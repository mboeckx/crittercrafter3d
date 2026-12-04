using System;
using System.Collections.Generic;
using UnityEngine;

namespace CritterCrafter
{
    /// <summary>
    /// Mouth geometry (lips, a dark inside, teeth, a tongue) and its four bones. Mouth space: x along the width,
    /// y up, z out of the face; one unit is the mouth's width. Speech shapes are poses of the four bones, see
    /// <see cref="PoseFor"/> and <see cref="ShapeOf"/>.
    /// </summary>
    public static class MouthMesher
    {
        // vertex roles (MeshData.eyeRole), kept clear of the eye roles
        public const byte Lip = 10, Inside = 11, UpperTeeth = 12, LowerTeeth = 13, Tongue = 14;

        /// <summary>A mouth shape: how open, how wide, how much it smiles (negative frowns), how round ("oo").</summary>
        [Serializable]
        public struct Shape
        {
            public float open, wide, smile, round;
            public Shape(float open, float wide, float smile, float round) { this.open = open; this.wide = wide; this.smile = smile; this.round = round; }
            public static Shape Rest(MouthNode m) => new Shape(m.open, m.wide, m.smile, m.round);
        }

        /// <summary>Speech and expression presets (name, shape).</summary>
        public static readonly (string name, Shape shape)[] Presets =
        {
            ("A", new Shape(0.75f, 0.1f, 0f, 0f)),
            ("E", new Shape(0.35f, 0.5f, 0.15f, 0f)),
            ("I", new Shape(0.22f, 0.45f, 0.3f, 0f)),
            ("O", new Shape(0.6f, -0.4f, 0f, 0.8f)),
            ("U", new Shape(0.22f, -0.6f, 0f, 1f)),
            ("M B P", new Shape(0f, 0f, 0f, 0f)),
            ("F V", new Shape(0.1f, 0.15f, 0f, 0f)),
            ("L Th", new Shape(0.4f, 0f, 0f, 0f)),
            ("smile", new Shape(0.12f, 0.35f, 0.9f, 0f)),
            ("frown", new Shape(0.05f, -0.1f, -0.8f, 0f)),
            ("scream", new Shape(1f, 0.25f, -0.35f, 0.35f)),
            ("roar", new Shape(1f, 0.7f, -0.6f, 0f)),
        };

        static float StyleWidth(MouthStyle s) => s == MouthStyle.Monster ? 1.2f : s == MouthStyle.Cat ? 0.8f : 1f;
        public static float HalfWidth(MouthNode m, float wide, float round) => 0.5f * (1f + 0.35f * wide) * (1f - 0.45f * round) * StyleWidth(m.style);
        public static float HalfOpen(float open, float round) => 0.015f + 0.32f * Mathf.Clamp01(open) * (1f + 0.4f * round);
        static float LipRadius(MouthNode m) => Mathf.Clamp(m.lipThickness, 0.01f, 0.4f) * 0.5f * (m.style == MouthStyle.Beak ? 2.4f : m.style == MouthStyle.Anime ? 0.45f : 1f);

        /// <summary>A point on the lip line (mouth space, z = 0) at angle th: 0 = left corner, pi/2 = top.</summary>
        public static Vector2 Ring(MouthNode m, float th, Shape sh)
        {
            float hw = HalfWidth(m, sh.wide, sh.round), hh = HalfOpen(sh.open, sh.round);
            float c = Mathf.Cos(th), s = Mathf.Sin(th);
            float y = s * hh;
            if (m.style == MouthStyle.Anime) y = s > 0 ? s * hh * 0.25f : s * hh * 1.6f;          // flat top, deep "D" below
            if (m.style == MouthStyle.Cat && s > 0) y -= 0.07f * Mathf.Exp(-(c / 0.28f) * (c / 0.28f)) * s;   // ":3" dip
            y += sh.smile * 0.18f * (c * c - 0.35f);
            return new Vector2(c * hw, y);
        }

