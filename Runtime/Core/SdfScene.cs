using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using static CritterCrafter.CritterMath;

namespace CritterCrafter
{
    /// <summary>
    /// An immutable, thread-safe snapshot of a <see cref="CritterModel"/>'s shapes and sculpt strokes,
    /// compiled for fast signed-distance evaluation. Build it on the main thread, evaluate anywhere.
    /// </summary>
    public sealed class SdfScene
    {
        sealed class Compiled
        {
            public int id;
            public ShapeType type;
            public BlendMode blend;
            public float k;
            public Xform xf;
            public float minScale;
            public Vector3 bmin, bmax;
            public float roundness, thickness, taper, angle;
            public int count;
            public Vector3[] segA, segB;
            public Vector2[] poly;     // bolt (XY) or sketch (XZ) outline, already scaled to world size
            public float[] segRA, segRB;
            public int[] targets;      // compiled indices this cutter applies to (null = global)
            public int[] cutters;      // compiled indices of targeted cutters applied to this shape
            public MeshVolume volume;
            public bool deformed;      // bend or top taper set
            public float bendK;        // curvature (1/world units), signed
            public float bendCos, bendSin;
            public float taperX, taperZ, lip;
            public float feature;      // world size of the shape's thinnest part (for picking a mesh resolution)
        }

        struct Stroke
        {
            public SculptMode mode;
            public Vector3 center, offset, dest;
            public float radius, strength;
            public Vector3 bmin, bmax;
        }

        readonly Compiled[] _shapes;
        readonly Stroke[] _strokes;
        public readonly Bounds bounds;
        public int ShapeCount => _shapes.Length;
        public int ShapeIdAt(int index) => _shapes[index].id;
        public bool IsAdditiveAt(int index) => _shapes[index].blend == BlendMode.SmoothUnion || _shapes[index].blend == BlendMode.HardUnion;
        public float BlendRadiusAt(int index) => _shapes[index].k;
        public bool IsEmpty => _shapes.Length == 0;
        /// <summary>True when a shape is bent or tapered, so the field is not a straight distance along grid edges.</summary>
        public bool IsWarped { get; private set; }

        /// <summary>
        /// World size of the thinnest part of any visible shape (star points, thin rings, spline tips, flattened
        /// shapes). The mesher uses it to add detail where a part would otherwise be thinner than a grid cell.
        /// </summary>
        public float MinFeatureSize
        {
            get
            {
                float f = float.MaxValue;
                foreach (var c in _shapes) f = Math.Min(f, c.feature);
                return f;
            }
        }

        public SdfScene(CritterModel model)
        {
            var list = new List<Compiled>();
            var idToIndex = new Dictionary<int, int>();
            foreach (var s in model.shapes)
            {
                if (!s.visible) continue;
                var c = Compile(s, model);
                if (c == null) continue;
                idToIndex[s.id] = list.Count;
                list.Add(c);
            }

            // Resolve targeted cuts.
            var cuttersPerTarget = new Dictionary<int, List<int>>();
            for (int i = 0; i < list.Count; i++)
            {
                var src = model.FindShape(list[i].id);
                if (list[i].blend != BlendMode.Subtract || src.cutTargets == null || src.cutTargets.Count == 0) continue;
                var t = new List<int>();
                foreach (var tid in src.cutTargets)
                    if (idToIndex.TryGetValue(tid, out int ti) && ti != i) t.Add(ti);
                if (t.Count == 0) continue;
                list[i].targets = t.ToArray();
                foreach (var ti in t)
                {
                    if (!cuttersPerTarget.TryGetValue(ti, out var cl)) cuttersPerTarget[ti] = cl = new List<int>();
                    cl.Add(i);
                }
            }
            foreach (var kv in cuttersPerTarget) list[kv.Key].cutters = kv.Value.ToArray();
            _shapes = list.ToArray();
            foreach (var c in _shapes) if (c.deformed) IsWarped = true;

            // Sculpt strokes.
            var st = new List<Stroke>();
            foreach (var s in model.sculpt)
            {
                var r = Math.Max(s.radius, 1e-3f);
                var k = new Stroke { mode = s.mode, center = s.center, offset = s.offset, dest = s.center + s.offset, radius = r, strength = s.strength };
                var ext = new Vector3(r, r, r);
                var a = s.mode == SculptMode.Grab ? k.dest : k.center;
                k.bmin = a - ext; k.bmax = a + ext;
                st.Add(k);
            }
            _strokes = st.ToArray();

            // Overall bounds (additive shapes + grab destinations).
            bool any = false;
            Vector3 mn = Vector3.zero, mx = Vector3.zero;
            foreach (var c in _shapes)
            {
                if (c.blend == BlendMode.Subtract || c.blend == BlendMode.Intersect) continue;
                if (!any) { mn = c.bmin; mx = c.bmax; any = true; }
                else { mn = Vector3.Min(mn, c.bmin); mx = Vector3.Max(mx, c.bmax); }
            }
            if (any)
            {
                foreach (var s in _strokes)
                {
                    float grow = s.mode == SculptMode.Grab ? Length(s.offset) : s.strength;
                    mn -= new Vector3(grow, grow, grow) * 0.5f; mx += new Vector3(grow, grow, grow) * 0.5f;
                    mn = Vector3.Min(mn, s.bmin); mx = Vector3.Max(mx, s.bmax);
                }
            }
            var b = new Bounds(); b.SetMinMax(mn, mx);
            bounds = b;
        }

