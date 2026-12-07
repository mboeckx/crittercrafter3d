using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;

namespace CritterCrafter
{
    /// <summary>
    /// Lowers the triangle count of an indexed mesh by collapsing edges in order of least shape change
    /// (Garland and Heckbert's quadric error metric). Each part can have its own share of triangles to keep,
    /// so a part set to less detail gets simpler while the rest stays as it was. Collapses that would flip a
    /// triangle or pinch the surface are skipped, so a closed mesh stays closed.
    /// </summary>
    public static class MeshDecimator
    {
        /// <summary>
        /// Reduces <paramref name="verts"/> and <paramref name="tris"/> in place (both are replaced by the
        /// compacted result). <paramref name="vertPart"/> gives each vertex's part (may be null: one part),
        /// <paramref name="keep"/> the fraction of a part's triangles to keep (1 = all). Returns the number of
        /// triangles left.
        /// </summary>
        /// <param name="maxTriangles">A cap on the whole result; every part's share shrinks evenly to meet it.</param>
        public static int Reduce(ref Vector3[] vertsIn, List<int> tris, int[] vertPart, Func<int, float> keep, CancellationToken ct = default,
                                 int maxTriangles = int.MaxValue)
        {
            var verts = vertsIn;
            int n = verts.Length, fc = tris.Count / 3;
            if (fc == 0 || keep == null && maxTriangles >= fc) return fc;
            if (keep == null) keep = _ => 1f;

            // ---- budgets per part (a triangle belongs to its first vertex's part)
            var facePart = new int[fc];
            var count = new Dictionary<int, int>();
            for (int f = 0; f < fc; f++)
            {
                int p = vertPart != null ? vertPart[tris[f * 3]] : 0;
                facePart[f] = p;
                count.TryGetValue(p, out int c); count[p] = c + 1;
            }
            var share = new Dictionary<int, double>();
            double total = 0;
            foreach (var kv in count)
            {
                float k = keep(kv.Key);
                if (float.IsNaN(k)) k = 1f;
                k = Math.Max(0.01f, Math.Min(1f, k));
                share[kv.Key] = kv.Value * (double)k;
                total += kv.Value * (double)k;
            }
            double squeeze = total > maxTriangles ? maxTriangles / total : 1.0;
            var target = new Dictionary<int, int>();
            bool any = false;
            foreach (var kv in count)
            {
                int t = Math.Max(4, (int)Math.Ceiling(share[kv.Key] * squeeze));
                target[kv.Key] = t;
                if (t < kv.Value) any = true;
            }
            if (!any) return fc;

            // ---- adjacency
            var vf = new List<int>[n];
            for (int i = 0; i < n; i++) vf[i] = new List<int>(6);
            for (int f = 0; f < fc; f++) for (int k = 0; k < 3; k++) vf[tris[f * 3 + k]].Add(f);
            var t3 = tris.ToArray();
            var faceDead = new bool[fc];
            var removed = new bool[n];
            var version = new int[n];

            // open edges (if any) are kept where they are
            var edgeUse = new Dictionary<long, int>(fc * 2, EdgeHash.Instance);
            for (int f = 0; f < fc; f++)
                for (int k = 0; k < 3; k++)
                {
                    long key = EdgeKey(t3[f * 3 + k], t3[f * 3 + (k + 1) % 3]);
                    edgeUse.TryGetValue(key, out int c); edgeUse[key] = c + 1;
                }
            var pinned = new bool[n];
            foreach (var kv in edgeUse)
                if (kv.Value != 2) { pinned[(int)(kv.Key >> 32)] = true; pinned[(int)(kv.Key & 0xffffffff)] = true; }

            // ---- quadrics
            var q = new double[n * 10];
            for (int f = 0; f < fc; f++)
            {
                Vector3 a = verts[t3[f * 3]], b = verts[t3[f * 3 + 1]], c = verts[t3[f * 3 + 2]];
                var nrm = Vector3.Cross(b - a, c - a);
                double len = Math.Sqrt((double)nrm.x * nrm.x + (double)nrm.y * nrm.y + (double)nrm.z * nrm.z);
                if (len < 1e-20) continue;
                double nx = nrm.x / len, ny = nrm.y / len, nz = nrm.z / len, d = -(nx * a.x + ny * a.y + nz * a.z);
                double w = len * 0.5;   // area weighted
                for (int k = 0; k < 3; k++) AddPlane(q, t3[f * 3 + k], nx, ny, nz, d, w);
            }

            // ---- candidate collapses
            var heap = new Heap(edgeUse.Count);
            foreach (var kv in edgeUse)
            {
                int u = (int)(kv.Key >> 32), v = (int)(kv.Key & 0xffffffff);
                Push(heap, q, verts, version, pinned, u, v);
            }

            var neighU = new HashSet<int>();
            var neighV = new HashSet<int>();
            int steps = 0;
            int partsLeft = 0;
            foreach (var kv in count) if (kv.Value > target[kv.Key]) partsLeft++;

            while (heap.Count > 0 && partsLeft > 0)
            {
                if ((++steps & 1023) == 0) ct.ThrowIfCancellationRequested();
                var e = heap.Pop();
                int u = e.u, v = e.v;
                if (removed[u] || removed[v] || version[u] != e.verU || version[v] != e.verV) continue;
                if (Done(u) && Done(v)) continue;

                // link condition: the two ends may only share the neighbours of the triangles between them
                neighU.Clear(); neighV.Clear();
                int shared = 0;
                foreach (int f in vf[u]) if (!faceDead[f]) for (int k = 0; k < 3; k++) { int w = t3[f * 3 + k]; if (w != u) neighU.Add(w); }
                foreach (int f in vf[v]) if (!faceDead[f])
                    {
                        bool hasU = false;
                        for (int k = 0; k < 3; k++) { int w = t3[f * 3 + k]; if (w != v) neighV.Add(w); if (w == u) hasU = true; }
                        if (hasU) shared++;
                    }
                if (shared == 0) continue;
                int common = 0;
                foreach (int w in neighV) if (w != u && neighU.Contains(w)) common++;
                if (common != shared) continue;

                var p = e.pos;
                if (Flips(u, v, p) || Flips(v, u, p)) continue;

                // collapse v into u
                verts[u] = p;
                for (int k = 0; k < 10; k++) q[u * 10 + k] += q[v * 10 + k];
                foreach (int f in vf[v])
                {
                    if (faceDead[f]) continue;
                    bool hasU = t3[f * 3] == u || t3[f * 3 + 1] == u || t3[f * 3 + 2] == u;
                    if (hasU)
                    {
                        faceDead[f] = true;
                        int part = facePart[f];
                        int before = count[part];
                        count[part] = before - 1;
                        if (before > target[part] && before - 1 <= target[part]) partsLeft--;
                    }
                    else
                    {
                        for (int k = 0; k < 3; k++) if (t3[f * 3 + k] == v) t3[f * 3 + k] = u;
                        vf[u].Add(f);
                    }
                }
                removed[v] = true;
                vf[v].Clear();
                vf[u].RemoveAll(f => faceDead[f]);
                version[u]++;
                neighU.Clear();
                foreach (int f in vf[u]) for (int k = 0; k < 3; k++) { int w = t3[f * 3 + k]; if (w != u) neighU.Add(w); }
                foreach (int w in neighU) Push(heap, q, verts, version, pinned, u, w);
            }

            // ---- compact
            var map = new int[n];
            for (int i = 0; i < n; i++) map[i] = -1;
            var outVerts = new List<Vector3>();
            tris.Clear();
            for (int f = 0; f < fc; f++)
            {
                if (faceDead[f]) continue;
                for (int k = 0; k < 3; k++)
                {
                    int vi = t3[f * 3 + k];
                    if (map[vi] < 0) { map[vi] = outVerts.Count; outVerts.Add(verts[vi]); }
                    tris.Add(map[vi]);
                }
            }
            vertsIn = outVerts.ToArray();
            return tris.Count / 3;

            bool Done(int vi)
            {
                int part = vertPart != null ? vertPart[vi] : 0;
                return !count.TryGetValue(part, out int c) || c <= target[part];
            }

            // would moving 'from' to p flip or squash one of its triangles that does not also hold 'other'?
            bool Flips(int from, int other, Vector3 p)
            {
                foreach (int f in vf[from])
                {
                    if (faceDead[f]) continue;
                    int i0 = t3[f * 3], i1 = t3[f * 3 + 1], i2 = t3[f * 3 + 2];
                    if (i0 == other || i1 == other || i2 == other) continue;
                    Vector3 a = verts[i0], b = verts[i1], c = verts[i2];
                    var before = Vector3.Cross(b - a, c - a);
                    if (i0 == from) a = p; else if (i1 == from) b = p; else c = p;
                    var after = Vector3.Cross(b - a, c - a);
                    float lb = before.magnitude, la = after.magnitude;
                    if (la < lb * 1e-3f || la < 1e-12f) return true;
                    if (Vector3.Dot(before, after) < 0.25f * lb * la) return true;   // turns more than ~75 degrees
                    // slivers shade badly: keep the smallest angle sensible
                    float e0 = (b - a).sqrMagnitude, e1 = (c - b).sqrMagnitude, e2 = (a - c).sqrMagnitude;
                    if (la * la < 0.0004f * Math.Max(e0, Math.Max(e1, e2)) * Math.Max(e0, Math.Max(e1, e2))) return true;
                }
                return false;
            }
        }

