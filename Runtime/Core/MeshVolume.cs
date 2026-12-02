using System;
using System.Collections.Generic;
using UnityEngine;

namespace CritterCrafter
{
    /// <summary>
    /// An imported external mesh, converted to a signed distance grid so it can blend, cut and be
    /// sculpted exactly like the built-in shapes. Normalised to fit the [-0.5, 0.5] unit box.
    /// </summary>
    [Serializable]
    public class MeshVolume
    {
        public int id;
        public string name = "Imported";
        public int nx, ny, nz;
        public Vector3 min;        // unit-box space
        public float cell;         // unit-box space
        public float band;         // max stored |distance|
        /// <summary>Distances quantised to 16 bits (little endian), unit-box space.</summary>
        public byte[] data;

        [NonSerialized] float[] _cache;

        public float[] Values
        {
            get
            {
                if (_cache != null && _cache.Length == nx * ny * nz) return _cache;
                var v = new float[nx * ny * nz];
                for (int i = 0; i < v.Length && i * 2 + 1 < data.Length; i++)
                {
                    short q = (short)(data[i * 2] | (data[i * 2 + 1] << 8));
                    v[i] = q / 32767f * band;
                }
                _cache = v;
                return v;
            }
        }

        public MeshVolume Clone()
        {
            var c = (MeshVolume)MemberwiseClone();
            c.data = (byte[])data.Clone();
            c._cache = null;
            return c;
        }

        /// <summary>Trilinear sample in unit-box space. Outside the grid, distance grows with the distance to the grid box.</summary>
        public float Sample(Vector3 p)
        {
            var v = Values;
            var g = (p - min) / cell;
            float outside = 0f;
            var clamped = new Vector3(CritterMath.Clamp(g.x, 0, nx - 1.001f), CritterMath.Clamp(g.y, 0, ny - 1.001f), CritterMath.Clamp(g.z, 0, nz - 1.001f));
            if (clamped != g) outside = CritterMath.Length(g - clamped) * cell;
            int x = (int)clamped.x, y = (int)clamped.y, z = (int)clamped.z;
            float fx = clamped.x - x, fy = clamped.y - y, fz = clamped.z - z;
            float V(int ix, int iy, int iz) => v[ix + nx * (iy + ny * iz)];
            float c00 = V(x, y, z) + (V(x + 1, y, z) - V(x, y, z)) * fx;
            float c10 = V(x, y + 1, z) + (V(x + 1, y + 1, z) - V(x, y + 1, z)) * fx;
            float c01 = V(x, y, z + 1) + (V(x + 1, y, z + 1) - V(x, y, z + 1)) * fx;
            float c11 = V(x, y + 1, z + 1) + (V(x + 1, y + 1, z + 1) - V(x, y + 1, z + 1)) * fx;
            float c0 = c00 + (c10 - c00) * fy, c1 = c01 + (c11 - c01) * fy;
            float d = c0 + (c1 - c0) * fz;
            return outside > 0f ? Math.Max(d, 0f) + outside : d;
        }

