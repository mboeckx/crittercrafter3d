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
            _paintTool = (PaintTool)GUILayout.Toolbar((int)_paintTool, new[] { "Brush", "Fill" });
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
            EditorGUILayout.LabelField("Tick parts to restrict the brush to them (or Ctrl/Cmd-click parts in the Scene view).", EditorStyles.wordWrappedMiniLabel);
            foreach (var s in M.shapes.Where(x => x.IsAdditive && x.visible)) PartToggle(s.id, s.name);
            foreach (var e in M.eyes.Where(x => x.visible)) PartToggle(e.id + CritterModel.EyePartOffset, "👁 " + e.name);
            if (_paintParts.Count > 0 && GUILayout.Button("Clear part selection (paint everywhere)")) _paintParts.Clear();

            Header("Fill & clear");
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(_paintParts.Count == 0 ? "Fill everything" : "Fill selected parts"))
                {
                    if (_paintParts.Count == 0) FillPart(-1); else foreach (var p in _paintParts.ToList()) FillPart(p);
                }
                if (GUILayout.Button("Clear all paint") && EditorUtility.DisplayDialog("Critter Crafter", "Remove all brush strokes and fills? Part base colours stay.", "Clear", "Cancel"))
                {
                    RecordUndo("Clear paint"); M.paint.dabs.Clear(); RebakeTexture();
                }
            }
            EditorGUILayout.LabelField($"{M.paint.dabs.Count} strokes/fills stored", EditorStyles.miniLabel);

            Header("Texture");
            int idx = Mathf.Max(0, System.Array.IndexOf(TexSizes, M.paint.textureSize));
            int nidx = EditorGUILayout.Popup("Texture size", idx, TexSizes.Select(t => t + " × " + t).ToArray());
            if (nidx != idx) { RecordUndo("Texture size"); M.paint.textureSize = TexSizes[nidx]; Changed(); }
            EditorGUILayout.HelpBox("Paint is stored in 3D on the parts, so you can keep editing shapes afterwards: the texture is re-baked automatically.", MessageType.None);
        }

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
