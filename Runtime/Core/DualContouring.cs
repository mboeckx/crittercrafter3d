using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using static CritterCrafter.CritterMath;

namespace CritterCrafter
{
    /// <summary>
    /// Narrow-band, multithreaded dual contouring. Dual contouring (rather than marching cubes)
    /// keeps sharp corners where shapes use hard unions, while smooth blends stay smooth.
    /// </summary>
    public static class DualContouring
    {
        const int Block = 4;

        /// <summary>
        /// The grid resolution to mesh a scene at: the chosen quality, raised (up to twice as fine, at most
        /// <paramref name="cap"/>) when some part is thinner than about four grid cells, so small and thin parts
        /// don't come out blocky.
        /// </summary>
        public static int DetailResolution(SdfScene scene, int quality, int cap = 320)
        {
            if (scene == null || scene.IsEmpty) return quality;
            float extent = MaxComp(scene.bounds.size);
            float feature = scene.MinFeatureSize;
            if (!(extent > 0f) || !(feature > 0f) || float.IsInfinity(feature)) return quality;
            int needed = (int)Math.Ceiling(extent / feature * 4f);
            return Math.Max(quality, Math.Min(Math.Min(needed, quality * 2), cap));
        }

        /// <param name="keep">Optional: the fraction of each part's triangles to keep (see <see cref="MeshDecimator"/>); null keeps all.</param>
        /// <param name="maxTriangles">Optional cap on the triangle count (the Pyrite64 / N64 budget).</param>
        public static MeshData Build(SdfScene scene, int resolution, float hardEdgeAngle = 50f, CancellationToken ct = default, Func<int, float> keep = null,
                                     int maxTriangles = int.MaxValue)
        {
            var mesh = new MeshData();
            if (scene == null || scene.IsEmpty) return mesh;
            var b = scene.bounds;
            float maxExtent = MaxComp(b.size);
            if (maxExtent <= 1e-5f || float.IsInfinity(maxExtent) || float.IsNaN(maxExtent)) return mesh;

            resolution = Math.Max(8, Math.Min(400, resolution));
            float cell = maxExtent / resolution;
            Vector3 origin = b.min - new Vector3(cell, cell, cell) * 2f;
            int nx = (int)Math.Ceiling(b.size.x / cell) + 5;
            int ny = (int)Math.Ceiling(b.size.y / cell) + 5;
            int nz = (int)Math.Ceiling(b.size.z / cell) + 5;
            // round point counts up so blocks tile the grid: points = blocks*Block + 1
            int bx = (nx - 1 + Block - 1) / Block, by = (ny - 1 + Block - 1) / Block, bz = (nz - 1 + Block - 1) / Block;
            nx = bx * Block + 1; ny = by * Block + 1; nz = bz * Block + 1;

            var values = new float[nx * ny * nz];
            for (int i = 0; i < values.Length; i++) values[i] = float.NaN;
            var activeBlock = new bool[bx * by * bz];

            // 1) Coarse pass: find blocks that may contain the surface.
            float halfDiag = Block * cell * 0.8660254f;
            Parallel.For(0, bx * by * bz, new ParallelOptions { CancellationToken = ct }, bi =>
            {
                int ix = bi % bx, iy = (bi / bx) % by, iz = bi / (bx * by);
                var center = origin + new Vector3((ix + 0.5f) * Block * cell, (iy + 0.5f) * Block * cell, (iz + 0.5f) * Block * cell);
                float d = scene.Evaluate(center);
                activeBlock[bi] = Math.Abs(d) <= halfDiag * 1.6f + cell;
            });
            ct.ThrowIfCancellationRequested();

            // 2) Fine pass: evaluate grid points of active blocks.
            Parallel.For(0, bx * by * bz, new ParallelOptions { CancellationToken = ct }, bi =>
            {
                if (!activeBlock[bi]) return;
                int ix = bi % bx, iy = (bi / bx) % by, iz = bi / (bx * by);
                for (int z = iz * Block; z <= iz * Block + Block; z++)
                    for (int y = iy * Block; y <= iy * Block + Block; y++)
                        for (int x = ix * Block; x <= ix * Block + Block; x++)
                        {
                            int idx = x + nx * (y + ny * z);
                            if (!float.IsNaN(values[idx])) continue;
                            values[idx] = scene.Evaluate(origin + new Vector3(x * cell, y * cell, z * cell));
                        }
            });
            ct.ThrowIfCancellationRequested();

            // 3) Collect cells with a sign change.
            int cx = nx - 1, cy = ny - 1, cz = nz - 1;
            var activeCells = new List<int>();
            for (int bi = 0; bi < activeBlock.Length; bi++)
            {
                if (!activeBlock[bi]) continue;
                int ix = bi % bx, iy = (bi / bx) % by, iz = bi / (bx * by);
                for (int z = iz * Block; z < iz * Block + Block; z++)
                    for (int y = iy * Block; y < iy * Block + Block; y++)
                        for (int x = ix * Block; x < ix * Block + Block; x++)
                        {
                            int mask = CornerMask(values, nx, ny, x, y, z);
                            if (mask != 0 && mask != 255) activeCells.Add(x + cx * (y + cy * z));
                        }
            }
            ct.ThrowIfCancellationRequested();

            // 4) Place one vertex per active cell (QEF).
            var cellVerts = new Vector3[activeCells.Count];
            float gradH = cell * 0.05f;
            Parallel.For(0, activeCells.Count, new ParallelOptions { CancellationToken = ct }, i =>
            {
                int c = activeCells[i];
                int x = c % cx, y = (c / cx) % cy, z = c / (cx * cy);
                cellVerts[i] = SolveCellVertex(scene, values, nx, ny, origin, cell, x, y, z, gradH);
            });
            ct.ThrowIfCancellationRequested();

            var cellToVert = new Dictionary<int, int>(activeCells.Count);
            for (int i = 0; i < activeCells.Count; i++) cellToVert[activeCells[i]] = i;

            // 5) Quads for every sign-changing edge.
            var tris = new List<int>(activeCells.Count * 6);
            foreach (var c in activeCells)
            {
                int x = c % cx, y = (c / cx) % cy, z = c / (cx * cy);
                // Consider the 3 edges that start at this cell's min corner.
                float v0 = values[x + nx * (y + ny * z)];
                if (float.IsNaN(v0)) continue;
                for (int axis = 0; axis < 3; axis++)
                {
                    int x1 = x + (axis == 0 ? 1 : 0), y1 = y + (axis == 1 ? 1 : 0), z1 = z + (axis == 2 ? 1 : 0);
                    float v1 = values[x1 + nx * (y1 + ny * z1)];
                    if (float.IsNaN(v1) || (v0 < 0f) == (v1 < 0f)) continue;
                    // The four cells around this edge.
                    int a0, a1, a2, a3;
                    if (axis == 0)
                    {
                        if (y < 1 || z < 1) continue;
                        a0 = Cell(x, y - 1, z - 1); a1 = Cell(x, y, z - 1); a2 = Cell(x, y, z); a3 = Cell(x, y - 1, z);
                    }
                    else if (axis == 1)
                    {
                        if (x < 1 || z < 1) continue;
                        a0 = Cell(x - 1, y, z - 1); a1 = Cell(x - 1, y, z); a2 = Cell(x, y, z); a3 = Cell(x, y, z - 1);
                    }
                    else
                    {
                        if (x < 1 || y < 1) continue;
                        a0 = Cell(x - 1, y - 1, z); a1 = Cell(x, y - 1, z); a2 = Cell(x, y, z); a3 = Cell(x - 1, y, z);
                    }
                    if (!cellToVert.TryGetValue(a0, out int i0) || !cellToVert.TryGetValue(a1, out int i1) ||
                        !cellToVert.TryGetValue(a2, out int i2) || !cellToVert.TryGetValue(a3, out int i3)) continue;

                    // Outward direction along the edge axis: from inside to outside.
                    var dir = axis == 0 ? Vector3.right : axis == 1 ? Vector3.up : Vector3.forward;
                    if (v0 >= 0f) dir = -dir;
                    var p0 = cellVerts[i0]; var p1 = cellVerts[i1]; var p2 = cellVerts[i2]; var p3 = cellVerts[i3];
                    // pick the shorter diagonal
                    bool diag02 = (p0 - p2).sqrMagnitude <= (p1 - p3).sqrMagnitude;
                    if (diag02) { AddTri(tris, cellVerts, i0, i1, i2, dir); AddTri(tris, cellVerts, i0, i2, i3, dir); }
                    else { AddTri(tris, cellVerts, i0, i1, i3, dir); AddTri(tris, cellVerts, i1, i2, i3, dir); }
                }
            }

            int Cell(int x, int y, int z) => x + cx * (y + cy * z);

            ct.ThrowIfCancellationRequested();
            if ((keep != null || maxTriangles < tris.Count / 3) && tris.Count > 0)
            {
                var vertPart = new int[cellVerts.Length];
                Parallel.For(0, cellVerts.Length, new ParallelOptions { CancellationToken = ct }, i => scene.Evaluate(cellVerts[i], out vertPart[i]));
                MeshDecimator.Reduce(ref cellVerts, tris, vertPart, keep, ct, maxTriangles);
                // the normals come from the field, so they see the true surface; at a coarse triangle that
                // reads as a hard edge only where the triangles really turn
                cell *= 1.5f;
            }
            BuildFinalMesh(scene, cellVerts, tris, hardEdgeAngle, cell, mesh, ct);
            return mesh;
        }