        /// <summary>
        /// Voxelises a triangle mesh. Inside/outside comes from ray parity along +X (works for closed meshes;
        /// open meshes are treated by majority over three axes). Distances are exact within a narrow band.
        /// </summary>
        public static MeshVolume Build(string name, IList<Vector3> vertices, IList<int> triangles, int resolution = 48)
        {
            resolution = Math.Max(8, Math.Min(128, resolution));
            // normalise into the unit box
            Vector3 mn = vertices[0], mx = vertices[0];
            foreach (var p in vertices) { mn = Vector3.Min(mn, p); mx = Vector3.Max(mx, p); }
            var size = mx - mn;
            float scale = 1f / Math.Max(CritterMath.MaxComp(size), 1e-6f);
            var center = (mn + mx) * 0.5f;
            var vs = new Vector3[vertices.Count];
            for (int i = 0; i < vs.Length; i++) vs[i] = (vertices[i] - center) * scale;

            float cell = 1f / resolution;
            var vol = new MeshVolume { name = name, cell = cell };
            var half = size * scale * 0.5f;
            vol.min = -half - new Vector3(cell, cell, cell) * 3f;
            vol.nx = (int)Math.Ceiling(half.x * 2 / cell) + 7;
            vol.ny = (int)Math.Ceiling(half.y * 2 / cell) + 7;
            vol.nz = (int)Math.Ceiling(half.z * 2 / cell) + 7;
            vol.band = cell * 4f;
            int n = vol.nx * vol.ny * vol.nz;
            var dist = new float[n];
            for (int i = 0; i < n; i++) dist[i] = vol.band;

            int tc = triangles.Count / 3;
            // narrow band distances: rasterise each triangle's AABB (+band) into the grid
            int bandCells = 4;
            for (int t = 0; t < tc; t++)
            {
                var a = vs[triangles[t * 3]]; var b = vs[triangles[t * 3 + 1]]; var c = vs[triangles[t * 3 + 2]];
                var tmin = Vector3.Min(a, Vector3.Min(b, c)); var tmax = Vector3.Max(a, Vector3.Max(b, c));
                int x0 = Math.Max(0, (int)((tmin.x - vol.min.x) / cell) - bandCells), x1 = Math.Min(vol.nx - 1, (int)((tmax.x - vol.min.x) / cell) + bandCells);
                int y0 = Math.Max(0, (int)((tmin.y - vol.min.y) / cell) - bandCells), y1 = Math.Min(vol.ny - 1, (int)((tmax.y - vol.min.y) / cell) + bandCells);
                int z0 = Math.Max(0, (int)((tmin.z - vol.min.z) / cell) - bandCells), z1 = Math.Min(vol.nz - 1, (int)((tmax.z - vol.min.z) / cell) + bandCells);
                for (int z = z0; z <= z1; z++)
                    for (int y = y0; y <= y1; y++)
                        for (int x = x0; x <= x1; x++)
                        {
                            var p = vol.min + new Vector3(x * cell, y * cell, z * cell);
                            float d = PointTriangleDistance(p, a, b, c);
                            int i = x + vol.nx * (y + vol.ny * z);
                            if (d < dist[i]) dist[i] = d;
                        }
            }

            // sign by parity of ray crossings along +X, +Y and +Z (majority vote)
            var insideVotes = new byte[n];
            for (int axis = 0; axis < 3; axis++) VoteAxis(vol, vs, triangles, axis, insideVotes);
            for (int i = 0; i < n; i++) if (insideVotes[i] >= 2) dist[i] = -dist[i];

            vol.data = new byte[n * 2];
            for (int i = 0; i < n; i++)
            {
                short q = (short)Math.Round(CritterMath.Clamp(dist[i] / vol.band, -1f, 1f) * 32767f);
                vol.data[i * 2] = (byte)(q & 0xFF);
                vol.data[i * 2 + 1] = (byte)((q >> 8) & 0xFF);
            }
            return vol;
        }

