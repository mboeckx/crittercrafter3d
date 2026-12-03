using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace CritterCrafter.EditorTools
{
    public partial class CritterCrafterWindow
    {
        enum PaintTool { Brush, Fill }
        [SerializeField] PaintTool _paintTool;
        [SerializeField] Color _paintColor = new Color(0.9f, 0.4f, 0.2f, 1f);
        [SerializeField] float _paintRadius = 0.05f;
        [SerializeField] float _paintHardness = 0.6f;
        [SerializeField] float _paintOpacity = 1f;
        [SerializeField] List<int> _paintParts = new List<int>();
        Vector3 _lastDab;
        bool _painting;
        static readonly int[] TexSizes = { 256, 512, 1024, 2048, 4096 };

        void DrawPaintTab()
        {
            Header("Paint");
            _paintTool = (PaintTool)Choice((int)_paintTool, "brush", "fill");
            _paintColor = EditorGUILayout.ColorField("Colour", _paintColor);
            if (_paintTool == PaintTool.Brush)
            {
                _paintRadius = EditorGUILayout.Slider("Brush size", _paintRadius, 0.005f, 0.5f);
                _paintHardness = EditorGUILayout.Slider("Hardness", _paintHardness, 0f, 1f);
                _paintOpacity = EditorGUILayout.Slider("Opacity", _paintOpacity, 0.02f, 1f);
                EditorGUILayout.LabelField("Drag on the creature to paint. [ and ] change the size.", EditorStyles.miniLabel);
            }
            else EditorGUILayout.LabelField("Click a part to fill it. Shift-click fills the whole creature.", EditorStyles.miniLabel);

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
                _paintRadius = Mathf.Clamp(_paintRadius * (e.keyCode == KeyCode.LeftBracket ? 0.85f : 1.18f), 0.005f, 0.5f);
                e.Use(); Repaint(); sv.Repaint();
            }
            bool hasHit = RaycastCreature(e.mousePosition, out var hit);
            if (e.type == EventType.Repaint && hasHit)
            {
                Handles.color = _paintColor;
                if (_paintTool == PaintTool.Brush)
                {
                    Handles.DrawWireDisc(hit.point, hit.normal, _paintRadius);
                    Handles.DrawWireDisc(hit.point, hit.normal, _paintRadius * Mathf.Max(_paintHardness, 0.05f));
                }
                else Handles.Label(hit.point, "Fill " + PartName(hit.partId), EditorStyles.whiteBoldLabel);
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

        void AddDab(MeshHit hit)
        {
            if (!M.TryGetPartXform(hit.partId, out var xf)) return;
            RecordUndo("Paint");
            _lastDab = hit.point;
            var color = _paintColor; color.a = _paintOpacity;
            var filters = _paintParts.Count == 0 ? new List<int> { -1 } : _paintParts.ToList();
            var canvas = _preview?.Current?.canvas;
            RectInt? dirtyAll = null;
            foreach (var f in filters)
            {
                var dab = new PaintDab
                {
                    anchorPartId = hit.partId, filterPartId = f, localPos = xf.InverseTransformPoint(hit.point),
                    radius = _paintRadius, hardness = _paintHardness, color = color,
                };
                M.paint.dabs.Add(dab);
                if (canvas != null && canvas.ApplyDab(M, dab, out var dirty))
                    dirtyAll = dirtyAll.HasValue ? Union(dirtyAll.Value, dirty) : dirty;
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