        static void AddTri(List<int> tris, Vector3[] v, int a, int b, int c, Vector3 outward)
        {
            if (a == b || b == c || a == c) return;
            var n = Vector3.Cross(v[b] - v[a], v[c] - v[a]);
            if (Vector3.Dot(n, outward) >= 0f) { tris.Add(a); tris.Add(b); tris.Add(c); }
            else { tris.Add(a); tris.Add(c); tris.Add(b); }
        }

        static int CornerMask(float[] values, int nx, int ny, int x, int y, int z)
        {
            int mask = 0;
            for (int i = 0; i < 8; i++)
            {
                int ox = i & 1, oy = (i >> 1) & 1, oz = (i >> 2) & 1;
                float v = values[(x + ox) + nx * ((y + oy) + ny * (z + oz))];
                if (float.IsNaN(v)) return 0; // incomplete cell (should not happen inside active blocks)
                if (v < 0f) mask |= 1 << i;
            }
            return mask;
        }

        static readonly int[,] Edges =
        {
            {0,1},{2,3},{4,5},{6,7}, // x edges
            {0,2},{1,3},{4,6},{5,7}, // y edges
            {0,4},{1,5},{2,6},{3,7}, // z edges
        };

        static Vector3 SolveCellVertex(SdfScene scene, float[] values, int nx, int ny, Vector3 origin, float cell, int x, int y, int z, float gradH)
        {
            Span<Vector3> pts = stackalloc Vector3[12];
            Span<Vector3> nrm = stackalloc Vector3[12];
            int count = 0;
            var cmin = origin + new Vector3(x * cell, y * cell, z * cell);
            for (int e = 0; e < 12; e++)
            {
                int ca = Edges[e, 0], cb = Edges[e, 1];
                float va = values[(x + (ca & 1)) + nx * ((y + ((ca >> 1) & 1)) + ny * (z + ((ca >> 2) & 1)))];
                float vb = values[(x + (cb & 1)) + nx * ((y + ((cb >> 1) & 1)) + ny * (z + ((cb >> 2) & 1)))];
                if ((va < 0f) == (vb < 0f)) continue;
                float t = va / (va - vb);
                var pa = cmin + new Vector3((ca & 1) * cell, ((ca >> 1) & 1) * cell, ((ca >> 2) & 1) * cell);
                var pb = cmin + new Vector3((cb & 1) * cell, ((cb >> 1) & 1) * cell, ((cb >> 2) & 1) * cell);
                var p = pa + (pb - pa) * t;
                if (scene.IsWarped)
                {
                    // bent or tapered space isn't linear along an edge: home in on the real crossing
                    float t0 = 0f, t1 = 1f, f0 = va, f1 = vb;
                    for (int it = 0; it < 3; it++)
                    {
                        float fm = scene.Evaluate(p);
                        if (Math.Abs(fm) < cell * 1e-3f) break;
                        if ((fm < 0f) == (f0 < 0f)) { t0 = t; f0 = fm; } else { t1 = t; f1 = fm; }
                        t = t0 + (t1 - t0) * (f0 / (f0 - f1));
                        p = pa + (pb - pa) * t;
                    }
                }
                pts[count] = p;
                nrm[count] = scene.Gradient(p, gradH);
                count++;
            }
            if (count == 0) return cmin + new Vector3(cell, cell, cell) * 0.5f;

            var mass = Vector3.zero;
            for (int i = 0; i < count; i++) mass += pts[i];
            mass /= count;

            // Minimise sum (n.(x-p))^2 + lambda |x - mass|^2, solved relative to the mass point.
            const float lambda = 0.08f;
            float a00 = lambda, a01 = 0, a02 = 0, a11 = lambda, a12 = 0, a22 = lambda;
            float b0 = 0, b1 = 0, b2 = 0;
            for (int i = 0; i < count; i++)
            {
                var n = nrm[i];
                float d = Vector3.Dot(n, pts[i] - mass);
                a00 += n.x * n.x; a01 += n.x * n.y; a02 += n.x * n.z;
                a11 += n.y * n.y; a12 += n.y * n.z; a22 += n.z * n.z;
                b0 += n.x * d; b1 += n.y * d; b2 += n.z * d;
            }
            // Solve symmetric 3x3 by Cramer's rule.
            float c00 = a11 * a22 - a12 * a12, c01 = a02 * a12 - a01 * a22, c02 = a01 * a12 - a02 * a11;
            float det = a00 * c00 + a01 * c01 + a02 * c02;
            if (Math.Abs(det) < 1e-9f) return mass;
            float c11 = a00 * a22 - a02 * a02, c12 = a01 * a02 - a00 * a12, c22 = a00 * a11 - a01 * a01;
            var sol = new Vector3(
                (c00 * b0 + c01 * b1 + c02 * b2) / det,
                (c01 * b0 + c11 * b1 + c12 * b2) / det,
                (c02 * b0 + c12 * b1 + c22 * b2) / det);
            var v = mass + sol;

            // Keep the vertex in (a slightly enlarged) cell. Clamping keeps a corner that lies just outside
            // close to where it belongs; jumping back to the mass point instead made thin parts zigzag.
            float m = cell * 0.25f;
            var lo = cmin - new Vector3(m, m, m);
            var hi = cmin + new Vector3(cell + m, cell + m, cell + m);
            return new Vector3(Clamp(v.x, lo.x, hi.x), Clamp(v.y, lo.y, hi.y), Clamp(v.z, lo.z, hi.z));
        }

