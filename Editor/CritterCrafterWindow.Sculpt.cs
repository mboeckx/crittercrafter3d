using UnityEditor;
using UnityEngine;

namespace CritterCrafter.EditorTools
{
    public partial class CritterCrafterWindow
    {
        [SerializeField] SculptMode _sculptMode = SculptMode.Grab;
        [SerializeField] float _brushRadius = 0.12f;
        [SerializeField] float _sculptStrength = 0.5f;
        bool _strokeActive;
        Vector3 _strokeLast;
        Plane _grabPlane;
        int _undoGroup;

        void DrawSculptTab()
        {
            Header("Sculpt (liquify)");
            EditorGUILayout.LabelField("Grab: drag the surface around like Photoshop's liquify. Inflate / Deflate: paint to push the surface out or in.\n" +
                "[ and ] change the brush size. Strokes are stored, so you can still move the shapes afterwards.", EditorStyles.wordWrappedMiniLabel);
            symmetry = EditorGUILayout.ToggleLeft("Symmetry (mirror strokes across X)", symmetry);
            _sculptMode = (SculptMode)GUILayout.Toolbar((int)_sculptMode, new[] { "Grab", "Inflate", "Deflate" });
            _brushRadius = EditorGUILayout.Slider("Brush size", _brushRadius, 0.01f, 1f);
            if (_sculptMode != SculptMode.Grab) _sculptStrength = EditorGUILayout.Slider("Strength", _sculptStrength, 0.05f, 1f);
            EditorGUILayout.LabelField("Strokes", M.sculpt.Count.ToString());
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(M.sculpt.Count == 0))
                {
                    if (GUILayout.Button("Undo (Ctrl+Z)")) Undo.PerformUndo();
                    if (GUILayout.Button("Clear all sculpting") && EditorUtility.DisplayDialog("Critter Crafter", "Remove all sculpt strokes?", "Remove", "Cancel"))
                    {
                        RecordUndo("Clear sculpt"); M.sculpt.Clear(); Changed();
                    }
                }
            }
            EditorGUILayout.HelpBox("Tip: sculpting works on the whole body. Skinning, painting and animation follow automatically.", MessageType.None);
        }

        void SculptSceneGUI(SceneView sv)
        {
            var e = Event.current;
            int id = GUIUtility.GetControlID(FocusType.Passive);
            if (e.type == EventType.Layout) HandleUtility.AddDefaultControl(id);

            if (e.type == EventType.KeyDown && (e.keyCode == KeyCode.LeftBracket || e.keyCode == KeyCode.RightBracket))
            {
                _brushRadius = Mathf.Clamp(_brushRadius * (e.keyCode == KeyCode.LeftBracket ? 0.85f : 1.18f), 0.01f, 1f);
                e.Use(); Repaint(); sv.Repaint();
            }

            bool hasHit = RaycastCreature(e.mousePosition, out var hit);
            if (e.type == EventType.Repaint && (hasHit || _strokeActive))
            {
                var c = _sculptMode == SculptMode.Grab ? Color.cyan : _sculptMode == SculptMode.Inflate ? Color.green : new Color(1f, 0.5f, 0.2f);
                Handles.color = c;
                var p = _strokeActive && _sculptMode == SculptMode.Grab ? _strokeLast : hit.point;
                var n = hasHit ? hit.normal : -sv.camera.transform.forward;
                Handles.DrawWireDisc(p, n, _brushRadius);
                Handles.DrawWireDisc(p, n, _brushRadius * 0.5f);
            }
            if (e.type == EventType.MouseMove) sv.Repaint();
            if (e.alt) return;

            switch (e.type)
            {
                case EventType.MouseDown when e.button == 0 && hasHit:
                    GUIUtility.hotControl = id;
                    _strokeActive = true;
                    Undo.IncrementCurrentGroup();
                    _undoGroup = Undo.GetCurrentGroup();
                    _strokeLast = hit.point;
                    _grabPlane = new Plane(-sv.camera.transform.forward, hit.point);
                    if (_sculptMode != SculptMode.Grab) AddBump(hit.point);
                    e.Use();
                    break;

                case EventType.MouseDrag when _strokeActive && GUIUtility.hotControl == id:
                    if (_sculptMode == SculptMode.Grab)
                    {
                        var ray = HandleUtility.GUIPointToWorldRay(e.mousePosition);
                        if (_grabPlane.Raycast(ray, out float dist))
                        {
                            var target = ray.GetPoint(dist);
                            var delta = target - _strokeLast;
                            float step = _brushRadius * 0.25f;
                            int steps = Mathf.CeilToInt(delta.magnitude / step);
                            if (steps > 0)
                            {
                                RecordUndo("Sculpt");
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
                    break;

                case EventType.MouseUp when _strokeActive:
                    _strokeActive = false;
                    if (GUIUtility.hotControl == id) GUIUtility.hotControl = 0;
                    Undo.CollapseUndoOperations(_undoGroup);
                    Undo.SetCurrentGroupName("Sculpt stroke");
                    Changed(false);
                    e.Use();
                    break;
            }
        }

        void AddBump(Vector3 at)
        {
            RecordUndo("Sculpt");
            AddStroke(new SculptStroke
            {
                mode = _sculptMode, center = at, radius = _brushRadius,
                strength = _brushRadius * 0.12f * _sculptStrength,
            });
            Changed(true);
        }

        /// <summary>Adds a stroke, plus its mirror image when symmetry is on and the stroke is off-centre.</summary>
        void AddStroke(SculptStroke s)
        {
            M.sculpt.Add(s);
            if (symmetry && Mathf.Abs(s.center.x) > s.radius * 0.5f)
            {
                var m = s.Clone();
                m.center = MirrorX(s.center); m.offset = MirrorX(s.offset);
                M.sculpt.Add(m);
            }
        }
    }
}
