using System;
using System.Collections.Generic;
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
            public float[] segRA, segRB;
            public int[] targets;      // compiled indices this cutter applies to (null = global)
            public int[] cutters;      // compiled indices of targeted cutters applied to this shape
            public MeshVolume volume;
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
                taper = Clamp01(s.taper), angle = s.angle, count = Math.Max(3, s.count),
            };
            if (s.blend == BlendMode.HardUnion) c.k = 0f;
            var sc = Abs(s.scale);
            sc = new Vector3(Math.Max(sc.x, 1e-3f), Math.Max(sc.y, 1e-3f), Math.Max(sc.z, 1e-3f));
            c.xf.scale = sc;
            c.minScale = MinComp(sc);

            Vector3 lmin = new Vector3(-0.5f, -0.5f, -0.5f), lmax = new Vector3(0.5f, 0.5f, 0.5f);
            if (s.type == ShapeType.ImportedMesh)
            {
                c.volume = model.FindVolume(s.volumeId);
                if (c.volume == null || c.volume.data == null || c.volume.data.Length == 0) return null;
                c.volume.Values.GetHashCode(); // decode once on the main thread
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
            c.bmin = wmin; c.bmax = wmax;
            return c;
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

        float ShapeDistanceRaw(Compiled c, Vector3 p)
        {
            var q = c.xf.InverseTransformPoint(p);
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
                default: d = Sdf.Sphere(q, 0.5f); break;
            }
            return d * c.minScale;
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