        static Compiled Compile(ShapeNode s, CritterModel model)
        {
            var c = new Compiled
            {
                id = s.id, type = s.type, blend = s.blend, k = Math.Max(0f, s.blendRadius),
                xf = s.GetXform(), roundness = Math.Max(0f, s.roundness), thickness = Clamp(s.thickness, 0.01f, 0.49f),
                taper = Clamp01(s.taper), angle = s.angle, count = Math.Max(s.type == ShapeType.Bolt ? 1 : 3, s.count),
            };
            if (s.blend == BlendMode.HardUnion) c.k = 0f;
            var sc = Abs(s.scale);
            sc = new Vector3(Math.Max(sc.x, 1e-3f), Math.Max(sc.y, 1e-3f), Math.Max(sc.z, 1e-3f));
            c.xf.scale = sc;
            c.minScale = MinComp(sc);
            if (s.HasDeform)
            {
                c.deformed = true;
                float bendRad = Clamp(s.bend, -330f, 330f) * (float)Math.PI / 180f;
                c.bendK = bendRad / sc.y;
                double dir = s.bendDirection * Math.PI / 180.0;
                c.bendCos = (float)Math.Cos(dir); c.bendSin = (float)Math.Sin(dir);
                c.taperX = Clamp(s.topTaper.x, -3f, 0.97f); c.taperZ = Clamp(s.topTaper.y, -3f, 0.97f);
                // keep distances conservative: narrowing squeezes space, a slope tilts it, bending compresses
                // the inside of the curve
                float narrow = Math.Min(1f, Math.Min(1f - c.taperX, 1f - c.taperZ));
                float slope = Math.Max(Math.Abs(c.taperX), Math.Abs(c.taperZ)) * 0.5f;
                float flareW = 1f - Math.Min(0f, Math.Min(c.taperX, c.taperZ));
                float bendLip = Math.Max(0.15f, 1f - Math.Abs(c.bendK) * 0.55f * Math.Max(sc.x, sc.z) * flareW);
                c.lip = Math.Max(0.05f, narrow / (float)Math.Sqrt(1f + slope * slope) * bendLip);
            }

            Vector3 lmin = new Vector3(-0.5f, -0.5f, -0.5f), lmax = new Vector3(0.5f, 0.5f, 0.5f);
            if (s.type == ShapeType.ImportedMesh)
            {
                c.volume = model.FindVolume(s.volumeId);
                if (c.volume == null || c.volume.data == null || c.volume.data.Length == 0) return null;
                c.volume.Values.GetHashCode(); // decode once on the main thread
            }
            // extruded outlines are measured in real units, so their rounded edges stay round however flat they are
            if (s.type == ShapeType.Bolt)
                c.poly = BoltOutline(c.count, c.angle, c.thickness, c.taper).Select(v => new Vector2(v.x * sc.x, v.y * sc.y)).ToArray();
            if (s.type == ShapeType.Sketch)
            {
                var outline = s.outline != null && s.outline.Count >= 3 ? s.outline : ShapeLibrary.DefaultSketch(); // e.g. a shape switched to Sketch
                c.poly = outline.Select(v => new Vector2(v.x * sc.x, v.y * sc.z)).ToArray();
            }
            if (s.type == ShapeType.Spline)
            {
                if (s.splinePoints == null || s.splinePoints.Count == 0) return null;
                BuildSpline(s, c);
                lmin = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue); lmax = -lmin;
                for (int i = 0; i < c.segA.Length; i++)
                {
                    var r = Math.Max(c.segRA[i], c.segRB[i]);
                    var e = new Vector3(r, r, r);
                    lmin = Vector3.Min(lmin, Vector3.Min(c.segA[i], c.segB[i]) - e);
                    lmax = Vector3.Max(lmax, Vector3.Max(c.segA[i], c.segB[i]) + e);
                }
            }
            else
            {
                float pad = 0.05f + c.roundness * 0.2f;
                lmin -= new Vector3(pad, pad, pad); lmax += new Vector3(pad, pad, pad);
            }

