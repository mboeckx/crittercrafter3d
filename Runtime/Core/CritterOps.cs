using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace CritterCrafter
{
    /// <summary>
    /// Edits to a <see cref="CritterModel"/> shared by the Unity editor window and the standalone app:
    /// placing parts, copies and mirror copies, deleting, and the skeleton operations. Undo and selection
    /// belong to the caller; these only change the model (managed code only, so they are tested headlessly).
    /// </summary>
    public static class CritterOps
    {
        public static Vector3 MirrorX(Vector3 p) => new Vector3(-p.x, p.y, p.z);
        public static Vector3 MirrorEuler(Vector3 e) => new Vector3(e.x, -e.y, -e.z);

        /// <summary>Where a part goes when it is added without clicking on the creature.</summary>
        public static Vector3 DefaultSpawnPoint(ShapeNode selected, MeshData creature)
        {
            if (selected != null) return selected.position + new Vector3(0, 0.1f, 0);
            if (creature != null && creature.VertexCount > 0)
            {
                var b = creature.ComputeBounds();
                return b.center + new Vector3(0, b.extents.y, 0);
            }
            return new Vector3(0, 0.5f, 0);
        }

        // ------------------------------------------------------------------ parts

        public static ShapeNode PlaceShape(CritterModel m, ShapeLibrary.Entry entry, MeshHit? hit, Vector3 fallback, bool symmetry)
        {
            var s = entry.create(m);
            if (hit.HasValue)
            {
                var h = hit.Value;
                s.position = h.point;
                // the shape's local up follows the surface normal (splines grow outwards)
                var rot = CritterMath.FromTo(s.type == ShapeType.Spline ? DominantDirection(s) : Vector3.up, h.normal);
                s.rotation = CritterMath.ToEuler(rot);
                var parent = m.FindShape(h.partId);
                if (parent != null && s.color == new ShapeNode().color) s.color = parent.color;
                if (parent != null) s.boneId = parent.boneId;
            }
            else s.position = fallback;
            m.shapes.Add(s);
            if (symmetry && System.Math.Abs(s.position.x) > 0.02f)
            {
                if (!s.name.EndsWith(".L") && !s.name.EndsWith(".R")) s.name += s.position.x > 0 ? ".L" : ".R";
                var mc = SampleCritters.MirrorCopy(m, s);
                mc.name = s.name.Substring(0, s.name.Length - 2) + (s.name.EndsWith(".L") ? ".R" : ".L");
                MirrorBoneAssignment(m, s, mc);
            }
            return s;
        }

        public static void MirrorBoneAssignment(CritterModel m, ShapeNode s, ShapeNode mirror)
        {
            var b = m.FindBone(s.boneId);
            if (b != null && b.mirrorPartnerId >= 0) mirror.boneId = b.mirrorPartnerId;
        }

        static Vector3 DominantDirection(ShapeNode s)
        {
            if (s.splinePoints.Count < 2) return Vector3.up;
            var d = s.splinePoints[s.splinePoints.Count - 1].position - s.splinePoints[0].position;
            return d.sqrMagnitude > 1e-8f ? CritterMath.Normalize(d) : Vector3.up;
        }

        public static EyeNode PlaceEye(CritterModel m, EyeStyle style, MeshHit? hit, Vector3 fallback, bool symmetry)
        {
            var e = new EyeNode { id = m.NewId(), name = "Eye", style = style };
            if (style == EyeStyle.Bug) { e.irisColor = new Color(0.4f, 0.1f, 0.1f); e.pupilColor = new Color(0.05f, 0.02f, 0.02f); e.hasLid = false; }
            if (style == EyeStyle.Cartoon) e.hasLid = false;
            if (style == EyeStyle.Goat || style == EyeStyle.Slit) e.irisColor = new Color(0.85f, 0.65f, 0.1f);
            if (hit.HasValue)
            {
                var h = hit.Value;
                e.position = h.point - h.normal * e.size * 0.2f;
                e.rotation = CritterMath.ToEuler(CritterMath.LookRotation(h.normal, Vector3.up));
                var parent = m.FindShape(h.partId);
                if (parent != null) { e.lidColor = parent.color; e.boneId = parent.boneId; }
            }
            else e.position = fallback;
            m.eyes.Add(e);
            if (symmetry && System.Math.Abs(e.position.x) > 0.01f)
            {
                e.name = e.position.x > 0 ? "Eye.L" : "Eye.R";
                var c = e.Clone();
                c.id = m.NewId(); c.name = e.position.x > 0 ? "Eye.R" : "Eye.L";
                c.position = MirrorX(e.position); c.rotation = MirrorEuler(e.rotation);
                c.mirrorPartnerId = e.id; e.mirrorPartnerId = c.id;
                var b = m.FindBone(e.boneId);
                if (b != null && b.mirrorPartnerId >= 0) c.boneId = b.mirrorPartnerId;
                m.eyes.Add(c);
            }
            return e;
        }

        /// <summary>
        /// Copies parts (from a part prefab, or a saved set of parts) into the model around <paramref name="at"/>.
        /// Ids are renumbered; mirror pairs and cut targets inside the set are kept. Returns the new shape ids.
        /// </summary>
        public static List<int> InsertParts(CritterModel m, IList<ShapeNode> shapes, IList<EyeNode> eyes, IList<MeshVolume> volumes, Vector3 at, int boneId)
        {
            var remap = new Dictionary<int, int>();
            var volRemap = new Dictionary<int, int>();
            foreach (var v in volumes)
            {
                var c = v.Clone(); c.id = m.NewId(); volRemap[v.id] = c.id; m.volumes.Add(c);
            }
            foreach (var s in shapes) remap[s.id] = m.NewId();
            var added = new List<int>();
            foreach (var s in shapes)
            {
                var c = s.Clone();
                c.id = remap[s.id];
                c.position += at;
                c.mirrorPartnerId = remap.TryGetValue(s.mirrorPartnerId, out int mp) ? mp : -1;
                c.cutTargets = c.cutTargets.Where(remap.ContainsKey).Select(t => remap[t]).ToList();
                if (c.type == ShapeType.ImportedMesh && volRemap.TryGetValue(c.volumeId, out int nv)) c.volumeId = nv;
                if (boneId >= 0) c.boneId = boneId;
                m.shapes.Add(c);
                added.Add(c.id);
            }
            foreach (var e in eyes)
            {
                var c = e.Clone(); c.id = m.NewId(); c.position += at; c.mirrorPartnerId = -1; m.eyes.Add(c);
            }
            return added;
        }

        /// <summary>
        /// Copies the given parts out of the model, centred on their average position, ready to be saved as
        /// a part prefab and inserted again with <see cref="InsertParts"/>.
        /// </summary>
        public static void ExtractParts(CritterModel m, IEnumerable<int> shapeIds, EyeNode eye,
            List<ShapeNode> outShapes, List<EyeNode> outEyes, List<MeshVolume> outVolumes)
        {
            var shapes = shapeIds.Select(m.FindShape).Where(s => s != null).ToList();
            var pts = shapes.Select(s => s.position).ToList();
            if (eye != null) pts.Add(eye.position);
            var pivot = pts.Count > 0 ? pts.Aggregate(Vector3.zero, (a, b) => a + b) / pts.Count : Vector3.zero;
            var ids = new HashSet<int>(shapes.Select(s => s.id));
            foreach (var s in shapes)
            {
                var c = s.Clone();
                c.position -= pivot; c.boneId = -1;
                if (!ids.Contains(c.mirrorPartnerId)) c.mirrorPartnerId = -1;
                c.cutTargets = c.cutTargets.Where(ids.Contains).ToList();
                outShapes.Add(c);
                if (s.type == ShapeType.ImportedMesh)
                {
                    var v = m.FindVolume(s.volumeId);
                    if (v != null && !outVolumes.Any(o => o.id == v.id)) outVolumes.Add(v.Clone());
                }
            }
            if (eye != null) { var c = eye.Clone(); c.position -= pivot; c.boneId = -1; c.mirrorPartnerId = -1; outEyes.Add(c); }
        }

        public static EyeNode DuplicateEye(CritterModel m, EyeNode e)
        {
            var c = e.Clone(); c.id = m.NewId(); c.mirrorPartnerId = -1; c.position += new Vector3(0, 0.05f, 0);
            m.eyes.Add(c);
            return c;
        }

        public static List<int> DuplicateShapes(CritterModel m, IEnumerable<int> ids)
        {
            var added = new List<int>();
            foreach (var s in ids.Select(m.FindShape).Where(x => x != null).ToList())
            {
                var c = s.Clone(); c.id = m.NewId(); c.mirrorPartnerId = -1; c.name = s.name + " copy"; c.position += new Vector3(0, 0.05f, 0);
                m.shapes.Add(c); added.Add(c.id);
            }
            return added;
        }

        /// <summary>Adds a mirror copy of an eye that has none.</summary>
        public static EyeNode MirrorEye(CritterModel m, EyeNode e)
        {
            if (e.mirrorPartnerId >= 0 && m.FindEye(e.mirrorPartnerId) != null) return null;
            var c = e.Clone(); c.id = m.NewId(); c.position = MirrorX(e.position); c.rotation = MirrorEuler(e.rotation);
            c.name = e.name.EndsWith(".L") ? e.name.Substring(0, e.name.Length - 2) + ".R" : e.name + ".R";
            c.mirrorPartnerId = e.id; e.mirrorPartnerId = c.id;
            m.eyes.Add(c);
            return c;
        }

        /// <summary>Adds mirror copies of the shapes that have none.</summary>
        public static void MirrorShapes(CritterModel m, IEnumerable<int> ids)
        {
            foreach (var s in ids.Select(m.FindShape).Where(x => x != null && (x.mirrorPartnerId < 0 || m.FindShape(x.mirrorPartnerId) == null)).ToList())
                MirrorBoneAssignment(m, s, SampleCritters.MirrorCopy(m, s));
        }

        public static void DeleteEye(CritterModel m, EyeNode e)
        {
            m.eyes.Remove(e);
            var partner = m.FindEye(e.mirrorPartnerId); if (partner != null) partner.mirrorPartnerId = -1;
            int part = e.id + CritterModel.EyePartOffset;
            m.paint.dabs.RemoveAll(d => d.anchorPartId == part || d.filterPartId == part);
        }

        public static void DeleteShapes(CritterModel m, IEnumerable<int> ids)
        {
            foreach (var id in ids.ToList())
            {
                var s = m.FindShape(id);
                if (s == null) continue;
                m.shapes.Remove(s);
                var partner = m.FindShape(s.mirrorPartnerId); if (partner != null) partner.mirrorPartnerId = -1;
                foreach (var o in m.shapes) o.cutTargets.Remove(id);
                m.paint.dabs.RemoveAll(d => d.anchorPartId == id || d.filterPartId == id);
                if (s.type == ShapeType.ImportedMesh && !m.shapes.Any(o => o.volumeId == s.volumeId)) m.volumes.RemoveAll(v => v.id == s.volumeId);
            }
        }

        /// <summary>Moves a shape up or down the list (blending happens in list order).</summary>
        public static bool MoveShape(CritterModel m, ShapeNode s, int dir)
        {
            int i = m.shapes.IndexOf(s), j = i + dir;
            if (i < 0 || j < 0 || j >= m.shapes.Count) return false;
            m.shapes[i] = m.shapes[j]; m.shapes[j] = s;
            return true;
        }

        // ------------------------------------------------------------------ symmetry

        /// <summary>Copies a shape's transform and settings onto its mirror partner.</summary>
        public static void SyncMirror(CritterModel m, ShapeNode s)
        {
            if (s == null || s.mirrorPartnerId < 0) return;
            var o = m.FindShape(s.mirrorPartnerId);
            if (o == null) { s.mirrorPartnerId = -1; return; }
            CopyShape(s, o);
            o.position = MirrorX(s.position);
            o.rotation = MirrorEuler(s.rotation);
            for (int i = 0; i < o.splinePoints.Count; i++) o.splinePoints[i].position = MirrorX(s.splinePoints[i].position);
        }

        /// <summary>Copies shape settings, keeping the target's identity (id, name, partner, bone, cut targets).</summary>
        public static void CopyShape(ShapeNode from, ShapeNode to)
        {
            to.type = from.type; to.visible = from.visible; to.position = from.position; to.rotation = from.rotation; to.scale = from.scale;
            to.roundness = from.roundness; to.thickness = from.thickness; to.taper = from.taper; to.angle = from.angle; to.count = from.count;
            to.blend = from.blend; to.blendRadius = from.blendRadius; to.color = from.color; to.volumeId = from.volumeId;
            to.splineSubdivisions = from.splineSubdivisions;
            to.splinePoints = new List<SplinePoint>();
            foreach (var p in from.splinePoints) to.splinePoints.Add(new SplinePoint(p.position, p.radius));
        }

        public static void SyncMirror(CritterModel m, EyeNode e)
        {
            if (e == null || e.mirrorPartnerId < 0) return;
            var o = m.FindEye(e.mirrorPartnerId);
            if (o == null) { e.mirrorPartnerId = -1; return; }
            var c = e.Clone();
            c.id = o.id; c.mirrorPartnerId = o.mirrorPartnerId; c.boneId = o.boneId; c.name = o.name;
            c.position = MirrorX(e.position); c.rotation = MirrorEuler(e.rotation);
            m.eyes[m.eyes.IndexOf(o)] = c;
        }

        public static void SyncMirror(CritterModel m, BoneNode b)
        {
            if (b == null || b.mirrorPartnerId < 0) return;
            var o = m.FindBone(b.mirrorPartnerId);
            if (o == null) { b.mirrorPartnerId = -1; return; }
            o.position = MirrorX(b.position);
            o.joint = b.joint; o.hingeAxis = b.hingeAxis;
            o.minAngles = new Vector3(b.minAngles.x, -b.maxAngles.y, -b.maxAngles.z);
            o.maxAngles = new Vector3(b.maxAngles.x, -b.minAngles.y, -b.minAngles.z);
        }

        // ------------------------------------------------------------------ skeleton

        /// <summary>Bones in tree order with their depth (roots first, children below their parent).</summary>
        public static IEnumerable<(BoneNode bone, int depth)> BoneTree(CritterModel m)
        {
            var roots = m.bones.Where(b => b.parentId < 0 || m.FindBone(b.parentId) == null).ToList();
            var stack = new Stack<(BoneNode, int)>();
            for (int i = roots.Count - 1; i >= 0; i--) stack.Push((roots[i], 0));
            var seen = new HashSet<int>();
            while (stack.Count > 0)
            {
                var (b, d) = stack.Pop();
                if (!seen.Add(b.id)) continue;
                yield return (b, d);
                var kids = m.bones.Where(c => c.parentId == b.id).ToList();
                for (int i = kids.Count - 1; i >= 0; i--) stack.Push((kids[i], d + 1));
            }
        }

        public static HashSet<int> Descendants(CritterModel m, int id)
        {
            var set = new HashSet<int>();
            var q = new Queue<int>(); q.Enqueue(id);
            while (q.Count > 0)
            {
                int cur = q.Dequeue();
                foreach (var c in m.bones) if (c.parentId == cur && set.Add(c.id)) q.Enqueue(c.id);
            }
            return set;
        }

        /// <summary>Adds <paramref name="count"/> bones in a line from <paramref name="parent"/>; returns the last one.</summary>
        public static BoneNode AddBoneChain(CritterModel m, BoneNode parent, int count, float length, Vector3 direction)
        {
            parent = parent ?? m.EnsureRootBone();
            var dir = direction.sqrMagnitude > 1e-6f ? CritterMath.Normalize(direction) : Vector3.back;
            if (count == 1) dir = Vector3.up;
            var start = parent.position;
            BoneNode prev = parent;
            string baseName = count == 1 ? "Bone" : "Chain";
            for (int i = 1; i <= count; i++)
            {
                var b = new BoneNode { id = m.NewId(), name = $"{baseName}{m.bones.Count}", parentId = prev.id, position = start + dir * (length * i / count) };
                m.bones.Add(b);
                prev = b;
            }
            return prev;
        }

        /// <summary>Adds one bone per point of a spline shape (tail, tentacle...); returns the last one, or null.</summary>
        public static BoneNode FitChainToSpline(CritterModel m, BoneNode parent, ShapeNode spline)
        {
            if (spline == null || spline.type != ShapeType.Spline || spline.splinePoints.Count < 2) return null;
            parent = parent ?? m.EnsureRootBone();
            var x = new Xform(spline.position, spline.rotation, spline.scale);
            BoneNode prev = parent;
            for (int i = 0; i < spline.splinePoints.Count; i++)
            {
                var b = new BoneNode { id = m.NewId(), name = $"{spline.name}_{i}", parentId = prev.id, position = x.TransformPoint(spline.splinePoints[i].position) };
                m.bones.Add(b);
                prev = b;
            }
            return prev;
        }

        /// <summary>Adds a mirrored copy of a bone and everything below it, named .L / .R.</summary>
        public static bool MirrorBoneBranch(CritterModel m, BoneNode b)
        {
            if (b == null || b.parentId < 0) return false;
            var map = new Dictionary<int, int>();
            var branch = new List<int> { b.id };
            branch.AddRange(Descendants(m, b.id));
            foreach (var id in branch) map[id] = m.NewId();
            foreach (var id in branch)
            {
                var src = m.FindBone(id);
                var c = src.Clone();
                c.id = map[id];
                c.name = src.name.EndsWith(".L") ? src.name.Substring(0, src.name.Length - 2) + ".R" :
                         src.name.EndsWith(".R") ? src.name.Substring(0, src.name.Length - 2) + ".L" : src.name + ".R";
                if (!src.name.EndsWith(".L") && !src.name.EndsWith(".R")) src.name += ".L";
                c.parentId = map.TryGetValue(src.parentId, out int np) ? np : src.parentId;
                c.position = MirrorX(src.position);
                c.minAngles = new Vector3(src.minAngles.x, -src.maxAngles.y, -src.maxAngles.z);
                c.maxAngles = new Vector3(src.maxAngles.x, -src.minAngles.y, -src.minAngles.z);
                c.mirrorPartnerId = src.id; src.mirrorPartnerId = c.id;
                m.bones.Add(c);
            }
            // mirrored parts follow mirrored bones
            foreach (var s in m.shapes)
                if (s.boneId >= 0 && map.TryGetValue(s.boneId, out int nb))
                {
                    var partner = m.FindShape(s.mirrorPartnerId);
                    if (partner != null && partner.boneId < 0) partner.boneId = nb;
                }
            return true;
        }

        /// <summary>Removes a bone; its children move up to its parent and its parts become automatic.</summary>
        public static void DeleteBone(CritterModel m, BoneNode b)
        {
            foreach (var c in m.bones) if (c.parentId == b.id) c.parentId = b.parentId;
            foreach (var s in m.shapes) if (s.boneId == b.id) s.boneId = -1;
            foreach (var e in m.eyes) if (e.boneId == b.id) e.boneId = -1;
            var partner = m.FindBone(b.mirrorPartnerId); if (partner != null) partner.mirrorPartnerId = -1;
            foreach (var clip in m.clips) foreach (var k in clip.keys) k.poses.RemoveAll(p => p.boneId == b.id);
            m.bones.Remove(b);
        }
    }

    /// <summary>
    /// Random blink timing for previews (the exported CritterBlinker component does the same in a game):
    /// all eyes together, or each eye on its own timer. Returns 0 (open) to 1 (closed).
    /// </summary>
    public sealed class BlinkClock
    {
        readonly Dictionary<int, (double next, double start)> _timers = new Dictionary<int, (double, double)>();
        double _sharedNext, _sharedStart = -10;
        readonly System.Random _rng = new System.Random();

        double Range(float a, float b) => a + _rng.NextDouble() * System.Math.Max(0f, b - a);

        /// <summary>Call once per frame before <see cref="Amount"/>.</summary>
        public void Tick(BlinkSettings s, double now)
        {
            if (s.synchronized && now >= _sharedNext)
            {
                _sharedStart = now;
                _sharedNext = now + s.duration + Range(s.minInterval, System.Math.Max(s.minInterval, s.maxInterval));
            }
        }

        public float Amount(BlinkSettings s, int eyeId, double now)
        {
            if (!s.enabled) return 0f;
            double start = _sharedStart;
            if (!s.synchronized)
            {
                if (!_timers.TryGetValue(eyeId, out var t))
                    _timers[eyeId] = t = (now + Range(s.minInterval, s.maxInterval), -10);
                if (now >= t.next) _timers[eyeId] = t = (now + s.duration + Range(s.minInterval, System.Math.Max(s.minInterval, s.maxInterval)), now);
                start = t.start;
            }
            double x = (now - start) / System.Math.Max(0.02f, s.duration);
            return x >= 0 && x <= 1 ? (float)System.Math.Sin(x * System.Math.PI) : 0f;
        }
    }
}
