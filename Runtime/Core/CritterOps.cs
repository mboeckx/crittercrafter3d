using System;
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

        /// <param name="sizeFrom">Optional: a shape of the same kind whose size and shape settings the new one takes (see <see cref="CopyDimensions"/>).</param>
        public static ShapeNode PlaceShape(CritterModel m, ShapeLibrary.Entry entry, MeshHit? hit, Vector3 fallback, bool symmetry, ShapeNode sizeFrom = null)
        {
            var s = entry.create(m);
            CopyDimensions(sizeFrom, s);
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
            AddShape(m, s, symmetry);
            return s;
        }

        /// <summary>
        /// Gives <paramref name="to"/> the size of <paramref name="from"/>: scale, the shape settings (roundness,
        /// thickness, taper, angle, points, bend, top taper, detail) and a spline's points. Nothing happens when
        /// either is null or they are different kinds of shape. Position, turn, colour and blend stay.
        /// </summary>
        public static void CopyDimensions(ShapeNode from, ShapeNode to)
        {
            if (from == null || to == null || from.type != to.type) return;
            to.scale = from.scale;
            to.roundness = from.roundness; to.thickness = from.thickness; to.taper = from.taper;
            to.angle = from.angle; to.count = from.count;
            to.bend = from.bend; to.bendDirection = from.bendDirection; to.topTaper = from.topTaper;
            to.blendRadius = from.blendRadius;
            to.simplify = from.simplify;
            if (from.type == ShapeType.Spline && from.splinePoints.Count >= 2)
            {
                to.splinePoints = new List<SplinePoint>();
                foreach (var sp in from.splinePoints) to.splinePoints.Add(new SplinePoint(sp.position, sp.radius));
                to.splineSubdivisions = from.splineSubdivisions;
            }
        }

        /// <summary>
        /// Places copies of existing parts where the creature was clicked. The first shape is the anchor: it
        /// lands on the hit point, turned so that its up (the way it grows out of the body) follows the surface
        /// there, and the other shapes keep their place and turn around it. Without a hit the copies go to
        /// <paramref name="fallback"/> unturned. With symmetry, a copy off the middle gets a mirror partner, and
        /// only one shape of each selected mirror pair is copied. Returns the new shape ids (not the mirrors).
        /// </summary>
        public static List<int> PlaceCopies(CritterModel m, IEnumerable<int> shapeIds, MeshHit? hit, Vector3 fallback, bool symmetry)
        {
            var src = new List<ShapeNode>();
            foreach (var s in shapeIds.Select(m.FindShape).Where(x => x != null))
            {
                if (src.Contains(s)) continue;
                if (symmetry && src.Any(o => o.id == s.mirrorPartnerId)) continue;
                src.Add(s);
            }
            var added = new List<int>();
            if (src.Count == 0) return added;

            var anchor = src[0];
            var pivot = anchor.position;
            var turn = Quaternion.identity;
            var to = fallback;
            ShapeNode parent = null;
            if (hit.HasValue)
            {
                var h = hit.Value;
                var localUp = anchor.type == ShapeType.Spline ? DominantDirection(anchor) : Vector3.up;
                var up = CritterMath.Rotate(CritterMath.Euler(anchor.rotation), localUp);
                turn = CritterMath.FromTo(up, h.normal);
                to = h.point;
                parent = m.FindShape(h.partId);
            }

            var remap = new Dictionary<int, int>();
            foreach (var s in src) remap[s.id] = m.NewId();
            foreach (var s in src)
            {
                var c = s.Clone();
                c.id = remap[s.id];
                c.name = BaseName(s.name) + " copy";
                c.position = to + CritterMath.Rotate(turn, s.position - pivot);
                c.rotation = CritterMath.ToEuler(CritterMath.Mul(turn, CritterMath.Euler(s.rotation)));
                c.mirrorPartnerId = -1;
                c.cutTargets = c.cutTargets.Select(t => remap.TryGetValue(t, out int nt) ? nt : t).ToList();
                if (parent != null && !src.Contains(parent)) c.boneId = parent.boneId;
                AddShape(m, c, symmetry);
                added.Add(c.id);
            }
            return added;
        }

        /// <summary>A copy of an eye placed where the creature was clicked, facing out of the surface (mirrored with symmetry).</summary>
        public static EyeNode PlaceEyeCopy(CritterModel m, EyeNode src, MeshHit? hit, Vector3 fallback, bool symmetry)
        {
            var e = src.Clone();
            e.id = m.NewId(); e.mirrorPartnerId = -1; e.name = BaseName(src.name);
            if (hit.HasValue)
            {
                var h = hit.Value;
                var fwd = CritterMath.Rotate(CritterMath.Euler(src.rotation), Vector3.forward);
                e.rotation = CritterMath.ToEuler(CritterMath.Mul(CritterMath.FromTo(fwd, h.normal), CritterMath.Euler(src.rotation)));
                e.position = h.point - h.normal * e.size * 0.2f;
                var parent = m.FindShape(h.partId);
                if (parent != null) e.boneId = parent.boneId;
            }
            else e.position = fallback;
            AddEye(m, e, symmetry);
            return e;
        }

        /// <summary>
        /// The name for the mirrored partner of a part renamed to <paramref name="name"/>: the side swapped
        /// (.L/.R, _L/_R, Left/Right), or, when the new name has no side, the new name with the side the partner
        /// had (renaming Arm.L to Wing gives its partner Arm.R the name Wing.R), or else the same name.
        /// </summary>
        public static string MirroredName(string name, string partnerOld)
        {
            name = (name ?? "").Trim();
            if (name.Length == 0) return partnerOld ?? "";
            foreach (var (a, b) in new[] { (".L", ".R"), ("_L", "_R"), (".l", ".r"), ("_l", "_r") })
            {
                if (name.EndsWith(a, StringComparison.Ordinal)) return name.Substring(0, name.Length - a.Length) + b;
                if (name.EndsWith(b, StringComparison.Ordinal)) return name.Substring(0, name.Length - b.Length) + a;
            }
            var words = System.Text.RegularExpressions.Regex.Replace(name, @"(?i)\b(left|right)\b", mt =>
            {
                string w = mt.Value, swap = w.Equals("left", StringComparison.OrdinalIgnoreCase) ? "right" : "left";
                if (w.ToUpperInvariant() == w) return swap.ToUpperInvariant();
                if (char.IsUpper(w[0])) return char.ToUpperInvariant(swap[0]) + swap.Substring(1);
                return swap;
            });
            if (words != name) return words;
            string side = SideSuffix(partnerOld);
            return side != null ? name + side : name;
        }

        static string SideSuffix(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            foreach (var sfx in new[] { ".L", ".R", "_L", "_R", ".l", ".r", "_l", "_r" })
                if (name.EndsWith(sfx, StringComparison.Ordinal)) return sfx;
            return null;
        }

        static string BaseName(string name) =>
            name.EndsWith(".L") || name.EndsWith(".R") ? name.Substring(0, name.Length - 2) : name;

        /// <summary>Adds a new shape to the model, plus a mirrored partner when symmetry is on and it is off the middle.</summary>
        public static void AddShape(CritterModel m, ShapeNode s, bool symmetry)
        {
            m.shapes.Add(s);
            if (symmetry && System.Math.Abs(s.position.x) > 0.02f)
            {
                if (!s.name.EndsWith(".L") && !s.name.EndsWith(".R")) s.name += s.position.x > 0 ? ".L" : ".R";
                var mc = SampleCritters.MirrorCopy(m, s);
                mc.name = s.name.Substring(0, s.name.Length - 2) + (s.name.EndsWith(".L") ? ".R" : ".L");
                MirrorBoneAssignment(m, s, mc);
            }
        }

        /// <summary>
        /// A sketch shape from an outline drawn in 2D (seen from above, +y in the drawing is the front), pulled
        /// up to height. size is the drawing's width and depth in world units. Returns null for a bad outline.
        /// </summary>
        public static ShapeNode SketchFromDrawing(CritterModel m, IList<Vector2> drawn, float unitsPerPoint, float height)
        {
            var outline = OutlineFromDrawing(drawn, out var size);
            if (outline == null) return null;
            var s = ShapeLibrary.NewShape(m, ShapeType.Sketch, "Sketch");
            s.outline = outline;
            s.scale = new Vector3(Math.Max(0.02f, size.x * unitsPerPoint), Math.Max(0.01f, height), Math.Max(0.02f, size.y * unitsPerPoint));
            s.roundness = 0.03f;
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

        /// <summary>Lid and colour settings that make a style read as intended when an eye is placed.</summary>
        public static void ApplyEyeStyleDefaults(EyeNode e)
        {
            switch (e.style)
            {
                case EyeStyle.Serious: e.hasLid = true; e.lidOpenAngle = 12f; e.lidTilt = 6f; e.irisSize = 0.5f; e.pupilSize = 0.45f; break;
                case EyeStyle.Angry: e.hasLid = true; e.lidOpenAngle = 18f; e.lidTilt = 28f; e.irisSize = 0.45f; e.pupilSize = 0.4f; e.irisColor = new Color(0.75f, 0.25f, 0.12f); break;
                case EyeStyle.Anime: e.hasLid = false; e.irisSize = 0.8f; e.pupilSize = 0.42f; e.irisColor = new Color(0.25f, 0.45f, 0.85f); break;
                case EyeStyle.AnimeStar: e.hasLid = false; e.irisSize = 0.8f; e.pupilSize = 0.4f; e.irisColor = new Color(0.75f, 0.3f, 0.65f); break;
            }
        }

        public static EyeNode PlaceEye(CritterModel m, EyeStyle style, MeshHit? hit, Vector3 fallback, bool symmetry)
        {
            var e = new EyeNode { id = m.NewId(), name = "Eye", style = style };
            if (style == EyeStyle.Bug) { e.irisColor = new Color(0.4f, 0.1f, 0.1f); e.pupilColor = new Color(0.05f, 0.02f, 0.02f); e.hasLid = false; }
            if (style == EyeStyle.Cartoon) e.hasLid = false;
            if (style == EyeStyle.Goat || style == EyeStyle.Slit) e.irisColor = new Color(0.85f, 0.65f, 0.1f);
            ApplyEyeStyleDefaults(e);
            if (hit.HasValue)
            {
                var h = hit.Value;
                e.position = h.point - h.normal * e.size * 0.2f;
                e.rotation = CritterMath.ToEuler(CritterMath.LookRotation(h.normal, Vector3.up));
                var parent = m.FindShape(h.partId);
                if (parent != null) { e.lidColor = parent.color; e.boneId = parent.boneId; }
            }
            else e.position = fallback;
            AddEye(m, e, symmetry);
            return e;
        }

        /// <summary>Adds an eye, plus a mirrored partner when symmetry is on and it is off the middle.</summary>
        public static void AddEye(CritterModel m, EyeNode e, bool symmetry)
        {
            m.eyes.Add(e);
            if (symmetry && System.Math.Abs(e.position.x) > 0.01f)
            {
                string bn = BaseName(e.name);
                e.name = bn + (e.position.x > 0 ? ".L" : ".R");
                var c = e.Clone();
                c.id = m.NewId(); c.name = bn + (e.position.x > 0 ? ".R" : ".L");
                c.position = MirrorX(e.position); c.rotation = MirrorEuler(e.rotation);
                c.mirrorPartnerId = e.id; e.mirrorPartnerId = c.id;
                var b = m.FindBone(e.boneId);
                if (b != null && b.mirrorPartnerId >= 0) c.boneId = b.mirrorPartnerId;
                m.eyes.Add(c);
            }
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
                c.lockedBones.RemoveAll(b => m.FindBone(b) == null);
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
                c.position -= pivot; c.boneId = -1; c.lockedBones.Clear();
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

        // ------------------------------------------------------------------ mouths

        /// <summary>A mouth on the surface (or at fallback), facing out of it, with its four bones.</summary>
        public static MouthNode PlaceMouth(CritterModel m, MouthStyle style, MeshHit? hit, Vector3 fallback)
        {
            if (m.mouths == null) m.mouths = new List<MouthNode>();
            var mo = new MouthNode { id = m.NewId(), style = style, name = m.mouths.Count == 0 ? "Mouth" : "Mouth" + (m.mouths.Count + 1) };
            MouthMesher.ApplyStyleDefaults(mo);
            if (hit.HasValue)
            {
                var h = hit.Value;
                mo.position = h.point;
                // keep the mouth level: its width runs sideways even on a slanted face
                mo.rotation = CritterMath.ToEuler(CritterMath.LookRotation(h.normal, Vector3.up));
                var parent = m.FindShape(h.partId);
                if (parent != null) mo.boneId = parent.boneId;
            }
            else mo.position = fallback;
            m.mouths.Add(mo);
            SyncMouthBones(m, mo);
            return mo;
        }

        /// <summary>
        /// Makes sure a mouth's four bones exist and sit where the mouth is (call after moving or reshaping it).
        /// They hang off the mouth's bone, or the nearest bone.
        /// </summary>
        public static void SyncMouthBones(CritterModel m, MouthNode mo)
        {
            var root = m.EnsureRootBone();
            var parent = m.FindBone(mo.boneId);
            if (parent == null || IsMouthBone(m, parent.id))
            {
                parent = root; float bd = float.MaxValue;
                foreach (var b in m.bones)
                {
                    if (IsMouthBone(m, b.id)) continue;
                    float d = CritterMath.Length(b.position - mo.position);
                    if (d < bd) { bd = d; parent = b; }
                }
            }
            var pos = MouthMesher.BonePositions(mo);
            string sfx = mo.name == "Mouth" ? "" : mo.name.Substring(Math.Min(5, mo.name.Length));
            string[] names = { "Mouth" + sfx + ".Upper", "Mouth" + sfx + ".Lower", "Mouth" + sfx + ".Corner.L", "Mouth" + sfx + ".Corner.R" };
            int[] ids = { mo.upperBoneId, mo.lowerBoneId, mo.cornerLBoneId, mo.cornerRBoneId };
            for (int i = 0; i < 4; i++)
            {
                var b = m.FindBone(ids[i]);
                if (b == null)
                {
                    b = new BoneNode { id = m.NewId(), name = names[i], minAngles = Vector3.zero, maxAngles = Vector3.zero };
                    m.bones.Add(b);
                    ids[i] = b.id;
                }
                b.parentId = parent.id;
                b.position = pos[i];
            }
            mo.upperBoneId = ids[0]; mo.lowerBoneId = ids[1]; mo.cornerLBoneId = ids[2]; mo.cornerRBoneId = ids[3];
        }

        public static void SyncAllMouths(CritterModel m)
        {
            if (m.mouths == null) return;
            foreach (var mo in m.mouths) SyncMouthBones(m, mo);
        }

        /// <summary>True for the generated bones of a mouth (they are posed with the mouth controls, not by hand).</summary>
        public static bool IsMouthBone(CritterModel m, int boneId)
        {
            if (m.mouths == null || boneId < 0) return false;
            foreach (var mo in m.mouths)
                if (mo.upperBoneId == boneId || mo.lowerBoneId == boneId || mo.cornerLBoneId == boneId || mo.cornerRBoneId == boneId) return true;
            return false;
        }

        public static void DeleteMouth(CritterModel m, MouthNode mo)
        {
            m.mouths.Remove(mo);
            foreach (var id in new[] { mo.upperBoneId, mo.lowerBoneId, mo.cornerLBoneId, mo.cornerRBoneId })
            {
                var b = m.FindBone(id);
                if (b != null) m.bones.Remove(b);
                foreach (var clip in m.clips) foreach (var k in clip.keys) k.poses.RemoveAll(p => p.boneId == id);
            }
            int part = mo.id + CritterModel.MouthPartOffset;
            m.paint.dabs.RemoveAll(d => d.anchorPartId == part || d.filterPartId == part);
        }

        /// <summary>The mouth shape a pose (bone id → pose) shows.</summary>
        public static MouthMesher.Shape GetMouthShape(MouthNode mo, Func<int, BonePose> pose)
        {
            Vector3 O(int id) { var p = pose(id); return p != null ? p.offset : Vector3.zero; }
            return MouthMesher.ShapeOf(mo, O(mo.upperBoneId), O(mo.lowerBoneId), O(mo.cornerLBoneId), O(mo.cornerRBoneId));
        }

        /// <summary>Writes a mouth shape into a pose (bone offsets of the mouth's four bones).</summary>
        public static void SetMouthShape(MouthNode mo, MouthMesher.Shape shape, Func<int, BonePose> pose)
        {
            var off = MouthMesher.PoseFor(mo, shape);
            int[] ids = { mo.upperBoneId, mo.lowerBoneId, mo.cornerLBoneId, mo.cornerRBoneId };
            for (int i = 0; i < 4; i++)
            {
                var p = pose(ids[i]);
                if (p == null) continue;
                p.offset = off[i]; p.rotation = Vector3.zero; p.scale = Vector3.one;
            }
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
            o.bendDirection = MirrorBendDirection(s.bendDirection);
            for (int i = 0; i < o.splinePoints.Count; i++) o.splinePoints[i].position = MirrorX(s.splinePoints[i].position);
            // the partner's local X is flipped, so its outline is too (and runs the other way round)
            if (s.outline != null) o.outline = s.outline.Select(v => new Vector2(-v.x, v.y)).Reverse().ToList();
        }

        /// <summary>A mirrored shape's local X axis is flipped, so its bend has to point the other way along X.</summary>
        public static float MirrorBendDirection(float deg) => CritterMath.Wrap180(180f - deg);

        /// <summary>Copies shape settings, keeping the target's identity (id, name, partner, bone, cut targets).</summary>
        public static void CopyShape(ShapeNode from, ShapeNode to)
        {
            to.type = from.type; to.visible = from.visible; to.position = from.position; to.rotation = from.rotation; to.scale = from.scale;
            to.roundness = from.roundness; to.thickness = from.thickness; to.taper = from.taper; to.angle = from.angle; to.count = from.count;
            to.blend = from.blend; to.blendRadius = from.blendRadius; to.color = from.color; to.volumeId = from.volumeId;
            to.splineSubdivisions = from.splineSubdivisions;
            to.outline = from.outline != null ? new List<Vector2>(from.outline) : new List<Vector2>();
            to.bend = from.bend; to.bendDirection = from.bendDirection; to.topTaper = from.topTaper; to.role = from.role;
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

        // ------------------------------------------------------------------ drawn strokes

        /// <summary>Points spaced evenly along a drawn stroke (the first and last points are kept).</summary>
        public static List<Vector3> Resample(IList<Vector3> pts, int count)
        {
            var result = new List<Vector3>();
            if (pts == null || pts.Count == 0) return result;
            count = Math.Max(2, count);
            var arc = new float[pts.Count];
            for (int i = 1; i < pts.Count; i++) arc[i] = arc[i - 1] + CritterMath.Length(pts[i] - pts[i - 1]);
            float total = arc[pts.Count - 1];
            if (total < 1e-6f) { result.Add(pts[0]); return result; }
            int seg = 1;
            for (int k = 0; k < count; k++)
            {
                float at = total * k / (count - 1);
                while (seg < pts.Count - 1 && arc[seg] < at) seg++;
                float len = Math.Max(arc[seg] - arc[seg - 1], 1e-9f);
                float t = CritterMath.Clamp01((at - arc[seg - 1]) / len);
                result.Add(pts[seg - 1] + (pts[seg] - pts[seg - 1]) * t);
            }
            return result;
        }

        public static float StrokeLength(IList<Vector3> pts)
        {
            float l = 0f;
            for (int i = 1; i < pts.Count; i++) l += CritterMath.Length(pts[i] - pts[i - 1]);
            return l;
        }

        /// <summary>
        /// A spline shape following a stroke drawn in the air (world points). thickness is the radius in the
        /// middle; tipTaper 0..1 thins both ends (1 = pointed). Returns null if the stroke is too short.
        /// </summary>
        public static ShapeNode SplineFromStroke(CritterModel m, IList<Vector3> worldPts, float thickness, float tipTaper, int maxPoints = 16)
        {
            float len = StrokeLength(worldPts);
            if (worldPts.Count < 2 || len < thickness * 0.5f) return null;
            int n = Math.Max(2, Math.Min(maxPoints, (int)Math.Ceiling(len / Math.Max(thickness * 1.2f, 1e-3f)) + 1));
            var pts = Resample(worldPts, n);
            var center = Vector3.zero;
            foreach (var p in pts) center += p;
            center /= pts.Count;
            var s = ShapeLibrary.NewShape(m, ShapeType.Spline, "Drawn");
            s.position = center; s.rotation = Vector3.zero; s.scale = Vector3.one;
            s.splinePoints.Clear();
            for (int i = 0; i < pts.Count; i++)
            {
                float u = pts.Count > 1 ? (float)i / (pts.Count - 1) : 0f;
                float edge = Math.Min(u, 1f - u) * 2f;                    // 0 at the ends, 1 in the middle
                float r = thickness * (1f - CritterMath.Clamp01(tipTaper) * (1f - (float)Math.Sqrt(edge)) * 0.9f);
                s.splinePoints.Add(new SplinePoint(pts[i] - center, Math.Max(r, 0.002f)));
            }
            s.splineSubdivisions = 4;
            return s;
        }

        /// <summary>
        /// Cleans up a drawn closed outline for a sketch shape: evenly spaced, lightly smoothed, centred and
        /// fitted into the -0.5..0.5 square. size gets the drawing's width and depth (in the units drawn).
        /// Returns null if it is too small or too thin to be a shape.
        /// </summary>
        public static List<Vector2> OutlineFromDrawing(IList<Vector2> drawn, out Vector2 size, int points = 64)
        {
            size = Vector2.zero;
            if (drawn == null || drawn.Count < 3) return null;
            var closed = drawn.Select(v => new Vector3(v.x, v.y, 0f)).ToList();
            closed.Add(closed[0]);
            var even = Resample(closed, points + 1);
            even.RemoveAt(even.Count - 1);
            // one round of neighbour averaging takes out the hand wobble
            var smooth = new List<Vector2>();
            for (int i = 0; i < even.Count; i++)
            {
                var a = even[(i + even.Count - 1) % even.Count]; var b = even[i]; var c = even[(i + 1) % even.Count];
                var p = (a + b * 2f + c) * 0.25f;
                smooth.Add(new Vector2(p.x, p.y));
            }
            Vector2 min = smooth[0], max = smooth[0];
            foreach (var p in smooth) { min = Vector2.Min(min, p); max = Vector2.Max(max, p); }
            var sz = max - min;
            size = sz;
            if (sz.x < 1e-4f || sz.y < 1e-4f) return null;
            var mid = (min + max) * 0.5f;
            return smooth.Select(p => new Vector2((p.x - mid.x) / sz.x, (p.y - mid.y) / sz.y)).ToList();
        }

        /// <summary>
        /// Bones along a stroke (world points): count bones spaced evenly from the start to the end, each the
        /// child of the one before, hanging off parent (the root if null). Returns the new bones in order.
        /// </summary>
        public static List<BoneNode> BonesFromStroke(CritterModel m, BoneNode parent, IList<Vector3> worldPts, int count, string baseName = "Bone")
        {
            var added = new List<BoneNode>();
            if (worldPts == null || worldPts.Count < 2 || count < 1) return added;
            parent = parent ?? m.EnsureRootBone();
            var pts = Resample(worldPts, count + 1);
            // the first point is where the chain starts: a new bone there unless the parent already sits on it
            int start = CritterMath.Length(pts[0] - parent.position) < 1e-3f ? 1 : 0;
            BoneNode prev = parent;
            for (int i = start; i < pts.Count; i++)
            {
                var b = new BoneNode { id = m.NewId(), name = $"{baseName}{m.bones.Count}", parentId = prev.id, position = pts[i] };
                m.bones.Add(b);
                added.Add(b);
                prev = b;
            }
            return added;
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
        /// <summary>
        /// Where every bone sits in creature space once the pose is applied (rotations and offsets; squash and
        /// stretch is left out). Bones without a pose stay at rest relative to their parent.
        /// </summary>
        public static Dictionary<int, Vector3> PosedBonePositions(CritterModel m, IReadOnlyDictionary<int, BonePose> pose)
        {
            var pos = new Dictionary<int, Vector3>();
            var rot = new Dictionary<int, Quaternion>();
            foreach (var (b, _) in BoneTree(m)) // parents come before their children
            {
                var parent = m.FindBone(b.parentId);
                pose.TryGetValue(b.id, out var p);
                var local = CritterMath.Euler(p != null ? p.rotation : Vector3.zero);
                var offset = p != null ? p.offset : Vector3.zero;
                if (parent == null || !pos.ContainsKey(parent.id)) { pos[b.id] = b.position + offset; rot[b.id] = local; continue; }
                var pr = rot[parent.id];
                pos[b.id] = pos[parent.id] + CritterMath.Rotate(pr, b.position - parent.position + offset);
                rot[b.id] = CritterMath.Mul(pr, local);
            }
            foreach (var b in m.bones) if (!pos.ContainsKey(b.id)) pos[b.id] = b.position;
            return pos;
        }

        /// <summary>
        /// The visible parts whose middle falls inside a screen rectangle. toScreen gives the screen point
        /// (x, y) and depth (z, positive in front of the camera) of a point in creature space.
        /// </summary>
        public static List<int> ShapesInRect(CritterModel m, Func<Vector3, Vector3> toScreen, Rect rect)
        {
            var ids = new List<int>();
            foreach (var s in m.shapes)
            {
                if (!s.visible) continue;
                var g = toScreen(AutoRig.PartBounds(s).center);
                if (g.z > 0f && rect.Contains(new Vector2(g.x, g.y))) ids.Add(s.id);
            }
            return ids;
        }

        /// <summary>True if turning this bone may not move the part (the bone or one above it in the chain is locked for it).</summary>
        public static bool IsLockedFrom(CritterModel m, ShapeNode s, int boneId)
        {
            if (s?.lockedBones == null || s.lockedBones.Count == 0) return false;
            for (int guard = 0; boneId >= 0 && guard < 1000; guard++)
            {
                if (s.lockedBones.Contains(boneId)) return true;
                var b = m.FindBone(boneId);
                if (b == null) break;
                boneId = b.parentId;
            }
            return false;
        }

        /// <summary>
        /// Locks or unlocks a part from a bone, and does the same for the mirror images when asked. A part stuck
        /// rigidly to a locked bone (or one below it) is unstuck, since it could not follow that bone any more.
        /// </summary>
        public static void SetLocked(CritterModel m, ShapeNode s, BoneNode bone, bool locked, bool symmetry)
        {
            void Apply(ShapeNode shape, BoneNode b)
            {
                if (shape == null || b == null) return;
                shape.lockedBones ??= new List<int>();
                shape.lockedBones.Remove(b.id);
                if (!locked) return;
                shape.lockedBones.Add(b.id);
                if (shape.boneId >= 0 && IsLockedFrom(m, shape, shape.boneId)) shape.boneId = -1;
            }
            Apply(s, bone);
            if (!symmetry) return;
            var ps = m.FindShape(s.mirrorPartnerId);
            var pb = m.FindBone(bone.mirrorPartnerId) ?? bone;
            if (ps != null && ps != s) Apply(ps, pb);
        }

        public static void DeleteBone(CritterModel m, BoneNode b)
        {
            foreach (var c in m.bones) if (c.parentId == b.id) c.parentId = b.parentId;
            foreach (var s in m.shapes)
            {
                if (s.boneId == b.id) s.boneId = -1;
                s.lockedBones?.Remove(b.id);
            }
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
