using UnityEngine;

namespace CritterCrafter
{
    public struct MeshHit
    {
        public Vector3 point, normal;
        public float distance;
        public int triangle;
        public int partId;
        public byte eyeRole;
    }

    /// <summary>Brute force ray / triangle test against a <see cref="MeshData"/> (fast enough for interactive picking).</summary>
    public static class MeshRaycaster
    {
        public static bool Raycast(MeshData m, Ray ray, out MeshHit hit)
        {
            hit = default;
            if (m == null) return false;
            float best = float.MaxValue;
            var o = ray.origin; var d = ray.direction;
            var v = m.vertices; var t = m.triangles;
            for (int i = 0; i < t.Count; i += 3)
            {
                var a = v[t[i]]; var b = v[t[i + 1]]; var c = v[t[i + 2]];
                var e1 = b - a; var e2 = c - a;
                var p = Vector3.Cross(d, e2);
                float det = Vector3.Dot(e1, p);
                if (det > -1e-12f && det < 1e-12f) continue;
                float inv = 1f / det;
                var s = o - a;
                float u = Vector3.Dot(s, p) * inv;
                if (u < 0f || u > 1f) continue;
                var q = Vector3.Cross(s, e1);
                float w = Vector3.Dot(d, q) * inv;
                if (w < 0f || u + w > 1f) continue;
                float dist = Vector3.Dot(e2, q) * inv;
                if (dist <= 0f || dist >= best) continue;
                best = dist;
                hit.distance = dist; hit.point = o + d * dist; hit.triangle = i / 3;
                var n = CritterMath.Normalize(Vector3.Cross(e1, e2));
                hit.normal = Vector3.Dot(n, d) > 0 ? -n : n;
                float w0 = 1f - u - w;
                int vi = w0 >= u && w0 >= w ? t[i] : (u >= w ? t[i + 1] : t[i + 2]);
                hit.partId = m.partIds[vi];
                hit.eyeRole = vi < m.eyeRole.Count ? m.eyeRole[vi] : (byte)0;
            }
            return best < float.MaxValue;
        }
    }
}
