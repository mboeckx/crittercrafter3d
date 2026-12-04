using System;
using UnityEngine;

namespace CritterCrafter
{
    /// <summary>
    /// Eyes are separate geometry (not part of the SDF body) so they never melt into the skin.
    /// Each eye is a UV-sphere eyeball plus an optional eyelid shell that rotates to blink.
    /// </summary>
    public static class EyeMesher
    {
        public const float LidScale = 1.08f;

        public static Vector3 EyeballScale(EyeNode e)
        {
            switch (e.style)
            {
                case EyeStyle.Almond: return new Vector3(1.15f, 0.8f, 0.9f);
                case EyeStyle.Bug: return new Vector3(1f, 1f, 1.1f);
                case EyeStyle.Anime: case EyeStyle.AnimeStar: return new Vector3(0.92f, 1.12f, 0.9f);
                case EyeStyle.Serious: case EyeStyle.Angry: return new Vector3(1.08f, 0.92f, 0.95f);
                default: return Vector3.one;
            }
        }

        /// <summary>Rest rotation of the lid relative to the eye (open state), about the lid's blink axis.</summary>
        public static float LidOpenRotation(EyeNode e) => -(90f + e.lidOpenAngle);

        /// <summary>
        /// Roll of the lid around the look axis, in degrees. lidTilt is measured towards the middle of the
        /// creature, so a mirrored pair slants the same way (both angry, not one angry and one sad).
        /// </summary>
        public static float LidRoll(EyeNode e)
        {
            if (e.lidTilt == 0f) return 0f;
            var localX = CritterMath.Rotate(CritterMath.Euler(e.rotation), Vector3.right);
            float inward = e.position.x >= 0f ? -1f : 1f;         // world X direction towards the middle
            bool innerIsPlusX = localX.x * inward >= 0f;
            // rolling about +Z lifts the +X end of the lid edge; angry lowers the inner end
            return innerIsPlusX ? -e.lidTilt : e.lidTilt;
        }

        /// <summary>Axis the lid turns about to blink, in the eye's local space (slanted with the lid).</summary>
        public static Vector3 BlinkAxis(EyeNode e) => CritterMath.Rotate(CritterMath.AxisAngle(Vector3.forward, LidRoll(e)), Vector3.right);

        public static MeshData Build(EyeNode e, int segments = 20)
        {
            var m = new MeshData();
            var xf = new Xform(e.position, e.rotation, Vector3.one);
            float r = e.size * 0.5f;
            int partId = e.id + CritterModel.EyePartOffset;
            AddSphere(m, xf, r, EyeballScale(e), segments, partId, 1, 0f, Mathf.PI);
            if (e.hasLid)
            {
                // Lid: front hemisphere (closed state), then rotated open around the eye's X axis.
                var lidRot = CritterMath.Mul(xf.rotation, CritterMath.Mul(CritterMath.AxisAngle(Vector3.forward, LidRoll(e)), CritterMath.AxisAngle(Vector3.right, LidOpenRotation(e))));
                var lidXf = new Xform { position = e.position, rotation = lidRot, scale = Vector3.one };
                AddCap(m, lidXf, r * LidScale, EyeballScale(e), segments, partId, 2);
            }
            return m;
        }

        // Sphere aligned so the poles are along local Z (the look direction).
        static void AddSphere(MeshData m, Xform xf, float r, Vector3 shape, int seg, int partId, byte role, float th0, float th1)
        {
            int rings = seg, sectors = seg * 2;
            int baseIndex = m.vertices.Count;
            for (int i = 0; i <= rings; i++)
            {
                float th = th0 + (th1 - th0) * i / rings; // 0 = front (+Z)
                float st = (float)Math.Sin(th), ct = (float)Math.Cos(th);
                for (int j = 0; j <= sectors; j++)
                {
                    float ph = 2f * Mathf.PI * j / sectors;
                    var n = new Vector3(st * (float)Math.Cos(ph), st * (float)Math.Sin(ph), ct);
                    var lp = CritterMath.Mul(n * r, shape);
                    m.vertices.Add(xf.TransformPoint(lp));
                    var ln = CritterMath.Normalize(CritterMath.Div(n, shape));
                    m.normals.Add(xf.TransformDirection(ln));
                    m.partIds.Add(partId); m.eyeRole.Add(role);
                }
            }
            for (int i = 0; i < rings; i++)
                for (int j = 0; j < sectors; j++)
                {
                    int a = baseIndex + i * (sectors + 1) + j, b = a + sectors + 1;
                    // Outward facing, clockwise winding for Unity.
                    m.triangles.Add(a); m.triangles.Add(a + 1); m.triangles.Add(b);
                    m.triangles.Add(a + 1); m.triangles.Add(b + 1); m.triangles.Add(b);
                }
            FixWinding(m, baseIndex, xf.position);
        }

        static void AddCap(MeshData m, Xform xf, float r, Vector3 shape, int seg, int partId, byte role)
        {
            int start = m.vertices.Count;
            int triStart = m.triangles.Count;
            AddSphere(m, xf, r, shape, seg, partId, role, 0f, Mathf.PI * 0.5f);
            // Make the lid double sided so the inside isn't invisible when seen at an angle.
            int count = m.vertices.Count - start;
            int triEnd = m.triangles.Count;
            for (int i = 0; i < count; i++)
            {
                m.vertices.Add(m.vertices[start + i]);
                m.normals.Add(-m.normals[start + i]);
                m.partIds.Add(partId); m.eyeRole.Add(role);
            }
            for (int t = triStart; t < triEnd; t += 3)
            {
                m.triangles.Add(m.triangles[t] + count);
                m.triangles.Add(m.triangles[t + 2] + count);
                m.triangles.Add(m.triangles[t + 1] + count);
            }
        }