        /// <summary>Bone weights (upper, lower, left corner, right corner) of a vertex at mouth-space point p.</summary>
        public static Vector4 Weights(MouthNode m, Vector3 p, byte role)
        {
            var sh = Shape.Rest(m);
            float hw = Math.Max(HalfWidth(m, sh.wide, sh.round), 1e-3f), hh = Math.Max(HalfOpen(sh.open, sh.round), 0.06f);
            float yc = p.y - sh.smile * 0.18f * (p.x * p.x / (hw * hw) - 0.35f);
            float th = Mathf.Atan2(yc / hh, p.x / hw);
            float c = Mathf.Cos(th), s = Mathf.Sin(th);
            float corner = Mathf.Pow(Math.Abs(c), 4f);
            float rest = 1f - corner;
            float up = rest * Mathf.Clamp01(0.5f + s * 1.5f), low = rest - up;
            // teeth ride on their lip but still follow the corners in and out
            if (role == UpperTeeth) { up = rest; low = 0f; }
            else if (role == LowerTeeth) { up = 0f; low = rest; }
            else if (role == Tongue)
            {
                // the tongue squeezes between the lips: its top follows the upper lip as the mouth closes
                float realHh = Math.Max(HalfOpen(sh.open, sh.round), 0.02f);
                float f = Mathf.Clamp01((yc + realHh) / (2f * realHh));
                up = rest * f * f; low = rest - up;
            }
            return c > 0 ? new Vector4(up, low, corner, 0) : new Vector4(up, low, 0, corner);
        }

        /// <summary>Rest positions (creature space) of the upper, lower, left and right bones.</summary>
        public static Vector3[] BonePositions(MouthNode m)
        {
            var xf = new Xform(m.position, m.rotation, Vector3.one * m.size);
            var sh = Shape.Rest(m);
            float hw = HalfWidth(m, sh.wide, sh.round), hh = HalfOpen(sh.open, sh.round);
            float cy = sh.smile * 0.18f * 0.65f;
            return new[]
            {
                xf.TransformPoint(new Vector3(0, hh, 0)), xf.TransformPoint(new Vector3(0, -hh, 0)),
                xf.TransformPoint(new Vector3(hw, cy, 0)), xf.TransformPoint(new Vector3(-hw, cy, 0)),
            };
        }

        /// <summary>Bone offsets (creature space; upper, lower, left, right) that turn the resting mouth into shape.</summary>
        public static Vector3[] PoseFor(MouthNode m, Shape shape)
        {
            var r = Shape.Rest(m);
            float dOpen = shape.open - r.open, dWide = shape.wide - r.wide, dSmile = shape.smile - r.smile, dRound = shape.round - r.round;
            float sw = StyleWidth(m.style);
            var q = CritterMath.Euler(m.rotation);
            Vector3 W(Vector3 l) => CritterMath.Rotate(q, l * m.size);
            float cx = (0.175f * dWide - 0.225f * dRound) * sw;
            float cy = 0.117f * dSmile;
            return new[]
            {
                W(new Vector3(0, 0.2f * dOpen, 0.08f * dRound)),
                W(new Vector3(0, -0.44f * dOpen, 0.08f * dRound)),
                W(new Vector3(cx, cy, 0)),
                W(new Vector3(-cx, cy, 0)),
            };
        }

        /// <summary>The shape a set of bone offsets shows (the inverse of <see cref="PoseFor"/>).</summary>
        public static Shape ShapeOf(MouthNode m, Vector3 upper, Vector3 lower, Vector3 left, Vector3 right)
        {
            var qi = CritterMath.Conjugate(CritterMath.Euler(m.rotation));
            float k = 1f / Math.Max(m.size, 1e-4f);
            Vector3 L(Vector3 w) => CritterMath.Rotate(qi, w) * k;
            Vector3 u = L(upper), d = L(lower), cl = L(left), cr = L(right);
            var r = Shape.Rest(m);
            float sw = StyleWidth(m.style);
            float dOpen = (u.y - d.y) / 0.64f;
            float dRound = (u.z + d.z) * 0.5f / 0.08f;
            float dSmile = (cl.y + cr.y) * 0.5f / 0.117f;
            float dWide = ((cl.x - cr.x) * 0.5f / sw + 0.225f * dRound) / 0.175f;
            return new Shape(r.open + dOpen, r.wide + dWide, r.smile + dSmile, r.round + dRound);
        }

        // ------------------------------------------------------------------ mesh

