using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace CritterCrafter.App
{
    public partial class CritterApp
    {
        enum PaintTool { Brush, Erase, Gradient, Fill }
        PaintTool _paintTool;
        Color _paintColor = new Color(0.85f, 0.35f, 0.3f), _paintColor2 = new Color(0.98f, 0.85f, 0.45f);
        float _paintRadius = 0.04f, _paintHardness = 0.6f, _paintOpacity = 1f;
        BrushShape _brushShape;
        bool _paintMirror, _eraseOnlyColor;
        Color _eraseColor = new Color(0.85f, 0.35f, 0.3f);
        float _eraseTolerance = 0.25f;
        GradientForm _gradientForm;
        readonly HashSet<int> _paintParts = new HashSet<int>();
        bool _painting, _dragGradient;
        Vector3 _lastDab, _gradStart, _gradEnd;
        int _gradPart;
        static readonly int[] TexSizes = { 256, 512, 1024, 2048 };
        static readonly string[] BrushShapeNames = { "round", "square", "flat", "star", "spray" };

        void DrawPaint()
        {
            Ui.Section("paint");
            _paintTool = (PaintTool)Ui.Choice((int)_paintTool, "brush", "eraser", "gradient", "fill");
            if (_paintTool != PaintTool.Erase && Ui.ColorRow(_paintTool == PaintTool.Gradient ? "start colour" : "colour", _paintColor, out var sw))
                _picker.Open(new Rect(sw.position + _panelOrigin - _scroll, sw.size), _paintColor, (c, final) => _paintColor = c);
            if (_paintTool == PaintTool.Gradient)
            {
                if (Ui.ColorRow("end colour", _paintColor2, out var sw2))
                    _picker.Open(new Rect(sw2.position + _panelOrigin - _scroll, sw2.size), _paintColor2, (c, final) => _paintColor2 = c);
                _gradientForm = (GradientForm)Ui.LabeledChoice("form", (int)_gradientForm, "linear", "radial", "mirrored");
                if (Ui.Btn("swap colours")) { var t = _paintColor; _paintColor = _paintColor2; _paintColor2 = t; }
                if (Ui.Touch)
                {
                    _gradientEverywhere = Ui.Toggle("cover the whole creature", _gradientEverywhere);
                    Ui.Note("Drag across a part: where you touch is the start colour, where you let go the end colour. Radial goes outwards from where you touch.");
                }
                else Ui.Note("Drag across a part: where you press is the start colour, where you let go the end colour. " +
                        "Radial goes outwards from where you press. Shift-drag covers the whole creature.");
            }
            if (_paintTool == PaintTool.Brush || _paintTool == PaintTool.Erase)
            {
                _brushShape = (BrushShape)Ui.LabeledChoice("shape", (int)_brushShape, BrushShapeNames);
                _paintRadius = Ui.LogSlider("brush size", _paintRadius, PaintMin, PaintMax);
                _paintHardness = Ui.Slider(_brushShape == BrushShape.Spray ? "density" : "hardness", _paintHardness, 0f, 1f);
                _paintOpacity = Ui.Slider(_paintTool == PaintTool.Erase ? "strength" : "opacity", _paintOpacity, 0.02f, 1f);
                _paintMirror = Ui.Toggle("mirror (paint both sides)", _paintMirror);
                if (_paintTool == PaintTool.Erase)
                {
                    _eraseOnlyColor = Ui.Toggle("only erase one colour", _eraseOnlyColor);
                    if (_eraseOnlyColor)
                    {
                        if (Ui.ColorRow("  that colour", _eraseColor, out var sw3))
                            _picker.Open(new Rect(sw3.position + _panelOrigin - _scroll, sw3.size), _eraseColor, (c, final) => _eraseColor = c);
                        _eraseTolerance = Ui.Slider("  tolerance", _eraseTolerance, 0.02f, 1f);
                        Ui.Note(Ui.Touch ? "Use the colour picker tool over the view, then tap the colour to erase." : "Alt-click the creature to pick the colour to erase.");
                    }
                    Ui.Note("The eraser brings back the colour under your brush strokes (the part colour, fill or gradient).");
                }
                else Ui.Note(Ui.Touch ? "Drag on the creature to paint. Start off the creature to turn the view instead." : "Drag on the creature to paint. [ and ] change the size; alt-click picks a colour.");
            }
            else if (_paintTool == PaintTool.Fill) Ui.Note(Ui.Touch ? "Tap a part to fill it." : "Click a part to fill it. Shift-click fills the whole creature.");

            Ui.Section(_paintParts.Count == 0 ? "paint on: all parts" : $"paint on: {_paintParts.Count} part(s)");
            Ui.Note(Ui.Touch ? "Tick parts to keep the brush on them, or use the target tool over the view and tap them." : "Tick parts to keep the brush on them, or ctrl-click parts in the view.");
            foreach (var s in M.shapes.Where(x => x.IsAdditive && x.visible).ToList()) PartToggle(s.id, s.name);
            foreach (var e in M.eyes.Where(x => x.visible).ToList()) PartToggle(e.id + CritterModel.EyePartOffset, e.name + "  (eye)");
            if (_paintParts.Count > 0 && Ui.Btn("paint everywhere again")) _paintParts.Clear();

            Ui.Section("fill and clear");
            GUILayout.BeginHorizontal();
            if (Ui.Btn(_paintParts.Count == 0 ? "fill everything" : "fill ticked parts"))
            {
                if (_paintParts.Count == 0) FillPart(-1); else foreach (var p in _paintParts.ToList()) FillPart(p);
            }
            GUI.enabled = M.paint.dabs.Count > 0;
            if (Ui.Btn("clear all paint")) { Record("clear paint"); M.paint.dabs.Clear(); Rebake(); }
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            GUILayout.Label($"{M.paint.dabs.Count} strokes and fills stored", Ui.MutedLabel);

            DrawStyle();

            Ui.Section("texture");
            int idx = Mathf.Max(0, System.Array.IndexOf(TexSizes, M.paint.textureSize));
            int n = Ui.LabeledChoice("size", idx, TexSizes.Select(t => t.ToString()).ToArray());
            if (n != idx) { Record("texture size"); M.paint.textureSize = TexSizes[n]; Changed(); }
            Ui.Note("Paint sticks to the parts in 3D, so you can keep editing shapes; the texture is re-baked for you.");
        }

        void PartToggle(int partId, string label)
        {
            bool on = _paintParts.Contains(partId);
            bool n = Ui.Toggle(label, on);
            if (n == on) return;
            if (n) _paintParts.Add(partId); else _paintParts.Remove(partId);
        }

        void DrawStyle()
        {
            var st = M.style ?? (M.style = new StyleSettings());
            Ui.Section("look");
            Ui.Note("A hand-made finish on top of your paint: watercolour washes, ink lines and an outline. Your paint is kept as it is.");
            int look = Ui.Choice(st.watercolor ? 1 : 0, "plain colour", "watercolour");
            if (look != (st.watercolor ? 1 : 0)) { Record("watercolour"); st.watercolor = look == 1; StyleChanged(); }
            if (st.watercolor)
            {
                StyleSlider("thin washes", ref st.wash);
                StyleSlider("bleed", ref st.bleed);
                StyleSlider("pooled edges", ref st.edgeDarkening);
                StyleSlider("painted shading", ref st.paintedShading);
                StyleSlider("blotchiness", ref st.unevenness);
                StyleSlider("grain", ref st.granulation);
                ColorField("paper", st.paperColor, "paper colour", c => st.paperColor = c);
                if (Ui.Btn("reshuffle the brush marks")) { Record("reshuffle"); st.seed++; StyleChanged(); }
            }
            GUILayout.Space(6);
            bool lines = Ui.Toggle("ink lines on the texture", st.inkLines);
            if (lines != st.inkLines) { Record("ink lines"); st.inkLines = lines; StyleChanged(); }
            if (st.inkLines)
            {
                StyleToggle("  where colours meet", ref st.inkColorEdges);
                StyleToggle("  around eyes and hard parts", ref st.inkPartEdges);
                StyleToggle("  in folds", ref st.inkCreases);
                StyleSlider("line width", ref st.inkWidth);
                StyleSlider("brush weight", ref st.inkWobble);
            }
            bool outline = Ui.Toggle("outline around the silhouette", st.outline);
            if (outline != st.outline) { Record("outline"); st.outline = outline; StyleChanged(); }
            if (st.outline) StyleSlider("outline width", ref st.outlineWidth);
            if (st.inkLines || st.outline) ColorField("ink", st.inkColor, "ink colour", c => st.inkColor = c);
            GUILayout.Space(4);
            if (Ui.Btn("storybook preset"))
            {
                Record("storybook preset");
                M.style = new StyleSettings { watercolor = true, inkLines = true, outline = true, seed = st.seed };
                StyleChanged();
            }
        }

        void StyleSlider(string label, ref float value)
        {
            float v = Ui.Slider(label, value, 0f, 1f);
            if (Mathf.Approximately(v, value)) return;
            Record(label); value = v; StyleChanged();
        }

        void StyleToggle(string label, ref bool value)
        {
            bool v = Ui.Toggle(label, value);
            if (v == value) return;
            Record(label); value = v; StyleChanged();
        }

        void StyleChanged() => Changed(Dragging);

        void FillPart(int partId)
        {
            Record("fill");
            var c = _paintColor; c.a = 1f;
            if (partId < 0)
            {
                M.paint.dabs.Clear();
                foreach (var s in M.shapes) s.color = c;
            }
            else
            {
                M.paint.dabs.RemoveAll(d => d.filterPartId == partId);
                M.paint.dabs.Add(PaintDab.Fill(partId, c));
            }
            Rebake();
        }

        void Rebake()
        {
            _dirty = true;
            var b = _preview.Current;
            if (b?.canvas != null && b.snapshot.paint.textureSize == M.paint.textureSize)
            {
                b.canvas.BakeAll(M);
                _preview.UploadTextureRect(new RectInt(0, 0, b.canvas.size, b.canvas.size));
            }
            else Changed();
        }

        void PaintView()
        {
            var e = Event.current;
            bool hasHit = RaycastCreature(e.mousePosition, out var hit);
            bool brush = _paintTool == PaintTool.Brush || _paintTool == PaintTool.Erase;
            if (e.type == EventType.Repaint && hasHit && (!Ui.Touch || PointerDown))
            {
                if (brush && !PaintTapTool)
                {
                    var ring = _paintTool == PaintTool.Erase ? Ui.Paper : _paintColor;
                    DrawBrushOutline(hit.point, hit.normal, ring);
                    if (_paintMirror)
                    {
                        var mp = CritterOps.MirrorX(hit.point);
                        if (Vector3.Distance(mp, hit.point) > _paintRadius * 0.5f) DrawBrushOutline(mp, CritterOps.MirrorX(hit.normal), ring);
                    }
                }
                CursorLabel(PartName(hit.partId).ToLowerInvariant(), 240);
            }
            if (e.type == EventType.Repaint && _dragGradient)
            {
                _vp.WorldLine(_gradStart, _gradEnd, 3f, Ui.Ink);
                Ui.Dot(_vp.ToGui2(_gradStart), 6f, _paintColor);
                Ui.Dot(_vp.ToGui2(_gradEnd), 6f, _paintColor2);
                if (_gradientForm == GradientForm.Radial)
                    _vp.WorldCircle(_gradStart, -_vp.Cam.transform.forward, Vector3.Distance(_gradStart, _gradEnd), 1f, Ui.Ink);
            }

            if (LeftDownInView(e) && hasHit && !PaintTapTool)
            {
                if (e.alt)
                {
                    var picked = ColorAt(hit);
                    if (_paintTool == PaintTool.Erase) { _eraseColor = picked; _eraseOnlyColor = true; }
                    else _paintColor = picked;
                }
                else if (e.control || e.command)
                {
                    if (!_paintParts.Remove(hit.partId)) _paintParts.Add(hit.partId);
                }
                else if (_paintTool == PaintTool.Fill)
                {
                    if (e.shift) FillPart(-1);
                    else FillPart(hit.partId);
                }
                else if (_paintTool == PaintTool.Gradient)
                {
                    _dragGradient = true;
                    _gradStart = _gradEnd = hit.point;
                    _gradPart = hit.partId;
                    _gradPlane = new Plane(-_vp.Cam.transform.forward, hit.point);
                }
                else
                {
                    _painting = true;
                    Record("paint");
                    AddDab(hit);
                }
                e.Use();
            }
            else if (_dragGradient && e.type == EventType.MouseDrag)
            {
                var ray = _vp.RayAt(e.mousePosition);
                if (hasHit) _gradEnd = hit.point;
                else if (_gradPlane.Raycast(ray, out float d)) _gradEnd = ray.GetPoint(d);
                e.Use();
            }
            else if (_dragGradient && e.rawType == EventType.MouseUp)
            {
                _dragGradient = false;
                if (Vector3.Distance(_gradStart, _gradEnd) > 1e-4f) AddGradient(e.shift || (Ui.Touch && _gradientEverywhere));
                e.Use();
            }
            else if (_painting && e.type == EventType.MouseDrag)
            {
                if (hasHit && Vector3.Distance(hit.point, _lastDab) > _paintRadius * (_brushShape == BrushShape.Spray ? 0.5f : 0.25f)) AddDab(hit);
                e.Use();
            }
            else if (_painting && e.rawType == EventType.MouseUp) { _painting = false; e.Use(); }
        }

        Plane _gradPlane;

        void DrawBrushOutline(Vector3 p, Vector3 n, Color c)
        {
            if (_brushShape == BrushShape.Round || _brushShape == BrushShape.Spray)
            {
                _vp.WorldCircle(p, n, _paintRadius, 2f, c);
                _vp.WorldCircle(p, n, _paintRadius * Mathf.Lerp(0.2f, 1f, _paintHardness), 1f, Ui.Ink);
                return;
            }
            // the outline of the shaped nib, as the canvas will stamp it
            var up = BrushUp(n); var side = Vector3.Cross(n, up);
            var pts = new List<Vector3>();
            const int N = 60;
            for (int i = 0; i < N; i++)
            {
                float a = i * Mathf.PI * 2f / N;
                float cu = Mathf.Cos(a), sv = Mathf.Sin(a), r;
                switch (_brushShape)
                {
                    case BrushShape.Square: r = 1f / Mathf.Max(Mathf.Abs(cu), Mathf.Abs(sv)); break;
                    case BrushShape.Flat: r = 1f / Mathf.Sqrt(cu * cu + sv * sv / 0.09f); break;
                    default: { float k = Mathf.Abs(Mathf.Cos(2.5f * a)); r = 0.42f + 0.58f * k * k * k; break; }
                }
                pts.Add(p + (up * cu + side * sv) * r * _paintRadius);
            }
            for (int i = 0; i < N; i++) _vp.WorldLine(pts[i], pts[(i + 1) % N], 2f, c);
        }

        /// <summary>Shaped brushes stand upright on screen: the camera's up, laid onto the surface.</summary>
        Vector3 BrushUp(Vector3 n)
        {
            var up = _vp.Cam.transform.up;
            up -= n * Vector3.Dot(up, n);
            if (up.sqrMagnitude < 1e-6f) up = _vp.Cam.transform.right - n * Vector3.Dot(_vp.Cam.transform.right, n);
            return up.normalized;
        }

        /// <summary>The painted colour under a hit (for the colour pickers).</summary>
        Color ColorAt(MeshHit hit)
        {
            var canvas = _preview.Current?.canvas;
            if (canvas != null && canvas.TrySample(hit.point, hit.partId, out var c)) return c;
            if (hit.partId < CritterModel.EyePartOffset) { var s = M.FindShape(hit.partId); if (s != null) return s.color; }
            return _paintColor;
        }

        /// <summary>The part on the other side of the mirror (or the part itself if it sits on the middle).</summary>
        int MirrorPart(int partId)
        {
            if (partId < 0) return partId;
            if (partId >= CritterModel.EyePartOffset)
            {
                var e = M.FindEye(partId - CritterModel.EyePartOffset);
                return e != null && e.mirrorPartnerId >= 0 ? e.mirrorPartnerId + CritterModel.EyePartOffset : partId;
            }
            var s = M.FindShape(partId);
            return s != null && s.mirrorPartnerId >= 0 ? s.mirrorPartnerId : partId;
        }

        void AddGradient(bool everywhere)
        {
            if (!M.TryGetPartXform(_gradPart, out var xf)) return;
            Record("gradient");
            var a = _paintColor; a.a = 1f; var b = _paintColor2; b.a = 1f;
            var filters = everywhere ? new List<int> { -1 } : _paintParts.Count > 0 ? _paintParts.ToList() : new List<int> { _gradPart };
            if (everywhere) M.paint.dabs.RemoveAll(d => d.IsFill);
            foreach (var f in filters)
            {
                if (f >= 0) M.paint.dabs.RemoveAll(d => d.filterPartId == f && d.IsFill);
                M.paint.dabs.Add(PaintDab.Gradient(_gradPart, f, xf.InverseTransformPoint(_gradStart), xf.InverseTransformPoint(_gradEnd), a, b, _gradientForm));
            }
            Rebake();
        }

        void AddDab(MeshHit hit)
        {
            Record("paint");
            _lastDab = hit.point;
            var canvas = _preview.Current?.canvas;
            RectInt? dirtyAll = null;
            void Stamp(int part, Vector3 point, Vector3 normal, Vector3 up, bool mirrored)
            {
                if (!M.TryGetPartXform(part, out var xf)) return;
                var color = _paintColor; color.a = _paintOpacity;
                var filters = _paintParts.Count == 0 ? new List<int> { -1 } : _paintParts.Select(f => mirrored ? MirrorPart(f) : f).Distinct().ToList();
                foreach (var f in filters)
                {
                    var dab = new PaintDab
                    {
                        anchorPartId = part, filterPartId = f, localPos = xf.InverseTransformPoint(point),
                        radius = _paintRadius, hardness = _paintHardness, color = color,
                        kind = _paintTool == PaintTool.Erase ? PaintKind.Erase : PaintKind.Paint,
                        shape = _brushShape,
                        localNormal = xf.InverseTransformDirection(normal), localAxis = xf.InverseTransformDirection(up),
                        seed = M.paint.dabs.Count,
                    };
                    if (_paintTool == PaintTool.Erase && _eraseOnlyColor) { dab.matchColor = _eraseColor; dab.matchTolerance = _eraseTolerance; }
                    M.paint.dabs.Add(dab);
                    if (canvas != null && canvas.ApplyDab(M, dab, out var dirty))
                        dirtyAll = dirtyAll.HasValue ? Union(dirtyAll.Value, dirty) : dirty;
                }
            }
            var n = hit.normal.normalized;
            var up = BrushUp(n);
            Stamp(hit.partId, hit.point, n, up, false);
            if (_paintMirror)
            {
                var mp = CritterOps.MirrorX(hit.point);
                if (Vector3.Distance(mp, hit.point) > _paintRadius * 0.5f)
                    Stamp(MirrorPart(hit.partId), mp, CritterOps.MirrorX(n), CritterOps.MirrorX(up), true);
            }
            if (dirtyAll.HasValue) _preview.UploadTextureRect(dirtyAll.Value);
        }

        static RectInt Union(RectInt a, RectInt b)
        {
            int x0 = Mathf.Min(a.xMin, b.xMin), y0 = Mathf.Min(a.yMin, b.yMin);
            return new RectInt(x0, y0, Mathf.Max(a.xMax, b.xMax) - x0, Mathf.Max(a.yMax, b.yMax) - y0);
        }
    }
}
