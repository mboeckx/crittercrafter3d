using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace CritterCrafter.EditorTools
{
    public partial class CritterCrafterWindow
    {
        [SerializeField] int _chainCount = 4;
        [SerializeField] float _chainLength = 0.4f;
        [SerializeField] Vector3 _chainDirection = new Vector3(0, 0, -1);
        [SerializeField] bool _moveWithChildren;
        [SerializeField] bool _showLimits = true, _swing = true, _showLocks;
        [System.NonSerialized] SwingClock _swingClock;
        [System.NonSerialized] Dictionary<int, BonePose> _swingPose;

        /// <summary>The bone swinging through its range in the skeleton tab, or null.</summary>
        BoneNode SwingingBone => tab == Tab.Skeleton && (_showLimits || _showLocks) && _swing && !_boneDraw && GUIUtility.hotControl == 0
            && SelectedBone is BoneNode b && b.parentId >= 0 && JointSwing.FreeAxes(b).Count > 0 ? b : null;

        static float Now => (float)EditorApplication.timeSinceStartup;

        /// <summary>Poses the preview with the swinging bone. Returns false when nothing swings.</summary>
        bool SwingTick()
        {
            var b = SwingingBone;
            if (b == null || _preview == null) return false;
            _swingClock ??= new SwingClock();
            _swingPose = JointSwing.Pose(M, b, _swingClock.Euler(b, Now));
            _preview.ApplyPose(_swingPose, null);
            _previewPosed = true;
            SceneView.RepaintAll();
            return true;
        }

        void DrawSkeletonTab()
        {
            M.EnsureRootBone();
            Header("Skeleton");
            CritterStyles.Note("Bones drive the animation. A part either follows one bone rigidly (jaws, shells, claws) or bends " +
                "smoothly with the bones near it (spines, tails, tentacles). Click the bone dots in the Scene view to pick one.");
            symmetry = EditorGUILayout.ToggleLeft("Symmetry (mirror edits to linked .L/.R bones)", symmetry);
            DrawAutoRig();
            Header("Bones");

            foreach (var (b, depth) in BoneTree())
            {
                var r = CritterStyles.RowRect(selBone == b.id);
                float x = r.x + 6 + depth * 14;
                if (Event.current.type == EventType.Repaint && depth > 0)
                {
                    // tree lines: a short elbow from the parent's column into this bone
                    float px = x - 9;
                    EditorGUI.DrawRect(new Rect(px, r.y - 2, 1, r.height * 0.5f + 2), CritterStyles.Rule);
                    EditorGUI.DrawRect(new Rect(px, r.y + r.height * 0.5f, 7, 1), CritterStyles.Rule);
                }
                if (Event.current.type == EventType.Repaint)
                    EditorGUI.DrawRect(new Rect(x, r.y + r.height * 0.5f - 2, 4, 4), selBone == b.id ? CritterStyles.Clay : CritterStyles.Muted);
                GUI.Label(new Rect(x + 8, r.y, r.width - (x - r.x) - 70, r.height), b.name, CritterStyles.RowLabel);
                string tag = (b.joint == JointType.Hinge ? "hinge " + b.hingeAxis.ToString().ToLowerInvariant() : "ball") + (b.mirrorPartnerId >= 0 ? ", paired" : "");
                GUI.Label(new Rect(r.xMax - 92, r.y, 88, r.height), tag, CritterStyles.Tag);
                if (Event.current.type == EventType.MouseDown && Event.current.button == 0 && r.Contains(Event.current.mousePosition))
                { selBone = b.id; Event.current.Use(); SceneView.RepaintAll(); }
            }

            Header("Add bones");
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("child bone")) AddBoneChain(1, 0.15f);
                if (GUILayout.Button("mirror selected (with children)")) MirrorBoneBranch();
            }
            _chainCount = EditorGUILayout.IntSlider("Chain bones", _chainCount, 2, 16);
            _chainLength = EditorGUILayout.Slider("Chain length", _chainLength, 0.05f, 3f);
            _chainDirection = EditorGUILayout.Vector3Field("Chain direction", _chainDirection);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("add chain (spine / tail / limb)")) AddBoneChain(_chainCount, _chainLength);
                if (GUILayout.Button("fit chain to selected spline"))
                    FitChainToSpline();
            }

            var bone = SelectedBone;
            if (bone == null) return;
            Header("Bone: " + bone.name);
            EditorGUI.BeginChangeCheck();
            string name = EditorGUILayout.TextField("Name", bone.name);
            int parent = bone.parentId;
            if (bone.parentId >= 0)
            {
                var desc = Descendants(bone.id);
                var candidates = M.bones.Where(o => o.id != bone.id && !desc.Contains(o.id)).ToList();
                int idx = Mathf.Max(0, candidates.FindIndex(o => o.id == bone.parentId));
                idx = EditorGUILayout.Popup("Parent", idx, candidates.Select(o => o.name).ToArray());
                parent = candidates.Count > 0 ? candidates[idx].id : bone.parentId;
            }
            var pos = EditorGUILayout.Vector3Field("Position", bone.position);
            var joint = (JointType)EditorGUILayout.EnumPopup(new GUIContent("Joint", "Ball: turns in every direction within limits. Hinge: turns around one axis only."), bone.joint);
            var axis = bone.hingeAxis;
            Vector3 mn = bone.minAngles, mx = bone.maxAngles;
            if (joint == JointType.Hinge)
                axis = (Axis)EditorGUILayout.EnumPopup("Hinge axis", bone.hingeAxis);
            bool changedBefore = GUI.changed;
            _showLimits = EditorGUILayout.Foldout(_showLimits, "How far it can turn", true);
            if (_showLimits)
                _swing = EditorGUILayout.ToggleLeft(new GUIContent("Swing the bone to show its range", "While this is open, the selected bone (and its mirror) keeps turning through every angle its limits allow. Changing a limit shows that limit for a moment."), _swing);
            GUI.changed = changedBefore;
            if (!_showLimits) { }
            else if (joint == JointType.Hinge)
            {
                int a = (int)axis;
                float lo = mn[a], hi = mx[a];
                LimitSlider($"Angle range ({axis})", ref lo, ref hi);
                mn[a] = lo; mx[a] = hi;
            }
            else
            {
                float lx = mn.x, hx = mx.x, ly = mn.y, hy = mx.y, lz = mn.z, hz = mx.z;
                LimitSlider("Pitch range (X)", ref lx, ref hx);
                LimitSlider("Yaw range (Y)", ref ly, ref hy);
                LimitSlider("Roll range (Z)", ref lz, ref hz);
                mn = new Vector3(lx, ly, lz); mx = new Vector3(hx, hy, hz);
            }
            if (EditorGUI.EndChangeCheck())
            {
                RecordUndo("Edit bone");
                var edited = JointSwing.Edited(bone.minAngles, bone.maxAngles, mn, mx);
                (_swingClock ??= new SwingClock()).Edited(edited.axis, edited.angle, Now);
                var delta = pos - bone.position;
                bone.name = name; bone.parentId = parent; bone.position = pos; bone.joint = joint; bone.hingeAxis = axis; bone.minAngles = mn; bone.maxAngles = mx;
                if (_moveWithChildren) foreach (var d in Descendants(bone.id)) { var db = M.FindBone(d); db.position += delta; SyncMirror(db); }
                SyncMirror(bone);
                Changed(GUIUtility.hotControl != 0);
            }
            _moveWithChildren = EditorGUILayout.ToggleLeft("Moving a bone also moves its children", _moveWithChildren);

            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(bone.parentId < 0))
                    if (GUILayout.Button("delete bone")) DeleteBone(bone);
            }

            Header("Parts that follow this bone rigidly");
            CritterStyles.Note("Unticked parts bend smoothly with nearby bones. Tick hard parts such as hats, shells, claws and jaws.");
            foreach (var s in M.shapes.Where(x => x.IsAdditive))
            {
                bool on = s.boneId == bone.id;
                string other = s.boneId >= 0 && s.boneId != bone.id ? $"  (on {M.FindBone(s.boneId)?.name})" : "";
                bool n = EditorGUILayout.ToggleLeft(s.name + other, on);
                if (n != on)
                {
                    RecordUndo("Bind part");
                    s.boneId = n ? bone.id : -1;
                    var partner = M.FindShape(s.mirrorPartnerId);
                    if (symmetry && partner != null) partner.boneId = n ? (bone.mirrorPartnerId >= 0 ? bone.mirrorPartnerId : bone.id) : -1;
                    Changed();
                }
            }
            foreach (var e in M.eyes)
            {
                bool on = e.boneId == bone.id;
                bool n = EditorGUILayout.ToggleLeft(e.name + "  (eye)", on);
                if (n != on) { RecordUndo("Bind eye"); e.boneId = n ? bone.id : -1; Changed(); }
            }

            if (bone.parentId < 0) return;
            int lockedCount = M.shapes.Count(s => s.lockedBones != null && s.lockedBones.Contains(bone.id));
            _showLocks = EditorGUILayout.Foldout(_showLocks, $"Parts this bone can't move ({lockedCount})", true);
            if (!_showLocks) return;
            CritterStyles.Note("Ticked parts stay put when this bone, or a bone further down its chain, turns. They still follow the bones above it. Locked parts are outlined in the Scene view.");
            foreach (var s in M.shapes.Where(x => x.IsAdditive).ToList())
            {
                bool direct = s.lockedBones != null && s.lockedBones.Contains(bone.id);
                var above = !direct && CritterOps.IsLockedFrom(M, s, bone.id)
                    ? M.bones.FirstOrDefault(b => b.id != bone.id && s.lockedBones.Contains(b.id) && CritterOps.Descendants(M, b.id).Contains(bone.id)) : null;
                bool n;
                using (new EditorGUI.DisabledScope(above != null))
                    n = EditorGUILayout.ToggleLeft(s.name + (above != null ? $"  (locked by {above.name})" : ""), direct || above != null);
                if (above != null || n == direct) continue;
                RecordUndo(n ? "Lock part" : "Unlock part");
                CritterOps.SetLocked(M, s, bone, n, symmetry);
                Changed();
            }
        }

        static void LimitSlider(string label, ref float lo, ref float hi)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel(label);
                lo = EditorGUILayout.FloatField(lo, GUILayout.Width(40));
                EditorGUILayout.MinMaxSlider(ref lo, ref hi, -180f, 180f);
                hi = EditorGUILayout.FloatField(hi, GUILayout.Width(40));
                lo = Mathf.Round(Mathf.Clamp(lo, -180f, 180f)); hi = Mathf.Round(Mathf.Clamp(hi, lo, 180f));
            }
        }

        IEnumerable<(BoneNode, int)> BoneTree() => CritterOps.BoneTree(M);

        HashSet<int> Descendants(int id) => CritterOps.Descendants(M, id);

        void AddBoneChain(int count, float length)
        {
            RecordUndo("Add bones");
            selBone = CritterOps.AddBoneChain(M, SelectedBone, count, length, _chainDirection).id;
            Changed();
        }

        void FitChainToSpline()
        {
            var s = SelectedShape ?? M.shapes.LastOrDefault(x => x.type == ShapeType.Spline);
            if (s == null || s.type != ShapeType.Spline || s.splinePoints.Count < 2)
            {
                EditorUtility.DisplayDialog("Critter Crafter", "Select a spline shape (tail, tentacle, snake, leg...) in the Build tab first.", "OK");
                return;
            }
            RecordUndo("Fit chain");
            selBone = CritterOps.FitChainToSpline(M, SelectedBone, s).id;
            Changed();
        }

        void MirrorBoneBranch()
        {
            var b = SelectedBone;
            if (b == null || b.parentId < 0) return;
            RecordUndo("Mirror bones");
            CritterOps.MirrorBoneBranch(M, b);
            Changed();
        }

        void DeleteBone(BoneNode b)
        {
            RecordUndo("Delete bone");
            CritterOps.DeleteBone(M, b);
            selBone = b.parentId;
            Changed();
        }

        // ------------------------------------------------------------------ scene

        void DrawBones(Func<BoneNode, Vector3> positionOf, bool clickable)
        {
            foreach (var b in M.bones)
            {
                var p = positionOf(b);
                var parent = M.FindBone(b.parentId);
                Handles.color = b.id == selBone ? CritterStyles.Clay : new Color(0.96f, 0.92f, 0.86f, 0.9f);
                if (parent != null && Event.current.type == EventType.Repaint)
                    Handles.DrawAAPolyLine(4f, positionOf(parent), p);
                float size = HandleUtility.GetHandleSize(p) * 0.07f;
                if (clickable)
                {
                    if (Handles.Button(p, Quaternion.identity, size, size * 1.4f, Handles.SphereHandleCap)) { selBone = b.id; Repaint(); }
                }
                else if (Event.current.type == EventType.Repaint) Handles.SphereHandleCap(0, p, Quaternion.identity, size, EventType.Repaint);
                if (b.id == selBone && Event.current.type == EventType.Repaint)
                    Handles.Label(p + Vector3.up * size * 2f, b.name, EditorStyles.whiteBoldLabel);
            }
        }

        void SkeletonSceneGUI(SceneView sv)
        {
            Handles.zTest = UnityEngine.Rendering.CompareFunction.Always;
            // the dots follow the swing preview while it runs
            var posed = SwingingBone != null && _swingPose != null ? CritterOps.PosedBonePositions(M, _swingPose) : null;
            DrawBones(b => posed != null && posed.TryGetValue(b.id, out var pp) ? pp : b.position, true);
            if (_showLocks && SelectedBone is BoneNode lb && Event.current.type == EventType.Repaint)
            {
                Handles.color = new Color(0.6f, 0.6f, 0.65f, 0.9f);
                foreach (var s in M.shapes)
                    if (CritterOps.IsLockedFrom(M, s, lb.id)) { var bb = AutoRig.PartBounds(s); Handles.DrawWireCube(bb.center, bb.size); }
            }
            if (_boneDraw) { BoneStrokeSceneGUI(sv); return; }
            var bone = SelectedBone;
            if (bone != null)
            {
                EditorGUI.BeginChangeCheck();
                var np = Handles.PositionHandle(bone.position, Quaternion.identity);
                if (EditorGUI.EndChangeCheck())
                {
                    RecordUndo("Move bone");
                    var delta = np - bone.position;
                    bone.position = np;
                    if (_moveWithChildren) foreach (var d in Descendants(bone.id)) { var db = M.FindBone(d); db.position += delta; SyncMirror(db); }
                    SyncMirror(bone);
                    Changed(true);
                }
            }
            Handles.zTest = UnityEngine.Rendering.CompareFunction.Always;
        }

        // ------------------------------------------------------------------ auto rig and drawn bones

        [SerializeField] bool _showTags = true;
        [SerializeField] int _boneDrawCount = 4;
        bool _boneDraw, _boneStroking;
        string _rigReport;
        readonly List<Vector3> _boneStroke = new List<Vector3>();
        Vector3 _bonePlanePoint, _bonePlaneNormal;

        void DrawAutoRig()
        {
            Header("Auto rig");
            CritterStyles.Note("Tag what each part is (body, head, leg, arm, ear, mouth...), then build: a spine, neck, head, jaw and " +
                "bones down every limb, fitted to the parts. It replaces the current bones (undo brings them back).");
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Guess tags"))
                {
                    RecordUndo("Guess tags");
                    int n = AutoRig.GuessRoles(M);
                    _rigReport = n > 0 ? $"Tagged {n} part(s) from their names and places. Check them below." : "Nothing new to guess: tag the rest by hand.";
                    Changed();
                }
                if (GUILayout.Button("Build skeleton"))
                {
                    RecordUndo("Auto rig");
                    var r = AutoRig.Build(M);
                    _rigReport = r.bonesAdded > 0 ? $"Made {r.bonesAdded} bones. " + string.Join(" ", r.notes) : string.Join(" ", r.notes);
                    selBone = -1;
                    Changed();
                }
            }
            if (!string.IsNullOrEmpty(_rigReport)) EditorGUILayout.HelpBox(_rigReport, MessageType.None);
            _showTags = EditorGUILayout.Foldout(_showTags, "Part tags", true);
            if (_showTags)
            {
                EditorGUI.indentLevel++;
                foreach (var s in M.shapes.Where(x => x.IsAdditive).ToList())
                {
                    EditorGUI.BeginChangeCheck();
                    var role = (PartRole)EditorGUILayout.EnumPopup(s.name, s.role);
                    if (!EditorGUI.EndChangeCheck()) continue;
                    RecordUndo("Tag part");
                    s.role = role;
                    var partner = M.FindShape(s.mirrorPartnerId);
                    if (symmetry && partner != null) partner.role = role;
                    Changed(true);
                }
                EditorGUI.indentLevel--;
            }

            Header("Draw bones");
            bool d = GUILayout.Toggle(_boneDraw, _boneDraw ? "drawing bones in the Scene view (click to stop)" : "draw bones in the Scene view", CritterStyles.Button);
            if (d != _boneDraw) { _boneDraw = d; SceneView.RepaintAll(); }
            if (_boneDraw)
                EditorGUILayout.HelpBox("Drag along a leg, tail or tentacle: bones are spread along the line and hang off the selected bone " +
                    "(or the nearest one). With symmetry on, strokes off the middle are mirrored. Esc stops.", MessageType.None);
            _boneDrawCount = EditorGUILayout.IntSlider("Bones per stroke", _boneDrawCount, 1, 16);
        }

        void BoneStrokeSceneGUI(SceneView sv)
        {
            var e = Event.current;
            int id = GUIUtility.GetControlID(FocusType.Passive);
            HandleUtility.AddDefaultControl(id);
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape) { _boneDraw = false; _boneStroking = false; e.Use(); Repaint(); return; }
            if (e.type == EventType.Repaint && _boneStroke.Count > 1)
            {
                Handles.color = CritterStyles.Clay;
                Handles.DrawAAPolyLine(3f, _boneStroke.ToArray());
                foreach (var p in CritterOps.Resample(_boneStroke, _boneDrawCount + 1))
                    Handles.SphereHandleCap(0, p, Quaternion.identity, HandleUtility.GetHandleSize(p) * 0.06f, EventType.Repaint);
            }
            if (e.type == EventType.MouseDown && e.button == 0 && !e.alt && HandleUtility.nearestControl == id)
            {
                _boneStroke.Clear();
                _bonePlaneNormal = -sv.camera.transform.forward;
                _bonePlanePoint = RaycastCreature(e.mousePosition, out var hit) ? hit.point : SelectedBone?.position ?? sv.pivot;
                AddBonePoint(e.mousePosition);
                _boneStroking = true;
                GUIUtility.hotControl = id;
                e.Use();
                return;
            }
            if (!_boneStroking) return;
            if (e.type == EventType.MouseDrag) { AddBonePoint(e.mousePosition); e.Use(); sv.Repaint(); }
            else if (e.type == EventType.MouseUp)
            {
                _boneStroking = false;
                GUIUtility.hotControl = 0;
                if (_boneStroke.Count > 1 && CritterOps.StrokeLength(_boneStroke) > 0.01f)
                {
                    RecordUndo("Draw bones");
                    var parent = SelectedBone ?? M.bones.OrderBy(b => (b.position - _boneStroke[0]).sqrMagnitude).FirstOrDefault();
                    var added = CritterOps.BonesFromStroke(M, parent, _boneStroke, _boneDrawCount, "Bone");
                    if (added.Count > 0)
                    {
                        string side = _boneStroke[0].x > 0.02f ? ".L" : _boneStroke[0].x < -0.02f ? ".R" : "";
                        int baseNo = M.bones.Count - added.Count;
                        for (int i = 0; i < added.Count; i++) added[i].name = $"Bone{baseNo + i}{side}";
                        if (symmetry && side != "") CritterOps.MirrorBoneBranch(M, added[0]);
                        selBone = added[added.Count - 1].id;
                    }
                    Changed();
                }
                _boneStroke.Clear();
                e.Use(); Repaint();
            }
        }

        void AddBonePoint(Vector2 gui)
        {
            var ray = HandleUtility.GUIPointToWorldRay(gui);
            float denom = Vector3.Dot(ray.direction, _bonePlaneNormal);
            if (Mathf.Abs(denom) < 1e-5f) return;
            float t = Vector3.Dot(_bonePlanePoint - ray.origin, _bonePlaneNormal) / denom;
            if (t <= 0) return;
            var p = ray.origin + ray.direction * t;
            if (_boneStroke.Count > 0 && (p - _boneStroke[_boneStroke.Count - 1]).magnitude < HandleUtility.GetHandleSize(p) * 0.02f) return;
            _boneStroke.Add(p);
        }
    }
}
