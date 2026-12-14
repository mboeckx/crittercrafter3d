using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace CritterCrafter.App
{
    /// <summary>Skeleton step: auto rig from part tags, bones drawn in the view, and the bone tree and inspector.</summary>
    public partial class CritterApp
    {
        int _chainCount = 4;
        float _chainLength = 0.6f;
        Vector3 _chainDirection = Vector3.back;
        bool _moveWithChildren = true;
        bool _showTags = true, _showMoreBones, _showLimits, _showBinding, _showLocks, _swing = true;
        Dictionary<int, BonePose> _swingPose;
        readonly SwingClock _swingClock = new SwingClock();

        /// <summary>The bone swinging through its range in the skeleton step, or null.</summary>
        BoneNode SwingingBone => _step == Step.Skeleton && (_showLimits || _showLocks) && _swing && !_boneDraw && !_gizmo.Dragging
            && SelectedBone is BoneNode b && b.parentId >= 0 && JointSwing.FreeAxes(b).Count > 0 ? b : null;

        /// <summary>Poses the preview with the swinging bone. Returns false when nothing swings.</summary>
        bool SwingTick()
        {
            var b = SwingingBone;
            if (b == null) return false;
            _swingPose = JointSwing.Pose(M, b, _swingClock.Euler(b, Time.realtimeSinceStartup));
            _preview.ApplyPose(_swingPose, null);
            _posed = true;
            return true;
        }
        int _tagPicking = -1;                  // shape whose tag picker is open
        bool _boneDraw;
        int _boneDrawCount = 4;
        bool _boneStroking;
        string _rigReport;

        static readonly PartRole[] Roles = (PartRole[])Enum.GetValues(typeof(PartRole));
        static readonly string[] RoleNames = Roles.Select(AutoRig.RoleLabel).ToArray();

        void DrawSkeleton()
        {
            M.EnsureRootBone();

            // ---------------- auto rig
            Ui.Section("auto rig");
            Ui.Note("Tag what each part is (body, head, leg, arm, ear, mouth...), then build. The skeleton is made to fit: " +
                    "a spine, neck and head, a jaw, and bones down every limb. It replaces the bones you have (undo brings them back).");
            GUILayout.BeginHorizontal();
            if (Ui.Btn("guess tags"))
            {
                Record("guess tags");
                int n = AutoRig.GuessRoles(M);
                _rigReport = n > 0 ? $"Tagged {n} part{(n == 1 ? "" : "s")} from their names and places. Check them below." : "Nothing new to guess: tag the rest by hand.";
                Changed();
            }
            if (Ui.PrimaryBtn("build skeleton"))
            {
                Record("auto rig");
                var r = AutoRig.Build(M);
                _rigReport = r.bonesAdded > 0 ? $"Made {r.bonesAdded} bones. " + string.Join(" ", r.notes) : string.Join(" ", r.notes);
                selBone = -1;
                Changed();
            }
            GUILayout.EndHorizontal();
            if (!string.IsNullOrEmpty(_rigReport)) Ui.Attention(_rigReport);
            if (Fold(ref _showTags, $"part tags ({M.shapes.Count(s => s.IsAdditive && s.role != PartRole.None)}/{M.shapes.Count(s => s.IsAdditive)})"))
                DrawTagList();

            // ---------------- draw bones
            Ui.Section("draw bones");
            GUILayout.BeginHorizontal();
            if (Ui.Btn(_boneDraw ? "stop drawing bones" : "draw bones in the view")) _boneDraw = !_boneDraw;
            GUILayout.EndHorizontal();
            if (_boneDraw)
                Ui.Note("Drag along a leg, tail or tentacle: the bones are spread evenly along the line and hang off the selected bone " +
                        "(or the bone nearest to where you start). With symmetry on, a stroke off the middle is mirrored.");
            _boneDrawCount = Ui.IntSlider("bones per stroke", _boneDrawCount, 1, 16);

            // ---------------- tree
            Ui.Section("bones");
            symmetry = Ui.Toggle("symmetry (mirror edits to paired .L/.R bones)", symmetry);
            foreach (var (b, depth) in CritterOps.BoneTree(M).ToList())
            {
                var r = Ui.RowRect(selBone == b.id);
                float x = r.x + 8 + depth * 14;
                if (depth > 0)
                {
                    Ui.Rect(new Rect(x - 9, r.y - 2, 1, r.height * 0.5f + 2), Ui.Rule);
                    Ui.Rect(new Rect(x - 9, r.y + r.height * 0.5f, 7, 1), Ui.Rule);
                }
                Ui.Rect(new Rect(x, r.y + r.height * 0.5f - 2, 4, 4), selBone == b.id ? Ui.Clay : Ui.Muted);
                GUI.Label(new Rect(x + 8, r.y, r.width - (x - r.x) - 90, r.height), b.name, Ui.RowLabel);
                string tag = (b.joint == JointType.Hinge ? "hinge " + b.hingeAxis.ToString().ToLowerInvariant() : "ball") + (b.mirrorPartnerId >= 0 ? ", paired" : "");
                GUI.Label(new Rect(r.xMax - 100, r.y, 94, r.height), tag, Ui.Tag);
                if (Ui.Clicked(r)) selBone = b.id;
            }

            if (Fold(ref _showMoreBones, "more ways to add bones"))
            {
                GUILayout.BeginHorizontal();
                if (Ui.Btn("child bone")) { Record("add bone"); selBone = CritterOps.AddBoneChain(M, SelectedBone, 1, 0.15f, Vector3.up).id; Changed(); }
                GUI.enabled = SelectedBone != null && SelectedBone.parentId >= 0;
                if (Ui.Btn("mirror branch")) { Record("mirror bones"); CritterOps.MirrorBoneBranch(M, SelectedBone); Changed(); }
                GUI.enabled = true;
                GUILayout.EndHorizontal();
                _chainCount = Ui.IntSlider("chain bones", _chainCount, 2, 16);
                _chainLength = Ui.Slider("chain length", _chainLength, 0.05f, 3f);
                _chainDirection = Ui.Vec3("direction", _chainDirection);
                GUILayout.BeginHorizontal();
                if (Ui.Btn("add chain")) { Record("add chain"); selBone = CritterOps.AddBoneChain(M, SelectedBone, _chainCount, _chainLength, _chainDirection).id; Changed(); }
                var spline = SelectedShape ?? M.shapes.LastOrDefault(x => x.type == ShapeType.Spline);
                GUI.enabled = spline != null && spline.type == ShapeType.Spline;
                if (Ui.Btn("fit to spline")) { Record("fit chain"); selBone = CritterOps.FitChainToSpline(M, SelectedBone, spline).id; Changed(); }
                GUI.enabled = true;
                GUILayout.EndHorizontal();
            }

            var bone = SelectedBone;
            if (bone == null) return;
            DrawBoneInspector(bone);
        }

        /// <summary>While the part tags are open, a tap or click on a part in the view opens its tag (and lights it up).</summary>
        bool TagPickAt(bool hasHit, MeshHit hit)
        {
            if (!_showTags || !hasHit) return false;
            var s = M.FindShape(hit.partId);
            if (s == null || !s.IsAdditive) return false;
            _tagPicking = s.id;
            return true;
        }

        void DrawTagList()
        {
            Ui.Note((Ui.Touch ? "Tap a part here or on the creature to tag it" : "Click a part here or on the creature to tag it") +
                    "; the one you are tagging glows. Mirrored parts get the same tag. Untagged parts bend with the bones near them.");
            foreach (var s in M.shapes.Where(x => x.IsAdditive).ToList())
            {
                var r = Ui.RowRect(_tagPicking == s.id);
                GUI.Label(new Rect(r.x + 8, r.y, r.width - 110, r.height), s.name, Ui.RowLabel);
                GUI.Label(new Rect(r.xMax - 100, r.y, 94, r.height), AutoRig.RoleLabel(s.role), Ui.Tag);
                if (Ui.Clicked(r)) _tagPicking = _tagPicking == s.id ? -1 : s.id;
                if (_tagPicking != s.id) continue;
                int cur = Array.IndexOf(Roles, s.role);
                int n = Ui.ChoiceRows(cur, RoleNames, 4);
                if (n != cur) SetRole(s, Roles[n]);
            }
        }

        void SetRole(ShapeNode s, PartRole role)
        {
            Record("tag part");
            s.role = role;
            var partner = M.FindShape(s.mirrorPartnerId);
            if (symmetry && partner != null) partner.role = role;
            _tagPicking = -1;
            Changed(true);
        }

        void DrawBoneInspector(BoneNode bone)
        {
            Ui.Section("bone: " + bone.name);
            GUI.changed = false;
            string name = Ui.Text("name", bone.name);
            int parent = bone.parentId;
            if (bone.parentId >= 0)
            {
                var desc = CritterOps.Descendants(M, bone.id);
                var candidates = M.bones.Where(o => o.id != bone.id && !desc.Contains(o.id)).ToList();
                int idx = Mathf.Max(0, candidates.FindIndex(o => o.id == bone.parentId));
                GUILayout.BeginHorizontal();
                GUILayout.Label("parent", Ui.Label, GUILayout.Width(Ui.LabelW));
                if (Ui.Btn("<", GUILayout.Width(28))) idx = (idx + candidates.Count - 1) % candidates.Count;
                GUILayout.Label(candidates.Count > 0 ? candidates[idx].name : "-", Ui.Label, GUILayout.ExpandWidth(true));
                if (Ui.Btn(">", GUILayout.Width(28))) idx = (idx + 1) % candidates.Count;
                GUILayout.EndHorizontal();
                if (candidates.Count > 0) parent = candidates[idx].id;
            }
            var pos = Ui.Vec3("position", bone.position);
            var joint = (JointType)Ui.LabeledChoice("joint", (int)bone.joint, "ball", "hinge");
            var axis = bone.hingeAxis;
            Vector3 mn = bone.minAngles, mx = bone.maxAngles;
            if (joint == JointType.Hinge)
                axis = (Axis)Ui.LabeledChoice("hinge axis", (int)bone.hingeAxis, "x", "y", "z");
            if (Fold(ref _showLimits, "how far it can turn"))
            {
                bool was = GUI.changed;
                _swing = Ui.Toggle("swing the bone to show its range", _swing);
                GUI.changed = was;
                if (joint == JointType.Hinge)
                {
                    int a = (int)axis;
                    float lo = mn[a], hi = mx[a];
                    Ui.Range("range", ref lo, ref hi, -180f, 180f);
                    mn[a] = Mathf.Round(lo); mx[a] = Mathf.Round(hi);
                }
                else
                {
                    float lx = mn.x, hx = mx.x, ly = mn.y, hy = mx.y, lz = mn.z, hz = mx.z;
                    Ui.Range("pitch (x)", ref lx, ref hx, -180f, 180f);
                    Ui.Range("yaw (y)", ref ly, ref hy, -180f, 180f);
                    Ui.Range("roll (z)", ref lz, ref hz, -180f, 180f);
                    mn = new Vector3(Mathf.Round(lx), Mathf.Round(ly), Mathf.Round(lz)); mx = new Vector3(Mathf.Round(hx), Mathf.Round(hy), Mathf.Round(hz));
                }
            }
            if (GUI.changed)
            {
                Record("edit bone");
                var edited = JointSwing.Edited(bone.minAngles, bone.maxAngles, mn, mx);
                _swingClock.Edited(edited.axis, edited.angle, Time.realtimeSinceStartup);
                var delta = pos - bone.position;
                bone.name = name; bone.parentId = parent; bone.joint = joint; bone.hingeAxis = axis; bone.minAngles = mn; bone.maxAngles = mx;
                MoveBone(bone, bone.position + delta);
                Changed(Dragging);
            }
            _moveWithChildren = Ui.Toggle("moving a bone moves its children", _moveWithChildren);
            GUILayout.BeginHorizontal();
            GUI.enabled = bone.parentId >= 0;
            if (Ui.Btn("delete bone")) { Record("delete bone"); CritterOps.DeleteBone(M, bone); selBone = bone.parentId; Changed(); }
            GUI.enabled = true;
            GUILayout.EndHorizontal();

            int bound = M.shapes.Count(s => s.boneId == bone.id) + M.eyes.Count(e => e.boneId == bone.id);
            if (Fold(ref _showBinding, $"parts stuck to this bone ({bound})"))
            {
                Ui.Note("Ticked parts follow this bone rigidly (hats, shells, claws, jaws). The rest bend smoothly with the bones near them.");
                foreach (var s in M.shapes.Where(x => x.IsAdditive).ToList())
                {
                    bool on = s.boneId == bone.id;
                    string other = s.boneId >= 0 && s.boneId != bone.id ? $"  (on {M.FindBone(s.boneId)?.name})" : "";
                    bool n = Ui.Toggle(s.name + other, on);
                    if (n == on) continue;
                    Record("bind part");
                    s.boneId = n ? bone.id : -1;
                    var partner = M.FindShape(s.mirrorPartnerId);
                    if (symmetry && partner != null) partner.boneId = n ? (bone.mirrorPartnerId >= 0 ? bone.mirrorPartnerId : bone.id) : -1;
                    Changed();
                }
                foreach (var e in M.eyes.ToList())
                {
                    bool on = e.boneId == bone.id;
                    bool n = Ui.Toggle(e.name + "  (eye)", on);
                    if (n != on) { Record("bind eye"); e.boneId = n ? bone.id : -1; Changed(); }
                }
            }
            if (bone.parentId < 0) return;
            int locked = M.shapes.Count(s => s.lockedBones != null && s.lockedBones.Contains(bone.id));
            if (Fold(ref _showLocks, $"parts this bone can't move ({locked})"))
            {
                Ui.Note("Ticked parts stay put when this bone, or a bone further down its chain, turns. They still follow the bones above it. Locked parts are outlined in the view.");
                foreach (var s in M.shapes.Where(x => x.IsAdditive).ToList())
                {
                    bool direct = s.lockedBones != null && s.lockedBones.Contains(bone.id);
                    var above = !direct && CritterOps.IsLockedFrom(M, s, bone.id) ? M.bones.FirstOrDefault(b => b.id != bone.id && s.lockedBones.Contains(b.id) && CritterOps.Descendants(M, b.id).Contains(bone.id)) : null;
                    GUI.enabled = above == null;
                    bool n = Ui.Toggle(s.name + (above != null ? $"  (locked by {above.name})" : ""), direct || above != null);
                    GUI.enabled = true;
                    if (above != null || n == direct) continue;
                    Record(n ? "lock part" : "unlock part");
                    CritterOps.SetLocked(M, s, bone, n, symmetry);
                    Changed();
                }
            }
        }

        /// <summary>Where a bone's dot goes: following the swing preview when it runs, else at rest.</summary>
        Vector3 BoneAt(BoneNode b, Dictionary<int, Vector3> posed) => posed != null && posed.TryGetValue(b.id, out var p) ? p : b.position;

        Dictionary<int, Vector3> PosedDots() => SwingingBone != null && _swingPose != null ? CritterOps.PosedBonePositions(M, _swingPose) : null;

        void MoveBone(BoneNode bone, Vector3 to)
        {
            var delta = to - bone.position;
            bone.position = to;
            if (_moveWithChildren && delta != Vector3.zero)
                foreach (var d in CritterOps.Descendants(M, bone.id)) { var db = M.FindBone(d); db.position += delta; Sync(db); }
            Sync(bone);
        }

        /// <summary>Bones as dots joined by lines; returns the id of a bone clicked this event, or -1.</summary>
        int DrawBones(Func<BoneNode, Vector3> positionOf)
        {
            var e = Event.current;
            int clicked = -1;
            float best = Ui.Touch ? 28f : 10f;
            foreach (var b in M.bones)
            {
                var p = positionOf(b);
                var parent = M.FindBone(b.parentId);
                if (parent != null) _vp.WorldLine(positionOf(parent), p, b.id == selBone ? 3f : 2f, b.id == selBone ? Ui.Clay : new Color(Ui.Ink.r, Ui.Ink.g, Ui.Ink.b, 0.7f));
            }
            foreach (var b in M.bones)
            {
                var g = _vp.ToGui(positionOf(b));
                if (g.z <= 0) continue;
                bool sel = b.id == selBone;
                Ui.Dot(g, sel ? 7 : 5, Color.white);
                Ui.Dot(g, sel ? 5 : 3.5f, sel ? Ui.Clay : Ui.Ink);
                float d = ((Vector2)g - e.mousePosition).magnitude;
                if (LeftDownInView(e) && d < best) { best = d; clicked = b.id; }
            }
            if (clicked >= 0) e.Use();
            return clicked;
        }

        void SkeletonView()
        {
            var e = Event.current;
            if (_boneDraw)
            {
                DrawBones(b => b.position);
                if (e.type == EventType.Used && !_boneStroking) return;   // a bone dot was clicked: just select it
                BoneStroke(e);
                return;
            }
            var posed = PosedDots();
            if (_showLocks && SelectedBone is BoneNode lb)
                foreach (var s in M.shapes) if (CritterOps.IsLockedFrom(M, s, lb.id)) DrawShapeBox(s, Ui.Muted);
            var bone = SelectedBone;
            if (bone != null)
            {
                var p = bone.position; var q = Quaternion.identity; var sc = Vector3.one;
                if (_gizmo.Do(_vp, Gizmo.Mode.Move, ref p, ref q, ref sc))
                {
                    Record("move bone");
                    MoveBone(bone, p);
                    Changed(true);
                }
                if (_gizmo.Dragging) { DrawBones(b => b.position); return; }
            }
            int hit = DrawBones(b => BoneAt(b, posed));
            if (hit >= 0) selBone = hit;
            else if (!Ui.Touch && LeftDownInView(e))   // a finger taps instead (OnViewTap)
            {
                if (!TagPickAt(RaycastCreature(e.mousePosition, out var mh), mh)) selBone = -1;
                e.Use();
            }
        }

        /// <summary>A stroke in the view that becomes a chain of bones.</summary>
        void BoneStroke(Event e)
        {
            if (e.type == EventType.Repaint && _airStrokeGui.Count > 1) Ui.Polyline(_airStrokeGui, 2f, Ui.Clay, false);
            if (e.type == EventType.Repaint && _airStroke.Count > 1)
                foreach (var p in CritterOps.Resample(_airStroke, _boneDrawCount + 1)) { var g = _vp.ToGui(p); if (g.z > 0) Ui.Dot(g, 4, Ui.ClayDeep); }
            if (LeftDownInView(e))
            {
                _airStroke.Clear(); _airStrokeGui.Clear();
                _airPlaneNormal = -_vp.Cam.transform.forward;
                // the stroke lies on a plane facing the camera, through the part it starts on (or the selected bone)
                _airPlanePoint = RaycastCreature(e.mousePosition, out var hit) ? hit.point : SelectedBone?.position ?? _vp.Pivot;
                AddAirPoint(e.mousePosition);
                _boneStroking = true;
                e.Use();
                return;
            }
            if (!_boneStroking) return;
            if (e.type == EventType.MouseDrag)
            {
                if (_airStrokeGui.Count == 0 || (e.mousePosition - _airStrokeGui[_airStrokeGui.Count - 1]).sqrMagnitude > 9f) AddAirPoint(e.mousePosition);
                e.Use();
            }
            else if (e.type == EventType.MouseUp)
            {
                _boneStroking = false;
                if (_airStroke.Count > 1 && CritterOps.StrokeLength(_airStroke) > 0.01f)
                {
                    Record("draw bones");
                    var parent = SelectedBone ?? NearestBoneTo(_airStroke[0]);
                    var added = CritterOps.BonesFromStroke(M, parent, _airStroke, _boneDrawCount, "Bone");
                    if (added.Count > 0)
                    {
                        string side = _airStroke[0].x > 0.02f ? ".L" : _airStroke[0].x < -0.02f ? ".R" : "";
                        int baseNo = M.bones.Count - added.Count;
                        for (int i = 0; i < added.Count; i++) added[i].name = $"Bone{baseNo + i}{side}";
                        if (symmetry && side != "") CritterOps.MirrorBoneBranch(M, added[0]);
                        selBone = added[added.Count - 1].id;
                    }
                    Changed();
                }
                _airStroke.Clear(); _airStrokeGui.Clear();
                e.Use();
            }
        }

        BoneNode NearestBoneTo(Vector3 p)
        {
            BoneNode best = M.EnsureRootBone(); float bd = float.MaxValue;
            foreach (var b in M.bones)
            {
                float d = (b.position - p).magnitude;
                if (d < bd) { bd = d; best = b; }
            }
            return best;
        }
    }
}
