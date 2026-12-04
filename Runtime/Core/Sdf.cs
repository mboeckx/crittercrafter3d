using System;
using UnityEngine;
using static CritterCrafter.CritterMath;

namespace CritterCrafter
{
    /// <summary>
    /// Signed distance functions for the primitive library. All primitives live in a local
    /// "unit" space roughly spanning [-0.5, 0.5] on every axis; the shape's scale sizes them.
    /// Most formulas are adapted from Inigo Quilez's distance function articles (MIT-style, public knowledge).
    /// </summary>
    public static class Sdf
    {
        public static float Sphere(Vector3 p, float r) => Length(p) - r;

        public static float Box(Vector3 p, Vector3 b, float round)
        {
            round = Math.Min(round, MinComp(b));
            var q = Abs(p) - b + new Vector3(round, round, round);
            return Length(Max(q, 0f)) + Math.Min(MaxComp(q), 0f) - round;
        }

        /// <summary>Capped cylinder along Y with half height h, radius r and edge rounding.</summary>
        public static float Cylinder(Vector3 p, float r, float h, float round)
        {
            round = Math.Min(round, Math.Min(r, h));
            float dx = Length(p.x, p.z) - r + round;
            float dy = Math.Abs(p.y) - h + round;
            return Math.Min(Math.Max(dx, dy), 0f) + Length(Math.Max(dx, 0f), Math.Max(dy, 0f)) - round;
        }

        /// <summary>Capped cone along Y: radius r1 at y=-h, r2 at y=+h.</summary>
        public static float CappedCone(Vector3 p, float h, float r1, float r2, float round)
        {
            round = Math.Min(round, h * 0.9f);
            h -= round; r1 = Math.Max(r1 - round, 0f); r2 = Math.Max(r2 - round, 0f);
            float qx = Length(p.x, p.z), qy = p.y;
            float k1x = r2, k1y = h;
            float k2x = r2 - r1, k2y = 2f * h;
            float cax = qx - Math.Min(qx, qy < 0f ? r1 : r2), cay = Math.Abs(qy) - h;
            float dotk2 = k2x * k2x + k2y * k2y;
            float t = Clamp01(((k1x - qx) * k2x + (k1y - qy) * k2y) / dotk2);
            float cbx = qx - k1x + k2x * t, cby = qy - k1y + k2y * t;
            float s = (cbx < 0f && cay < 0f) ? -1f : 1f;
            return s * Sqrt(Math.Min(cax * cax + cay * cay, cbx * cbx + cby * cby)) - round;
        }

        public static float Capsule(Vector3 p, Vector3 a, Vector3 b, float r)
        {
            var pa = p - a; var ba = b - a;
            float h = Clamp01(Vector3.Dot(pa, ba) / Math.Max(Vector3.Dot(ba, ba), 1e-12f));
            return Length(pa - ba * h) - r;
        }

        /// <summary>Round cone between two points with different radii (exact).</summary>
        public static float RoundCone(Vector3 p, Vector3 a, Vector3 b, float r1, float r2)
        {
            var ba = b - a;
            float l2 = Vector3.Dot(ba, ba);
            if (l2 < 1e-10f) return Length(p - a) - Math.Max(r1, r2);
            float rr = r1 - r2;
            float a2 = l2 - rr * rr;
            float il2 = 1f / l2;
            var pa = p - a;
            float y = Vector3.Dot(pa, ba);
            float z = y - l2;
            var xv = pa * l2 - ba * y;
            float x2 = Vector3.Dot(xv, xv);
            float y2 = y * y * l2;
            float z2 = z * z * l2;
            float k = Math.Sign(rr) * rr * rr * x2;
            if (Math.Sign(z) * a2 * z2 > k) return Sqrt(x2 + z2) * il2 - r2;
            if (Math.Sign(y) * a2 * y2 < k) return Sqrt(x2 + y2) * il2 - r1;
            return (Sqrt(x2 * a2 * il2) + y * rr) * il2 - r1;
        }

        public static float Torus(Vector3 p, float R, float r)
        {
            float qx = Length(p.x, p.z) - R;
            return Length(qx, p.y) - r;
        }