        /// <summary>Ensure triangles added since <paramref name="baseIndex"/> face away from the center.</summary>
        static void FixWinding(MeshData m, int baseIndex, Vector3 center)
        {
            for (int t = 0; t < m.triangles.Count; t += 3)
            {
                int a = m.triangles[t], b = m.triangles[t + 1], c = m.triangles[t + 2];
                if (a < baseIndex) continue;
                var n = Vector3.Cross(m.vertices[b] - m.vertices[a], m.vertices[c] - m.vertices[a]);
                var outward = (m.vertices[a] + m.vertices[b] + m.vertices[c]) / 3f - center;
                if (Vector3.Dot(n, outward) < 0f) { m.triangles[t + 1] = c; m.triangles[t + 2] = b; }
            }
        }

        /// <summary>Eye colour for a point given in the eye's local (unit-direction) space.</summary>
        public static Color Shade(EyeNode e, Vector3 localDir, byte role)
        {
            if (role == 2) return e.lidColor;
            var d = CritterMath.Normalize(localDir);
            // angular distance from the look direction, 0..1 where 1 = 90 degrees
            float x = d.x, y = d.y;
            if (d.z <= 0f) return e.scleraColor;
            float ang = (float)Math.Acos(CritterMath.Clamp(d.z, -1f, 1f)) / (Mathf.PI * 0.5f);
            float iris = e.irisSize * 0.6f;
            float pupilR = iris * e.pupilSize;
            switch (e.style)
            {
                case EyeStyle.Bug:
                    return Color.Lerp(e.pupilColor, e.irisColor, CritterMath.Clamp01(ang * 1.2f));
                case EyeStyle.Cartoon:
                    return ang < iris ? e.pupilColor : e.scleraColor;
                case EyeStyle.Slit:
                    {
                        if (ang >= iris) return e.scleraColor;
                        // narrow vertical pupil
                        float px = Math.Abs(x) / Math.Max(pupilR * 0.35f, 1e-3f);
                        float py = Math.Abs(y) / Math.Max(iris * 0.95f, 1e-3f);
                        return px * px + py * py < 1f ? e.pupilColor : e.irisColor;
                    }
                case EyeStyle.Goat:
                    {
                        if (ang >= iris) return e.scleraColor;
                        float px = Math.Abs(x) / Math.Max(iris * 0.9f, 1e-3f);
                        float py = Math.Abs(y) / Math.Max(pupilR * 0.4f, 1e-3f);
                        return px * px + py * py < 1f ? e.pupilColor : e.irisColor;
                    }
                case EyeStyle.Anime:
                case EyeStyle.AnimeStar:
                    return AnimeShade(e, x, y, iris, pupilR);
                case EyeStyle.Serious:
                case EyeStyle.Angry:
                    // small, focused iris
                    if (ang < pupilR * 0.8f) return e.pupilColor;
                    if (ang < iris * 0.82f) return e.irisColor;
                    return e.scleraColor;
                default:
                    if (ang < pupilR) return e.pupilColor;
                    if (ang < iris) return e.irisColor;
                    return e.scleraColor;
            }
        }

        /// <summary>
        /// Big, tall, glossy iris: darker towards the top, an oval pupil, a dark rim and painted highlights
        /// (round ones, or a four-pointed sparkle for AnimeStar).
        /// </summary>
        static Color AnimeShade(EyeNode e, float x, float y, float iris, float pupilR)
        {
            float rx = iris * 0.95f, ry = iris * 1.3f;
            float ix = x / Math.Max(rx, 1e-3f), iy = y / Math.Max(ry, 1e-3f);
            float ir = ix * ix + iy * iy;
            if (ir >= 1f) return e.scleraColor;

            // highlights sit on top of everything else inside the iris
            float hx = (x + rx * 0.38f) / (rx * 0.34f), hy = (y - ry * 0.4f) / (ry * 0.26f);
            if (e.style == EyeStyle.AnimeStar)
            {
                float ax = Math.Abs(x + rx * 0.3f) / (rx * 0.55f), ay = Math.Abs(y - ry * 0.32f) / (ry * 0.5f);
                if ((float)Math.Sqrt(ax) + (float)Math.Sqrt(ay) < 1.05f) return Color.white;
            }
            else if (hx * hx + hy * hy < 1f) return Color.white;
            float sx = (x - rx * 0.42f) / (rx * 0.16f), sy = (y + ry * 0.45f) / (ry * 0.12f);
            if (sx * sx + sy * sy < 1f) return new Color(1f, 1f, 1f, 1f);

            if (ir > 0.8f) return Color.Lerp(e.irisColor * 0.35f, e.pupilColor, 0.5f).WithAlpha(1f); // dark rim
            float px = x / Math.Max(pupilR * 0.62f, 1e-3f), py = y / Math.Max(pupilR * 0.95f, 1e-3f);
            if (px * px + py * py < 1f) return e.pupilColor;
            // darker at the top, lighter and warmer at the bottom
            float t = CritterMath.Clamp01(0.5f - iy * 0.5f);
            var top = e.irisColor * 0.45f; var bottom = Color.Lerp(e.irisColor, Color.white, 0.25f);
            var c = Color.Lerp(top, bottom, t * t);
            c.a = 1f;
            return c;
        }
    }

    static class ColorExt
    {
        public static Color WithAlpha(this Color c, float a) { c.a = a; return c; }
    }
}
