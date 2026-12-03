using UnityEngine;

namespace CritterCrafter
{
    /// <summary>
    /// Small, fully managed math helpers. The core (SDF evaluation, meshing, baking) only uses
    /// managed code so it can also run outside the Unity player (e.g. in the headless test harness)
    /// and on background threads.
    /// </summary>
    public static class CritterMath
    {
        /// <summary>Euler (degrees) to quaternion using Unity's convention (Z, then X, then Y).</summary>
        public static Quaternion Euler(Vector3 deg)
        {
            float rx = deg.x * Mathf.Deg2Rad * 0.5f, ry = deg.y * Mathf.Deg2Rad * 0.5f, rz = deg.z * Mathf.Deg2Rad * 0.5f;
            var qx = new Quaternion((float)System.Math.Sin(rx), 0, 0, (float)System.Math.Cos(rx));
            var qy = new Quaternion(0, (float)System.Math.Sin(ry), 0, (float)System.Math.Cos(ry));
            var qz = new Quaternion(0, 0, (float)System.Math.Sin(rz), (float)System.Math.Cos(rz));
            return Mul(Mul(qy, qx), qz);
        }

        public static Quaternion AxisAngle(Vector3 axis, float deg)
        {
            axis = Normalize(axis);
            float h = deg * Mathf.Deg2Rad * 0.5f, s = (float)System.Math.Sin(h);
            return new Quaternion(axis.x * s, axis.y * s, axis.z * s, (float)System.Math.Cos(h));
        }

        public static Quaternion Mul(Quaternion a, Quaternion b)
        {
            return new Quaternion(
                a.w * b.x + a.x * b.w + a.y * b.z - a.z * b.y,
                a.w * b.y + a.y * b.w + a.z * b.x - a.x * b.z,
                a.w * b.z + a.z * b.w + a.x * b.y - a.y * b.x,
                a.w * b.w - a.x * b.x - a.y * b.y - a.z * b.z);
        }

        public static Quaternion Conjugate(Quaternion q) => new Quaternion(-q.x, -q.y, -q.z, q.w);

        public static Vector3 Rotate(Quaternion q, Vector3 v)
        {
            // v' = v + 2w(q x v) + 2 q x (q x v)
            float tx = 2f * (q.y * v.z - q.z * v.y);
            float ty = 2f * (q.z * v.x - q.x * v.z);
            float tz = 2f * (q.x * v.y - q.y * v.x);
            return new Vector3(
                v.x + q.w * tx + (q.y * tz - q.z * ty),
                v.y + q.w * ty + (q.z * tx - q.x * tz),
                v.z + q.w * tz + (q.x * ty - q.y * tx));
        }

        public static Vector3 Normalize(Vector3 v)
        {
            float m = (float)System.Math.Sqrt(v.x * v.x + v.y * v.y + v.z * v.z);
            return m > 1e-12f ? v / m : Vector3.zero;
        }

        public static float Length(Vector3 v) => (float)System.Math.Sqrt(v.x * v.x + v.y * v.y + v.z * v.z);
        public static float Length(float x, float y) => (float)System.Math.Sqrt(x * x + y * y);
        public static float Sqrt(float v) => (float)System.Math.Sqrt(v);
        public static float Clamp01(float v) => v < 0 ? 0 : (v > 1 ? 1 : v);
        public static float Clamp(float v, float a, float b) => v < a ? a : (v > b ? b : v);

        public static Vector3 Abs(Vector3 v) => new Vector3(System.Math.Abs(v.x), System.Math.Abs(v.y), System.Math.Abs(v.z));
        public static Vector3 Max(Vector3 v, float m) => new Vector3(System.Math.Max(v.x, m), System.Math.Max(v.y, m), System.Math.Max(v.z, m));
        public static Vector3 Mul(Vector3 a, Vector3 b) => new Vector3(a.x * b.x, a.y * b.y, a.z * b.z);
        public static Vector3 Div(Vector3 a, Vector3 b) => new Vector3(a.x / b.x, a.y / b.y, a.z / b.z);
        public static float MaxComp(Vector3 v) => System.Math.Max(v.x, System.Math.Max(v.y, v.z));
        public static float MinComp(Vector3 v) => System.Math.Min(v.x, System.Math.Min(v.y, v.z));

        /// <summary>Smooth falloff: 1 at t=0, 0 at t>=1 (smootherstep based).</summary>
        public static float Falloff(float t)
        {
            if (t >= 1f) return 0f;
            if (t <= 0f) return 1f;
            float u = 1f - t;
            return u * u * (3f - 2f * u);
        }

        // Polynomial smooth min/max (Inigo Quilez). Exact min when |a-b| >= k.
        public static float SMin(float a, float b, float k)
        {
            if (k <= 1e-6f) return a < b ? a : b;
            float h = System.Math.Max(k - System.Math.Abs(a - b), 0f) / k;
            return System.Math.Min(a, b) - h * h * k * 0.25f;
        }

        public static float SMax(float a, float b, float k) => -SMin(-a, -b, k);