        public static MeshData Build(MouthNode m, int ringSegments = 40)
        {
            var md = new MeshData();
            var xf = new Xform(m.position, m.rotation, Vector3.one * m.size);
            int part = m.id + CritterModel.MouthPartOffset;
            var sh = Shape.Rest(m);
            int n = ringSegments;
            float lipR = LipRadius(m);
            float hh = HalfOpen(sh.open, sh.round);

            var ring = new Vector2[n];
            var outward = new Vector2[n];
            for (int i = 0; i < n; i++) ring[i] = Ring(m, 2f * Mathf.PI * i / n, sh);
            for (int i = 0; i < n; i++)
            {
                var t = ring[(i + 1) % n] - ring[(i + n - 1) % n];
                var o = new Vector2(t.y, -t.x);                       // the ring runs anticlockwise: this points out
                outward[i] = o.sqrMagnitude > 1e-12f ? o.normalized : (ring[i].sqrMagnitude > 0 ? ring[i].normalized : Vector2.up);
            }

            // ---- inside: a shallow dark dish closing the lip line, a little in front of the surface
            {
                int rings = 4;
                int b0 = md.vertices.Count;
                for (int k = 0; k <= rings; k++)
                {
                    float f = 1f - (float)k / rings;                          // 1 = lip edge, 0 = middle
                    float z = Mathf.Lerp(0.004f, lipR * 0.5f, f * f);
                    for (int i = 0; i < n; i++)
                    {
                        var p = ring[i] * f;
                        Add(md, xf, new Vector3(p.x, p.y, z), Vector3.forward, part, Inside);
                    }
                }
                for (int k = 0; k < rings; k++)
                    for (int i = 0; i < n; i++)
                    {
                        int a = b0 + k * n + i, b = b0 + k * n + (i + 1) % n, c = a + n, d = b + n;
                        Quad(md, a, b, d, c, xf, Vector3.forward);
                    }
            }

            // ---- lips: a tube along the lip line
            {
                int seg = 8;
                int b0 = md.vertices.Count;
                float zc = lipR * (m.style == MouthStyle.Beak ? 1.2f : 0.8f);
                for (int i = 0; i < n; i++)
                {
                    var o = new Vector3(outward[i].x, outward[i].y, 0);
                    var cen = new Vector3(ring[i].x, ring[i].y, zc);
                    // thinner at the corners so they tuck in
                    float r = lipR * (0.55f + 0.45f * Mathf.Abs(Mathf.Sin(2f * Mathf.PI * i / n)));
                    for (int j = 0; j < seg; j++)
                    {
                        float a = 2f * Mathf.PI * j / seg;
                        var nrm = o * Mathf.Cos(a) + Vector3.forward * Mathf.Sin(a);
                        var p = cen + nrm * r;
                        if (m.style == MouthStyle.Beak) p.z += lipR * 1.4f * Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(ring[i].x) / 0.5f), 1.5f);
                        Add(md, xf, p, nrm, part, Lip);
                    }
                }
                for (int i = 0; i < n; i++)
                    for (int j = 0; j < seg; j++)
                    {
                        int a = b0 + i * seg + j, b = b0 + i * seg + (j + 1) % seg;
                        int c = b0 + ((i + 1) % n) * seg + j, d = b0 + ((i + 1) % n) * seg + (j + 1) % seg;
                        Quad(md, a, c, d, b, xf, null);
                    }
                FixWindingOutOf(md, b0, xf, ring, zc);
            }

            // ---- teeth
            bool teeth = m.teeth && hh > 0.02f;
            float tz = lipR * 0.45f + 0.006f;
            if (teeth)
            {
                float hwr = HalfWidth(m, sh.wide, sh.round);
                switch (m.style)
                {
                    case MouthStyle.Monster:
                        Spikes(md, xf, m, sh, part, 7, 0.75f, 0.11f, tz, true);
                        Spikes(md, xf, m, sh, part, 6, 0.65f, 0.08f, tz, false);
                        break;
                    case MouthStyle.Fangs:
                        Fang(md, xf, m, sh, part, -0.42f * hwr, 0.06f, 0.2f, tz);
                        Fang(md, xf, m, sh, part, 0.42f * hwr, 0.06f, 0.2f, tz);
                        break;
                    case MouthStyle.Toothy:
                        Band(md, xf, m, sh, part, 0.8f, 0.7f, tz, true);
                        Band(md, xf, m, sh, part, 0.7f, 0.5f, tz, false);
                        break;
                    default:
                        Band(md, xf, m, sh, part, 0.55f, 0.55f, tz, true);
                        break;
                }
            }

