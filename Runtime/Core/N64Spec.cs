using System;
using System.Collections.Generic;
using UnityEngine;

namespace CritterCrafter
{
    /// <summary>Settings of the Pyrite64 / N64 mode, saved with the creature.</summary>
    [Serializable]
    public class N64Settings
    {
        [Tooltip("Keep the creature inside Pyrite64's (N64) limits while you build it, and export it that way")]
        public bool enabled;
        [Tooltip("Most triangles for the whole creature, eyes and mouth included")]
        public int triangleBudget = 1200;
        [Tooltip("Texture width and height in pixels (the N64's texture memory is 4 KB: 64 x 64 fits at 4 or 8 bits a pixel)")]
        public int textureSize = 64;
        [Tooltip("Also store the painted colours in the vertices (shaded without a texture)")]
        public bool vertexColors = true;
        [Tooltip("The creature's height in engine units after export")]
        public float height = 100f;

        public N64Settings Clone() => (N64Settings)MemberwiseClone();
    }

    /// <summary>
    /// The limits of the Pyrite64 engine (an N64 engine built on tiny3d) and the conversions that meet them:
    /// a triangle budget, one bone per vertex (tiny3d skins rigidly, up to three bones per triangle), a small
    /// texture plus vertex colours, low-detail eyes and mouths, no ink outline (it would be a second material
    /// and double the triangles), and vertex positions scaled so they keep their precision as 16-bit integers.
    /// </summary>
    public static class N64Spec
    {
        /// <summary>tiny3d's vertex cache; its converter splits meshes into parts of this many vertices.</summary>
        public const int VertexCache = 70;
        /// <summary>The import pre-scale Pyrite64 uses by default when it turns positions into 16-bit integers.</summary>
        public const float ImportPreScale = 16f;
        public const int EyeSegments = 6, MouthSegments = 12;
        public static readonly int[] TextureSizes = { 32, 64, 128, 256 };

        /// <summary>Each vertex follows only its strongest bone.</summary>
        public static void MakeRigid(VertexWeights[] w)
        {
            for (int i = 0; i < w.Length; i++)
            {
                var v = w[i];
                int b = v.b0; float best = v.w0;
                if (v.w1 > best) { best = v.w1; b = v.b1; }
                if (v.w2 > best) { best = v.w2; b = v.b2; }
                if (v.w3 > best) { b = v.b3; }
                w[i] = new VertexWeights { b0 = b, w0 = 1f };
            }
        }

        public static bool IsRigid(VertexWeights[] w)
        {
            foreach (var v in w)
                if (v.w1 > 0f || v.w2 > 0f || v.w3 > 0f || Math.Abs(v.w0 - 1f) > 1e-4f) return false;
            return true;
        }

        /// <summary>The painted texture sampled at each vertex (bilinear), for engines and looks that use vertex colours.</summary>
        public static Color32[] VertexColors(MeshData mesh, Color32[] texture, int size)
        {
            var c = new Color32[mesh.VertexCount];
            if (mesh.uvs == null || texture == null) { for (int i = 0; i < c.Length; i++) c[i] = new Color32(255, 255, 255, 255); return c; }
            for (int i = 0; i < c.Length; i++)
            {
                float x = mesh.uvs[i].x * size - 0.5f, y = mesh.uvs[i].y * size - 0.5f;
                int x0 = Clamp((int)Math.Floor(x), size), y0 = Clamp((int)Math.Floor(y), size);
                int x1 = Clamp(x0 + 1, size), y1 = Clamp(y0 + 1, size);
                float fx = Math.Max(0f, Math.Min(1f, x - x0)), fy = Math.Max(0f, Math.Min(1f, y - y0));
                Color32 a = texture[x0 + y0 * size], b = texture[x1 + y0 * size], d = texture[x0 + y1 * size], e = texture[x1 + y1 * size];
                byte L(byte p, byte q, byte r, byte s) => (byte)Math.Round((p * (1 - fx) + q * fx) * (1 - fy) + (r * (1 - fx) + s * fx) * fy);
                c[i] = new Color32(L(a.r, b.r, d.r, e.r), L(a.g, b.g, d.g, e.g), L(a.b, b.b, d.b, e.b), 255);
            }
            return c;
        }

        static int Clamp(int v, int size) => v < 0 ? 0 : v >= size ? size - 1 : v;

        /// <summary>The factor that makes the creature <see cref="N64Settings.height"/> units tall.</summary>
        public static float UnitScale(MeshData mesh, N64Settings s)
        {
            if (mesh == null || mesh.VertexCount == 0) return 1f;
            float h = mesh.ComputeBounds().size.y;
            return h > 1e-4f ? Math.Max(1e-3f, s.height) / h : 1f;
        }

        public struct Check
        {
            public bool ok;
            public string text;
            public Check(bool ok, string text) { this.ok = ok; this.text = text; }
        }

        /// <summary>How a built creature measures up against the limits, one line per limit.</summary>
        public static List<Check> Report(MeshData mesh, VertexWeights[] weights, Rig rig, N64Settings s, int textureSize, bool outline)
        {
            var r = new List<Check>();
            if (mesh == null || mesh.VertexCount == 0) { r.Add(new Check(false, "nothing built yet")); return r; }
            int tris = mesh.TriangleCount;
            r.Add(new Check(tris <= s.triangleBudget, $"{tris:N0} of {s.triangleBudget:N0} triangles"));
            int parts = (mesh.VertexCount + VertexCache - 1) / VertexCache;
            r.Add(new Check(mesh.VertexCount <= 65535, $"{mesh.VertexCount:N0} vertices (about {parts} loads of {VertexCache})"));
            bool rigid = weights != null && IsRigid(weights);
            r.Add(new Check(rigid, rigid ? "one bone per vertex" : "vertices blend several bones (tiny3d uses one)"));
            if (rig != null) r.Add(new Check(rig.bones.Count <= 255, $"{rig.bones.Count} bones"));
            r.Add(new Check(textureSize <= 64, textureSize <= 64 ? $"texture {textureSize} x {textureSize} fits the 4 KB texture memory (CI4 / CI8)"
                                                                  : $"texture {textureSize} x {textureSize} needs Pyrite64's big-texture mode"));
            float scale = UnitScale(mesh, s);
            var b = mesh.ComputeBounds();
            float far = Math.Max(Math.Max(Math.Abs(b.min.x), Math.Abs(b.max.x)), Math.Max(Math.Max(Math.Abs(b.min.y), Math.Abs(b.max.y)), Math.Max(Math.Abs(b.min.z), Math.Abs(b.max.z))));
            float fixedMax = far * scale * ImportPreScale;
            r.Add(new Check(fixedMax <= 32767f, $"positions reach {far * scale:0.#} units ({fixedMax:N0} of 32,767 after the x{ImportPreScale:0} import scale)"));
            r.Add(new Check(true, outline ? "the ink outline is a second mesh and material: it is left out" : "one material"));
            return r;
        }
    }
}
