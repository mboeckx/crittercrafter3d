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

        public Bounds ComputeBounds()
        {
            if (vertices.Count == 0) return new Bounds();
            Vector3 mn = vertices[0], mx = vertices[0];
            foreach (var v in vertices) { mn = Vector3.Min(mn, v); mx = Vector3.Max(mx, v); }
            var b = new Bounds(); b.SetMinMax(mn, mx); return b;
        }
    }
}