            // ---- tongue: a flat dome on the floor of the mouth
            if (m.tongue && hh > 0.03f)
            {
                var low = Ring(m, -Mathf.PI * 0.5f, sh);
                float rx = HalfWidth(m, sh.wide, sh.round) * 0.5f, ry = Math.Max(0.02f, Math.Abs(low.y) * 0.45f);
                var c = new Vector3(0, low.y + ry * 0.9f, lipR * 0.3f + 0.008f);
                int seg = 16, b0 = md.vertices.Count;
                Add(md, xf, c + new Vector3(0, 0, 0.01f), Vector3.forward, part, Tongue);
                for (int i = 0; i < seg; i++)
                {
                    float a = 2f * Mathf.PI * i / seg;
                    Add(md, xf, c + new Vector3(Mathf.Cos(a) * rx, Mathf.Sin(a) * ry, 0), Vector3.forward, part, Tongue);
                }
                for (int i = 0; i < seg; i++) Tri(md, b0, b0 + 1 + i, b0 + 1 + (i + 1) % seg, xf, Vector3.forward);
            }
            return md;
        }

        /// <summary>A row of triangular teeth hanging from the upper lip (or standing on the lower one).</summary>
        static void Spikes(MeshData md, Xform xf, MouthNode m, Shape sh, int part, int count, float span, float length, float z, bool upper)
        {
            float hw = HalfWidth(m, sh.wide, sh.round);
            for (int i = 0; i < count; i++)
            {
                float u = count == 1 ? 0 : (i / (float)(count - 1) * 2f - 1f) * span;
                float w = span * hw * 2f / count * 0.5f;
                var a = LipAt(m, sh, u - w / hw, upper); var b = LipAt(m, sh, u + w / hw, upper);
                var mid = (a + b) * 0.5f;
                float len = length * (1f - 0.35f * Mathf.Abs(u));
                var tip = mid + new Vector2(0, upper ? -len : len);
                Flat(md, xf, part, upper ? UpperTeeth : LowerTeeth, z, a, b, tip);
            }
        }

        static void Fang(MeshData md, Xform xf, MouthNode m, Shape sh, int part, float x, float halfWidth, float length, float z)
        {
            float hw = HalfWidth(m, sh.wide, sh.round);
            var a = LipAt(m, sh, (x - halfWidth) / hw, true); var b = LipAt(m, sh, (x + halfWidth) / hw, true);
            var tip = (a + b) * 0.5f + new Vector2(0, -length);
            Flat(md, xf, part, UpperTeeth, z, a, b, tip);
        }

        /// <summary>A strip of teeth along the lip, depth = fraction of the mouth's half height.</summary>
        static void Band(MeshData md, Xform xf, MouthNode m, Shape sh, int part, float span, float depth, float z, bool upper)
        {
            int seg = 12;
            float hh = HalfOpen(sh.open, sh.round);
            int b0 = md.vertices.Count;
            byte role = upper ? UpperTeeth : LowerTeeth;
            for (int i = 0; i <= seg; i++)
            {
                float u = (i / (float)seg * 2f - 1f) * span;
                var p = LipAt(m, sh, u, upper);
                float d = hh * depth * (1f - 0.5f * u * u);
                Add(md, xf, new Vector3(p.x, p.y, z), Vector3.forward, part, role);
                Add(md, xf, new Vector3(p.x, p.y + (upper ? -d : d), z), Vector3.forward, part, role);
            }
            for (int i = 0; i < seg; i++)
            {
                int a = b0 + i * 2;
                Quad(md, a, a + 2, a + 3, a + 1, xf, Vector3.forward);
            }
        }

        /// <summary>The point of the upper (or lower) lip line above (below) x = u * half width, u in -1..1.</summary>
        static Vector2 LipAt(MouthNode m, Shape sh, float u, bool upper)
        {
            u = Mathf.Clamp(u, -0.999f, 0.999f);
            float th = Mathf.Acos(u);
            return Ring(m, upper ? th : -th, sh);
        }

        static void Flat(MeshData md, Xform xf, int part, byte role, float z, Vector2 a, Vector2 b, Vector2 c)
        {
            int b0 = md.vertices.Count;
            Add(md, xf, new Vector3(a.x, a.y, z), Vector3.forward, part, role);
            Add(md, xf, new Vector3(b.x, b.y, z), Vector3.forward, part, role);
            Add(md, xf, new Vector3(c.x, c.y, z), Vector3.forward, part, role);
            Tri(md, b0, b0 + 1, b0 + 2, xf, Vector3.forward);
        }

        static void Add(MeshData md, Xform xf, Vector3 local, Vector3 localNormal, int part, byte role)
        {
            md.vertices.Add(xf.TransformPoint(local));
            md.normals.Add(CritterMath.Normalize(xf.TransformDirection(localNormal)));
            md.partIds.Add(part); md.eyeRole.Add(role);
        }

        /// <summary>A triangle facing the given mouth-space direction (null: as given).</summary>
        static void Tri(MeshData md, int a, int b, int c, Xform xf, Vector3? facing)
        {
            if (facing.HasValue)
            {
                var n = Vector3.Cross(md.vertices[b] - md.vertices[a], md.vertices[c] - md.vertices[a]);
                // same convention as the eyes: the triangle's cross product points out of the front
                if (Vector3.Dot(n, xf.TransformDirection(facing.Value)) < 0) { var t = b; b = c; c = t; }
            }
            md.triangles.Add(a); md.triangles.Add(b); md.triangles.Add(c);
        }

        static void Quad(MeshData md, int a, int b, int c, int d, Xform xf, Vector3? facing)
        {
            Tri(md, a, b, c, xf, facing);
            Tri(md, a, c, d, xf, facing);
        }

        /// <summary>Lip tube triangles face away from the tube's centre line.</summary>
        static void FixWindingOutOf(MeshData md, int baseIndex, Xform xf, Vector2[] ring, float zc)
        {
            int start = 0;
            while (start < md.triangles.Count && md.triangles[start] < baseIndex) start += 3;
            for (int t = start; t < md.triangles.Count; t += 3)
            {
                int a = md.triangles[t], b = md.triangles[t + 1], c = md.triangles[t + 2];
                if (a < baseIndex) continue;
                var n = Vector3.Cross(md.vertices[b] - md.vertices[a], md.vertices[c] - md.vertices[a]);
                var center = (md.vertices[a] + md.vertices[b] + md.vertices[c]) / 3f;
                // nearest point on the tube's centre line
                var local = xf.InverseTransformPoint(center);
                var best = Vector2.zero; float bd = float.MaxValue;
                foreach (var r in ring) { float d = (new Vector2(local.x, local.y) - r).sqrMagnitude; if (d < bd) { bd = d; best = r; } }
                var axis = xf.TransformPoint(new Vector3(best.x, best.y, zc));
                if (Vector3.Dot(n, center - axis) < 0f) { md.triangles[t + 1] = c; md.triangles[t + 2] = b; }
            }
        }

        /// <summary>Base colour of a mouth vertex/texel.</summary>
        public static Color Shade(MouthNode m, byte role) =>
            role == Lip ? m.lipColor : role == UpperTeeth || role == LowerTeeth ? m.teethColor : role == Tongue ? m.tongueColor : m.insideColor;

        /// <summary>Sensible looks per style, applied when the style is picked.</summary>
        public static void ApplyStyleDefaults(MouthNode m)
        {
            switch (m.style)
            {
                case MouthStyle.Smile: m.teeth = false; m.tongue = true; m.open = 0.15f; m.smile = 0.5f; m.lipThickness = 0.1f; break;
                case MouthStyle.Toothy: m.teeth = true; m.tongue = true; m.open = 0.35f; m.smile = 0.4f; m.lipThickness = 0.1f; break;
                case MouthStyle.Monster: m.teeth = true; m.tongue = true; m.open = 0.45f; m.smile = -0.1f; m.lipThickness = 0.07f; m.insideColor = new Color(0.15f, 0.03f, 0.05f); break;
                case MouthStyle.Fangs: m.teeth = true; m.tongue = true; m.open = 0.3f; m.smile = 0.2f; m.lipThickness = 0.08f; break;
                case MouthStyle.Anime: m.teeth = false; m.tongue = true; m.open = 0.3f; m.smile = 0.1f; m.lipThickness = 0.08f; m.lipColor = new Color(0.3f, 0.12f, 0.12f); break;
                case MouthStyle.Cat: m.teeth = false; m.tongue = false; m.open = 0.05f; m.smile = 0.2f; m.lipThickness = 0.08f; break;
                case MouthStyle.Beak: m.teeth = false; m.tongue = true; m.open = 0.2f; m.smile = 0f; m.lipThickness = 0.12f; m.lipColor = new Color(0.95f, 0.7f, 0.2f); break;
            }
        }
    }
}
