using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace CritterCrafter.App
{
    /// <summary>Build-step drawing tools: tubes drawn in the air and outlines drawn in 2D and pulled up.</summary>
    public partial class CritterApp
    {
        bool _airDraw;
        float _airThickness = 0.05f, _airTaper = 0.6f;
        readonly List<Vector3> _airStroke = new List<Vector3>();
        readonly List<Vector2> _airStrokeGui = new List<Vector2>();
        bool _airStroking;
        Vector3 _airPlanePoint, _airPlaneNormal;

        readonly List<Vector2> _padStroke = new List<Vector2>();
        bool _padStroking;
        float _sketchWidth = 0.8f, _sketchHeight = 0.2f;

        void DrawDrawTools()
        {
            // ---- in the air
            GUILayout.BeginHorizontal();
            if (Ui.Btn(_airDraw ? "stop drawing in the air" : "draw in the air"))
            {
                _airDraw = !_airDraw;
                if (_airDraw) _placing = null;
            }
            GUILayout.EndHorizontal();
            if (_airDraw)
                Ui.Note("Drag in the view to draw a tube. Start on the creature to grow it out of the body; strokes lie on a plane facing the camera.");
            _airThickness = Ui.LogSlider("thickness", _airThickness, 0.005f, 0.5f);
            _airTaper = Ui.Slider("pointy ends", _airTaper, 0f, 1f);

            // ---- 2D outline, pulled up
            GUILayout.Space(8);
            Ui.Note("Draw an outline seen from above (front is up), then make it a shape. Change its height to pull it up; " +
                    "\"top width\" under bend and taper narrows the top.");
            float w = ContentWidth;
            var pad = GUILayoutUtility.GetRect(w, w * 0.7f, GUILayout.Width(w), GUILayout.Height(w * 0.7f));
            DrawSketchPad(pad);
            _sketchWidth = Ui.LogSlider("pad width", _sketchWidth, 0.05f, 4f);
            _sketchHeight = Ui.LogSlider("height", _sketchHeight, 0.01f, 2f);
            var sel = SelectedShape;
            GUILayout.BeginHorizontal();
            GUI.enabled = _padStroke.Count > 3;
            if (Ui.PrimaryBtn("make shape")) MakeSketch(pad.width);
            GUI.enabled = _padStroke.Count > 3 && sel != null && sel.type == ShapeType.Sketch;
            if (Ui.Btn("reshape selected")) ReshapeSketch(sel, pad.width);
            GUI.enabled = _padStroke.Count > 0;
            if (Ui.Btn("clear", GUILayout.Width(60))) _padStroke.Clear();
            GUI.enabled = true;
            GUILayout.EndHorizontal();
        }

        void DrawSketchPad(Rect pad)
        {
            var e = Event.current;
            if (e.type == EventType.Repaint)
            {
                Ui.Rect(pad, Ui.Paper);
                Ui.Rect(new Rect(pad.center.x, pad.y, 1, pad.height), Ui.Rule);   // the middle
                Ui.Rect(new Rect(pad.x, pad.center.y, pad.width, 1), Ui.Rule);
                GUI.Label(new Rect(pad.center.x + 4, pad.y + 2, 60, 16), "front", Ui.Label);
                if (_padStroke.Count > 1)
                {
                    var pts = _padStroke.Select(p => new Vector2(pad.x + p.x, pad.y + p.y)).ToList();
                    Ui.Polyline(pts, 2f, Ui.Clay, !_padStroking);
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
                    e.Use();
                    break;
                }
                case EventType.MouseUp when _padStroking:
                    _padStroking = false;
                    if (_padStroke.Count < 4) _padStroke.Clear();
                    e.Use();
                    break;
            }
        }

        // pad points have y going down; the outline wants the front (+z) up
        List<Vector2> PadToOutline() => _padStroke.Select(p => new Vector2(p.x, -p.y)).ToList();

        void MakeSketch(float padWidth)
        {
            var s = CritterOps.SketchFromDrawing(M, PadToOutline(), _sketchWidth / padWidth, _sketchHeight);
            if (s == null) return;
            Record("add drawn shape");
            s.position = DefaultSpawnPoint();
            CritterOps.AddShape(M, s, symmetry);
            SelectShape(s.id, false);
            Changed();
        }

        void ReshapeSketch(ShapeNode s, float padWidth)
        {
            var fresh = CritterOps.SketchFromDrawing(M, PadToOutline(), _sketchWidth / padWidth, s.scale.y);
            if (fresh == null) return;
            Record("redraw outline");
            s.outline = fresh.outline;
            s.scale = new Vector3(fresh.scale.x, s.scale.y, fresh.scale.z);
            Sync(s);
            Changed();
        }

        /// <summary>Handles a tube stroke drawn in the view. Returns true while the tool owns the mouse.</summary>
        bool DrawStrokeInView(Event e)
        {
            if (e.type == EventType.Repaint && _vp.Area.Contains(e.mousePosition) && !_airStroking)
                GUI.Label(new Rect(e.mousePosition.x + 14, e.mousePosition.y + 8, 200, 20), "draw a tube", Ui.Label);
            if (e.type == EventType.Repaint && _airStrokeGui.Count > 1) Ui.Polyline(_airStrokeGui, Mathf.Max(2f, _airThickness * 2f / _vp.WorldSize(_airPlanePoint, 1f)), Ui.ClaySoft, false);
            if (e.type == EventType.Repaint && _airStrokeGui.Count > 1) Ui.Polyline(_airStrokeGui, 2f, Ui.Clay, false);

            if (LeftDownInView(e))
            {
                _airStroke.Clear(); _airStrokeGui.Clear();
                _airPlaneNormal = -_vp.Cam.transform.forward;
                _airPlanePoint = RaycastCreature(e.mousePosition, out var hit) ? hit.point : _vp.Pivot;
                AddAirPoint(e.mousePosition);
                _airStroking = true;
                e.Use();
                return true;
            }
            if (!_airStroking) return false;
            if (e.type == EventType.MouseDrag)
            {
                if (_airStrokeGui.Count == 0 || (e.mousePosition - _airStrokeGui[_airStrokeGui.Count - 1]).sqrMagnitude > 9f) AddAirPoint(e.mousePosition);
                e.Use();
            }
            else if (e.type == EventType.MouseUp)
            {
                _airStroking = false;
                var s = CritterOps.SplineFromStroke(M, _airStroke, _airThickness, _airTaper);
                if (s != null)
                {
                    Record("draw tube");
                    // a stroke that starts on a part takes its colour and bone
                    if (RaycastCreature(_airStrokeGui[0], out var hit))
                    {
                        var parent = M.FindShape(hit.partId);
                        if (parent != null) { s.color = parent.color; s.boneId = parent.boneId; }
                    }
                    CritterOps.AddShape(M, s, symmetry);
                    SelectShape(s.id, false);
                    Changed();
                }
                _airStroke.Clear(); _airStrokeGui.Clear();
                e.Use();
            }
            return true;
        }

        void AddAirPoint(Vector2 gui)
        {
            var ray = _vp.RayAt(gui);
            float denom = Vector3.Dot(ray.direction, _airPlaneNormal);
            if (Mathf.Abs(denom) < 1e-5f) return;
            float t = Vector3.Dot(_airPlanePoint - ray.origin, _airPlaneNormal) / denom;
            if (t <= 0) return;
            _airStroke.Add(ray.origin + ray.direction * t);
            _airStrokeGui.Add(gui);
        }
    }
}
