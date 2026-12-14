using System.Linq;
using UnityEngine;

namespace CritterCrafter.App
{
    public partial class CritterApp
    {
        SculptMode _sculptMode = SculptMode.Grab;
        float _brushRadius = 0.12f;
        float _sculptStrength = 0.5f;
        const float SculptMin = 0.002f, SculptMax = 1.5f, PaintMin = 0.001f, PaintMax = 0.8f;
        bool _strokeActive;
        Vector3 _strokeLast;
        Plane _grabPlane;

        void DrawSculpt()
        {
            Ui.Section("sculpt (liquify)");
            Ui.Note(Ui.Touch ? "Grab drags the surface around, like liquify. Inflate and deflate push it out or in as you paint. Start a drag off the creature to turn the view."
                             : "Grab drags the surface around, like liquify. Inflate and deflate push it out or in as you paint. [ and ] change the brush size.");
            symmetry = Ui.Toggle("symmetry (mirror strokes across the middle)", symmetry);
            _sculptMode = (SculptMode)Ui.Choice((int)_sculptMode, "grab", "inflate", "deflate");
            _brushRadius = Ui.LogSlider("brush size", _brushRadius, SculptMin, SculptMax);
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
            if (e.type == EventType.Repaint && (hasHit || _strokeActive) && (!Ui.Touch || _strokeActive))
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
    }
}
