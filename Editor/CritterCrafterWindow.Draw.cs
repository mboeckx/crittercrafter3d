using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace CritterCrafter.EditorTools
{
    /// <summary>Build tab drawing tools: tubes drawn in the Scene view and outlines drawn in 2D and pulled up.</summary>
    public partial class CritterCrafterWindow
    {
        bool _airDraw;
        float _airThickness = 0.05f, _airTaper = 0.6f;
        readonly List<Vector3> _airStroke = new List<Vector3>();
        bool _airStroking;
        Vector3 _airPlanePoint, _airPlaneNormal;

        readonly List<Vector2> _padStroke = new List<Vector2>();
        bool _padStroking;
        float _sketchWidth = 0.8f, _sketchHeight = 0.2f;

        void DrawDrawTools()
        {
            bool air = GUILayout.Toggle(_airDraw, _airDraw ? "drawing in the Scene view (click to stop)" : "draw a tube in the Scene view", CritterStyles.Button);
            if (air != _airDraw) { _airDraw = air; if (air) _placing = null; SceneView.RepaintAll(); }
            if (_airDraw)
                EditorGUILayout.HelpBox("Drag in the Scene view to draw a tube. Start on the creature to grow it out of the body. Alt-drag still orbits; Esc stops.", MessageType.None);
            _airThickness = LogSlider("Tube thickness", _airThickness, 0.005f, 0.5f);
            _airTaper = EditorGUILayout.Slider("Pointy ends", _airTaper, 0f, 1f);

            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField("Draw an outline seen from above (front is up), then make it a shape. Its height pulls it up; \"top width\" narrows the top.", EditorStyles.wordWrappedMiniLabel);
            float w = Mathf.Min(LibraryWidth, 320f);
            var pad = GUILayoutUtility.GetRect(w, w * 0.7f, GUILayout.Width(w), GUILayout.Height(w * 0.7f));
            DrawSketchPad(pad);
            _sketchWidth = LogSlider("Pad width", _sketchWidth, 0.05f, 4f);
            _sketchHeight = LogSlider("Height", _sketchHeight, 0.01f, 2f);
            var sel = SelectedShape;
            using (new EditorGUILayout.HorizontalScope())
            {
                GUI.enabled = _padStroke.Count > 3;
                if (GUILayout.Button("Make shape")) MakeSketch(pad.width);
                GUI.enabled = _padStroke.Count > 3 && sel != null && sel.type == ShapeType.Sketch;
                if (GUILayout.Button("Reshape selected")) ReshapeSketch(sel, pad.width);
                GUI.enabled = _padStroke.Count > 0;
                if (GUILayout.Button("Clear", GUILayout.Width(60))) _padStroke.Clear();
                GUI.enabled = true;
            }
        }

        void DrawSketchPad(Rect pad)
        {
            var e = Event.current;
            if (e.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(pad, CritterStyles.Paper);
                EditorGUI.DrawRect(new Rect(pad.center.x, pad.y, 1, pad.height), CritterStyles.Rule);
                EditorGUI.DrawRect(new Rect(pad.x, pad.center.y, pad.width, 1), CritterStyles.Rule);
                GUI.Label(new Rect(pad.center.x + 4, pad.y + 2, 60, 16), "front", EditorStyles.miniLabel);
                if (_padStroke.Count > 1)
                {
                    Handles.color = CritterStyles.Clay;
                    var pts = _padStroke.Select(p => (Vector3)(pad.position + p)).ToList();
                    if (!_padStroking) pts.Add(pts[0]);
                    Handles.DrawAAPolyLine(2f, pts.ToArray());
                }
            }
            switch (e.type)
            {
                case EventType.MouseDown when e.button == 0 && pad.Contains(e.mousePosition):
                    _padStroke.Clear();
                    _padStroke.Add(e.mousePosition - pad.position);
                    _padStroking = true;
                    e.Use();
                    break;
                case EventType.MouseDrag when _padStroking:
                {
                    var p = e.mousePosition - pad.position;
                    p.x = Mathf.Clamp(p.x, 0, pad.width); p.y = Mathf.Clamp(p.y, 0, pad.height);
                    if ((p - _padStroke[_padStroke.Count - 1]).sqrMagnitude > 4f) _padStroke.Add(p);
                    e.Use(); Repaint();
                    break;
                }
                case EventType.MouseUp when _padStroking:
                    _padStroking = false;
                    if (_padStroke.Count < 4) _padStroke.Clear();
                    e.Use(); Repaint();
                    break;
            }
        }

        List<Vector2> PadToOutline() => _padStroke.Select(p => new Vector2(p.x, -p.y)).ToList();

        void MakeSketch(float padWidth)
        {
            var s = CritterOps.SketchFromDrawing(M, PadToOutline(), _sketchWidth / padWidth, _sketchHeight);
            if (s == null) return;
            RecordUndo("Add drawn shape");
            s.position = DefaultSpawnPoint();
            CritterOps.AddShape(M, s, symmetry);
            SelectShape(s.id, false);
            Changed();
        }

        void ReshapeSketch(ShapeNode s, float padWidth)
        {
            var fresh = CritterOps.SketchFromDrawing(M, PadToOutline(), _sketchWidth / padWidth, s.scale.y);
            if (fresh == null) return;
            RecordUndo("Redraw outline");
            s.outline = fresh.outline;
            s.scale = new Vector3(fresh.scale.x, s.scale.y, fresh.scale.z);
            SyncMirror(s);
            Changed();
        }

        void AirDrawSceneGUI(SceneView sv, Event e, int id)
        {
            HandleUtility.AddDefaultControl(id);
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape) { _airDraw = false; _airStroking = false; e.Use(); Repaint(); return; }
            if (e.type == EventType.Repaint && _airStroke.Count > 1)
            {
                Handles.color = CritterStyles.Clay;
                Handles.DrawAAPolyLine(3f, _airStroke.ToArray());
            }
            if (e.type == EventType.MouseDown && e.button == 0 && !e.alt)
            {
                _airStroke.Clear();
                _airPlaneNormal = -sv.camera.transform.forward;
                _airPlanePoint = RaycastCreature(e.mousePosition, out var hit) ? hit.point : sv.pivot;
                _strokeStartGui = e.mousePosition;
                AddAirPoint(e.mousePosition);
                _airStroking = true;
                GUIUtility.hotControl = id;
                e.Use();
                return;
            }
            if (!_airStroking) return;
            if (e.type == EventType.MouseDrag)
            {
                AddAirPoint(e.mousePosition);
                e.Use(); sv.Repaint();
            }
            else if (e.type == EventType.MouseUp)
            {
                _airStroking = false;
                GUIUtility.hotControl = 0;
                var s = CritterOps.SplineFromStroke(M, _airStroke, _airThickness, _airTaper);
                if (s != null)
                {
                    RecordUndo("Draw tube");
                    if (RaycastCreature(_strokeStartGui, out var hit))
                    {
                        var parent = M.FindShape(hit.partId);
                        if (parent != null) { s.color = parent.color; s.boneId = parent.boneId; }
                    }
                    CritterOps.AddShape(M, s, symmetry);
                    SelectShape(s.id, false);
                    Changed();
                }
                _airStroke.Clear();
                e.Use(); Repaint();
            }
        }

        Vector2 _strokeStartGui;

        void AddAirPoint(Vector2 gui)
        {
            var ray = HandleUtility.GUIPointToWorldRay(gui);
            float denom = Vector3.Dot(ray.direction, _airPlaneNormal);
            if (Mathf.Abs(denom) < 1e-5f) return;
            float t = Vector3.Dot(_airPlanePoint - ray.origin, _airPlaneNormal) / denom;
            if (t <= 0) return;
            var p = ray.origin + ray.direction * t;
            if (_airStroke.Count > 0 && (p - _airStroke[_airStroke.Count - 1]).magnitude < HandleUtility.GetHandleSize(p) * 0.02f) return;
            _airStroke.Add(p);
        }
    }
}
