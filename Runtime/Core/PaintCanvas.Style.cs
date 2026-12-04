using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace CritterCrafter
{
    /// <summary>
    /// The optional hand-made look, applied when the paint is turned into the final texture.
    ///
    /// Watercolour follows the pigment-density idea from Bousseau et al. 2006 ("Interactive watercolor
    /// rendering with temporal coherence and abstraction"): every effect raises or lowers the local amount
    /// of pigment, and a colour C with density d becomes C - (C - C^2)(d - 1). More pigment makes a colour
    /// darker and richer, less pigment lets the paper through. The effects are:
    ///  - bleed: colour borders are pushed around by noise and softened, so they look ragged and wet
    ///  - edge darkening: pigment pools where two colours meet
    ///  - unevenness and granulation: blotchy washes and fine pigment grain, plus paper texture
    ///  - painted shading: darker washes in folds and on undersides, the paper left white on top
    /// Ink lines are drawn where colours meet, around eyes and hard-joined parts, and in creases.
    ///
    /// Filters run in texture space but never mix texels of different UV charts (neighbouring charts in
    /// the atlas are not neighbours on the body). All noise is looked up by 3D position, so it carries on
    /// across seams.
    /// </summary>
    public sealed partial class PaintCanvas
    {
        SdfScene _scene;
        float _creatureSize = 1f, _texelsPerUnit = 256f;
        int[] _chart;                 // connected texel islands = UV charts (-1 = empty)
        float[] _occlusion, _cavity;  // broad and narrow concavity from the SDF (body texels only)
        readonly object _lazyLock = new object();

        /// <summary>Texels covered by one creature-size of distance; all style sizes are relative to it.</summary>
        float CreatureTexels => _creatureSize * _texelsPerUnit;

        struct Radii { public float warp, soft, edge, line; }

        Radii GetRadii(StyleSettings s)
        {
            float u = CreatureTexels;
            return new Radii
            {
                warp = s.watercolor ? s.bleed * 0.012f * u : 0f,
                soft = s.watercolor ? 0.5f + s.bleed * 0.005f * u : 0f,
                edge = s.watercolor ? Math.Max(1.5f, 0.016f * u) : 0f,
                line = s.inkLines ? Math.Max(0.55f, (0.001f + 0.005f * s.inkWidth) * u) : 0f,
            };
        }

        /// <summary>How far (in texels) a change of the clean paint can affect styled pixels.</summary>
        int StyleReach(StyleSettings s)
        {
            var r = GetRadii(s);
            return (int)Math.Ceiling(r.warp + 3f * r.soft + 3f * r.edge + 2f * r.line + 3f);
        }

        void ApplyStyle(CritterModel model, RectInt r)
        {
            var s = model.style;
            EnsureCharts();
            bool wantShading = s.watercolor && s.paintedShading > 0f;
            bool wantCreases = s.inkLines && s.inkCreases;
            if (wantShading || wantCreases) EnsureConcavity();

            var rad = GetRadii(s);
            int reach = StyleReach(s);
            // the area read: the output rectangle plus everything that can influence it
            int ax0 = Math.Max(0, r.xMin - reach), ay0 = Math.Max(0, r.yMin - reach);
            int ax1 = Math.Min(size, r.xMax + reach), ay1 = Math.Min(size, r.yMax + reach);
            int W = ax1 - ax0, H = ay1 - ay0;
            int Local(int x, int y) => (x - ax0) + (y - ay0) * W;

            var hardParts = new HashSet<int>();
            foreach (var sh in model.shapes) if (sh.blend == BlendMode.HardUnion) hardParts.Add(sh.id);
            uint seed = (uint)s.seed * 2654435761u;

            // ---- 1. bleed: displace colour borders with noise, then soften them
            Color[] soft = null, wide = null;
            if (s.watercolor)
            {
                var warped = new Color[W * H];
                float noiseScale = 1f / Math.Max(0.035f * _creatureSize, 1e-4f);
                Parallel.For(ay0, ay1, y =>
                {
                    for (int x = ax0; x < ax1; x++)
                    {
                        int t = x + y * size;
                        if (!_covered[t]) continue;
                        var c = _raw[t];
                        if (rad.warp > 0.01f && _part[t] < CritterModel.EyePartOffset)
                        {
                            var p = _pos[t] * noiseScale;
                            float dx = (Noise.Fbm(p, seed, 2) - 0.5f) * 2f * rad.warp;
                            float dy = (Noise.Fbm(p + new Vector3(31.4f, 17.2f, 5.9f), seed, 2) - 0.5f) * 2f * rad.warp;
                            int sx = x + (int)Math.Round(dx), sy = y + (int)Math.Round(dy);
                            if (sx >= 0 && sy >= 0 && sx < size && sy < size)
                            {
                                int st = sx + sy * size;
                                if (_covered[st] && _chart[st] == _chart[t] && _part[st] < CritterModel.EyePartOffset) c = _raw[st];
                            }
                        }
                        warped[Local(x, y)] = c;
                    }
                });
                soft = ChartBlur(warped, ax0, ay0, W, H, rad.soft, eyesKeepOwn: true);
                if (s.edgeDarkening > 0f) wide = ChartBlur(soft, ax0, ay0, W, H, rad.edge, eyesKeepOwn: false);
            }

            // ---- 2. ink: mark boundary texels, then draw lines of a given width around them
            bool[] mark = null;
            if (s.inkLines)
            {
                mark = new bool[W * H];
                var crease = new bool[W * H];
                // colour edges: a soft brush changes colour over many texels, so marking every texel that differs
                // from its neighbour drew a wide, blurry band. Instead an edge is found by the contrast across a
                // few texels, and only the texel where the colour changes fastest is marked (like Canny's
                // non-maximum suppression), so the line sits on the middle of the transition and stays crisp.
                float Grad(int x, int y, int dx, int dy, int k)
                {
                    int x0 = x - dx * k, y0 = y - dy * k, x1 = x + dx * k, y1 = y + dy * k;
                    if (x0 < 0 || y0 < 0 || x1 < 0 || y1 < 0 || x0 >= size || y0 >= size || x1 >= size || y1 >= size) return 0f;
                    int a = x0 + y0 * size, b = x1 + y1 * size, t = x + y * size;
                    if (!_covered[a] || !_covered[b] || _chart[a] != _chart[t] || _chart[b] != _chart[t]) return 0f;
                    return ColorDistance(_raw[a], _raw[b]);
                }
                const int Span = 3;
                Parallel.For(ay0, ay1, y =>
                {
                    for (int x = ax0; x < ax1; x++)
                    {
                        int t = x + y * size;
                        if (!_covered[t]) continue;
                        bool m = wantCreases && _cavity != null && IsCreaseLine(t, x, y);
                        if (m) crease[Local(x, y)] = true;
                        if (!m && s.inkColorEdges)
                        {
                            for (int axis = 0; axis < 2 && !m; axis++)
                            {
                                int dx = axis == 0 ? 1 : 0, dy = 1 - dx;
                                if (Grad(x, y, dx, dy, Span) <= 0.15f) continue;      // no real colour change here
                                float g = Grad(x, y, dx, dy, 1);
                                if (g <= 0.02f) continue;
                                // the steepest texel across the change; ties go to the lower side so a hard edge gets one line
                                if (g >= Grad(x - dx, y - dy, dx, dy, 1) && g > Grad(x + dx, y + dy, dx, dy, 1)) m = true;
                            }
                        }
                        if (!m && s.inkPartEdges)
                            for (int k = 0; k < 4 && !m; k++)
                            {
                                int nx = x + (k == 0 ? 1 : k == 1 ? -1 : 0), ny = y + (k == 2 ? 1 : k == 3 ? -1 : 0);
                                if (nx < 0 || ny < 0 || nx >= size || ny >= size) continue;
                                int n = nx + ny * size;
                                if (!_covered[n] || _chart[n] != _chart[t]) continue;
                                if (_part[n] != _part[t] && IsLinedBorder(_part[t], _part[n], hardParts)) m = true;
                            }
                        mark[Local(x, y)] = m;
                    }
                });
                // a crease texel with no marked neighbour is a speck, not a line
                var keep = (bool[])mark.Clone();
                Parallel.For(1, H - 1, ly =>
                {
                    for (int lx = 1; lx < W - 1; lx++)
                    {
                        int i = lx + ly * W;
                        if (!crease[i]) continue;
                        bool any = false;
                        for (int oy = -1; oy <= 1 && !any; oy++)
                            for (int ox = -1; ox <= 1; ox++)
                                if ((ox != 0 || oy != 0) && mark[i + ox + oy * W]) { any = true; break; }
                        if (!any) keep[i] = false;
                    }
                });
                mark = keep;
            }

            // ---- 3. combine
            float occScale = 1f / Math.Max(0.12f * _creatureSize, 1e-4f);
            float shadowScale = 1f / Math.Max(0.07f * _creatureSize, 1e-4f);
            float grainScale = 1f / Math.Max(0.006f * _creatureSize, 1e-4f);
            float paperScale = 1f / Math.Max(0.0025f * _creatureSize, 1e-4f);
            float wobbleScale = 1f / Math.Max(0.05f * _creatureSize, 1e-4f);
            var light = CritterMath.Normalize(new Vector3(-0.35f, 0.85f, -0.4f));
            var paper = s.paperColor;
            var ink = s.inkColor;
            int lineSearch = (int)Math.Ceiling(rad.line * (1f + s.inkWobble) + 1f);

            Parallel.For(r.yMin, r.yMax, y =>
            {
                for (int x = r.xMin; x < r.xMax; x++)
                {
                    int t = x + y * size;
                    if (!_covered[t]) continue;
                    int li = Local(x, y);
                    var p = _pos[t];
                    Color col = _raw[t];

                    if (s.watercolor)
                    {
                        bool eye = _part[t] >= CritterModel.EyePartOffset;
                        col = soft[li];
                        float edge = 0f;
                        if (wide != null)
                        {
                            var w = wide[li];
                            edge = CritterMath.Clamp01(CritterMath.Length(new Vector3(col.r - w.r, col.g - w.g, col.b - w.b)) * 5f);
                        }
                        float d = 1f - 0.7f * s.wash;
                        d += s.edgeDarkening * 1.3f * edge;
                        d += s.unevenness * 0.75f * (Noise.Fbm(p * occScale, seed + 7u, 3) - 0.5f);
                        d += s.granulation * 0.6f * (Noise.Value(p * grainScale, seed + 13u) - 0.5f);
                        float highlight = 0f;
                        if (s.paintedShading > 0f && !eye)
                        {
                            // a second, darker wash laid over the side away from the light; its border wanders
                            // with noise and collects a little extra pigment, like a hand-painted shadow
                            float ndl = Vector3.Dot(_nrm[t], light);
                            float border = -0.05f + 0.35f * (Noise.Fbm(p * shadowScale, seed + 3u, 3) - 0.5f);
                            float shadow = Smooth(border + 0.06f, border - 0.06f, ndl);
                            float rim = shadow * (1f - Smooth(border - 0.06f, border - 0.2f, ndl));
                            float occ = _occlusion != null ? _occlusion[t] : 0f;
                            d += s.paintedShading * (0.85f * shadow + 0.5f * rim + 1.1f * occ);
                            highlight = s.paintedShading * Smooth(0.8f, 0.97f, ndl) * (1f - edge);
                        }
                        if (d < 0.2f) d = 0.2f; else if (d > 3f) d = 3f;
                        col = Pigment(col, d);
                        col = Color.Lerp(col, paper, highlight * 0.75f);
                        // pigment sits on the paper: tint by it and let its grain show in light areas
                        float tooth = 1f - s.granulation * 0.09f * Noise.Value(p * paperScale, seed + 29u);
                        col = new Color(col.r * paper.r * tooth, col.g * paper.g * tooth, col.b * paper.b * tooth, 1f);
                    }

                    if (mark != null)
                    {
                        float best = float.MaxValue;
                        int ch = _chart[t];
                        for (int oy = -lineSearch; oy <= lineSearch; oy++)
                        {
                            int yy = y + oy; if (yy < ay0 || yy >= ay1) continue;
                            for (int ox = -lineSearch; ox <= lineSearch; ox++)
                            {
                                int xx = x + ox; if (xx < ax0 || xx >= ax1) continue;
                                if (!mark[Local(xx, yy)] || _chart[xx + yy * size] != ch) continue;
                                float dd = ox * ox + oy * oy;
                                if (dd < best) best = dd;
                            }
                        }
                        if (best < float.MaxValue)
                        {
                            float weight = 1f + s.inkWobble * 1.4f * (Noise.Fbm(p * wobbleScale, seed + 41u, 2) - 0.5f);
                            float radius = Math.Max(0.35f, rad.line * weight - 0.5f);
                            float a = CritterMath.Clamp01(radius + 0.5f - (float)Math.Sqrt(best));
                            col = Color.Lerp(col, ink, a);
                        }
                    }
                    col.a = 1f;
                    pixels[t] = col;
                }
            });
        }

        /// <summary>A crease line runs along the bottom of a fold: deep enough, and deepest across at least one axis.</summary>
        bool IsCreaseLine(int t, int x, int y)
        {
            float c = _cavity[t];
            if (c < 0.35f) return false;
            float Cav(int xx, int yy)
            {
                if (xx < 0 || yy < 0 || xx >= size || yy >= size) return 0f;
                int n = xx + yy * size;
                return _covered[n] && _chart[n] == _chart[t] ? _cavity[n] : 0f;
            }
            float l = Cav(x - 1, y), r = Cav(x + 1, y), d = Cav(x, y - 1), u = Cav(x, y + 1);
            // only test across the fold (the axis where depth changes fastest), so no side stubs grow
            return 2f * c - l - r >= 2f * c - d - u ? c >= l && c >= r : c >= d && c >= u;
        }

        static bool IsLinedBorder(int a, int b, HashSet<int> hardParts) =>
            a >= CritterModel.EyePartOffset || b >= CritterModel.EyePartOffset || hardParts.Contains(a) || hardParts.Contains(b);

        static float ColorDistance(Color a, Color b) => CritterMath.Length(new Vector3(a.r - b.r, a.g - b.g, a.b - b.b));

        /// <summary>A colour seen through a layer of pigment of density d (1 = as painted).</summary>
        static Color Pigment(Color c, float d)
        {
            float k = d - 1f;
            return new Color(c.r - (c.r - c.r * c.r) * k, c.g - (c.g - c.g * c.g) * k, c.b - (c.b - c.b * c.b) * k, 1f);
        }

        static float Smooth(float e0, float e1, float x)
        {
            float t = CritterMath.Clamp01((x - e0) / (e1 - e0));
            return t * t * (3f - 2f * t);
        }

        /// <summary>
        /// Gaussian blur over the local area that only mixes texels of the centre texel's chart
        /// (normalised convolution, separable). With eyesKeepOwn, eye texels keep their crisp colour.
        /// </summary>
        Color[] ChartBlur(Color[] src, int ax0, int ay0, int W, int H, float sigma, bool eyesKeepOwn)
        {
            var dst = new Color[W * H];
            if (sigma < 0.3f) { Array.Copy(src, dst, src.Length); return dst; }
            int rad = (int)Math.Ceiling(sigma * 3f);
            var kernel = new float[rad * 2 + 1];
            for (int i = -rad; i <= rad; i++) kernel[i + rad] = (float)Math.Exp(-0.5 * i * i / (sigma * sigma));

            // horizontal: keep numerator (rgb * w) and denominator (w) separately
            var num = new Vector3[W * H];
            var den = new float[W * H];
            Parallel.For(0, H, ly =>
            {
                int y = ly + ay0;
                for (int lx = 0; lx < W; lx++)
                {
                    int t = lx + ax0 + y * size;
                    if (!_covered[t]) continue;
                    int ch = _chart[t];
                    Vector3 n = Vector3.zero; float dsum = 0f;
                    for (int k = -rad; k <= rad; k++)
                    {
                        int sx = lx + k; if (sx < 0 || sx >= W) continue;
                        int st = sx + ax0 + y * size;
                        if (!_covered[st] || _chart[st] != ch) continue;
                        float w = kernel[k + rad];
                        var c = src[sx + ly * W];
                        n.x += c.r * w; n.y += c.g * w; n.z += c.b * w; dsum += w;
                    }
                    num[lx + ly * W] = n; den[lx + ly * W] = dsum;
                }
            });
            // vertical
            Parallel.For(0, H, ly =>
            {
                int y = ly + ay0;
                for (int lx = 0; lx < W; lx++)
                {
                    int t = lx + ax0 + y * size;
                    if (!_covered[t]) continue;
                    if (eyesKeepOwn && _part[t] >= CritterModel.EyePartOffset) { dst[lx + ly * W] = src[lx + ly * W]; continue; }
                    int ch = _chart[t];
                    Vector3 n = Vector3.zero; float dsum = 0f;
                    for (int k = -rad; k <= rad; k++)
                    {
                        int sy = ly + k; if (sy < 0 || sy >= H) continue;
                        int st = lx + ax0 + (sy + ay0) * size;
                        if (!_covered[st] || _chart[st] != ch) continue;
                        float w = kernel[k + rad];
                        int si = lx + sy * W;
                        n += num[si] * w; dsum += den[si] * w;
                    }
                    dst[lx + ly * W] = dsum > 1e-6f ? new Color(n.x / dsum, n.y / dsum, n.z / dsum, 1f) : src[lx + ly * W];
                }
            });
            return dst;
        }

        /// <summary>Labels connected islands of covered texels; each is one UV chart.</summary>
        void EnsureCharts()
        {
            if (_chart != null) return;
            lock (_lazyLock)
            {
                if (_chart != null) return;
                var chart = new int[size * size];
                for (int i = 0; i < chart.Length; i++) chart[i] = -1;
                var stack = new Stack<int>();
                int next = 0;
                for (int start = 0; start < chart.Length; start++)
                {
                    if (!_covered[start] || chart[start] >= 0) continue;
                    chart[start] = next; stack.Push(start);
                    while (stack.Count > 0)
                    {
                        int t = stack.Pop();
                        int x = t % size, y = t / size;
                        if (x > 0) Visit(t - 1); if (x < size - 1) Visit(t + 1);
                        if (y > 0) Visit(t - size); if (y < size - 1) Visit(t + size);
                    }
                    next++;
                }
                _chart = chart;

                void Visit(int n)
                {
                    if (!_covered[n] || chart[n] >= 0) return;
                    chart[n] = next; stack.Push(n);
                }
            }
        }

        /// <summary>
        /// How much the surface is enclosed by other surface, measured with the SDF along the normal:
        /// broad (for painted shading) and narrow (for crease lines).
        /// </summary>
        void EnsureConcavity()
        {
            if (_occlusion != null || _scene == null || _scene.IsEmpty) return;
            lock (_lazyLock)
            {
                if (_occlusion != null) return;
                var occ = new float[size * size];
                var cav = new float[size * size];
                float broad = 0.045f * _creatureSize, narrow = 0.012f * _creatureSize;
                Parallel.For(0, size * size, t =>
                {
                    if (!_covered[t] || _part[t] >= CritterModel.EyePartOffset) return;
                    occ[t] = Enclosure(_pos[t], _nrm[t], broad);
                    cav[t] = Enclosure(_pos[t], _nrm[t], narrow);
                });
                // the mesh is faceted at small scale; smooth the fold depth so crease lines run cleanly
                EnsureCharts();
                var tmp = new Color[size * size];
                for (int t = 0; t < tmp.Length; t++) tmp[t] = new Color(cav[t], 0f, 0f, 1f);
                var smooth = ChartBlur(tmp, 0, 0, size, size, Math.Max(1f, 0.004f * CreatureTexels), eyesKeepOwn: false);
                for (int t = 0; t < tmp.Length; t++) cav[t] = smooth[t].r;
                _cavity = cav;
                _occlusion = occ;
            }
        }

        float Enclosure(Vector3 p, Vector3 n, float step)
        {
            // The SDF of stretched or blended shapes is only a bound, not the true distance. Its slope along
            // the normal tells how much it under-reports here, so a flat surface always reads as open.
            float e = step * 0.5f;
            float slope = (_scene.Evaluate(p + n * e) - _scene.Evaluate(p - n * e)) / (2f * e);
            if (slope < 0.05f) return 0f;
            float sum = 0f;
            for (int i = 1; i <= 3; i++)
            {
                float h = step * i;
                float d = _scene.Evaluate(p + n * h) / slope;
                sum += CritterMath.Clamp01((h - d) / h) / i;
            }
            return CritterMath.Clamp01(sum / 1.8333f * 1.6f);
        }
    }

    /// <summary>Small seeded value noise in 3D (no textures, deterministic everywhere).</summary>
    public static class Noise
    {
        static float Hash(int x, int y, int z, uint seed)
        {
            uint h = seed ^ (uint)x * 374761393u ^ (uint)y * 668265263u ^ (uint)z * 2147483647u;
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / 16777215f;
        }

        public static float Value(Vector3 p, uint seed)
        {
            int x0 = (int)Math.Floor(p.x), y0 = (int)Math.Floor(p.y), z0 = (int)Math.Floor(p.z);
            float fx = p.x - x0, fy = p.y - y0, fz = p.z - z0;
            fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy); fz = fz * fz * (3 - 2 * fz);
            float L(float a, float b, float t) => a + (b - a) * t;
            float c00 = L(Hash(x0, y0, z0, seed), Hash(x0 + 1, y0, z0, seed), fx);
            float c10 = L(Hash(x0, y0 + 1, z0, seed), Hash(x0 + 1, y0 + 1, z0, seed), fx);
            float c01 = L(Hash(x0, y0, z0 + 1, seed), Hash(x0 + 1, y0, z0 + 1, seed), fx);
            float c11 = L(Hash(x0, y0 + 1, z0 + 1, seed), Hash(x0 + 1, y0 + 1, z0 + 1, seed), fx);
            return L(L(c00, c10, fy), L(c01, c11, fy), fz);
        }

        /// <summary>Fractal sum of value noise, roughly 0..1.</summary>
        public static float Fbm(Vector3 p, uint seed, int octaves)
        {
            float sum = 0f, amp = 0.5f, norm = 0f;
            for (int i = 0; i < octaves; i++)
            {
                sum += Value(p, seed + (uint)i * 101u) * amp;
                norm += amp; amp *= 0.5f; p = p * 2.03f + new Vector3(19.1f, 7.7f, 3.3f);
            }
            return sum / norm;
        }
    }
}