        /// <summary>long's own hash is hi ^ lo, which collides badly for vertex pairs; this mixes the bits.</summary>
        internal sealed class EdgeHash : IEqualityComparer<long>
        {
            public static readonly EdgeHash Instance = new EdgeHash();
            public bool Equals(long a, long b) => a == b;
            public int GetHashCode(long k)
            {
                ulong x = (ulong)k * 0x9E3779B97F4A7C15UL;
                return (int)(x >> 32) ^ (int)x;
            }
        }

        static long EdgeKey(int a, int b) => a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;

        static void AddPlane(double[] q, int vi, double a, double b, double c, double d, double w)
        {
            int o = vi * 10;
            q[o] += w * a * a; q[o + 1] += w * a * b; q[o + 2] += w * a * c; q[o + 3] += w * a * d;
            q[o + 4] += w * b * b; q[o + 5] += w * b * c; q[o + 6] += w * b * d;
            q[o + 7] += w * c * c; q[o + 8] += w * c * d;
            q[o + 9] += w * d * d;
        }

        static double Error(double[] s, double x, double y, double z) =>
            s[0] * x * x + 2 * s[1] * x * y + 2 * s[2] * x * z + 2 * s[3] * x +
            s[4] * y * y + 2 * s[5] * y * z + 2 * s[6] * y +
            s[7] * z * z + 2 * s[8] * z + s[9];

