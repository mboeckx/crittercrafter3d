using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace CritterCrafter
{
    /// <summary>
    /// Texture painting. Every texel knows the 3D point (and part) it shows, so paint is stored as
    /// 3D dabs anchored to parts and can be re-baked onto any new mesh / UV layout.
    /// </summary>
    public sealed class PaintCanvas
    {
        public readonly int size;
        public readonly Color[] pixels;
        readonly Vector3[] _pos;
        readonly int[] _part;
        readonly byte[] _role;
        readonly bool[] _covered;
        readonly Dictionary<long, List<int>> _buckets = new Dictionary<long, List<int>>();
        readonly float _cell;

        public bool IsCovered(int texel) => _covered[texel];

        PaintCanvas(int size, float cell)
        {
            this.size = size;
            int n = size * size;
            pixels = new Color[n]; _pos = new Vector3[n]; _part = new int[n]; _role = new byte[n]; _covered = new bool[n];
            _cell = Math.Max(cell, 1e-4f);
        }

        /// <summary>Rasterises the mesh in UV space to build the texel → surface lookup.</summary>
        public static PaintCanvas Build(SdfScene scene, MeshData mesh, int size)
        {
            if (mesh.uvs == null) throw new ArgumentException("Mesh has no UVs; run UvUnwrapper first.");
            var bounds = mesh.ComputeBounds();
            var canvas = new PaintCanvas(size, Math.Max(CritterMath.MaxComp(bounds.size) / 48f, 1e-3f));
            var tris = mesh.triangles; var uv = mesh.uvs; var v = mesh.vertices;
            int tc = tris.Count / 3;

            Parallel.For(0, tc, f =>
            {
                int ia = tris[f * 3], ib = tris[f * 3 + 1], ic = tris[f * 3 + 2];
                Vector2 a = uv[ia] * size, b = uv[ib] * size, c = uv[ic] * size;
                int x0 = Math.Max(0, (int)Math.Floor(Math.Min(a.x, Math.Min(b.x, c.x)) - 1));
                int y0 = Math.Max(0, (int)Math.Floor(Math.Min(a.y, Math.Min(b.y, c.y)) - 1));
                int x1 = Math.Min(size - 1, (int)Math.Ceiling(Math.Max(a.x, Math.Max(b.x, c.x)) + 1));
                int y1 = Math.Min(size - 1, (int)Math.Ceiling(Math.Max(a.y, Math.Max(b.y, c.y)) + 1));
                float area = (b.x - a.x) * (c.y - a.y) - (c.x - a.x) * (b.y - a.y);
                if (Math.Abs(area) < 1e-12f) return;
                int pa = mesh.partIds[ia], pb = mesh.partIds[ib], pc = mesh.partIds[ic];
                byte role = mesh.eyeRole.Count > ia ? mesh.eyeRole[ia] : (byte)0;
                bool mixed = pa != pb || pb != pc;
                const float eps = -0.02f; // slightly conservative to avoid cracks
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        var p = new Vector2(x + 0.5f, y + 0.5f);
                        float w0 = ((b.x - p.x) * (c.y - p.y) - (c.x - p.x) * (b.y - p.y)) / area;
                        float w1 = ((c.x - p.x) * (a.y - p.y) - (a.x - p.x) * (c.y - p.y)) / area;
                        float w2 = 1f - w0 - w1;
                        if (w0 < eps || w1 < eps || w2 < eps) continue;
                        int t = x + y * size;
                        var wp = v[ia] * w0 + v[ib] * w1 + v[ic] * w2;
                        int part = pa;
                        if (mixed)
                        {
                            if (pa < CritterModel.EyePartOffset && scene != null) scene.Evaluate(wp, out part);
                            else part = w0 >= w1 && w0 >= w2 ? pa : (w1 >= w2 ? pb : pc);
                            if (part < 0) part = pa;
                        }
                        canvas._pos[t] = wp; canvas._part[t] = part; canvas._role[t] = role; canvas._covered[t] = true;
                    }
            });

            for (int t = 0; t < canvas._covered.Length; t++)
            {
                if (!canvas._covered[t]) continue;
                long key = canvas.Key(canvas._pos[t]);
                if (!canvas._buckets.TryGetValue(key, out var list)) canvas._buckets[key] = list = new List<int>();
                list.Add(t);
            }
            return canvas;
        }

        long Key(Vector3 p) => Key((int)Math.Floor(p.x / _cell), (int)Math.Floor(p.y / _cell), (int)Math.Floor(p.z / _cell));
        static long Key(int x, int y, int z) => ((long)(x & 0x1FFFFF) << 42) | ((long)(y & 0x1FFFFF) << 21) | (long)(z & 0x1FFFFF);

        public int PartAt(int texel) => _part[texel];

        /// <summary>Base colour of a texel (part fill colour or procedural eye colour).</summary>
        Color BaseColor(CritterModel model, int t)
        {
            int part = _part[t];
            if (part >= CritterModel.EyePartOffset)
            {
                var e = model.FindEye(part - CritterModel.EyePartOffset);
                if (e == null) return Color.magenta;
                var xf = new Xform(e.position, e.rotation, Vector3.one);
                var local = xf.InverseTransformPoint(_pos[t]);
                if (_role[t] == 2)
                {
                    // lid: unrotate the open lid so the colour sits on the shell consistently
                    return e.lidColor;
                }
                return EyeMesher.Shade(e, local, _role[t]);
            }
            var s = model.FindShape(part);
            return s != null ? s.color : Color.gray;
        }

        /// <summary>Recomputes every texel from part colours and all paint dabs, then pads chart borders.</summary>
        public void BakeAll(CritterModel model)
        {
            var dabs = model.paint.dabs;
            var world = new Vector3[dabs.Count];
            var valid = new bool[dabs.Count];
            var fills = new List<int>();
            float maxR = 0f;
            for (int i = 0; i < dabs.Count; i++)
            {
                if (dabs[i].IsFill) { fills.Add(i); continue; }
                if (model.TryGetPartXform(dabs[i].anchorPartId, out var xf))
                {
                    world[i] = xf.TransformPoint(dabs[i].localPos);
                    valid[i] = true;
                    maxR = Math.Max(maxR, dabs[i].radius);
                }
            }
            // spatial grid of dabs (chronological order kept inside each cell list)
            float cell = Math.Max(maxR, _cell);
            var grid = new Dictionary<long, List<int>>();
            for (int i = 0; i < dabs.Count; i++)
            {
                if (!valid[i]) continue;
                var p = world[i];
                int cx = (int)Math.Floor(p.x / cell), cy = (int)Math.Floor(p.y / cell), cz = (int)Math.Floor(p.z / cell);
                long k = Key(cx, cy, cz);
                if (!grid.TryGetValue(k, out var l)) grid[k] = l = new List<int>();
                l.Add(i);
            }

            Parallel.For(0, size * size, () => new List<int>(), (t, st, scratch) =>
            {
                if (!_covered[t]) { pixels[t] = new Color(0, 0, 0, 0); return scratch; }
                var col = BaseColor(model, t);
                int after = -1;
                for (int f = fills.Count - 1; f >= 0; f--)
                {
                    var fd = dabs[fills[f]];
                    if (fd.filterPartId >= 0 && fd.filterPartId != _part[t]) continue;
                    col = Color.Lerp(col, fd.color, fd.color.a); after = fills[f]; break;
                }
                if (grid.Count > 0)
                {
                    var p = _pos[t];
                    int cx = (int)Math.Floor(p.x / cell), cy = (int)Math.Floor(p.y / cell), cz = (int)Math.Floor(p.z / cell);
                    scratch.Clear();
                    for (int dz = -1; dz <= 1; dz++)
                        for (int dy = -1; dy <= 1; dy++)
                            for (int dx = -1; dx <= 1; dx++)
                                if (grid.TryGetValue(Key(cx + dx, cy + dy, cz + dz), out var l)) scratch.AddRange(l);
                    if (scratch.Count > 0)
                    {
                        scratch.Sort();
                        foreach (var i in scratch) if (i > after) col = Blend(col, dabs[i], world[i], p, _part[t]);
                    }
                }
                col.a = 1f;
                pixels[t] = col;
                return scratch;
            }, _ => { });
            Dilate(0, 0, size - 1, size - 1, 4);
        }

        static Color Blend(Color col, in PaintDab d, Vector3 center, Vector3 p, int part)
        {
            if (d.filterPartId >= 0 && d.filterPartId != part) return col;
            float dist = CritterMath.Length(p - center);
            if (dist >= d.radius) return col;
            float t = dist / Math.Max(d.radius, 1e-6f);
            float h = CritterMath.Clamp(d.hardness, 0f, 0.999f);
            float a = t <= h ? 1f : CritterMath.Falloff((t - h) / (1f - h));
            a *= d.color.a;
            if (a <= 0f) return col;
            return new Color(col.r + (d.color.r - col.r) * a, col.g + (d.color.g - col.g) * a, col.b + (d.color.b - col.b) * a, 1f);
        }

        /// <summary>Applies one new dab incrementally. Returns the dirty texel rectangle (or false if nothing changed).</summary>
        public bool ApplyDab(CritterModel model, PaintDab dab, out RectInt dirty)
        {
            dirty = default;
            if (dab.IsFill) { BakeAll(model); dirty = new RectInt(0, 0, size, size); return true; }
            if (!model.TryGetPartXform(dab.anchorPartId, out var xf)) return false;
            var c = xf.TransformPoint(dab.localPos);
            int r = (int)Math.Ceiling(dab.radius / _cell);
            int cx = (int)Math.Floor(c.x / _cell), cy = (int)Math.Floor(c.y / _cell), cz = (int)Math.Floor(c.z / _cell);
            int minX = size, minY = size, maxX = -1, maxY = -1;
            for (int dz = -r; dz <= r; dz++)
                for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (!_buckets.TryGetValue(Key(cx + dx, cy + dy, cz + dz), out var list)) continue;
                        foreach (var t in list)
                        {
                            var before = pixels[t];
                            var after = Blend(before, dab, c, _pos[t], _part[t]);
                            if (after == before) continue;
                            pixels[t] = after;
                            int x = t % size, y = t / size;
                            if (x < minX) minX = x; if (y < minY) minY = y; if (x > maxX) maxX = x; if (y > maxY) maxY = y;
                        }
                    }
            if (maxX < 0) return false;
            Dilate(minX - 4, minY - 4, maxX + 4, maxY + 4, 4);
            minX = Math.Max(0, minX - 4); minY = Math.Max(0, minY - 4);
            maxX = Math.Min(size - 1, maxX + 4); maxY = Math.Min(size - 1, maxY + 4);
            dirty = new RectInt(minX, minY, maxX - minX + 1, maxY - minY + 1);
            return true;
        }

        /// <summary>Spreads colours into uncovered texels around charts so seams don't show dark lines.</summary>
        void Dilate(int x0, int y0, int x1, int y1, int passes)
        {
            x0 = Math.Max(0, x0); y0 = Math.Max(0, y0); x1 = Math.Min(size - 1, x1); y1 = Math.Min(size - 1, y1);
            var filled = new HashSet<int>();
            for (int pass = 0; pass < passes; pass++)
            {
                var updates = new List<KeyValuePair<int, Color>>();
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        int t = x + y * size;
                        if (_covered[t] || filled.Contains(t)) continue;
                        Color sum = new Color(0, 0, 0, 0); int n = 0;
                        for (int oy = -1; oy <= 1; oy++)
                            for (int ox = -1; ox <= 1; ox++)
                            {
                                int nx = x + ox, ny = y + oy;
                                if (nx < 0 || ny < 0 || nx >= size || ny >= size) continue;
                                int nt = nx + ny * size;
                                if (_covered[nt] || filled.Contains(nt)) { sum += pixels[nt]; n++; }
                            }
                        if (n > 0) { var c = sum / n; c.a = 1f; updates.Add(new KeyValuePair<int, Color>(t, c)); }
                    }
                if (updates.Count == 0) break;
                foreach (var u in updates) { pixels[u.Key] = u.Value; filled.Add(u.Key); }
            }
        }

        public Color32[] ToColor32()
        {
            var o = new Color32[pixels.Length];
            for (int i = 0; i < o.Length; i++)
            {
                var c = pixels[i];
                o[i] = new Color32(ToByte(c.r), ToByte(c.g), ToByte(c.b), ToByte(c.a));
            }
            return o;
        }

        static byte ToByte(float f) => (byte)Math.Round(CritterMath.Clamp01(f) * 255f);
    }
}