        /// <summary>Unity-compatible conversion back to Euler degrees (ZXY order), range [0,360).</summary>
        public static Vector3 ToEuler(Quaternion q)
        {
            // Rotation matrix elements needed for ZXY decomposition.
            float xx = q.x * q.x, yy = q.y * q.y, zz = q.z * q.z;
            float xy = q.x * q.y, xz = q.x * q.z, yz = q.y * q.z, wx = q.w * q.x, wy = q.w * q.y, wz = q.w * q.z;
            float m12 = 2f * (yz - wx);
            float sx = Clamp(-m12, -1f, 1f);
            float x = (float)System.Math.Asin(sx);
            float y, z;
            if (System.Math.Abs(sx) < 0.99999f)
            {
                float m02 = 2f * (xz + wy), m22 = 1f - 2f * (xx + yy);
                float m10 = 2f * (xy + wz), m11 = 1f - 2f * (xx + zz);
                y = (float)System.Math.Atan2(m02, m22);
                z = (float)System.Math.Atan2(m10, m11);
            }
            else
            {
                float m01 = 2f * (xy - wz), m00 = 1f - 2f * (yy + zz);
                y = 0f;
                z = (float)System.Math.Atan2(-m01, m00);
            }
            var e = new Vector3(x, y, z) * Mathf.Rad2Deg;
            return new Vector3(Wrap360(e.x), Wrap360(e.y), Wrap360(e.z));
        }

        /// <summary>Shortest rotation taking direction a onto direction b.</summary>
        public static Quaternion FromTo(Vector3 a, Vector3 b)
        {
            a = Normalize(a); b = Normalize(b);
            float d = Vector3.Dot(a, b);
            if (d < -0.999999f)
            {
                var axis = Vector3.Cross(Vector3.right, a);
                if (axis.sqrMagnitude < 1e-6f) axis = Vector3.Cross(Vector3.up, a);
                return AxisAngle(axis, 180f);
            }
            var c = Vector3.Cross(a, b);
            var q = new Quaternion(c.x, c.y, c.z, 1f + d);
            float m = (float)System.Math.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w);
            return new Quaternion(q.x / m, q.y / m, q.z / m, q.w / m);
        }

        /// <summary>Rotation whose forward (+Z) is <paramref name="forward"/> and whose up is as close to <paramref name="up"/> as possible.</summary>
        public static Quaternion LookRotation(Vector3 forward, Vector3 up)
        {
            var z = Normalize(forward);
            if (z == Vector3.zero) return Quaternion.identity;
            var x = Normalize(Vector3.Cross(up, z));
            if (x == Vector3.zero) x = Normalize(Vector3.Cross(System.Math.Abs(z.x) < 0.9f ? Vector3.right : Vector3.forward, z));
            var y = Vector3.Cross(z, x);
            float m00 = x.x, m10 = x.y, m20 = x.z, m01 = y.x, m11 = y.y, m21 = y.z, m02 = z.x, m12 = z.y, m22 = z.z;
            float tr = m00 + m11 + m22;
            if (tr > 0f)
            {
                float s = Sqrt(tr + 1f) * 2f;
                return new Quaternion((m21 - m12) / s, (m02 - m20) / s, (m10 - m01) / s, 0.25f * s);
            }
            if (m00 > m11 && m00 > m22)
            {
                float s = Sqrt(1f + m00 - m11 - m22) * 2f;
                return new Quaternion(0.25f * s, (m01 + m10) / s, (m02 + m20) / s, (m21 - m12) / s);
            }
            if (m11 > m22)
            {
                float s = Sqrt(1f + m11 - m00 - m22) * 2f;
                return new Quaternion((m01 + m10) / s, 0.25f * s, (m12 + m21) / s, (m02 - m20) / s);
            }
            {
                float s = Sqrt(1f + m22 - m00 - m11) * 2f;
                return new Quaternion((m02 + m20) / s, (m12 + m21) / s, 0.25f * s, (m10 - m01) / s);
            }
        }

        public static float Wrap360(float a) { a %= 360f; return a < 0 ? a + 360f : a; }
        public static float Wrap180(float a) { a = Wrap360(a); return a > 180f ? a - 360f : a; }
        public static Vector3 Wrap180(Vector3 e) => new Vector3(Wrap180(e.x), Wrap180(e.y), Wrap180(e.z));
    }

    /// <summary>Position / rotation / non-uniform scale transform with managed math only.</summary>
    public struct Xform
    {
        public Vector3 position;
        public Quaternion rotation;
        public Vector3 scale;

        public Xform(Vector3 p, Vector3 eulerDeg, Vector3 s)
        {
            position = p; rotation = CritterMath.Euler(eulerDeg); scale = s;
        }

        public Vector3 InverseTransformPoint(Vector3 p)
        {
            var l = CritterMath.Rotate(CritterMath.Conjugate(rotation), p - position);
            return CritterMath.Div(l, scale);
        }

        public Vector3 TransformPoint(Vector3 l) => position + CritterMath.Rotate(rotation, CritterMath.Mul(l, scale));
        public Vector3 TransformDirection(Vector3 d) => CritterMath.Rotate(rotation, d);
        public Vector3 InverseTransformDirection(Vector3 d) => CritterMath.Rotate(CritterMath.Conjugate(rotation), d);
    }
}
