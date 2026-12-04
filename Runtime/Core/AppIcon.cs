using System;
using System.Threading.Tasks;
using UnityEngine;

namespace CritterCrafter
{
    /// <summary>
    /// Draws the app's icon: the built-in sample creature in the library's three-tone cut-paper style, each
    /// part in its own colour, with ink outlines and eyes, on a rounded paper tile. Made by code like every
    /// other picture in the tool. Rows bottom-up (as Unity textures and PngWriter expect).
    /// </summary>
    public static class AppIcon
    {
        public static Color32[] Render(int size) => Render(SampleCritters.Blobby(), size);

        public static Color32[] Render(CritterModel model, int size)
        {
            const int ss = 2; // supersampling per axis
            int n = size * ss;
            var scene = new SdfScene(model);
            var b = scene.bounds;
            // three-quarter view from the front right, a little above
            var fwd = new Vector3(-0.42f, -0.30f, -0.86f).normalized;
            var right = Vector3.Cross(Vector3.up, fwd).normalized;
            var up = Vector3.Cross(fwd, right);
            var light = (-fwd * 0.45f + up * 0.75f - right * 0.5f).normalized;

            float minU = float.MaxValue, maxU = float.MinValue, minV = float.MaxValue, maxV = float.MinValue;
            for (int i = 0; i < 8; i++)
            {
                var c = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
                float pu = Vector3.Dot(c, right), pv = Vector3.Dot(c, up);
                minU = Math.Min(minU, pu); maxU = Math.Max(maxU, pu); minV = Math.Min(minV, pv); maxV = Math.Max(maxV, pv);
            }
            // the creature fills the middle of the tile, standing a little below the centre
            float extent = Math.Max(maxU - minU, maxV - minV) * 0.5f / 0.84f;
            var center = right * ((minU + maxU) * 0.5f) + up * ((minV + maxV) * 0.5f - extent * 0.02f) + fwd * Vector3.Dot(b.center, fwd);
            var feet = new Vector3(b.center.x, b.min.y, b.center.z);
            float shadowX = Vector3.Dot(feet - center, right) / extent * 0.5f + 0.5f, shadowY = Vector3.Dot(feet - center, up) / extent * 0.5f + 0.5f;
            float depthRange = Math.Max(1e-3f, b.extents.magnitude);

            var depth = new float[n * n];
            var shade = new float[n * n];
            var part = new int[n * n];
            Parallel.For(0, n, y =>
            {
                for (int x = 0; x < n; x++)
                {
                    float u = ((x + 0.5f) / n * 2f - 1f) * extent, v = ((y + 0.5f) / n * 2f - 1f) * extent;
                    var o = center + right * u + up * v - fwd * depthRange * 2f;
                    float t = 0f, hit = -1f;
                    int id = -1;
                    for (int i = 0; i < 160 && t < depthRange * 4f; i++)
                    {
                        float d = scene.Evaluate(o + fwd * t, out id);
                        if (d < extent * 0.001f) { hit = t; break; }
                        t += Math.Max(d * 0.85f, extent * 0.001f);
                    }
                    int idx = x + y * n;
                    depth[idx] = hit; part[idx] = id;
                    if (hit >= 0f) shade[idx] = Vector3.Dot(scene.Gradient(o + fwd * hit, extent * 0.004f), light);
                }
            });

            var paper = new Color(0.97f, 0.94f, 0.88f);
            var rim = new Color(0.80f, 0.47f, 0.33f);   // terracotta, the tool's accent
            var ink = new Color(0.10f, 0.08f, 0.07f);
            float edgeStep = Math.Max(1f, n * 0.006f);
            var hi = new Color[n * n];
            Parallel.For(0, n, y =>
            {
                for (int x = 0; x < n; x++)
                {
                    int idx = x + y * n;
                    float fx = (x + 0.5f) / n, fy = (y + 0.5f) / n;
                    // rounded tile with a thin accent rim, and a soft ground shadow under the creature
                    float tile = RoundedBox(fx - 0.5f, fy - 0.5f, 0.46f, 0.2f);
                    Color bg = tile > 0f ? Color.clear : tile > -0.018f ? rim : paper;
                    if (tile <= -0.018f)
                    {
                        float gx = (fx - shadowX) / 0.34f, gy = (fy - shadowY - 0.02f) / 0.055f;
                        if (gx * gx + gy * gy < 1f) bg = Color.Lerp(paper, rim, 0.22f);
                    }
                    if (depth[idx] < 0f) { hi[idx] = bg; continue; }
                    bool edge = false;
                    for (int k = 0; k < 4 && !edge; k++)
                    {
                        int nx = x + (int)(k == 0 ? edgeStep : k == 1 ? -edgeStep : 0), ny = y + (int)(k == 2 ? edgeStep : k == 3 ? -edgeStep : 0);
                        if (nx < 0 || ny < 0 || nx >= n || ny >= n) { edge = true; break; }
                        int ni = nx + ny * n;
                        if (depth[ni] < 0f || Math.Abs(depth[ni] - depth[idx]) > extent * 0.08f || (part[ni] != part[idx] && depth[ni] < depth[idx] - extent * 0.004f)) edge = true;
                    }
                    if (edge) { hi[idx] = ink; continue; }
                    var s = model.FindShape(part[idx]);
                    var c = s != null ? s.color : new Color(0.8f, 0.55f, 0.37f);
                    hi[idx] = shade[idx] > 0.62f ? Color.Lerp(c, Color.white, 0.28f) : shade[idx] > 0.1f ? c : new Color(c.r * 0.7f, c.g * 0.66f, c.b * 0.72f);
                }
            });

            // eyes: discs facing the viewer where they sit on the surface
            foreach (var e in model.eyes)
            {
                if (!e.visible) continue;
                var p = e.position;
                float ex = (Vector3.Dot(p - center, right) / extent * 0.5f + 0.5f) * n;
                float ey = (Vector3.Dot(p - center, up) / extent * 0.5f + 0.5f) * n;
                float r = e.size * 0.5f / extent * 0.5f * n;
                float eyeDepth = Vector3.Dot(p - center, fwd) + depthRange * 2f;
                var look = CritterMath.Rotate(CritterMath.Euler(e.rotation), Vector3.forward);
                float px = Vector3.Dot(look, right) * r * 0.35f, py = Vector3.Dot(look, up) * r * 0.35f;
                for (int y = (int)(ey - r - 2); y <= (int)(ey + r + 2); y++)
                    for (int x = (int)(ex - r - 2); x <= (int)(ex + r + 2); x++)
                    {
                        if (x < 0 || y < 0 || x >= n || y >= n) continue;
                        int idx = x + y * n;
                        // hidden behind something nearer than the eye's front
                        if (depth[idx] >= 0f && depth[idx] < eyeDepth - e.size * 0.6f) continue;
                        float dx = x + 0.5f - ex, dy = y + 0.5f - ey, d = (float)Math.Sqrt(dx * dx + dy * dy);
                        if (d > r) continue;
                        float dp = (float)Math.Sqrt((dx - px) * (dx - px) + (dy - py) * (dy - py));
                        float hx = dx - px + r * 0.18f, hy = dy - py - r * 0.2f;
                        Color c = d > r - edgeStep * 1.2f ? ink : e.scleraColor;
                        if (dp < r * 0.55f) c = e.irisColor;
                        if (dp < r * 0.55f * e.pupilSize) c = e.pupilColor;
                        if (hx * hx + hy * hy < r * r * 0.03f) c = Color.white;
                        hi[idx] = c;
                    }
            }

            var px32 = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float r = 0, g = 0, bl = 0, a = 0;
                    for (int sy = 0; sy < ss; sy++)
                        for (int sx = 0; sx < ss; sx++)
                        {
                            var c = hi[(x * ss + sx) + (y * ss + sy) * n];
                            r += c.r * c.a; g += c.g * c.a; bl += c.b * c.a; a += c.a;
                        }
                    float k = 1f / (ss * ss);
                    px32[x + y * size] = a > 0f
                        ? new Color32((byte)(r / a * 255f + 0.5f), (byte)(g / a * 255f + 0.5f), (byte)(bl / a * 255f + 0.5f), (byte)(a * k * 255f + 0.5f))
                        : new Color32(0, 0, 0, 0);
                }
            return px32;
        }

        /// <summary>Signed distance to a rounded square of half-size h and corner radius r (negative inside).</summary>
        static float RoundedBox(float x, float y, float h, float r)
        {
            float qx = Math.Abs(x) - h + r, qy = Math.Abs(y) - h + r;
            float ox = Math.Max(qx, 0f), oy = Math.Max(qy, 0f);
            return (float)Math.Sqrt(ox * ox + oy * oy) + Math.Min(Math.Max(qx, qy), 0f) - r;
        }
    }
}