            // World AABB from the 8 transformed corners.
            Vector3 wmin = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue), wmax = -wmin;
            for (int i = 0; i < 8; i++)
            {
                var corner = new Vector3((i & 1) == 0 ? lmin.x : lmax.x, (i & 2) == 0 ? lmin.y : lmax.y, (i & 4) == 0 ? lmin.z : lmax.z);
                var w = c.xf.TransformPoint(corner);
                wmin = Vector3.Min(wmin, w); wmax = Vector3.Max(wmax, w);
            }
            if (c.deformed)
            {
                // a bent or flared shape can leave its box; a sphere around the pivot holds it
                float flare = 1f - Math.Min(0f, Math.Min(c.taperX, c.taperZ));
                var ext = Abs(lmax - lmin) * 0.5f;
                var ctr = (lmax + lmin) * 0.5f;
                float rad = Length(new Vector3(ext.x * sc.x * flare, ext.y * sc.y, ext.z * sc.z * flare)) + Length(Mul(ctr, sc));
                var w0 = c.xf.position;
                wmin = Vector3.Min(wmin, w0 - new Vector3(rad, rad, rad));
                wmax = Vector3.Max(wmax, w0 + new Vector3(rad, rad, rad));
            }
            c.bmin = wmin; c.bmax = wmax;
            c.feature = Math.Max(1e-4f, WorldFeature(c, sc));
            if (c.deformed)
            {
                // the narrowed top can be much thinner than the shape's smallest size
                float top = Math.Min(sc.x * Math.Min(1f, 1f - c.taperX), sc.z * Math.Min(1f, 1f - c.taperZ));
                c.feature = Math.Max(1e-4f, Math.Min(c.feature, LocalFeature(c) * Math.Max(top, 0.03f * c.minScale)));
            }
            return c;
        }

        /// <summary>
        /// Outline of a lightning bolt in the unit square (x, y): a zigzag band from the top down to the tip.
        /// count = number of zigzags, angle = how far each one leans (degrees), width = band width, taper = how
        /// sharp the bottom tip gets.
        /// </summary>
        public static Vector2[] BoltOutline(int count, float angle, float width, float taper)
        {
            int n = Math.Max(1, Math.Min(count, 12));
            float seg = 1f / n;
            float lean = (float)Math.Tan(Clamp(angle, 0f, 80f) * Math.PI / 180.0) * seg;
            var pts = new Vector2[n + 1];
            for (int i = 0; i <= n; i++) pts[i] = new Vector2((i % 2 == 0 ? -0.5f : 0.5f) * lean, 0.5f - i * seg);
            var left = new List<Vector2>(); var right = new List<Vector2>();
            for (int i = 0; i <= n; i++)
            {
                var dIn = i > 0 ? Norm(pts[i] - pts[i - 1]) : Norm(pts[1] - pts[0]);
                var dOut = i < n ? Norm(pts[i + 1] - pts[i]) : dIn;
                var nIn = new Vector2(-dIn.y, dIn.x); var nOut = new Vector2(-dOut.y, dOut.x);
                var nrm = Norm(nIn + nOut);
                float cos = Math.Max(0.35f, nrm.x * nOut.x + nrm.y * nOut.y);
                float half = 0.5f * width * (1f - 0.94f * Clamp01(taper) * i / n); // a tiny flat tip meshes cleanly
                var off = nrm * (half / cos);
                left.Add(pts[i] + off);
                right.Add(pts[i] - off);
            }
            right.Reverse();
            left.AddRange(right);
            // fit into the unit square so the shape's size is what you see
            float maxX = 0f;
            foreach (var p in left) maxX = Math.Max(maxX, Math.Abs(p.x));
            if (maxX > 0.5f) for (int i = 0; i < left.Count; i++) left[i] = new Vector2(left[i].x * 0.5f / maxX, left[i].y);
            return left.ToArray();
        }

        static Vector2 Norm(Vector2 v)
        {
            float l = (float)Math.Sqrt(v.x * v.x + v.y * v.y);
            return l > 1e-8f ? new Vector2(v.x / l, v.y / l) : new Vector2(0f, -1f);
        }

        /// <summary>
        /// Rough thinnest width of an outline: the closest two points get, among pairs that lie far apart along
        /// the outline (so neighbours on the same edge don't count).
        /// </summary>
        static float OutlineFeature(Vector2[] poly)
        {
            if (poly == null || poly.Length < 3) return 1f;
            int n = poly.Length;
            var arc = new float[n + 1];
            for (int i = 0; i < n; i++)
            {
                var d = poly[(i + 1) % n] - poly[i];
                arc[i + 1] = arc[i] + (float)Math.Sqrt(d.x * d.x + d.y * d.y);
            }
            float total = arc[n], best = 1f;
            for (int i = 0; i < n; i++)
                for (int j = i + 1; j < n; j++)
                {
                    float along = arc[j] - arc[i];
                    along = Math.Min(along, total - along);
                    float dx = poly[i].x - poly[j].x, dy = poly[i].y - poly[j].y;
                    float across = (float)Math.Sqrt(dx * dx + dy * dy);
                    // only pairs where going round the outline is much longer than going straight across
                    if (along > 2.5f * across + 0.02f) best = Math.Min(best, across);
                }
            return best;
        }

        /// <summary>
        /// Thinnest part of a shape in world units. Extruded outlines (bolt, sketch, star) are thin across the
        /// outline and separately thin in depth; mixing those up asked for far more detail than needed.
        /// </summary>
        static float WorldFeature(Compiled c, Vector3 sc)
        {
            float lf = LocalFeature(c);
            switch (c.type)
            {
                case ShapeType.Bolt: return Math.Min(lf * Math.Min(sc.x, sc.y), sc.z);
                case ShapeType.Sketch: return Math.Min(OutlineFeature(c.poly), sc.y); // poly is in world units
                case ShapeType.Star: return Math.Min(lf * Math.Min(sc.x, sc.z), sc.y);
                default: return lf * c.minScale;
            }
        }

        /// <summary>Thinnest part of a shape in its own unit space.</summary>
        static float LocalFeature(Compiled c)
        {
            switch (c.type)
            {
                case ShapeType.Star:
                {
                    // width of a point near its tip; more points and a deeper taper make thinner points
                    float n = Math.Max(3, c.count);
                    return Math.Max(0.02f, 0.5f * (float)Math.Sin(Math.PI / n) * (1f - 0.85f * c.taper));
                }
                case ShapeType.Torus: case ShapeType.Arc: return 2f * Math.Min(c.thickness, 0.25f);
                case ShapeType.Tube: case ShapeType.Leaf: case ShapeType.Crescent: return Math.Max(0.02f, c.thickness);
                case ShapeType.Link: return 2f * Math.Min(c.thickness, 0.15f);
                case ShapeType.Bolt: return Math.Max(0.03f, c.thickness * (1f - 0.7f * c.taper));
                case ShapeType.Sketch: return 1f; // measured in world units, see WorldFeature
                case ShapeType.Bean: return 2f * Math.Min(c.thickness, 0.3f);
                case ShapeType.Spline:
                {
                    float r = float.MaxValue;
                    for (int i = 0; i < c.segRA.Length; i++) r = Math.Min(r, Math.Min(c.segRA[i], c.segRB[i]));
                    // the tip of a tapered spline is a point anyway; judge it by a radius a little way in
                    return Math.Max(2f * r, 0.03f);
                }
                default: return 1f;
            }
        }

        static void BuildSpline(ShapeNode s, Compiled c)
        {
            var pts = s.splinePoints;
            int n = pts.Count;
            var a = new List<Vector3>(); var b = new List<Vector3>();
            var ra = new List<float>(); var rb = new List<float>();
            if (n == 1)
            {
                a.Add(pts[0].position); b.Add(pts[0].position); ra.Add(pts[0].radius); rb.Add(pts[0].radius);
            }
            else
            {
                int sub = Math.Max(1, Math.Min(16, s.splineSubdivisions));
                Vector3 prevP = pts[0].position; float prevR = Math.Max(pts[0].radius, 0.001f);
                for (int i = 0; i < n - 1; i++)
                {
                    var p0 = pts[Math.Max(i - 1, 0)]; var p1 = pts[i]; var p2 = pts[i + 1]; var p3 = pts[Math.Min(i + 2, n - 1)];
                    for (int j = 1; j <= sub; j++)
                    {
                        float t = j / (float)sub;
                        var p = CatmullRom(p0.position, p1.position, p2.position, p3.position, t);
                        float r = Math.Max(0.001f, Lerp(p1.radius, p2.radius, t));
                        a.Add(prevP); b.Add(p); ra.Add(prevR); rb.Add(r);
                        prevP = p; prevR = r;
                    }
                }
            }
            c.segA = a.ToArray(); c.segB = b.ToArray(); c.segRA = ra.ToArray(); c.segRB = rb.ToArray();
        }

        static float Lerp(float a, float b, float t) => a + (b - a) * t;

        public static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        {
            float t2 = t * t, t3 = t2 * t;
            return 0.5f * ((2f * p1) + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
        }

        // ------------------------------------------------------------------ evaluation

        static float DistToBox(Vector3 p, Vector3 mn, Vector3 mx)
        {
            float dx = Math.Max(Math.Max(mn.x - p.x, p.x - mx.x), 0f);
            float dy = Math.Max(Math.Max(mn.y - p.y, p.y - mx.y), 0f);
            float dz = Math.Max(Math.Max(mn.z - p.z, p.z - mx.z), 0f);
            return Sqrt(dx * dx + dy * dy + dz * dz);
        }

        static bool InBox(Vector3 p, Vector3 mn, Vector3 mx) =>
            p.x >= mn.x && p.y >= mn.y && p.z >= mn.z && p.x <= mx.x && p.y <= mx.y && p.z <= mx.z;

        /// <summary>Applies the sculpt strokes (in reverse) and returns the warped query point and additive bump.</summary>
        Vector3 Warp(Vector3 p, out float bump)
        {
            bump = 0f;
            for (int i = _strokes.Length - 1; i >= 0; i--)
            {
                ref readonly var s = ref _strokes[i];
                if (!InBox(p, s.bmin, s.bmax)) continue;
                if (s.mode == SculptMode.Grab)
                {
                    float w = Falloff(Length(p - s.dest) / s.radius);
                    p -= s.offset * w;
                }
                else
                {
                    float w = Falloff(Length(p - s.center) / s.radius);
                    bump += (s.mode == SculptMode.Inflate ? -1f : 1f) * s.strength * w;
                }
            }
            return p;
        }

        /// <summary>Point in a deformed shape's unit space: undo the bend (in world units), then the top taper.</summary>
        static Vector3 DeformedLocal(Compiled c, Vector3 p)
        {
            var r = CritterMath.Rotate(CritterMath.Conjugate(c.xf.rotation), p - c.xf.position);
            if (c.bendK != 0f)
            {
                // turn the bend plane onto local XY, bending towards +X
                float x = r.x * c.bendCos + r.z * c.bendSin, z = -r.x * c.bendSin + r.z * c.bendCos, y = r.y;
                float k = c.bendK, sgn = 1f;
                if (k < 0f) { k = -k; x = -x; sgn = -1f; }
                float R = 1f / k;
                float vx = R - x;
                float phi = (float)Math.Atan2(y, vx);
                float rho = (float)Math.Sqrt(vx * vx + y * y);
                y = phi * R;
                x = (R - rho) * sgn;
                r = new Vector3(x * c.bendCos - z * c.bendSin, y, x * c.bendSin + z * c.bendCos);
            }
            var sc = c.xf.scale;
            var q = new Vector3(r.x / sc.x, r.y / sc.y, r.z / sc.z);
            if (c.taperX != 0f || c.taperZ != 0f)
            {
                // carried on a little past both ends, so there is no kink in the field right at a flat cap
                float t = Clamp(q.y + 0.5f, -0.35f, 1.35f);
                q.x /= Math.Max(0.03f, 1f - c.taperX * t);
                q.z /= Math.Max(0.03f, 1f - c.taperZ * t);
            }
            return q;
        }

        float ShapeDistanceRaw(Compiled c, Vector3 p)
        {
            var q = c.deformed ? DeformedLocal(c, p) : c.xf.InverseTransformPoint(p);
            float d;
            switch (c.type)
            {
                case ShapeType.Sphere: d = Sdf.Sphere(q, 0.5f); break;
                case ShapeType.Cube: d = Sdf.Box(q, new Vector3(0.5f, 0.5f, 0.5f), c.roundness); break;
                case ShapeType.Cylinder: d = Sdf.Cylinder(q, 0.5f, 0.5f, c.roundness); break;
                case ShapeType.Cone: d = Sdf.CappedCone(q, 0.5f, 0.5f, 0.5f * c.taper, c.roundness); break;
                case ShapeType.Capsule: d = Sdf.Capsule(q, new Vector3(0, -0.25f, 0), new Vector3(0, 0.25f, 0), 0.25f); break;
                case ShapeType.Torus: { float t = Math.Min(c.thickness, 0.25f); d = Sdf.Torus(q, 0.5f - t, t); break; }
                case ShapeType.Egg: d = Sdf.Egg(q, c.taper); break;
                case ShapeType.Pyramid: d = Sdf.Pyramid(q, 1f) - c.roundness * 0.2f; break;
                case ShapeType.Octahedron: d = Sdf.Octahedron(q, 0.5f); break;
                case ShapeType.HexPrism: d = Sdf.HexPrism(q, 0.433f, 0.5f); break;
                case ShapeType.TriPrism: d = Sdf.Extrude(Sdf.Triangle2D(q.x, q.z, 0.43f), q.y, 0.5f, Math.Min(c.roundness, 0.1f)); break;
                case ShapeType.Wedge: d = Sdf.Wedge(q, c.roundness); break;
                case ShapeType.Dome:
                    d = Math.Max(Length(q - new Vector3(0, -0.25f, 0)) - 0.5f, -(q.y + 0.25f));
                    break;
                case ShapeType.Tube:
                    {
                        float t = Math.Min(c.thickness, 0.45f);
                        float ring = Math.Abs(Length(q.x, q.z) - (0.5f - t * 0.5f)) - t * 0.5f;
                        d = Sdf.Extrude(ring, q.y, 0.5f, Math.Min(c.roundness, t * 0.45f));
                        break;
                    }
                case ShapeType.Arc: { float t = Math.Min(c.thickness, 0.25f); d = Sdf.CappedTorus(q, c.angle, 0.5f - t, t); break; }
                case ShapeType.Star:
                    d = Sdf.Extrude(Sdf.Star2D(q.x, q.z, 0.5f, c.count, 2f + c.taper * (c.count - 2)), q.y, 0.5f, Math.Min(c.roundness, 0.1f));
                    break;
                case ShapeType.Link: d = Sdf.Link(q, 0.15f, 0.2f, Math.Min(c.thickness, 0.15f)); break;
                case ShapeType.RoundCone:
                    {
                        float r1 = 0.3f, r2 = Math.Max(0.3f * c.taper, 0.005f);
                        d = Sdf.RoundCone(q, new Vector3(0, -0.5f + r1, 0), new Vector3(0, 0.5f - r2, 0), r1, r2);
                        break;
                    }
                case ShapeType.Bean: d = Sdf.Bean(q, c.angle, Math.Min(c.thickness, 0.3f)); break;
                case ShapeType.Crescent: d = Sdf.Crescent(q, c.thickness); break;
                case ShapeType.Teardrop: d = Sdf.Teardrop(q, c.taper * 0.3f); break;
                case ShapeType.Leaf:
                    d = Sdf.Extrude(Sdf.Vesica2D(q.x, q.z, 0.25f, 0.5f), q.y, Math.Max(c.thickness * 0.5f, 0.02f), Math.Min(c.roundness, c.thickness * 0.45f));
                    break;
                case ShapeType.Spline:
                    {
                        d = float.MaxValue;
                        var a = c.segA; var b = c.segB;
                        for (int i = 0; i < a.Length; i++)
                        {
                            float di = Sdf.RoundCone(q, a[i], b[i], c.segRA[i], c.segRB[i]);
                            if (di < d) d = di;
                        }
                        break;
                    }
                case ShapeType.ImportedMesh: d = c.volume.Sample(q); break;
                case ShapeType.Bolt:
                case ShapeType.Sketch:
                {
                    var sc = c.xf.scale;
                    var w = new Vector3(q.x * sc.x, q.y * sc.y, q.z * sc.z);
                    bool bolt = c.type == ShapeType.Bolt;
                    float depth = 0.5f * (bolt ? sc.z : sc.y);
                    float r = Math.Min(c.roundness * 2f * c.minScale, depth * 0.9f);
                    d = bolt ? Sdf.Extrude(Sdf.Polygon2D(w.x, w.y, c.poly), w.z, depth, r)
                             : Sdf.Extrude(Sdf.Polygon2D(w.x, w.z, c.poly), w.y, depth, r);
                    return c.deformed ? d * c.lip : d; // already in world units
                }
                default: d = Sdf.Sphere(q, 0.5f); break;
            }
            return c.deformed ? d * c.minScale * c.lip : d * c.minScale;
        }

        float ShapeDistance(int index, Vector3 p, float far)
        {
            var c = _shapes[index];
            float box = DistToBox(p, c.bmin, c.bmax);
            float d = box > far ? box : ShapeDistanceRaw(c, p);
            if (c.cutters != null)
            {
                foreach (var ci in c.cutters)
                {
                    var cut = _shapes[ci];
                    float cbox = DistToBox(p, cut.bmin, cut.bmax);
                    if (cbox > cut.k + 1e-4f) continue; // cutter has no influence here
                    d = SMax(d, -ShapeDistanceRaw(cut, p), cut.k);
                }
            }
            return d;
        }

        /// <summary>Signed distance of the whole creature body (negative = inside).</summary>
        public float Evaluate(Vector3 p) => Evaluate(p, out _);

        public float Evaluate(Vector3 p, out int dominantShapeId)
        {
            dominantShapeId = -1;
            if (_shapes.Length == 0) return 1e6f;
            var q = Warp(p, out float bump);
            float acc = float.MaxValue;
            float best = float.MaxValue;
            bool first = true;
            for (int i = 0; i < _shapes.Length; i++)
            {
                var c = _shapes[i];
                if (c.targets != null) continue; // targeted cutters were applied to their targets
                float far = c.k + 0.25f + (first ? 0f : Math.Max(0f, Math.Abs(acc)));
                float d = ShapeDistance(i, q, far);
                switch (c.blend)
                {
                    case BlendMode.SmoothUnion:
                        acc = first ? d : SMin(acc, d, c.k);
                        if (d < best) { best = d; dominantShapeId = c.id; }
                        break;
                    case BlendMode.HardUnion:
                        acc = first ? d : Math.Min(acc, d);
                        if (d < best) { best = d; dominantShapeId = c.id; }
                        break;
                    case BlendMode.Subtract:
                        if (!first) acc = SMax(acc, -d, c.k);
                        break;
                    case BlendMode.Intersect:
                        if (!first) acc = SMax(acc, d, c.k);
                        break;
                }
                if (c.blend == BlendMode.SmoothUnion || c.blend == BlendMode.HardUnion) first = false;
            }
            if (first) return 1e6f;
            return acc + bump;
        }

        /// <summary>
        /// Fills <paramref name="distances"/> (length ShapeCount) with each shape's own distance at p
        /// (after sculpt warps and targeted cuts). Non-additive shapes get +inf. Used for part ownership and skinning.
        /// </summary>
        public void EvaluatePerShape(Vector3 p, float[] distances)
        {
            var q = Warp(p, out float bump);
            for (int i = 0; i < _shapes.Length; i++)
            {
                if (!IsAdditiveAt(i)) { distances[i] = float.PositiveInfinity; continue; }
                distances[i] = ShapeDistance(i, q, 4f) + bump;
            }
        }

        public Vector3 Gradient(Vector3 p, float h)
        {
            float dx = Evaluate(new Vector3(p.x + h, p.y, p.z)) - Evaluate(new Vector3(p.x - h, p.y, p.z));
            float dy = Evaluate(new Vector3(p.x, p.y + h, p.z)) - Evaluate(new Vector3(p.x, p.y - h, p.z));
            float dz = Evaluate(new Vector3(p.x, p.y, p.z + h)) - Evaluate(new Vector3(p.x, p.y, p.z - h));
            return Normalize(new Vector3(dx, dy, dz));
        }
    }
}
