using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace CritterCrafter.EditorTools
{
    public partial class CritterCrafterWindow
    {
        enum PaintTool { Brush, Erase, Gradient, Fill }
        [SerializeField] PaintTool _paintTool;
        [SerializeField] Color _paintColor = new Color(0.9f, 0.4f, 0.2f, 1f);
        [SerializeField] Color _paintColor2 = new Color(0.98f, 0.85f, 0.45f, 1f);
        [SerializeField] float _paintRadius = 0.04f;
        [SerializeField] float _paintHardness = 0.6f;
        [SerializeField] float _paintOpacity = 1f;
        [SerializeField] BrushShape _brushShape;
        [SerializeField] bool _paintMirror, _eraseOnlyColor;
        [SerializeField] Color _eraseColor = new Color(0.9f, 0.4f, 0.2f, 1f);
        [SerializeField] float _eraseTolerance = 0.25f;
        [SerializeField] GradientForm _gradientForm;
        [SerializeField] List<int> _paintParts = new List<int>();
        Vector3 _lastDab, _gradStart, _gradEnd;
        int _gradPart;
        bool _painting, _dragGradient;
        const float PaintMin = 0.001f, PaintMax = 0.8f;
        static readonly int[] TexSizes = { 256, 512, 1024, 2048, 4096 };

        /// <summary>A slider with a logarithmic track, so tiny brushes are as easy to set as big ones.</summary>
        internal static float LogSlider(string label, float value, float min, float max)
        {
            var r = EditorGUILayout.GetControlRect();
            r = EditorGUI.PrefixLabel(r, new GUIContent(label));
            var slider = new Rect(r.x, r.y, r.width - 58, r.height);
            var field = new Rect(r.xMax - 52, r.y, 52, r.height);
            float lmin = Mathf.Log(min), lmax = Mathf.Log(max);
            float pos = (Mathf.Log(Mathf.Clamp(value, min, max)) - lmin) / (lmax - lmin);
            EditorGUI.BeginChangeCheck();
            pos = GUI.HorizontalSlider(slider, pos, 0f, 1f);
            if (EditorGUI.EndChangeCheck()) value = Mathf.Exp(lmin + pos * (lmax - lmin));
            int indent = EditorGUI.indentLevel; EditorGUI.indentLevel = 0;
            value = EditorGUI.FloatField(field, value);
            EditorGUI.indentLevel = indent;
            return Mathf.Clamp(value, min, max);
        }

        void DrawPaintTab()
        {
            Header("Paint");
            _paintTool = (PaintTool)Choice((int)_paintTool, "brush", "eraser", "gradient", "fill");
            if (_paintTool != PaintTool.Erase) _paintColor = EditorGUILayout.ColorField(_paintTool == PaintTool.Gradient ? "Start colour" : "Colour", _paintColor);
            if (_paintTool == PaintTool.Gradient)
            {
                _paintColor2 = EditorGUILayout.ColorField("End colour", _paintColor2);
                _gradientForm = (GradientForm)EditorGUILayout.EnumPopup("Form", _gradientForm);
                CritterStyles.Note("Drag across a part in the Scene view: start colour where you press, end colour where you let go. Shift-drag covers the whole creature.");
            }
            if (_paintTool == PaintTool.Brush || _paintTool == PaintTool.Erase)
            {
                _brushShape = (BrushShape)EditorGUILayout.EnumPopup("Shape", _brushShape);
                _paintRadius = LogSlider("Brush size", _paintRadius, PaintMin, PaintMax);
                _paintHardness = EditorGUILayout.Slider(_brushShape == BrushShape.Spray ? "Density" : "Hardness", _paintHardness, 0f, 1f);
                _paintOpacity = EditorGUILayout.Slider(_paintTool == PaintTool.Erase ? "Strength" : "Opacity", _paintOpacity, 0.02f, 1f);
                _paintMirror = EditorGUILayout.Toggle(new GUIContent("Mirror", "Paint both sides of the creature at once"), _paintMirror);
                if (_paintTool == PaintTool.Erase)
                {
                    _eraseOnlyColor = EditorGUILayout.Toggle("Only erase one colour", _eraseOnlyColor);
                    if (_eraseOnlyColor)
                    {
                        _eraseColor = EditorGUILayout.ColorField("  That colour", _eraseColor);
                        _eraseTolerance = EditorGUILayout.Slider("  Tolerance", _eraseTolerance, 0.02f, 1f);
                    }
                    EditorGUILayout.LabelField("Brings back the colour under the brush strokes (part colour, fill or gradient).", EditorStyles.miniLabel);
                }
                else EditorGUILayout.LabelField("Drag on the creature to paint. [ and ] change the size.", EditorStyles.miniLabel);
            }
            else if (_paintTool == PaintTool.Fill) EditorGUILayout.LabelField("Click a part to fill it. Shift-click fills the whole creature.", EditorStyles.miniLabel);

            Header(_paintParts.Count == 0 ? "Paint on: all parts" : $"Paint on: {_paintParts.Count} selected part(s)");
            CritterStyles.Note("Tick parts to keep the brush on them, or Ctrl/Cmd-click parts in the Scene view.");
            foreach (var s in M.shapes.Where(x => x.IsAdditive && x.visible)) PartToggle(s.id, s.name);
            foreach (var e in M.eyes.Where(x => x.visible)) PartToggle(e.id + CritterModel.EyePartOffset, e.name + "  (eye)");
            if (_paintParts.Count > 0 && GUILayout.Button("clear part selection (paint everywhere)")) _paintParts.Clear();

            Header("Fill & clear");
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(_paintParts.Count == 0 ? "Fill everything" : "Fill selected parts"))
                {
                    if (_paintParts.Count == 0) FillPart(-1); else foreach (var p in _paintParts.ToList()) FillPart(p);
                }
                if (GUILayout.Button("clear all paint") && EditorUtility.DisplayDialog("Critter Crafter", "Remove all brush strokes and fills? Part base colours stay.", "Clear", "Cancel"))
                {
                    RecordUndo("Clear paint"); M.paint.dabs.Clear(); RebakeTexture();
                }
            }
            EditorGUILayout.LabelField($"{M.paint.dabs.Count} strokes/fills stored", EditorStyles.miniLabel);

            DrawStyleSection();

            Header("Texture");
            int idx = Mathf.Max(0, System.Array.IndexOf(TexSizes, M.paint.textureSize));
            int nidx = EditorGUILayout.Popup("Texture size", idx, TexSizes.Select(t => t + " x " + t).ToArray());
            if (nidx != idx) { RecordUndo("Texture size"); M.paint.textureSize = TexSizes[nidx]; Changed(); }
            CritterStyles.Note("Paint sticks to the parts in 3D, so you can keep editing shapes; the texture is re-baked for you.");
        }

        // ------------------------------------------------------------------ style

        void DrawStyleSection()
        {
            var st = M.style ?? (M.style = new StyleSettings());
            Header("Look");
            CritterStyles.Note("A hand-made finish on top of your paint: watercolour washes, ink lines and an outline. " +
                               "Your paint is kept as it is, so you can switch any of it off again.");

            int look = Choice(st.watercolor ? 1 : 0, "plain colour", "watercolour");
            if (look != (st.watercolor ? 1 : 0)) { RecordUndo("Watercolour"); st.watercolor = look == 1; StyleChanged(); }
            if (st.watercolor)
            {
                StyleSlider("Thin washes", "How far the colours thin out so the paper shows through", ref st.wash);
                StyleSlider("Bleed", "Soft, ragged borders where colours run into each other", ref st.bleed);
                StyleSlider("Pooled edges", "Pigment collecting into darker rims where colours meet", ref st.edgeDarkening);
                StyleSlider("Painted shading", "A darker wash on the side away from the light and in folds; paper left white on top", ref st.paintedShading);
                StyleSlider("Blotchiness", "Uneven, blotchy washes", ref st.unevenness);
                StyleSlider("Grain", "Pigment grain and paper texture", ref st.granulation);
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUI.BeginChangeCheck();
                    var paper = EditorGUILayout.ColorField(new GUIContent("Paper"), st.paperColor, false, false, false);
                    if (EditorGUI.EndChangeCheck()) { RecordUndo("Paper colour"); st.paperColor = paper; StyleChanged(); }
                    if (GUILayout.Button(new GUIContent("reshuffle", "Same settings, different blotches and brush marks"), GUILayout.Width(80)))
                    { RecordUndo("Reshuffle"); st.seed++; StyleChanged(); }
                }
            }

            GUILayout.Space(6);
            EditorGUI.BeginChangeCheck();
            bool lines = EditorGUILayout.ToggleLeft(new GUIContent("Ink lines on the texture", "Drawn into the texture, so they work in any shader and engine"), st.inkLines);
            if (EditorGUI.EndChangeCheck()) { RecordUndo("Ink lines"); st.inkLines = lines; StyleChanged(); }
            if (st.inkLines)
            {
                using (new EditorGUI.IndentLevelScope())
                {
                    StyleToggle("where colours meet", "Along hard-edged paint and fills", ref st.inkColorEdges);
                    StyleToggle("around eyes and hard parts", "Eyes and parts joined with Hard blending", ref st.inkPartEdges);
                    StyleToggle("in folds", "Creases where parts meet or the body folds", ref st.inkCreases);
                    StyleSlider("Line width", null, ref st.inkWidth);
                    StyleSlider("Brush weight", "Lines swell and thin like a brush pen", ref st.inkWobble);
                }
            }
            EditorGUI.BeginChangeCheck();
            bool outline = EditorGUILayout.ToggleLeft(new GUIContent("Outline around the silhouette",
                "An extra mesh that draws the outer contour from every angle (inverted hull). Works in Built-in, URP and HDRP."), st.outline);
            if (EditorGUI.EndChangeCheck()) { RecordUndo("Outline"); st.outline = outline; StyleChanged(); }
            if (st.outline)
                using (new EditorGUI.IndentLevelScope())
                    StyleSlider("Outline width", null, ref st.outlineWidth);
            if (st.inkLines || st.outline)
            {
                EditorGUI.BeginChangeCheck();
                var ink = EditorGUILayout.ColorField(new GUIContent("Ink"), st.inkColor, false, false, false);
                if (EditorGUI.EndChangeCheck()) { RecordUndo("Ink colour"); st.inkColor = ink; StyleChanged(); }
            }

            GUILayout.Space(4);
            if (GUILayout.Button(new GUIContent("storybook preset", "Watercolour washes with painted shading, ink lines and a heavier outer outline")))
            {
                RecordUndo("Storybook preset");
                int seed = st.seed;
                M.style = new StyleSettings { watercolor = true, inkLines = true, outline = true, seed = seed };
                StyleChanged();
            }
        }

        void StyleSlider(string label, string tip, ref float value)
        {
            EditorGUI.BeginChangeCheck();
            float v = EditorGUILayout.Slider(new GUIContent(label, tip), value, 0f, 1f);
            if (EditorGUI.EndChangeCheck()) { RecordUndo(label); value = v; StyleChanged(); }
        }

        void StyleToggle(string label, string tip, ref bool value)
        {
            EditorGUI.BeginChangeCheck();
            bool v = EditorGUILayout.ToggleLeft(new GUIContent(label, tip), value);
            if (EditorGUI.EndChangeCheck()) { RecordUndo(label); value = v; StyleChanged(); }
        }

        /// <summary>Style edits re-bake in the background: a quick draft while a slider is dragged, full quality on release.</summary>
        void StyleChanged() => Changed(Dragging);

        void PartToggle(int partId, string label)
        {
            bool on = _paintParts.Contains(partId);
            bool n = EditorGUILayout.ToggleLeft(label, on);
            if (n == on) return;
            if (n) _paintParts.Add(partId); else _paintParts.Remove(partId);
        }

        void FillPart(int partId)
        {
            RecordUndo("Fill");
            var c = _paintColor; c.a = 1f;
            if (partId < 0)
            {
                // whole creature: reset to clean base colours
                M.paint.dabs.Clear();
                foreach (var s in M.shapes) s.color = c;
            }
            else
            {
                M.paint.dabs.RemoveAll(d => d.filterPartId == partId);
                M.paint.dabs.Add(PaintDab.Fill(partId, c));
            }
            RebakeTexture();
        }

        void RebakeTexture()
        {
            EditorUtility.SetDirty(asset);
            var b = _preview?.Current;
            if (b?.canvas != null)
            {
                b.canvas.BakeAll(M);
                _preview.UploadTextureRect(new RectInt(0, 0, b.canvas.size, b.canvas.size));
            }
            else Changed();
            SceneView.RepaintAll();
        }

        void PaintSceneGUI(SceneView sv)
        {
            var e = Event.current;
            int id = GUIUtility.GetControlID(FocusType.Passive);
            if (e.type == EventType.Layout) HandleUtility.AddDefaultControl(id);
            if (e.type == EventType.KeyDown && (e.keyCode == KeyCode.LeftBracket || e.keyCode == KeyCode.RightBracket))
            {
                _paintRadius = Mathf.Clamp(_paintRadius * (e.keyCode == KeyCode.LeftBracket ? 0.85f : 1.18f), PaintMin, PaintMax);
                e.Use(); Repaint(); sv.Repaint();
            }
            bool hasHit = RaycastCreature(e.mousePosition, out var hit);
            if (e.type == EventType.Repaint && hasHit)
            {
                Handles.color = _paintColor;
                if (_paintTool == PaintTool.Brush || _paintTool == PaintTool.Erase)
                {
                    if (_paintTool == PaintTool.Erase) Handles.color = Color.white;
                    Handles.DrawWireDisc(hit.point, hit.normal, _paintRadius);
                    Handles.DrawWireDisc(hit.point, hit.normal, _paintRadius * Mathf.Max(_paintHardness, 0.05f));
                    if (_paintMirror) Handles.DrawWireDisc(CritterOps.MirrorX(hit.point), CritterOps.MirrorX(hit.normal), _paintRadius);
                }
                else if (_paintTool == PaintTool.Fill) Handles.Label(hit.point, "Fill " + PartName(hit.partId), EditorStyles.whiteBoldLabel);
            }
            if (e.type == EventType.MouseMove) sv.Repaint();
            if (e.alt) return;

            if (e.type == EventType.MouseDown && e.button == 0 && hasHit && (e.control || e.command))
            {
                if (_paintParts.Contains(hit.partId)) _paintParts.Remove(hit.partId); else _paintParts.Add(hit.partId);
                e.Use(); Repaint();
                return;
            }

            if (_paintTool == PaintTool.Fill)
            {
                if (e.type == EventType.MouseDown && e.button == 0 && hasHit) { FillPart(e.shift ? -1 : hit.partId); e.Use(); }
                return;
            }
            if (_paintTool == PaintTool.Gradient)
            {
                if (e.type == EventType.Repaint && _dragGradient)
                {
                    Handles.color = Color.white;
                    Handles.DrawLine(_gradStart, _gradEnd, 2f);
                    Handles.color = _paintColor; Handles.DrawSolidDisc(_gradStart, -sv.camera.transform.forward, HandleUtility.GetHandleSize(_gradStart) * 0.04f);
                    Handles.color = _paintColor2; Handles.DrawSolidDisc(_gradEnd, -sv.camera.transform.forward, HandleUtility.GetHandleSize(_gradEnd) * 0.04f);
                }
                if (e.type == EventType.MouseDown && e.button == 0 && hasHit)
                {
                    GUIUtility.hotControl = id;
                    _dragGradient = true; _gradStart = _gradEnd = hit.point; _gradPart = hit.partId;
                    e.Use();
                }
                else if (e.type == EventType.MouseDrag && _dragGradient)
                {
                    if (hasHit) _gradEnd = hit.point;
                    else
                    {
                        var ray = HandleUtility.GUIPointToWorldRay(e.mousePosition);
                        var plane = new Plane(-sv.camera.transform.forward, _gradStart);
                        if (plane.Raycast(ray, out float d)) _gradEnd = ray.GetPoint(d);
                    }
                    e.Use(); sv.Repaint();
                }
                else if (e.type == EventType.MouseUp && _dragGradient)
                {
                    _dragGradient = false;
                    if (GUIUtility.hotControl == id) GUIUtility.hotControl = 0;
                    if (Vector3.Distance(_gradStart, _gradEnd) > 1e-4f) AddGradient(e.shift);
                    e.Use();
                }
                return;
            }

            switch (e.type)
            {
                case EventType.MouseDown when e.button == 0 && hasHit:
                    GUIUtility.hotControl = id;
                    _painting = true;
                    Undo.IncrementCurrentGroup();
                    _undoGroup = Undo.GetCurrentGroup();
                    AddDab(hit);
                    e.Use();
                    break;
                case EventType.MouseDrag when _painting:
                    if (hasHit && Vector3.Distance(hit.point, _lastDab) > _paintRadius * 0.25f) AddDab(hit);
                    e.Use();
                    break;
                case EventType.MouseUp when _painting:
                    _painting = false;
                    if (GUIUtility.hotControl == id) GUIUtility.hotControl = 0;
                    Undo.CollapseUndoOperations(_undoGroup);
                    Undo.SetCurrentGroupName("Paint stroke");
                    e.Use();
                    break;
            }
        }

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
            RecordUndo("Gradient");
            var a = _paintColor; a.a = 1f; var b = _paintColor2; b.a = 1f;
            var filters = everywhere ? new List<int> { -1 } : _paintParts.Count > 0 ? _paintParts.ToList() : new List<int> { _gradPart };
            if (everywhere) M.paint.dabs.RemoveAll(d => d.IsFill);
            foreach (var f in filters)
            {
                if (f >= 0) M.paint.dabs.RemoveAll(d => d.filterPartId == f && d.IsFill);
                M.paint.dabs.Add(PaintDab.Gradient(_gradPart, f, xf.InverseTransformPoint(_gradStart), xf.InverseTransformPoint(_gradEnd), a, b, _gradientForm));
            }
            RebakeTexture();
        }

        void AddDab(MeshHit hit)
        {
            RecordUndo("Paint");
            _lastDab = hit.point;
            var canvas = _preview?.Current?.canvas;
            RectInt? dirtyAll = null;
            var cam = SceneView.lastActiveSceneView != null ? SceneView.lastActiveSceneView.camera : null;
            var n = hit.normal.normalized;
            var up = cam != null ? cam.transform.up : Vector3.up;
            up -= n * Vector3.Dot(up, n);
            if (up.sqrMagnitude < 1e-6f) up = Vector3.Cross(n, Vector3.right);
            up.Normalize();
            void Stamp(int part, Vector3 point, Vector3 normal, Vector3 axis, bool mirrored)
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
                        kind = _paintTool == PaintTool.Erase ? PaintKind.Erase : PaintKind.Paint, shape = _brushShape,
                        localNormal = xf.InverseTransformDirection(normal), localAxis = xf.InverseTransformDirection(axis),
                        seed = M.paint.dabs.Count,
                    };
                    if (_paintTool == PaintTool.Erase && _eraseOnlyColor) { dab.matchColor = _eraseColor; dab.matchTolerance = _eraseTolerance; }
                    M.paint.dabs.Add(dab);
                    if (canvas != null && canvas.ApplyDab(M, dab, out var dirty))
                        dirtyAll = dirtyAll.HasValue ? Union(dirtyAll.Value, dirty) : dirty;
                }
            }
            Stamp(hit.partId, hit.point, n, up, false);
            if (_paintMirror)
            {
                var mp = CritterOps.MirrorX(hit.point);
                if (Vector3.Distance(mp, hit.point) > _paintRadius * 0.5f)
                    Stamp(MirrorPart(hit.partId), mp, CritterOps.MirrorX(n), CritterOps.MirrorX(up), true);
            }
            if (dirtyAll.HasValue) _preview.UploadTextureRect(dirtyAll.Value);
            EditorUtility.SetDirty(asset);
            SceneView.RepaintAll();
        }

        static RectInt Union(RectInt a, RectInt b)
        {
            int x0 = Mathf.Min(a.xMin, b.xMin), y0 = Mathf.Min(a.yMin, b.yMin), x1 = Mathf.Max(a.xMax, b.xMax), y1 = Mathf.Max(a.yMax, b.yMax);
            return new RectInt(x0, y0, x1 - x0, y1 - y0);
        }
    }
}
