using UnityEngine;

namespace CritterCrafter.EditorTools
{
    /// <summary>Pure pixel rendering for the library icons (no editor API, so it can be tested headless).</summary>
    static class IconRaster
    {
        public static Color[] Eye(EyeStyle style, Color ink, int size)
        {
            var e = new EyeNode { style = style };
            if (style == EyeStyle.Bug) { e.irisColor = new Color(0.4f, 0.1f, 0.1f); e.pupilColor = new Color(0.05f, 0.02f, 0.02f); }
            if (style == EyeStyle.Goat || style == EyeStyle.Slit) e.irisColor = new Color(0.85f, 0.65f, 0.1f);
            var px = new Color[size * size];
            float sx = style == EyeStyle.Almond ? 1.15f : 1f, sy = style == EyeStyle.Almond ? 0.8f : 1f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size * 2f - 1f, v = (y + 0.5f) / size * 2f - 1f;
                    u /= 0.78f * sx; v /= 0.78f * sy;
                    float r2 = u * u + v * v;
                    if (r2 > 1f) { px[x + y * size] = Color.clear; continue; }
                    var dir = new Vector3(u, v, Mathf.Sqrt(1f - r2));
                    var c = EyeMesher.Shade(e, dir, 1);
                    float shade = Mathf.Lerp(0.78f, 1f, Mathf.Clamp01(Vector3.Dot(dir, new Vector3(-0.4f, 0.5f, 0.77f))));
                    c = c * shade; c.a = 1f;
                    if (r2 > 0.86f) c = ink;               // outline ring
                    px[x + y * size] = c;
                }
            // a small square highlight, deliberately graphic rather than glossy
            for (int y = (int)(size * 0.64f); y < (int)(size * 0.72f); y++)
                for (int x = (int)(size * 0.36f); x < (int)(size * 0.44f); x++)
                    if (px[x + y * size].a > 0) px[x + y * size] = Color.white;
            return px;
        }

        public static Color[] Shape(SdfScene scene, bool advanced, Color ink, int size)
        {
            var b = scene.bounds;
            // three-quarter view from front-right-above
            var fwd = new Vector3(-0.62f, -0.48f, -0.62f).normalized;
            if (advanced) fwd = new Vector3(-0.9f, -0.25f, -0.35f).normalized; // splines read better from the side
            var right = Vector3.Cross(Vector3.up, fwd).normalized;
            var up = Vector3.Cross(fwd, right);
            // light from the viewer's upper left, so the three visible faces of a box get three tones
            var light = (-fwd * 0.45f + up * 0.75f - right * 0.5f).normalized;

            // frame the projected silhouette of the bounds rather than the bounding sphere
            float minU = float.MaxValue, maxU = float.MinValue, minV = float.MaxValue, maxV = float.MinValue;
            for (int i = 0; i < 8; i++)
            {
                var c = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
                float pu = Vector3.Dot(c, right), pv = Vector3.Dot(c, up);
                minU = Mathf.Min(minU, pu); maxU = Mathf.Max(maxU, pu); minV = Mathf.Min(minV, pv); maxV = Mathf.Max(maxV, pv);
            }
            var center = b.center - right * (Vector3.Dot(b.center, right) - (minU + maxU) * 0.5f) - up * (Vector3.Dot(b.center, up) - (minV + maxV) * 0.5f);
            float extent = Mathf.Max(1e-3f, Mathf.Max(maxU - minU, maxV - minV) * 0.5f) * 0.92f;
            float depthRange = Mathf.Max(1e-3f, b.extents.magnitude);

            var depth = new float[size * size];
            var shade = new float[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = ((x + 0.5f) / size * 2f - 1f) * extent, v = ((y + 0.5f) / size * 2f - 1f) * extent;
                    var o = center + right * u + up * v - fwd * depthRange * 2f;
                    float t = 0f, hit = -1f;
                    for (int i = 0; i < 128 && t < depthRange * 4f; i++)
                    {
                        float d = scene.Evaluate(o + fwd * t);
                        if (d < extent * 0.002f) { hit = t; break; }
                        t += Mathf.Max(d * 0.8f, extent * 0.002f);
                    }
                    int idx = x + y * size;
                    depth[idx] = hit;
                    if (hit >= 0f)
                    {
                        var n = scene.Gradient(o + fwd * hit, extent * 0.01f);
                        shade[idx] = Vector3.Dot(n, light);
                    }
                }

            var clayLight = new Color32(232, 180, 136, 255);
            var clay = new Color32(206, 140, 94, 255);
            var clayShadow = new Color32(170, 98, 62, 255);
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    int idx = x + y * size;
                    if (depth[idx] < 0f) { px[idx] = Color.clear; continue; }
                    // outline where a neighbour misses or jumps in depth
                    bool edge = false;
                    for (int k = 0; k < 4 && !edge; k++)
                    {
                        int nx = x + (k == 0 ? 2 : k == 1 ? -2 : 0), ny = y + (k == 2 ? 2 : k == 3 ? -2 : 0);
                        if (nx < 0 || ny < 0 || nx >= size || ny >= size) { edge = true; break; }
                        float nd = depth[nx + ny * size];
                        if (nd < 0f || Mathf.Abs(nd - depth[idx]) > extent * 0.12f) edge = true;
                    }
                    if (edge) { px[idx] = ink; continue; }
                    // three flat tones with hard terminators, like a cut-paper illustration
                    px[idx] = shade[idx] > 0.62f ? (Color)clayLight : shade[idx] > 0.12f ? (Color)clay : (Color)clayShadow;
                }
            return px;
        }
    }
}
