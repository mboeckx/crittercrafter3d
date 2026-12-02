using System;
using System.Collections.Generic;
using UnityEngine;

namespace CritterCrafter
{
    /// <summary>
    /// Fast automatic UV layout: triangles are grouped into charts by their dominant axis (cube projection),
    /// split into connected pieces, projected and shelf-packed into the unit square.
    /// Paint is stored in 3D (see <see cref="PaintCanvas"/>), so the layout can be regenerated at any time
    /// without losing paint.
    /// </summary>
    public static class UvUnwrapper
    {
        /// <summary>Returns a new mesh whose vertices are split along chart seams and that has uvs set.</summary>
        public static MeshData Unwrap(MeshData src, int textureSize, int paddingPixels = 3)
        {
            int tc = src.TriangleCount;
            var tris = src.triangles;
            // 1) classify triangles by dominant axis of the (smoothed) normal
            var cls = new int[tc];
            for (int f = 0; f < tc; f++)
            {
                int a = tris[f * 3], b = tris[f * 3 + 1], c = tris[f * 3 + 2];
                var n = src.normals[a] + src.normals[b] + src.normals[c];
                var fn = Vector3.Cross(src.vertices[b] - src.vertices[a], src.vertices[c] - src.vertices[a]);
                if (fn.sqrMagnitude > 1e-20f) n = n.normalized + fn.normalized * 2f;
                cls[f] = DominantAxis(n);
            }

            // 2) connected components (shared edges, same class)
            var parent = new int[tc];
            for (int i = 0; i < tc; i++) parent[i] = i;
            int Find(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
            var edgeOwner = new Dictionary<long, int>(tc * 2);
            for (int f = 0; f < tc; f++)
                for (int k = 0; k < 3; k++)
                {
                    int a = tris[f * 3 + k], b = tris[f * 3 + (k + 1) % 3];
                    // Hard-edge splits duplicate vertices, so hard edges naturally become chart seams.
                    long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                    if (edgeOwner.TryGetValue(key, out int g))
                    {
                        if (cls[g] == cls[f]) { int ra = Find(g), rb = Find(f); if (ra != rb) parent[ra] = rb; }
                    }
                    else edgeOwner[key] = f;
                }

            var chartOf = new int[tc];
            var chartIndex = new Dictionary<int, int>();
            for (int f = 0; f < tc; f++)
            {
                int r = Find(f);
                if (!chartIndex.TryGetValue(r, out int ci)) { ci = chartIndex.Count; chartIndex[r] = ci; }
                chartOf[f] = ci;
            }
            int chartCount = chartIndex.Count;

            // 3) build output vertices (one per chart/vertex pair) with projected coordinates
            var dst = new MeshData();
            var map = new Dictionary<long, int>(src.VertexCount * 2);
            var proj = new List<Vector2>();
            var vChart = new List<int>();
            var cmin = new Vector2[chartCount]; var cmax = new Vector2[chartCount];
            for (int i = 0; i < chartCount; i++) { cmin[i] = new Vector2(float.MaxValue, float.MaxValue); cmax[i] = new Vector2(float.MinValue, float.MinValue); }
            for (int f = 0; f < tc; f++)
            {
                int ch = chartOf[f];
                for (int k = 0; k < 3; k++)
                {
                    int v = tris[f * 3 + k];
                    long key = ((long)ch << 32) | (uint)v;
                    if (!map.TryGetValue(key, out int nv))
                    {
                        nv = dst.vertices.Count;
                        map[key] = nv;
                        dst.vertices.Add(src.vertices[v]);
                        dst.normals.Add(src.normals[v]);
                        dst.partIds.Add(src.partIds[v]);
                        dst.eyeRole.Add(v < src.eyeRole.Count ? src.eyeRole[v] : (byte)0);
                        var uv = Project(src.vertices[v], cls[f]);
                        proj.Add(uv); vChart.Add(ch);
                        cmin[ch] = Vector2.Min(cmin[ch], uv); cmax[ch] = Vector2.Max(cmax[ch], uv);
                    }
                    dst.triangles.Add(nv);
                }
            }

            // 4) shelf pack charts
            double area = 0;
            for (int i = 0; i < chartCount; i++) { var s = cmax[i] - cmin[i]; area += Math.Max(s.x, 1e-5) * Math.Max(s.y, 1e-5); }
            float side = (float)Math.Sqrt(area) * 1.15f;
            var order = new int[chartCount];
            for (int i = 0; i < chartCount; i++) order[i] = i;
            Array.Sort(order, (a, b) => (cmax[b].y - cmin[b].y).CompareTo(cmax[a].y - cmin[a].y));
            var offset = new Vector2[chartCount];
            for (int attempt = 0; attempt < 60; attempt++)
            {
                float pad = side * paddingPixels / Math.Max(16, textureSize);
                float x = pad, y = pad, rowH = 0f;
                bool ok = true;
                foreach (var c in order)
                {
                    var s = cmax[c] - cmin[c];
                    if (x + s.x + pad > side) { x = pad; y += rowH + pad; rowH = 0f; }
                    if (s.x + 2 * pad > side) { ok = false; break; }
                    offset[c] = new Vector2(x, y) - cmin[c];
                    x += s.x + pad;
                    rowH = Math.Max(rowH, s.y);
                }
                if (ok && y + rowH + pad <= side) break;
                side *= 1.06f;
            }

            var uvs = new Vector2[dst.vertices.Count];
            for (int i = 0; i < uvs.Length; i++) uvs[i] = (proj[i] + offset[vChart[i]]) / side;
            dst.uvs = uvs;
            return dst;
        }

        static int DominantAxis(Vector3 n)
        {
            float ax = Math.Abs(n.x), ay = Math.Abs(n.y), az = Math.Abs(n.z);
            if (ax >= ay && ax >= az) return n.x >= 0 ? 0 : 1;
            if (ay >= az) return n.y >= 0 ? 2 : 3;
            return n.z >= 0 ? 4 : 5;
        }

        static Vector2 Project(Vector3 p, int cls)
        {
            switch (cls)
            {
                case 0: return new Vector2(-p.z, p.y);
                case 1: return new Vector2(p.z, p.y);
                case 2: return new Vector2(p.x, -p.z);
                case 3: return new Vector2(p.x, p.z);
                case 4: return new Vector2(p.x, p.y);
                default: return new Vector2(-p.x, p.y);
            }
        }
    }
}
