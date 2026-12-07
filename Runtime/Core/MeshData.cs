using System.Collections.Generic;
using UnityEngine;

namespace CritterCrafter
{
    /// <summary>Plain mesh container used by the core (no UnityEngine.Mesh so it can be built off the main thread).</summary>
    public sealed class MeshData
    {
        public readonly List<Vector3> vertices = new List<Vector3>();
        public readonly List<Vector3> normals = new List<Vector3>();
        public readonly List<int> triangles = new List<int>();
        /// <summary>Owning part per vertex: shape id, or eye id + <see cref="CritterModel.EyePartOffset"/>.</summary>
        public readonly List<int> partIds = new List<int>();
        /// <summary>Optional: eye sub-part per vertex (0 = not eye, 1 = eyeball, 2 = lid).</summary>
        public readonly List<byte> eyeRole = new List<byte>();
        public Vector2[] uvs;

        public int VertexCount => vertices.Count;
        public int TriangleCount => triangles.Count / 3;

        public void Append(MeshData other)
        {
            int baseIndex = vertices.Count;
            vertices.AddRange(other.vertices);
            normals.AddRange(other.normals);
            partIds.AddRange(other.partIds);
            eyeRole.AddRange(other.eyeRole);
            foreach (var t in other.triangles) triangles.Add(t + baseIndex);
            uvs = null;
        }

        /// <summary>Drops triangles with no area (a sphere's pole rows make some); returns how many went.</summary>
        public int RemoveDegenerateTriangles()
        {
            int kept = 0, before = triangles.Count / 3;
            for (int t = 0; t + 2 < triangles.Count; t += 3)
            {
                int a = triangles[t], b = triangles[t + 1], c = triangles[t + 2];
                Vector3 pa = vertices[a], pb = vertices[b], pc = vertices[c];
                var n = Vector3.Cross(pb - pa, pc - pa);
                float e = System.Math.Max((pb - pa).sqrMagnitude, System.Math.Max((pc - pb).sqrMagnitude, (pa - pc).sqrMagnitude));
                if (a == b || b == c || a == c || n.sqrMagnitude <= e * e * 1e-12f) continue;
                triangles[kept * 3] = a; triangles[kept * 3 + 1] = b; triangles[kept * 3 + 2] = c;
                kept++;
            }
            triangles.RemoveRange(kept * 3, triangles.Count - kept * 3);
            return before - kept;
        }

        public Bounds ComputeBounds()
        {
            if (vertices.Count == 0) return new Bounds();
            Vector3 mn = vertices[0], mx = vertices[0];
            foreach (var v in vertices) { mn = Vector3.Min(mn, v); mx = Vector3.Max(mx, v); }
            var b = new Bounds(); b.SetMinMax(mn, mx); return b;
        }
    }
}