        /// <summary>Torus arc in the XY plane... capped torus opening around +Y, aperture angle in degrees.</summary>
        public static float CappedTorus(Vector3 p, float angleDeg, float R, float r)
        {
            float half = Clamp(angleDeg, 1f, 360f) * 0.5f * Mathf.Deg2Rad;
            float scx = (float)Math.Sin(half), scy = (float)Math.Cos(half);
            float px = Math.Abs(p.x);
            float k = (scy * px > scx * p.y) ? (px * scx + p.y * scy) : Length(px, p.y);
            return Sqrt(px * px + p.y * p.y + p.z * p.z + R * R - 2f * R * k) - r;
        }

        public static float Octahedron(Vector3 p, float s)
        {
            p = Abs(p);
            return (p.x + p.y + p.z - s) * 0.57735027f;
        }

        public static float Pyramid(Vector3 p, float h)
        {
            // Square base side 1 centered at origin, apex at height h (iq), shifted so it is centered.
            p.y += h * 0.5f;
            float m2 = h * h + 0.25f;
            p.x = Math.Abs(p.x); p.z = Math.Abs(p.z);
            if (p.z > p.x) { float t = p.x; p.x = p.z; p.z = t; }
            p.x -= 0.5f; p.z -= 0.5f;
            var q = new Vector3(p.z, h * p.y - 0.5f * p.x, h * p.x + 0.5f * p.y);
            float s = Math.Max(-q.x, 0f);
            float t2 = Clamp01((q.y - 0.5f * p.z) / (m2 + 0.25f));
            float a = m2 * (q.x + s) * (q.x + s) + q.y * q.y;
            float b = m2 * (q.x + 0.5f * t2) * (q.x + 0.5f * t2) + (q.y - m2 * t2) * (q.y - m2 * t2);
            float d2 = Math.Min(q.y, -q.x * m2 - q.y * 0.5f) > 0f ? 0f : Math.Min(a, b);
            float d = Sqrt((d2 + q.z * q.z) / m2) * Math.Sign(Math.Max(q.z, -p.y));
            return d;
        }

        public static float HexPrism(Vector3 p, float r, float h)
        {
            const float kx = -0.8660254f, ky = 0.5f, kz = 0.57735f;
            p = Abs(p);
            float dot = Math.Min(kx * p.x + ky * p.z, 0f) * 2f;
            p.x -= dot * kx; p.z -= dot * ky;
            float dx = Length(p.x - Clamp(p.x, -kz * r, kz * r), p.z - r) * Math.Sign(p.z - r);
            float dy = Math.Abs(p.y) - h;
            return Math.Min(Math.Max(dx, dy), 0f) + Length(Math.Max(dx, 0f), Math.Max(dy, 0f));
        }

        /// <summary>Generic extrusion of a 2D distance (in XZ plane) along Y.</summary>
        public static float Extrude(float d2, float py, float h, float round)
        {
            float dy = Math.Abs(py) - h + round;
            d2 += round;
            return Math.Min(Math.Max(d2, dy), 0f) + Length(Math.Max(d2, 0f), Math.Max(dy, 0f)) - round;
        }

        public static float Triangle2D(float px, float py, float r)
        {
            const float k = 1.7320508f;
            px = Math.Abs(px) - r;
            py = py + r / k;
            if (px + k * py > 0f) { float nx = (px - k * py) * 0.5f, ny = (-k * px - py) * 0.5f; px = nx; py = ny; }
            px -= Clamp(px, -2f * r, 0f);
            return -Length(px, py) * Math.Sign(py);
        }

        public static float Star2D(float px, float py, float r, int n, float m)
        {
            n = Math.Max(3, n);
            float an = Mathf.PI / n, en = Mathf.PI / m;
            float acsx = (float)Math.Cos(an), acsy = (float)Math.Sin(an);
            float ecsx = (float)Math.Cos(en), ecsy = (float)Math.Sin(en);
            float ang = (float)Math.Atan2(px, py);
            float bn = (ang % (2f * an) + 2f * an) % (2f * an) - an;
            float len = Length(px, py);
            px = len * (float)Math.Cos(bn); py = len * Math.Abs((float)Math.Sin(bn));
            px -= r * acsx; py -= r * acsy;
            float t = Clamp(-(px * ecsx + py * ecsy), 0f, r * acsy / ecsy);
            px += ecsx * t; py += ecsy * t;
            return Length(px, py) * Math.Sign(px);
        }

