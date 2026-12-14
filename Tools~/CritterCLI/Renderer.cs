using System;
using System.Collections.Generic;
using CritterCrafter;
using UnityEngine;

/// <summary>
/// A small software rasterizer for previews: the textured creature from several labelled angles, all at the same
/// scale so proportions can be compared between views. Orthographic, 2x supersampled, simple key + fill light.
/// Conventions: +Y up, the creature faces +Z, mirrored ".L" parts are on +X. Seen from the front, +X is on the
/// screen's left; seen from the top, the face points up the image.
/// </summary>
static class Renderer
{
    public struct View
    {
        public string label; public float yaw, pitch;
        public View(string l, float y, float p) { label = l; yaw = y; pitch = p; }
    }

    /// <summary>yaw 0 looks at the face (camera on +Z), 90 at the +X side, 180 at the back; pitch 90 looks down.</summary>
    public static readonly View[] Sheet =
    {
        new View("FRONT", 0, 0), new View("3/4 +X", 35, 20), new View("SIDE +X", 90, 0),
        new View("BACK", 180, 0), new View("3/4 -X LOW", -40, -8), new View("TOP", 180, 89.5f),
    };

    public sealed class Image
    {
        public readonly int w, h; public readonly Color32[] px;
        public Image(int w, int h) { this.w = w; this.h = h; px = new Color32[w * h]; }
    }

    /// <summary>Renders the views side by side in rows of <paramref name="columns"/>, each cell size x size pixels.</summary>
    public static Image RenderSheet(MeshData mesh, Color[] tex, int texSize, IList<View> views, int size, int columns, bool unlit)
    {
        int cols = Math.Min(columns, views.Count), rows = (views.Count + cols - 1) / cols;
        var sheet = new Image(cols * size, rows * size);
        Framing(mesh, out var center, out float radius);
        for (int i = 0; i < views.Count; i++)
        {
            var cell = RenderView(mesh, tex, texSize, views[i], size, center, radius, unlit);
            int ox = (i % cols) * size, oy = (i / cols) * size;
            for (int y = 0; y < size; y++) Array.Copy(cell.px, y * size, sheet.px, (oy + y) * sheet.w + ox, size);
        }
        return sheet;
    }

    /// <summary>The middle of the mesh and the radius of a sphere around it, so every angle fits the frame.</summary>
    public static void Framing(MeshData mesh, out Vector3 center, out float radius)
    {
        center = mesh.ComputeBounds().center;
        radius = 1e-4f;
        foreach (var v in mesh.vertices) radius = Math.Max(radius, (v - center).magnitude);
    }

    /// <summary>One view with a fixed framing (for animation frames, where the mesh moves but the camera must not).</summary>
    public static Image RenderFrame(MeshData mesh, Color[] tex, int texSize, View view, int size, Vector3 center, float radius, bool unlit, bool flatBackground) =>
        RenderView(mesh, tex, texSize, view, size, center, radius, unlit, flatBackground);