        /// <summary>Assigns parts, computes normals and splits vertices along hard edges.</summary>
        static void BuildFinalMesh(SdfScene scene, Vector3[] verts, List<int> tris, float hardEdgeAngle, float cell, MeshData mesh, CancellationToken ct)
        {
            int vc = verts.Length;
            var parts = new int[vc];
            var gradN = new Vector3[vc];
            Parallel.For(0, vc, new ParallelOptions { CancellationToken = ct }, i =>
            {
                scene.Evaluate(verts[i], out parts[i]);
                gradN[i] = scene.Gradient(verts[i], cell * 0.3f);
            });

            int tc = tris.Count / 3;
            var faceN = new Vector3[tc];
            for (int f = 0; f < tc; f++)
            {
                var a = verts[tris[f * 3]]; var b = verts[tris[f * 3 + 1]]; var c = verts[tris[f * 3 + 2]];
                faceN[f] = Vector3.Cross(b - a, c - a); // area weighted
            }

            // vertex -> incident faces
            var start = new int[vc + 1];
            foreach (var t in tris) start[t + 1]++;
            for (int i = 0; i < vc; i++) start[i + 1] += start[i];
            var fill = new int[vc];
            var inc = new int[tris.Count];
            for (int f = 0; f < tc; f++)
                for (int k = 0; k < 3; k++) { int v = tris[f * 3 + k]; inc[start[v] + fill[v]++] = f; }

            float cosT = (float)Math.Cos(hardEdgeAngle * Mathf.Deg2Rad);
            var remap = new Dictionary<long, int>(tris.Count, MeshDecimator.EdgeHash.Instance);
            var outTris = new int[tris.Count];
            var unitFace = new Vector3[tc];
            for (int f = 0; f < tc; f++) unitFace[f] = Normalize(faceN[f]);

            for (int v = 0; v < vc; v++)
            {
                int s = start[v], e = start[v + 1];
                if (s == e) continue;
                // Is the neighbourhood smooth? (all incident faces agree with the gradient normal)
                bool smooth = true;
                for (int i = s; i < e && smooth; i++)
                    if (Vector3.Dot(unitFace[inc[i]], gradN[v]) < cosT) smooth = false;

                if (smooth)
                {
                    int ni = mesh.vertices.Count;
                    mesh.vertices.Add(verts[v]); mesh.normals.Add(gradN[v]); mesh.partIds.Add(parts[v]); mesh.eyeRole.Add(0);
                    for (int i = s; i < e; i++) remap[((long)inc[i] << 32) | (uint)v] = ni;
                    continue;
                }

                // Hard edge: cluster incident faces by normal.
                var clusterRep = new List<Vector3>();
                var clusterSum = new List<Vector3>();
                var faceCluster = new int[e - s];
                for (int i = s; i < e; i++)
                {
                    var fn = unitFace[inc[i]];
                    int found = -1;
                    for (int c = 0; c < clusterRep.Count; c++)
                        if (Vector3.Dot(clusterRep[c], fn) >= cosT) { found = c; break; }
                    if (found < 0) { found = clusterRep.Count; clusterRep.Add(fn); clusterSum.Add(Vector3.zero); }
                    clusterSum[found] += faceN[inc[i]];
                    faceCluster[i - s] = found;
                }
                var clusterIndex = new int[clusterRep.Count];
                for (int c = 0; c < clusterRep.Count; c++)
                {
                    clusterIndex[c] = mesh.vertices.Count;
                    mesh.vertices.Add(verts[v]); mesh.normals.Add(Normalize(clusterSum[c])); mesh.partIds.Add(parts[v]); mesh.eyeRole.Add(0);
                }
                for (int i = s; i < e; i++) remap[((long)inc[i] << 32) | (uint)v] = clusterIndex[faceCluster[i - s]];
            }

            for (int f = 0; f < tc; f++)
                for (int k = 0; k < 3; k++)
                {
                    int v = tris[f * 3 + k];
                    outTris[f * 3 + k] = remap[((long)f << 32) | (uint)v];
                }
            mesh.triangles.AddRange(outTris);
        }
    }
}
