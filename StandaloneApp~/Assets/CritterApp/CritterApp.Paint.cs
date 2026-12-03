using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace CritterCrafter.App
{
    public partial class CritterApp
    {
        enum PaintTool { Brush, Fill }
        PaintTool _paintTool;
        Color _paintColor = new Color(0.85f, 0.35f, 0.3f);
        float _paintRadius = 0.05f, _paintHardness = 0.6f, _paintOpacity = 1f;
        readonly HashSet<int> _paintParts = new HashSet<int>();
        bool _painting;
        Vector3 _lastDab;
        static readonly int[] TexSizes = { 256, 512, 1024, 2048 };

        void DrawPaint()
        {
            Ui.Section("paint");
            _paintTool = (PaintTool)Ui.Choice((int)_paintTool, "brush", "fill");
            if (Ui.ColorRow("colour", _paintColor, out var sw))
                _picker.Open(new Rect(sw.position + _panelOrigin - _scroll, sw.size), _paintColor, (c, final) => _paintColor = c);
            if (_paintTool == PaintTool.Brush)
            {
                _paintRadius = Ui.Slider("brush size", _paintRadius, 0.005f, 0.5f);
                _paintHardness = Ui.Slider("hardness", _paintHardness, 0f, 1f);
                _paintOpacity = Ui.Slider("opacity", _paintOpacity, 0.02f, 1f);
                Ui.Note("Drag on the creature to paint. [ and ] change the size.");
            }
            else Ui.Note("Click a part to fill it. Shift-click fills the whole creature.");

            Ui.Section(_paintParts.Count == 0 ? "paint on: all parts" : $"paint on: {_paintParts.Count} part(s)");
            Ui.Note("Tick parts to keep the brush on them, or ctrl-click parts in the view.");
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
            if (e.type == EventType.Repaint && hasHit)
            {
                if (_paintTool == PaintTool.Brush)
                {
                    _vp.WorldCircle(hit.point, hit.normal, _paintRadius, 2f, _paintColor);
                    _vp.WorldCircle(hit.point, hit.normal, _paintRadius * Mathf.Lerp(0.2f, 1f, _paintHardness), 1f, Ui.Ink);
                }
                GUI.Label(new Rect(e.mousePosition.x + 14, e.mousePosition.y + 8, 240, 20), PartName(hit.partId).ToLowerInvariant(), Ui.Label);
            }

            if (LeftDownInView(e) && hasHit)
            {
                if (e.control || e.command)
                {
                    if (!_paintParts.Remove(hit.partId)) _paintParts.Add(hit.partId);
                }
                else if (_paintTool == PaintTool.Fill)
                {
                    if (e.shift) FillPart(-1);
                    else FillPart(hit.partId);
                }
                else
                {
                    _painting = true;
                    Record("paint");
                    AddDab(hit);
                }
                e.Use();
            }
            else if (_painting && e.type == EventType.MouseDrag)
            {
                if (hasHit && Vector3.Distance(hit.point, _lastDab) > _paintRadius * 0.25f) AddDab(hit);
                e.Use();
            }
            else if (_painting && e.rawType == EventType.MouseUp) { _painting = false; e.Use(); }
        }

        void AddDab(MeshHit hit)
        {
            if (!M.TryGetPartXform(hit.partId, out var xf)) return;
            Record("paint");
            _lastDab = hit.point;
            var color = _paintColor; color.a = _paintOpacity;
            var filters = _paintParts.Count == 0 ? new List<int> { -1 } : _paintParts.ToList();
            var canvas = _preview.Current?.canvas;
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
        }

        static RectInt Union(RectInt a, RectInt b)
        {
            int x0 = Mathf.Min(a.xMin, b.xMin), y0 = Mathf.Min(a.yMin, b.yMin);
            return new RectInt(x0, y0, Mathf.Max(a.xMax, b.xMax) - x0, Mathf.Max(a.yMax, b.yMax) - y0);
        }
    }
}