    static Image RenderView(MeshData mesh, Color[] tex, int texSize, View view, int size, Vector3 center, float radius, bool unlit, bool flatBackground = false)
    {
        const int ss = 2;
        int W = size * ss;
        float yaw = view.yaw * Mathf.Deg2Rad, pitch = view.pitch * Mathf.Deg2Rad;
        var toCam = new Vector3((float)(Math.Sin(yaw) * Math.Cos(pitch)), (float)Math.Sin(pitch), (float)(Math.Cos(yaw) * Math.Cos(pitch)));
        var fwd = -toCam;
        var right = Vector3.Cross(Vector3.up, fwd).normalized;
        var up = Vector3.Cross(fwd, right);
        float scale = W * 0.46f / radius;
        // light from the viewer's upper left, a little in front
        var light = (toCam * 0.8f + up * 0.6f - right * 0.45f).normalized;

        var col = new Color[W * W];
        var depth = new float[W * W];
        for (int i = 0; i < depth.Length; i++) depth[i] = float.MinValue;
        for (int y = 0; y < W; y++)
        {
            float t = y / (float)W;
            var bg = flatBackground ? new Color(0.82f, 0.82f, 0.8f) : new Color(0.86f - 0.1f * t, 0.86f - 0.1f * t, 0.84f - 0.1f * t);
            for (int x = 0; x < W; x++) col[y * W + x] = bg;
        }

        int nv = mesh.VertexCount;
        var sx = new float[nv]; var sy = new float[nv]; var sz = new float[nv];
        for (int i = 0; i < nv; i++)
        {
            var p = mesh.vertices[i] - center;
            sx[i] = W * 0.5f + Vector3.Dot(p, right) * scale;
            sy[i] = W * 0.5f - Vector3.Dot(p, up) * scale;
            sz[i] = Vector3.Dot(p, toCam);
        }
        var uv = mesh.uvs; var nrm = mesh.normals; var tri = mesh.triangles;
        bool hasTex = tex != null && uv != null;
        for (int t = 0; t < tri.Count; t += 3)
        {
            int a = tri[t], bI = tri[t + 1], c = tri[t + 2];
            float area = (sx[bI] - sx[a]) * (sy[c] - sy[a]) - (sx[c] - sx[a]) * (sy[bI] - sy[a]);
            if (Math.Abs(area) < 1e-9f) continue;
            int x0 = Math.Max(0, (int)Math.Floor(Math.Min(sx[a], Math.Min(sx[bI], sx[c]))));
            int x1 = Math.Min(W - 1, (int)Math.Ceiling(Math.Max(sx[a], Math.Max(sx[bI], sx[c]))));
            int y0 = Math.Max(0, (int)Math.Floor(Math.Min(sy[a], Math.Min(sy[bI], sy[c]))));
            int y1 = Math.Min(W - 1, (int)Math.Ceiling(Math.Max(sy[a], Math.Max(sy[bI], sy[c]))));
            float inv = 1f / area;
            for (int y = y0; y <= y1; y++)
            {
                float py = y + 0.5f;
                for (int x = x0; x <= x1; x++)
                {
                    float px = x + 0.5f;
                    float w0 = ((sx[bI] - px) * (sy[c] - py) - (sx[c] - px) * (sy[bI] - py)) * inv;
                    float w1 = ((sx[c] - px) * (sy[a] - py) - (sx[a] - px) * (sy[c] - py)) * inv;
                    float w2 = 1f - w0 - w1;
                    if (w0 < 0 || w1 < 0 || w2 < 0) continue;
                    float z = w0 * sz[a] + w1 * sz[bI] + w2 * sz[c];
                    int k = y * W + x;
                    if (z <= depth[k]) continue;
                    depth[k] = z;
                    Color baseCol = new Color(0.8f, 0.8f, 0.8f);
                    if (hasTex)
                    {
                        var u = uv[a] * w0 + uv[bI] * w1 + uv[c] * w2;
                        int tx = Math.Clamp((int)(u.x * texSize), 0, texSize - 1), ty = Math.Clamp((int)(u.y * texSize), 0, texSize - 1);
                        baseCol = tex[tx + ty * texSize];
                    }
                    if (!unlit)
                    {
                        var n = (nrm[a] * w0 + nrm[bI] * w1 + nrm[c] * w2).normalized;
                        if (Vector3.Dot(n, toCam) < 0) n = -n;
                        float d = Math.Max(0f, Vector3.Dot(n, light));
                        float rim = (float)Math.Pow(1f - Math.Max(0f, Vector3.Dot(n, toCam)), 3) * 0.15f;
                        float sh = 0.42f + 0.62f * d + rim;
                        baseCol = new Color(baseCol.r * sh, baseCol.g * sh, baseCol.b * sh);
                    }
                    col[k] = baseCol;
                }
            }
        }

        // silhouette edge: darken background pixels next to the creature, so pale parts read against the backdrop
        var outImg = new Image(size, size);
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float r = 0, g = 0, bl = 0;
                for (int dy = 0; dy < ss; dy++)
                    for (int dx = 0; dx < ss; dx++)
                    {
                        int X = x * ss + dx, Y = y * ss + dy, k = Y * W + X;
                        var cc = col[k];
                        if (depth[k] == float.MinValue && NearSurface(depth, W, X, Y)) cc = new Color(0.25f, 0.25f, 0.27f);
                        r += cc.r; g += cc.g; bl += cc.b;
                    }
                float q = 1f / (ss * ss);
                outImg.px[y * size + x] = new Color32(B(r * q), B(g * q), B(bl * q), 255);
            }
        if (!string.IsNullOrEmpty(view.label))
        {
            DrawText(outImg, view.label, 8, 8, 3, new Color32(60, 60, 64, 255));
            // a frame line between cells
            for (int i = 0; i < size; i++) { outImg.px[i] = outImg.px[i * size] = new Color32(150, 150, 150, 255); }
        }
        return outImg;
    }

    static bool NearSurface(float[] depth, int W, int x, int y)
    {
        for (int dy = -2; dy <= 2; dy++)
            for (int dx = -2; dx <= 2; dx++)
            {
                int X = x + dx, Y = y + dy;
                if (X < 0 || Y < 0 || X >= W || Y >= W) continue;
                if (depth[Y * W + X] != float.MinValue) return true;
            }
        return false;
    }

    static byte B(float f) => (byte)Math.Clamp((int)Math.Round(f * 255f), 0, 255);

    /// <summary>Converts to the bottom-row-first order PngWriter expects.</summary>
    public static byte[] ToPng(Image img)
    {
        var flipped = new Color32[img.px.Length];
        for (int y = 0; y < img.h; y++) Array.Copy(img.px, y * img.w, flipped, (img.h - 1 - y) * img.w, img.w);
        return PngWriter.Encode(flipped, img.w, img.h);
    }

    // ------------------------------------------------------------------ a 3x5 pixel font for the view labels

    static readonly Dictionary<char, string> Glyphs = new Dictionary<char, string>
    {
        ['A'] = ".#.#.#####.##.#", ['B'] = "##.#.###.#.###.", ['C'] = ".###..#..#...##", ['D'] = "##.#.##.##.###.", ['E'] = "####..##.#..###",
        ['F'] = "####..##.#..#..", ['G'] = ".###..#.##.#.##", ['H'] = "#.##.#####.##.#", ['I'] = "###.#..#..#.###", ['J'] = "..#..#..##.#.#.",
        ['K'] = "#.##.###.#.##.#", ['L'] = "#..#..#..#..###", ['M'] = "#.########.##.#", ['N'] = "##.#.##.##.##.#", ['O'] = ".#.#.##.##.#.#.",
        ['P'] = "##.#.###.#..#..", ['Q'] = ".#.#.##.###..##", ['R'] = "##.#.###.#.##.#", ['S'] = ".###...#...###.", ['T'] = "###.#..#..#..#.",
        ['U'] = "#.##.##.##.####", ['V'] = "#.##.##.##.#.#.", ['W'] = "#.##.########.#", ['X'] = "#.##.#.#.#.##.#", ['Y'] = "#.##.#.#..#..#.",
        ['Z'] = "###..#.#.#..###", ['0'] = "####.##.##.####", ['1'] = ".#.##..#..#.###", ['2'] = "##...#.#.#..###", ['3'] = "##...#.#...###.",
        ['4'] = "#.##.####..#..#", ['5'] = "####..##...###.", ['6'] = ".###..####.####", ['7'] = "###..#.#..#..#.", ['8'] = "####.#####.####",
        ['9'] = "####.####..###.", ['/'] = "..#..#.#.#..#..", ['-'] = "......###......", ['.'] = ".............#.", [':'] = "....#.....#....",
        ['+'] = "....#.###.#....", [','] = "..........#.#..",
    };

    public static void DrawText(Image img, string text, int x, int y, int scale, Color32 c)
    {
        foreach (char ch0 in text.ToUpperInvariant())
        {
            if (Glyphs.TryGetValue(ch0, out var g))
            {
                for (int r = 0; r < 5; r++)
                    for (int k = 0; k < 3; k++)
                        if (g[r * 3 + k] == '#')
                            for (int dy = 0; dy < scale; dy++)
                                for (int dx = 0; dx < scale; dx++)
                                {
                                    int X = x + k * scale + dx, Y = y + r * scale + dy;
                                    if (X >= 0 && Y >= 0 && X < img.w && Y < img.h) img.px[Y * img.w + X] = c;
                                }
            }
            x += 4 * scale;
        }
    }
}