        /// <summary>Signed distance to a closed 2D polygon (any simple outline; self-crossing ones use even-odd).</summary>
        public static float Polygon2D(float px, float py, Vector2[] v)
        {
            int n = v.Length;
            float dx0 = px - v[0].x, dy0 = py - v[0].y;
            float d = dx0 * dx0 + dy0 * dy0, s = 1f;
            for (int i = 0, j = n - 1; i < n; j = i, i++)
            {
                float ex = v[j].x - v[i].x, ey = v[j].y - v[i].y;
                float wx = px - v[i].x, wy = py - v[i].y;
                float ee = ex * ex + ey * ey;
                float t = ee > 1e-12f ? Clamp((wx * ex + wy * ey) / ee, 0f, 1f) : 0f;
                float bx = wx - ex * t, by = wy - ey * t;
                d = Math.Min(d, bx * bx + by * by);
                bool c1 = py >= v[i].y, c2 = py < v[j].y, c3 = ex * wy > ey * wx;
                if ((c1 && c2 && c3) || (!c1 && !c2 && !c3)) s = -s;
            }
            return s * (float)Math.Sqrt(d);
        }

        /// <summary>Vesica (leaf / lens) 2D shape: half-width w, half-length h along y.</summary>
        public static float Vesica2D(float px, float py, float w, float h)
        {
            px = Math.Abs(px); py = Math.Abs(py);
            w = Math.Max(w, 1e-4f);
            float d = (h * h - w * w) / (2f * w);
            float r = w + d;
            if (py > h && (py - h) * d > -px * h) return Length(px, py - h);
            return Length(px + d, py) - r;
        }

        public static float Link(Vector3 p, float le, float r1, float r2)
        {
            float qy = Math.Max(Math.Abs(p.y) - le, 0f);
            return Length(Length(p.x, qy) - r1, p.z) - r2;
        }

        public static float Wedge(Vector3 p, float round)
        {
            // Ramp: full box cut by the diagonal plane through (y=-0.5,z=+0.5)-(y=+0.5,z=-0.5)
            float box = Box(p, new Vector3(0.5f, 0.5f, 0.5f), round);
            float plane = (p.y + p.z) * 0.70710678f;
            return Math.Max(box, plane - round * 0.3f);
        }

        public static float Egg(Vector3 p, float taper)
        {
            // Sphere whose radius shrinks towards +Y.
            float k = Clamp(taper, 0f, 0.9f);
            float r = 0.5f * (1f - k * Clamp(p.y / 0.5f, -1f, 1f) * 0.5f);
            return (Length(p) - r) * 0.85f;
        }

        public static float Bean(Vector3 p, float bendDeg, float thickness)
        {
            // Capsule bent around Z along an arc of given angle, spanning x in [-0.5,0.5].
            float ang = Clamp(bendDeg, 1f, 180f) * Mathf.Deg2Rad;
            float half = ang * 0.5f;
            float R = 0.5f / (float)Math.Sin(half);
            var c = new Vector3(0f, -R * (float)Math.Cos(half), 0f);
            var q = p - c;
            float a = (float)Math.Atan2(q.x, q.y);
            float r = Clamp(thickness, 0.02f, 0.5f);
            if (Math.Abs(a) <= half)
            {
                return Length(Length(q.x, q.y) - R, q.z) - r;
            }
            float sgn = a > 0 ? 1f : -1f;
            var end = new Vector3(sgn * R * (float)Math.Sin(half), R * (float)Math.Cos(half), 0f);
            return Length(q - end) - r;
        }

        public static float Crescent(Vector3 p, float thickness)
        {
            float outer = Length(p) - 0.5f;
            float cut = Length(p - new Vector3(0f, 0f, Clamp(thickness, 0.05f, 0.9f) * 0.5f + 0.05f)) - 0.48f;
            return Math.Max(outer, -cut);
        }

        public static float Teardrop(Vector3 p, float taper)
        {
            // Round cone from a fat bottom sphere to a pointed tip.
            float tip = Clamp(taper, 0f, 0.3f);
            return RoundCone(p, new Vector3(0f, -0.2f, 0f), new Vector3(0f, 0.5f - tip, 0f), 0.3f, tip);
        }
    }
}
