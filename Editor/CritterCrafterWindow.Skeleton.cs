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

        void DrawSkeletonTab()
        {
            M.EnsureRootBone();
            Header("Skeleton");
            EditorGUILayout.LabelField("Bones drive the animation. Parts can follow a bone rigidly (hinged objects), or bend smoothly " +
                "with the nearest bones (spines, tails, tentacles). Click bone spheres in the Scene view to select them.", EditorStyles.wordWrappedMiniLabel);
            symmetry = EditorGUILayout.ToggleLeft("Symmetry (mirror edits to linked .L/.R bones)", symmetry);

            foreach (var (b, depth) in BoneTree())
            {
                using (new Row(selBone == b.id))
                {
                    GUILayout.Space(depth * 14);
                    string jointLabel = b.joint == JointType.Hinge ? $" (hinge {b.hingeAxis})" : "";
                    if (GUILayout.Button($"🦴 {b.name}{jointLabel}" + (b.mirrorPartnerId >= 0 ? " ⇆" : ""), EditorStyles.label)) { selBone = b.id; SceneView.RepaintAll(); }
                }
            }

            Header("Add bones");
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Child bone")) AddBoneChain(1, 0.15f);
                if (GUILayout.Button("Mirror selected (with children)")) MirrorBoneBranch();
            }
            _chainCount = EditorGUILayout.IntSlider("Chain bones", _chainCount, 2, 16);
            _chainLength = EditorGUILayout.Slider("Chain length", _chainLength, 0.05f, 3f);
            _chainDirection = EditorGUILayout.Vector3Field("Chain direction", _chainDirection);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Add chain (spine / tail / limb)")) AddBoneChain(_chainCount, _chainLength);
                if (GUILayout.Button("Fit chain to selected spline"))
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
            {
                axis = (Axis)EditorGUILayout.EnumPopup("Hinge axis", bone.hingeAxis);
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
                    if (GUILayout.Button("Delete bone")) DeleteBone(bone);
            }

            Header("Parts that follow this bone rigidly");
            EditorGUILayout.LabelField("Unticked parts bend smoothly with nearby bones. Tick hard parts like hats, shells, claws, jaws.", EditorStyles.wordWrappedMiniLabel);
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
                bool n = EditorGUILayout.ToggleLeft("👁 " + e.name, on);
                if (n != on) { RecordUndo("Bind eye"); e.boneId = n ? bone.id : -1; Changed(); }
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

        IEnumerable<(BoneNode, int)> BoneTree()
        {
            var roots = M.bones.Where(b => b.parentId < 0 || M.FindBone(b.parentId) == null).ToList();
            var stack = new Stack<(BoneNode, int)>();
            for (int i = roots.Count - 1; i >= 0; i--) stack.Push((roots[i], 0));
            var seen = new HashSet<int>();
            while (stack.Count > 0)
            {
                var (b, d) = stack.Pop();
                if (!seen.Add(b.id)) continue;
                yield return (b, d);
                var kids = M.bones.Where(c => c.parentId == b.id).ToList();
                for (int i = kids.Count - 1; i >= 0; i--) stack.Push((kids[i], d + 1));
            }
        }

        HashSet<int> Descendants(int id)
        {
            var set = new HashSet<int>();
            var q = new Queue<int>(); q.Enqueue(id);
            while (q.Count > 0)
            {
                int cur = q.Dequeue();
                foreach (var c in M.bones) if (c.parentId == cur && set.Add(c.id)) q.Enqueue(c.id);
            }
            return set;
        }

        void AddBoneChain(int count, float length)
        {
            RecordUndo("Add bones");
            var parent = SelectedBone ?? M.EnsureRootBone();
            var dir = _chainDirection.sqrMagnitude > 1e-6f ? _chainDirection.normalized : Vector3.back;
            if (count == 1) dir = Vector3.up;
            var start = parent.position;
            BoneNode prev = parent;
            string baseName = count == 1 ? "Bone" : "Chain";
            for (int i = 1; i <= count; i++)
            {
                var b = new BoneNode
                {
                    id = M.NewId(), name = $"{baseName}{M.bones.Count}", parentId = prev.id,
                    position = start + dir * (length * i / count),
                };
                M.bones.Add(b);
                prev = b;
            }
            selBone = prev.id;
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
            var parent = SelectedBone ?? M.EnsureRootBone();
            var mtx = Matrix4x4.TRS(s.position, Quaternion.Euler(s.rotation), s.scale);
            BoneNode prev = parent;
            for (int i = 0; i < s.splinePoints.Count; i++)
            {
                var b = new BoneNode { id = M.NewId(), name = $"{s.name}_{i}", parentId = prev.id, position = mtx.MultiplyPoint3x4(s.splinePoints[i].position) };
                M.bones.Add(b);
                prev = b;
            }
            selBone = prev.id;
            Changed();
        }

        void MirrorBoneBranch()
        {
            var b = SelectedBone;
            if (b == null || b.parentId < 0) return;
            RecordUndo("Mirror bones");
            var map = new Dictionary<int, int>();
            var branch = new List<int> { b.id };
            branch.AddRange(Descendants(b.id));
            foreach (var id in branch) map[id] = M.NewId();
            foreach (var id in branch)
            {
                var src = M.FindBone(id);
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
                M.bones.Add(c);
            }
            // mirrored parts follow mirrored bones
            foreach (var s in M.shapes)
                if (s.boneId >= 0 && map.TryGetValue(s.boneId, out int nb))
                {
                    var partner = M.FindShape(s.mirrorPartnerId);
                    if (partner != null && partner.boneId < 0) partner.boneId = nb;
                }
            Changed();
        }

        void DeleteBone(BoneNode b)
        {
            RecordUndo("Delete bone");
            foreach (var c in M.bones) if (c.parentId == b.id) c.parentId = b.parentId;
            foreach (var s in M.shapes) if (s.boneId == b.id) s.boneId = -1;
            foreach (var e in M.eyes) if (e.boneId == b.id) e.boneId = -1;
            var partner = M.FindBone(b.mirrorPartnerId); if (partner != null) partner.mirrorPartnerId = -1;
            foreach (var clip in M.clips) foreach (var k in clip.keys) k.poses.RemoveAll(p => p.boneId == b.id);
            M.bones.Remove(b);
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
                Handles.color = b.id == selBone ? Color.yellow : new Color(0.9f, 0.9f, 1f, 0.9f);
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
            DrawBones(b => b.position, true);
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
    }
}