        static readonly ThreadLocal<double[]> Scratch = new ThreadLocal<double[]>(() => new double[10]);

        static void Push(Heap heap, double[] q, Vector3[] verts, int[] version, bool[] pinned, int u, int v)
        {
            if (pinned[u] && pinned[v]) return;
            var s = Scratch.Value;
            for (int k = 0; k < 10; k++) s[k] = q[u * 10 + k] + q[v * 10 + k];
            Vector3 a = verts[u], b = verts[v];
            Vector3 best;
            double cost;
            if (pinned[u]) { best = a; cost = Error(s, a.x, a.y, a.z); }
            else if (pinned[v]) { best = b; cost = Error(s, b.x, b.y, b.z); }
            else
            {
                var mid = (a + b) * 0.5f;
                best = mid; cost = Error(s, mid.x, mid.y, mid.z);
                double ea = Error(s, a.x, a.y, a.z); if (ea < cost) { cost = ea; best = a; }
                double eb = Error(s, b.x, b.y, b.z); if (eb < cost) { cost = eb; best = b; }
                // the point of least error, when it is well defined and stays near the edge
                double a11 = s[0], a12 = s[1], a13 = s[2], a22 = s[4], a23 = s[5], a33 = s[7];
                double det = a11 * (a22 * a33 - a23 * a23) - a12 * (a12 * a33 - a23 * a13) + a13 * (a12 * a23 - a22 * a13);
                double tr = a11 + a22 + a33;
                if (Math.Abs(det) > 1e-7 * tr * tr * tr && tr > 0)
                {
                    double r1 = -s[3], r2 = -s[6], r3 = -s[8];
                    double x = (r1 * (a22 * a33 - a23 * a23) - a12 * (r2 * a33 - a23 * r3) + a13 * (r2 * a23 - a22 * r3)) / det;
                    double y = (a11 * (r2 * a33 - a23 * r3) - r1 * (a12 * a33 - a23 * a13) + a13 * (a12 * r3 - r2 * a13)) / det;
                    double z = (a11 * (a22 * r3 - r2 * a23) - a12 * (a12 * r3 - r2 * a13) + r1 * (a12 * a23 - a22 * a13)) / det;
                    var opt = new Vector3((float)x, (float)y, (float)z);
                    if ((opt - mid).sqrMagnitude <= (a - b).sqrMagnitude)
                    {
                        double eo = Error(s, x, y, z);
                        if (eo < cost) { cost = eo; best = opt; }
                    }
                }
            }
            heap.Push(new Candidate { cost = Math.Max(0, cost), u = u, v = v, verU = version[u], verV = version[v], pos = best });
        }

        struct Candidate
        {
            public double cost;
            public int u, v, verU, verV;
            public Vector3 pos;
        }

        /// <summary>Binary min-heap on cost.</summary>
        sealed class Heap
        {
            Candidate[] _a;
            public int Count { get; private set; }
            public Heap(int capacity) { _a = new Candidate[Math.Max(16, capacity)]; }

            public void Push(Candidate c)
            {
                if (Count == _a.Length) Array.Resize(ref _a, _a.Length * 2);
                int i = Count++;
                while (i > 0)
                {
                    int p = (i - 1) >> 1;
                    if (_a[p].cost <= c.cost) break;
                    _a[i] = _a[p]; i = p;
                }
                _a[i] = c;
            }

            public Candidate Pop()
            {
                var top = _a[0];
                var last = _a[--Count];
                int i = 0;
                while (true)
                {
                    int l = i * 2 + 1;
                    if (l >= Count) break;
                    int r = l + 1;
                    int m = r < Count && _a[r].cost < _a[l].cost ? r : l;
                    if (_a[m].cost >= last.cost) break;
                    _a[i] = _a[m]; i = m;
                }
                if (Count > 0) _a[i] = last;
                return top;
            }
        }
    }
}
