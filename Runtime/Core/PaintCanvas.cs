using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace CritterCrafter
{
    /// <summary>
    /// Texture painting. Every texel knows the 3D point (and part) it shows, so paint is stored as
    /// 3D dabs anchored to parts and can be re-baked onto any new mesh / UV layout.
    /// </summary>
    public sealed partial class PaintCanvas
    {
        public readonly int size;
        /// <summary>Final texture: paint plus the optional style, with padded chart borders.</summary>
        public readonly Color[] pixels;
        readonly Color[] _raw;          // clean paint (part colours + dabs) before styling
        readonly Vector3[] _pos;
        readonly Vector3[] _nrm;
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
            pixels = new Color[n]; _raw = new Color[n]; _pos = new Vector3[n]; _nrm = new Vector3[n]; _part = new int[n]; _role = new byte[n]; _covered = new bool[n];
            _cell = Math.Max(cell, 1e-4f);
        }

        /// <summary>Rasterises the mesh in UV space to build the texel → surface lookup.</summary>
        public static PaintCanvas Build(SdfScene scene, MeshData mesh, int size)
        {
            if (mesh.uvs == null) throw new ArgumentException("Mesh has no UVs; run UvUnwrapper first.");
            var bounds = mesh.ComputeBounds();
            var canvas = new PaintCanvas(size, Math.Max(CritterMath.MaxComp(bounds.size) / 48f, 1e-3f));
            var tris = mesh.triangles; var uv = mesh.uvs; var v = mesh.vertices; var nv = mesh.normals;
            int tc = tris.Count / 3;
            canvas._scene = scene;
            canvas._creatureSize = Math.Max(CritterMath.MaxComp(bounds.size), 1e-3f);
            canvas._texelsPerUnit = TexelDensity(mesh, size);

            // Texels on shared edges are reached by more than one triangle. Two passes keep the result
            // independent of thread timing: first the lowest triangle index claims each texel, then only it writes.
            var owner = new int[size * size];
            for (int i = 0; i < owner.Length; i++) owner[i] = int.MaxValue;
            for (int pass = 0; pass < 2; pass++)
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
                        if (pass == 0)
                        {
                            int cur;
                            while (f < (cur = Volatile.Read(ref owner[t])) && Interlocked.CompareExchange(ref owner[t], f, cur) != cur) { }
                            continue;
                        }
                        if (owner[t] != f) continue;
                        var wp = v[ia] * w0 + v[ib] * w1 + v[ic] * w2;
                        int part = pa;
                        if (mixed)
                        {
                            if (pa < CritterModel.EyePartOffset && scene != null) scene.Evaluate(wp, out part);
                            else part = w0 >= w1 && w0 >= w2 ? pa : (w1 >= w2 ? pb : pc);
                            if (part < 0) part = pa;
                        }
                        var wn = nv != null && nv.Count == v.Count ? nv[ia] * w0 + nv[ib] * w1 + nv[ic] * w2 : Vector3.up;
                        canvas._pos[t] = wp; canvas._nrm[t] = CritterMath.Normalize(wn); canvas._part[t] = part; canvas._role[t] = role; canvas._covered[t] = true;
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

        /// <summary>Average texels per world unit over the whole mesh (charts share one scale).</summary>
        static float TexelDensity(MeshData mesh, int size)
        {
            double uvLen = 0, worldLen = 0;
            var tris = mesh.triangles; var uv = mesh.uvs; var v = mesh.vertices;
            for (int i = 0; i < tris.Count; i += 3)
                for (int k = 0; k < 3; k++)
                {
                    int a = tris[i + k], b = tris[i + (k + 1) % 3];
                    uvLen += CritterMath.Length((Vector3)(uv[a] - uv[b])) * size;
                    worldLen += CritterMath.Length(v[a] - v[b]);
                }
            return worldLen > 1e-9 ? (float)(uvLen / worldLen) : size;
        }

        long Key(Vector3 p) => Key((int)Math.Floor(p.x / _cell), (int)Math.Floor(p.y / _cell), (int)Math.Floor(p.z / _cell));
        static long Key(int x, int y, int z) => ((long)(x & 0x1FFFFF) << 42) | ((long)(y & 0x1FFFFF) << 21) | (long)(z & 0x1FFFFF);

        public int PartAt(int texel) => _part[texel];

        /// <summary>Base colour of a texel (part fill colour or procedural eye colour).</summary>
        Color BaseColor(CritterModel model, int t)
        {
            int part = _part[t];
            if (part >= CritterModel.MouthPartOffset)
            {
                var mo = model.FindMouth(part - CritterModel.MouthPartOffset);
                return mo != null ? MouthMesher.Shade(mo, _role[t]) : Color.magenta;
            }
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

        /// <summary>A dab resolved to world space for one bake.</summary>
        struct Placed
        {
            public Vector3 center, normal, axis, side, end;
            public bool valid, oriented;
        }

        static Placed Place(CritterModel model, in PaintDab d)
        {
            var pl = new Placed();
            if (d.anchorPartId < 0 && d.IsFill) { pl.valid = true; return pl; }
            if (!model.TryGetPartXform(d.anchorPartId, out var xf)) return pl;
            pl.valid = true;
            pl.center = xf.TransformPoint(d.localPos);
            if (d.kind == PaintKind.Gradient) pl.end = xf.TransformPoint(d.localEnd);
            if (d.shape != BrushShape.Round && d.localNormal.sqrMagnitude > 1e-8f)
            {
                var n = CritterMath.Normalize(xf.TransformDirection(d.localNormal));
                var ax = d.localAxis.sqrMagnitude > 1e-8f ? xf.TransformDirection(d.localAxis) : Vector3.up;
                ax -= n * Vector3.Dot(ax, n);
                if (ax.sqrMagnitude < 1e-8f) { ax = Math.Abs(n.y) < 0.9f ? Vector3.up : Vector3.right; ax -= n * Vector3.Dot(ax, n); }
                pl.normal = n; pl.axis = CritterMath.Normalize(ax); pl.side = Vector3.Cross(n, pl.axis);
                pl.oriented = true;
            }
            return pl;
        }

        /// <summary>Index of the newest fill or gradient per texel is found from this list (oldest first).</summary>
        static List<int> Fills(List<PaintDab> dabs)
        {
            var fills = new List<int>();
            for (int i = 0; i < dabs.Count; i++) if (dabs[i].IsFill) fills.Add(i);
            return fills;
        }

        /// <summary>Colour of a texel under all brush strokes: the part colour, or the newest fill or gradient on it.</summary>
        Color Under(CritterModel model, int t, List<PaintDab> dabs, List<int> fills, Placed[] placed, out int after)
        {
            var col = BaseColor(model, t);
            after = -1;
            for (int f = fills.Count - 1; f >= 0; f--)
            {
                var fd = dabs[fills[f]];
                if (fd.filterPartId >= 0 && fd.filterPartId != _part[t]) continue;
                if (!placed[fills[f]].valid) continue;
                var c = fd.kind == PaintKind.Gradient ? GradientColor(fd, placed[fills[f]], _pos[t]) : fd.color;
                col = Color.Lerp(col, c, c.a); col.a = 1f; after = fills[f]; break;
            }
            return col;
        }

        static Color GradientColor(in PaintDab d, in Placed pl, Vector3 p)
        {
            var ab = pl.end - pl.center;
            float len2 = Math.Max(Vector3.Dot(ab, ab), 1e-10f), t;
            switch (d.gradientForm)
            {
                case GradientForm.Radial: t = CritterMath.Length(p - pl.center) / (float)Math.Sqrt(len2); break;
                case GradientForm.Mirrored: t = Math.Abs(Vector3.Dot(p - pl.center, ab) / len2); break;
                default: t = Vector3.Dot(p - pl.center, ab) / len2; break;
            }
            t = CritterMath.Clamp(t, 0f, 1f);
            t = t * t * (3f - 2f * t); // eased, so the ends don't show a hard crease
            return Color.Lerp(d.color, d.color2, t);
        }

        /// <summary>Recomputes every texel from part colours and all paint dabs, then pads chart borders.</summary>
        public void BakeAll(CritterModel model)
        {
            var dabs = model.paint.dabs;
            var placed = new Placed[dabs.Count];
            var fills = Fills(dabs);
            float maxR = 0f;
            for (int i = 0; i < dabs.Count; i++)
            {
                placed[i] = Place(model, dabs[i]);
                if (!dabs[i].IsFill && placed[i].valid) maxR = Math.Max(maxR, dabs[i].Reach);
            }
            // spatial grid of dabs (chronological order kept inside each cell list)
            float cell = Math.Max(maxR, _cell);
            var grid = new Dictionary<long, List<int>>();
            for (int i = 0; i < dabs.Count; i++)
            {
                if (dabs[i].IsFill || !placed[i].valid) continue;
                var p = placed[i].center;
                int cx = (int)Math.Floor(p.x / cell), cy = (int)Math.Floor(p.y / cell), cz = (int)Math.Floor(p.z / cell);
                long k = Key(cx, cy, cz);
                if (!grid.TryGetValue(k, out var l)) grid[k] = l = new List<int>();
                l.Add(i);
            }

            Parallel.For(0, size * size, () => new List<int>(), (t, st, scratch) =>
            {
                if (!_covered[t]) { _raw[t] = new Color(0, 0, 0, 0); return scratch; }
                var under = Under(model, t, dabs, fills, placed, out int after);
                var col = under;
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
                        foreach (var i in scratch) if (i > after) col = Blend(col, under, dabs[i], placed[i], p, _part[t]);
                    }
                }
                col.a = 1f;
                _raw[t] = col;
                return scratch;
            }, _ => { });
            Finish(model, new RectInt(0, 0, size, size));
        }

        /// <summary>Turns clean paint into final pixels inside a rectangle: style (if any), then border padding.</summary>
        void Finish(CritterModel model, RectInt r)
        {
            var style = model.style;
            if (style != null && style.AffectsTexture) ApplyStyle(model, r);
            else
                for (int y = r.yMin; y < r.yMax; y++)
                    Array.Copy(_raw, r.xMin + y * size, pixels, r.xMin + y * size, r.width);
            Dilate(r.xMin, r.yMin, r.xMax - 1, r.yMax - 1, 4);
        }

        /// <summary>How strongly a brush dab covers point p (0..1), from its shape, size and hardness.</summary>
        static float Coverage(in PaintDab d, in Placed pl, Vector3 p)
        {
            var off = p - pl.center;
            float r = Math.Max(d.radius, 1e-6f);
            float t;
            if (!pl.oriented)
            {
                t = CritterMath.Length(off) / r;
                if (d.shape == BrushShape.Spray && t < 1f) return Speckle(d, p, t);
            }
            else
            {
                float u = Vector3.Dot(off, pl.axis) / r, v = Vector3.Dot(off, pl.side) / r, w = Vector3.Dot(off, pl.normal) / r;
                if (Math.Abs(w) >= 1f) return 0f;
                switch (d.shape)
                {
                    case BrushShape.Square: t = Math.Max(Math.Abs(u), Math.Abs(v)); break;
                    case BrushShape.Flat: t = (float)Math.Sqrt(u * u + v * v / 0.09f); break; // a flat nib, 30% as wide as it is long
                    case BrushShape.Star:
                    {
                        float rr = (float)Math.Sqrt(u * u + v * v);
                        float ang = (float)Math.Atan2(v, u);
                        // five points: the edge swings between an inner and an outer radius
                        float k = (float)Math.Abs(Math.Cos(2.5 * ang));
                        float edge = 0.42f + 0.58f * k * k * k;
                        t = rr / edge;
                        break;
                    }
                    case BrushShape.Spray:
                        t = (float)Math.Sqrt(u * u + v * v + w * w);
                        return t < 1f ? Speckle(d, p, t) : 0f;
                    default: t = (float)Math.Sqrt(u * u + v * v + w * w); break;
                }
            }
            if (t >= 1f) return 0f;
            float h = CritterMath.Clamp(d.hardness, 0f, 0.999f);
            return t <= h ? 1f : CritterMath.Falloff((t - h) / (1f - h));
        }

        /// <summary>Spray: scattered round specks, denser towards the middle, harder brushes spray more.</summary>
        static float Speckle(in PaintDab d, Vector3 p, float t)
        {
            float grain = Math.Max(d.radius * 0.09f, 1e-5f);
            int gx = (int)Math.Floor(p.x / grain), gy = (int)Math.Floor(p.y / grain), gz = (int)Math.Floor(p.z / grain);
            // each grain cell holds one speck at a random spot with a random size
            float best = 0f;
            for (int dz = -1; dz <= 1; dz++)
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        uint hsh = Hash(gx + dx, gy + dy, gz + dz, d.seed);
                        float keep = (hsh & 1023) / 1023f;
                        float density = (0.25f + 0.5f * d.hardness) * (1f - t * t);
                        if (keep > density) continue;
                        var c = new Vector3(gx + dx + ((hsh >> 10) & 255) / 255f, gy + dy + ((hsh >> 18) & 255) / 255f, gz + dz + ((hsh >> 26) & 63) / 63f) * grain;
                        float rad = grain * (0.35f + 0.4f * (((hsh >> 4) & 63) / 63f));
                        float q = CritterMath.Length(p - c) / rad;
                        if (q < 1f) best = Math.Max(best, q < 0.7f ? 1f : (1f - q) / 0.3f);
                    }
            return best;
        }

        static uint Hash(int x, int y, int z, int seed)
        {
            unchecked
            {
                uint h = (uint)x * 73856093u ^ (uint)y * 19349663u ^ (uint)z * 83492791u ^ (uint)seed * 2654435761u;
                h ^= h >> 13; h *= 0x5bd1e995u; h ^= h >> 15;
                return h;
            }
        }

        static float ChannelDistance(Color a, Color b) =>
            Math.Max(Math.Abs(a.r - b.r), Math.Max(Math.Abs(a.g - b.g), Math.Abs(a.b - b.b)));

        /// <summary>
        /// How far a texel's colour is from the colour a limited brush looks for. For the eraser, soft edges
        /// of the strokes (a blend of that colour and the colour underneath) count as that colour too, so
        /// erasing one colour leaves no fringe.
        /// </summary>
        static float MatchDistance(Color col, Color under, in PaintDab d)
        {
            if (d.kind != PaintKind.Erase) return ChannelDistance(col, d.matchColor);
            var seg = new Vector3(d.matchColor.r - under.r, d.matchColor.g - under.g, d.matchColor.b - under.b);
            var off = new Vector3(col.r - under.r, col.g - under.g, col.b - under.b);
            float k = CritterMath.Clamp(Vector3.Dot(off, seg) / Math.Max(Vector3.Dot(seg, seg), 1e-8f), 0f, 1f);
            var near = new Color(under.r + seg.x * k, under.g + seg.y * k, under.b + seg.z * k, 1f);
            return ChannelDistance(col, near);
        }

        /// <summary>One brush dab over a texel. under = the colour below all brush strokes (what the eraser brings back).</summary>
        static Color Blend(Color col, Color under, in PaintDab d, in Placed pl, Vector3 p, int part)
        {
            if (d.filterPartId >= 0 && d.filterPartId != part) return col;
            if (CritterMath.Length(p - pl.center) >= d.Reach) return col;
            if (d.matchTolerance > 0f && MatchDistance(col, under, d) > d.matchTolerance) return col;
            float a = Coverage(d, pl, p) * d.color.a;
            if (a <= 0f) return col;
            var target = d.kind == PaintKind.Erase ? under : d.color;
            return new Color(col.r + (target.r - col.r) * a, col.g + (target.g - col.g) * a, col.b + (target.b - col.b) * a, 1f);
        }

        /// <summary>Applies one new dab incrementally. Returns the dirty texel rectangle (or false if nothing changed).</summary>
        public bool ApplyDab(CritterModel model, PaintDab dab, out RectInt dirty)
        {
            dirty = default;
            if (dab.IsFill) { BakeAll(model); dirty = new RectInt(0, 0, size, size); return true; }
            var pl = Place(model, dab);
            if (!pl.valid) return false;
            var c = pl.center;
            int r = (int)Math.Ceiling(dab.Reach / _cell);
            // the eraser needs the colour under the strokes, which comes from fills and gradients
            List<PaintDab> dabs = null; List<int> fills = null; Placed[] placed = null;
            if (dab.kind == PaintKind.Erase)
            {
                dabs = model.paint.dabs; fills = Fills(dabs); placed = new Placed[dabs.Count];
                foreach (var f in fills) placed[f] = Place(model, dabs[f]);
            }
            int cx = (int)Math.Floor(c.x / _cell), cy = (int)Math.Floor(c.y / _cell), cz = (int)Math.Floor(c.z / _cell);
            bool styled = model.style != null && model.style.AffectsTexture;
            if (styled) EnsureCharts();
            // changed texels, boxed per UV chart: styling never mixes charts, and the charts a dab touches
            // can lie far apart in the atlas, so separate small boxes are much cheaper than one big one
            var boxes = new Dictionary<int, RectInt>();
            for (int dz = -r; dz <= r; dz++)
                for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (!_buckets.TryGetValue(Key(cx + dx, cy + dy, cz + dz), out var list)) continue;
                        foreach (var t in list)
                        {
                            var before = _raw[t];
                            var under = dabs != null ? Under(model, t, dabs, fills, placed, out _) : before;
                            var after = Blend(before, under, dab, pl, _pos[t], _part[t]);
                            if (after == before) continue;
                            _raw[t] = after;
                            int x = t % size, y = t / size, key = styled ? _chart[t] : 0;
                            boxes[key] = boxes.TryGetValue(key, out var bx)
                                ? new RectInt(Math.Min(bx.xMin, x), Math.Min(bx.yMin, y), 0, 0) { xMax = Math.Max(bx.xMax, x + 1), yMax = Math.Max(bx.yMax, y + 1) }
                                : new RectInt(x, y, 1, 1);
                        }
                    }
            if (boxes.Count == 0) return false;
            // styled pixels depend on a neighbourhood, so each box grows by the style's reach
            int m = 4 + (styled ? StyleReach(model.style) : 0);
            bool first = true;
            foreach (var bx in boxes.Values)
            {
                int x0 = Math.Max(0, bx.xMin - m), y0 = Math.Max(0, bx.yMin - m);
                int x1 = Math.Min(size, bx.xMax + m), y1 = Math.Min(size, bx.yMax + m);
                var rect = new RectInt(x0, y0, x1 - x0, y1 - y0);
                Finish(model, rect);
                if (first) { dirty = rect; first = false; }
                else
                {
                    int ux0 = Math.Min(dirty.xMin, rect.xMin), uy0 = Math.Min(dirty.yMin, rect.yMin);
                    int ux1 = Math.Max(dirty.xMax, rect.xMax), uy1 = Math.Max(dirty.yMax, rect.yMax);
                    dirty = new RectInt(ux0, uy0, ux1 - ux0, uy1 - uy0);
                }
            }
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

        /// <summary>The clean painted colour nearest to a point on a part (for colour pickers).</summary>
        public bool TrySample(Vector3 point, int partId, out Color color)
        {
            color = default;
            int cx = (int)Math.Floor(point.x / _cell), cy = (int)Math.Floor(point.y / _cell), cz = (int)Math.Floor(point.z / _cell);
            float best = float.MaxValue;
            for (int dz = -1; dz <= 1; dz++)
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (!_buckets.TryGetValue(Key(cx + dx, cy + dy, cz + dz), out var list)) continue;
                        foreach (var t in list)
                        {
                            if (_part[t] != partId && partId >= 0) continue;
                            float d = (_pos[t] - point).sqrMagnitude;
                            if (d < best) { best = d; color = _raw[t]; }
                        }
                    }
            color.a = 1f;
            return best < float.MaxValue;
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