        static void VoteAxis(MeshVolume vol, Vector3[] vs, IList<int> tris, int axis, byte[] votes)
        {
            int u = (axis + 1) % 3, w = (axis + 2) % 3;
            int[] dims = { vol.nx, vol.ny, vol.nz };
            int nu = dims[u], nw = dims[w], na = dims[axis];
            var hits = new List<float>[nu * nw];
            int tc = tris.Count / 3;
            for (int t = 0; t < tc; t++)
            {
                var a = vs[tris[t * 3]]; var b = vs[tris[t * 3 + 1]]; var c = vs[tris[t * 3 + 2]];
                float umin = Math.Min(a[u], Math.Min(b[u], c[u])), umax = Math.Max(a[u], Math.Max(b[u], c[u]));
                float wmin = Math.Min(a[w], Math.Min(b[w], c[w])), wmax = Math.Max(a[w], Math.Max(b[w], c[w]));
                int i0 = Math.Max(0, (int)Math.Ceiling((umin - vol.min[u]) / vol.cell)), i1 = Math.Min(nu - 1, (int)Math.Floor((umax - vol.min[u]) / vol.cell));
                int j0 = Math.Max(0, (int)Math.Ceiling((wmin - vol.min[w]) / vol.cell)), j1 = Math.Min(nw - 1, (int)Math.Floor((wmax - vol.min[w]) / vol.cell));
                for (int j = j0; j <= j1; j++)
                    for (int i = i0; i <= i1; i++)
                    {
                        // tiny jitter avoids rays passing exactly through edges/vertices
                        float pu = vol.min[u] + i * vol.cell + 1.37e-5f, pw = vol.min[w] + j * vol.cell + 2.11e-5f;
                        if (!RayHit2D(pu, pw, a[u], a[w], b[u], b[w], c[u], c[w], out float l0, out float l1, out float l2)) continue;
                        float hitA = l0 * a[axis] + l1 * b[axis] + l2 * c[axis];
                        int k = i + nu * j;
                        (hits[k] ?? (hits[k] = new List<float>())).Add(hitA);
                    }
            }
            for (int j = 0; j < nw; j++)
                for (int i = 0; i < nu; i++)
                {
                    var h = hits[i + nu * j];
                    if (h == null || h.Count < 2) continue;
                    h.Sort();
                    for (int s = 0; s + 1 < h.Count; s += 2)
                    {
                        int k0 = Math.Max(0, (int)Math.Ceiling((h[s] - vol.min[axis]) / vol.cell));
                        int k1 = Math.Min(na - 1, (int)Math.Floor((h[s + 1] - vol.min[axis]) / vol.cell));
                        for (int k = k0; k <= k1; k++)
                        {
                            int gx = axis == 0 ? k : (u == 0 ? i : j);
                            int gy = axis == 1 ? k : (u == 1 ? i : j);
                            int gz = axis == 2 ? k : (u == 2 ? i : j);
                            votes[gx + vol.nx * (gy + vol.ny * gz)]++;
                        }
                    }
                }
        }

        static bool RayHit2D(float px, float py, float ax, float ay, float bx, float by, float cx, float cy, out float l0, out float l1, out float l2)
        {
            float d = (by - cy) * (ax - cx) + (cx - bx) * (ay - cy);
            l0 = l1 = l2 = 0;
            if (Math.Abs(d) < 1e-14f) return false;
            l0 = ((by - cy) * (px - cx) + (cx - bx) * (py - cy)) / d;
            l1 = ((cy - ay) * (px - cx) + (ax - cx) * (py - cy)) / d;
            l2 = 1f - l0 - l1;
            return l0 >= 0 && l1 >= 0 && l2 >= 0;
        }

        public static float PointTriangleDistance(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
        {
            // Ericson, Real-Time Collision Detection: closest point on triangle
            var ab = b - a; var ac = c - a; var ap = p - a;
            float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
            if (d1 <= 0f && d2 <= 0f) return CritterMath.Length(p - a);
            var bp = p - b;
            float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
            if (d3 >= 0f && d4 <= d3) return CritterMath.Length(p - b);
            float vc = d1 * d4 - d3 * d2;
            if (vc <= 0f && d1 >= 0f && d3 <= 0f) { float v = d1 / (d1 - d3); return CritterMath.Length(p - (a + ab * v)); }
            var cp = p - c;
            float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
            if (d6 >= 0f && d5 <= d6) return CritterMath.Length(p - c);
            float vb = d5 * d2 - d1 * d6;
            if (vb <= 0f && d2 >= 0f && d6 <= 0f) { float w = d2 / (d2 - d6); return CritterMath.Length(p - (a + ac * w)); }
            float va = d3 * d6 - d5 * d4;
            if (va <= 0f && (d4 - d3) >= 0f && (d5 - d6) >= 0f) { float w = (d4 - d3) / ((d4 - d3) + (d5 - d6)); return CritterMath.Length(p - (b + (c - b) * w)); }
            float denom = 1f / (va + vb + vc);
            float vv = vb * denom, ww = vc * denom;
            return CritterMath.Length(p - (a + ab * vv + ac * ww));
        }
    }
}
