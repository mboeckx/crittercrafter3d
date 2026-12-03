using System.Linq;
using UnityEngine;

namespace CritterCrafter.App
{
    public partial class CritterApp
    {
        SculptMode _sculptMode = SculptMode.Grab;
        float _brushRadius = 0.12f;
        float _sculptStrength = 0.5f;
        bool _strokeActive;
        Vector3 _strokeLast;
        Plane _grabPlane;

        void DrawSculpt()
        {
            Ui.Section("sculpt (liquify)");
            Ui.Note("Grab drags the surface around, like liquify. Inflate and deflate push it out or in as you paint. [ and ] change the brush size.");
            symmetry = Ui.Toggle("symmetry (mirror strokes across the middle)", symmetry);
            _sculptMode = (SculptMode)Ui.Choice((int)_sculptMode, "grab", "inflate", "deflate");
            _brushRadius = Ui.Slider("brush size", _brushRadius, 0.01f, 1f);
            if (_sculptMode != SculptMode.Grab) _sculptStrength = Ui.Slider("strength", _sculptStrength, 0.05f, 1f);
            GUILayout.Label($"{M.sculpt.Count} strokes", Ui.MutedLabel);
            GUI.enabled = M.sculpt.Count > 0;
            if (Ui.Btn("clear all strokes")) { Record("clear sculpt"); M.sculpt.Clear(); Changed(); }
            GUI.enabled = true;
            Ui.Note("Strokes are stored, so you can still move shapes afterwards. Skinning, paint and animation follow along.");
        }

        void SculptView()
        {
            var e = Event.current;
            bool hasHit = RaycastCreature(e.mousePosition, out var hit);
            if (e.type == EventType.Repaint && (hasHit || _strokeActive))
            {
                var c = _sculptMode == SculptMode.Grab ? Ui.Clay : _sculptMode == SculptMode.Inflate ? new Color(0.95f, 0.75f, 0.55f) : Ui.Keep;
                var p = _strokeActive && _sculptMode == SculptMode.Grab ? _strokeLast : hit.point;
                var n = hasHit ? hit.normal : -_vp.Cam.transform.forward;
                _vp.WorldCircle(p, n, _brushRadius, 2f, c);
                _vp.WorldCircle(p, n, _brushRadius * 0.5f, 1f, c);
            }

            if (LeftDownInView(e) && hasHit)
            {
                _strokeActive = true;
                _strokeLast = hit.point;
                _grabPlane = new Plane(-_vp.Cam.transform.forward, hit.point);
                Record("sculpt");
                if (_sculptMode != SculptMode.Grab) AddBump(hit.point);
                e.Use();
            }
            else if (_strokeActive && e.type == EventType.MouseDrag)
            {
                if (_sculptMode == SculptMode.Grab)
                {
                    var ray = _vp.RayAt(e.mousePosition);
                    if (_grabPlane.Raycast(ray, out float dist))
                    {
                        var delta = ray.GetPoint(dist) - _strokeLast;
                        float step = _brushRadius * 0.25f;
                        int steps = Mathf.CeilToInt(delta.magnitude / step);
                        if (steps > 0)
                        {
                            Record("sculpt");
                            for (int i = 0; i < steps; i++)
                            {
                                var off = delta / steps;
                                AddStroke(new SculptStroke { mode = SculptMode.Grab, center = _strokeLast, offset = off, radius = _brushRadius });
                                _strokeLast += off;
                            }
                            Changed(true);
                        }
                    }
                }
                else if (hasHit && Vector3.Distance(hit.point, _strokeLast) > _brushRadius * 0.3f)
                {
                    AddBump(hit.point);
                    _strokeLast = hit.point;
                }
                e.Use();
            }
            else if (_strokeActive && e.rawType == EventType.MouseUp)
            {
                _strokeActive = false;
                Changed(false);
                e.Use();
            }
        }

        void AddBump(Vector3 at)
        {
            Record("sculpt");
            AddStroke(new SculptStroke { mode = _sculptMode, center = at, radius = _brushRadius, strength = _brushRadius * 0.12f * _sculptStrength });
            Changed(true);
        }

        void AddStroke(SculptStroke s)
        {
            M.sculpt.Add(s);
            if (symmetry && Mathf.Abs(s.center.x) > s.radius * 0.5f)
            {
                var m = s.Clone();
                m.center = CritterOps.MirrorX(s.center); m.offset = CritterOps.MirrorX(s.offset);
                M.sculpt.Add(m);
            }
        }

        // ================================================================== skeleton

        int _chainCount = 4;
        float _chainLength = 0.6f;
        Vector3 _chainDirection = Vector3.back;
        bool _moveWithChildren = true;

        void DrawSkeleton()
        {
            M.EnsureRootBone();
            Ui.Section("skeleton");
            Ui.Note("Bones drive the animation. A part either follows one bone rigidly (jaws, shells, claws) or bends smoothly with the bones near it (spines, tails, tentacles).");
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

            Ui.Section("add bones");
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

            var bone = SelectedBone;
            if (bone == null) return;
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
                GUILayout.Label("parent", Ui.Label, GUILayout.Width(Ui.LabelWidth));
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
            {
                axis = (Axis)Ui.LabeledChoice("hinge axis", (int)bone.hingeAxis, "x", "y", "z");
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
            if (GUI.changed)
            {
                Record("edit bone");
                var delta = pos - bone.position;
                bone.name = name; bone.parentId = parent; bone.joint = joint; bone.hingeAxis = axis; bone.minAngles = mn; bone.maxAngles = mx;
                MoveBone(bone, bone.position + delta);
                Changed(Dragging);
            }
            _moveWithChildren = Ui.Toggle("moving a bone moves its children", _moveWithChildren);
            GUI.enabled = bone.parentId >= 0;
            if (Ui.Btn("delete bone")) { Record("delete bone"); CritterOps.DeleteBone(M, bone); selBone = bone.parentId; Changed(); }
            GUI.enabled = true;

            Ui.Section("parts that follow this bone rigidly");
            Ui.Note("Unticked parts bend smoothly with nearby bones. Tick hard parts such as hats, shells, claws and jaws.");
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

        void MoveBone(BoneNode bone, Vector3 to)
        {
            var delta = to - bone.position;
            bone.position = to;
            if (_moveWithChildren && delta != Vector3.zero)
                foreach (var d in CritterOps.Descendants(M, bone.id)) { var db = M.FindBone(d); db.position += delta; Sync(db); }
            Sync(bone);
        }

        /// <summary>Bones as dots joined by lines; returns the id of a bone clicked this event, or -1.</summary>
        int DrawBones(System.Func<BoneNode, Vector3> positionOf)
        {
            var e = Event.current;
            int clicked = -1;
            float best = 10f;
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
            int hit = DrawBones(b => b.position);
            if (hit >= 0) selBone = hit;
        }
    }
}
