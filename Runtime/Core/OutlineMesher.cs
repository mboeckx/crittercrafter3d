using System;
using System.Collections.Generic;
using UnityEngine;

namespace CritterCrafter
{
    /// <summary>
    /// Builds an "inverted hull" for ink outlines: a copy of the mesh pushed outwards along smoothed normals
    /// with its triangles flipped. Drawn with any unlit colour material, only its far side shows, as a rim
    /// around the silhouette. It keeps the source's vertex order, so the same skin weights animate it.
    /// </summary>
    public static class OutlineMesher
    {
        public static MeshData Build(MeshData src, float width)
        {
            var hull = new MeshData();
            int n = src.VertexCount;
            if (n == 0) return hull;

            // Hard edges split vertices; average normals per position so the hull doesn't crack open there.
            var bounds = src.ComputeBounds();
            float q = Math.Max(CritterMath.MaxComp(bounds.size), 1e-3f) * 1e-5f;
            var groups = new Dictionary<(long, long, long, int), Vector3>();
            var keys = new (long, long, long, int)[n];
            for (int i = 0; i < n; i++)
            {
                var v = src.vertices[i];
                // eyes and the body stay separate: an eye's rim must not bend the body's normals
                int island = src.partIds.Count > i && src.partIds[i] >= CritterModel.EyePartOffset ? src.partIds[i] : -1;
                var k = ((long)Math.Round(v.x / q), (long)Math.Round(v.y / q), (long)Math.Round(v.z / q), island);
                keys[i] = k;
                groups.TryGetValue(k, out var sum);
                groups[k] = sum + (src.normals.Count > i ? src.normals[i] : Vector3.zero);
            }

            for (int i = 0; i < n; i++)
            {
                var own = src.normals.Count > i ? src.normals[i] : Vector3.up;
                var nn = CritterMath.Normalize(groups[keys[i]]);
                // back-to-back shells (an eyelid's inside and outside) cancel out: keep the vertex's own normal
                if (Vector3.Dot(nn, own) < 0.3f) nn = CritterMath.Normalize(own);
                hull.vertices.Add(src.vertices[i] + nn * width);
                hull.normals.Add(-nn);
            }
            hull.partIds.AddRange(src.partIds);
            hull.eyeRole.AddRange(src.eyeRole);
            for (int i = 0; i < src.triangles.Count; i += 3)
            {
                hull.triangles.Add(src.triangles[i]);
                hull.triangles.Add(src.triangles[i + 2]);
                hull.triangles.Add(src.triangles[i + 1]);
            }
            hull.uvs = src.uvs;
            return hull;
        }
    }
}
