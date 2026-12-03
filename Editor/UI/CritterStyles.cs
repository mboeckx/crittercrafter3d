using System;
using UnityEditor;
using UnityEngine;

namespace CritterCrafter.EditorTools
{
    /// <summary>
    /// The tool's look: warm neutrals, one terracotta "clay" accent, hairlines instead of boxes,
    /// flat key-like buttons and lowercase labels. Everything is drawn with plain IMGUI.
    /// </summary>
    static class CritterStyles
    {
        static bool Pro => EditorGUIUtility.isProSkin;

        // ---- palette
        public static Color Clay => new Color32(200, 100, 60, 255);
        public static Color ClayDeep => new Color32(160, 74, 40, 255);
        public static Color ClaySoft => Pro ? new Color(0.78f, 0.39f, 0.24f, 0.22f) : new Color(0.78f, 0.39f, 0.24f, 0.16f);
        public static Color Ink => Pro ? new Color32(222, 214, 202, 255) : new Color32(43, 38, 34, 255);
        public static Color Muted => Pro ? new Color32(140, 133, 123, 255) : new Color32(122, 113, 104, 255);
        public static Color Rule => Pro ? new Color32(64, 59, 54, 255) : new Color32(207, 199, 187, 255);
        public static Color Paper => Pro ? new Color32(42, 39, 36, 255) : new Color32(238, 233, 225, 255);
        public static Color Tile => Pro ? new Color32(52, 48, 44, 255) : new Color32(228, 221, 210, 255);
        public static Color TileHover => Pro ? new Color32(64, 59, 54, 255) : new Color32(218, 209, 196, 255);
        public static Color Key => Pro ? new Color32(70, 65, 59, 255) : new Color32(222, 215, 204, 255);
        public static Color KeyEdge => Pro ? new Color32(36, 33, 30, 255) : new Color32(178, 168, 154, 255);
        public static Color Warn => new Color32(214, 120, 64, 255);
        public static Color Cut => new Color32(196, 82, 72, 255);
        public static Color Keep => new Color32(98, 140, 170, 255);

        static int _skinState = -1;
        static GUIStyle _wordmark, _sub, _section, _note, _tab, _tabNum, _button, _primary, _rowLabel, _tag, _tileLabel, _small;

        static void Ensure()
        {
            int state = Pro ? 1 : 0;
            if (_skinState == state && _button != null && _button.normal.background != null) return;
            _skinState = state;

            _wordmark = new GUIStyle(EditorStyles.boldLabel) { fontSize = 14, normal = { textColor = Ink }, padding = new RectOffset(0, 0, 0, 0) };
            _sub = new GUIStyle(EditorStyles.label) { fontSize = 11, normal = { textColor = Muted } };
            _small = new GUIStyle(EditorStyles.miniLabel) { normal = { textColor = Muted } };
            _section = new GUIStyle(EditorStyles.miniBoldLabel) { normal = { textColor = Muted }, padding = new RectOffset(0, 6, 0, 0) };
            _note = new GUIStyle(EditorStyles.miniLabel) { wordWrap = true, normal = { textColor = Muted }, richText = true };
            _tab = new GUIStyle(EditorStyles.label) { fontSize = 12, alignment = TextAnchor.MiddleLeft, normal = { textColor = Muted }, padding = new RectOffset(0, 0, 0, 0) };
            _tabNum = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleRight, normal = { textColor = Muted }, padding = new RectOffset(0, 3, 2, 0) };
            _rowLabel = new GUIStyle(EditorStyles.label) { normal = { textColor = Ink }, padding = new RectOffset(2, 2, 1, 1), clipping = TextClipping.Clip };
            _tag = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleRight, normal = { textColor = Muted } };
            _tileLabel = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.UpperCenter, wordWrap = true, normal = { textColor = Ink }, clipping = TextClipping.Clip };

            _button = KeyStyle(Key, Tile, KeyEdge, Ink);
            _primary = KeyStyle(Clay, new Color(0.84f, 0.45f, 0.29f), ClayDeep, Color.white);
            _primary.fontStyle = FontStyle.Bold;
        }

        /// <summary>Flat button with a darker bottom edge, like a physical key.</summary>
        static GUIStyle KeyStyle(Color face, Color hover, Color edge, Color text)
        {
            var s = new GUIStyle(EditorStyles.label)
            {
                alignment = TextAnchor.MiddleCenter,
                padding = new RectOffset(8, 8, 3, 4),
                margin = new RectOffset(2, 2, 2, 2),
                border = new RectOffset(2, 2, 2, 3),
                fixedHeight = 0,
                normal = { background = KeyTex(face, edge), textColor = text },
                hover = { background = KeyTex(hover, edge), textColor = text },
                active = { background = KeyTex(edge, edge), textColor = text },
                focused = { background = KeyTex(face, edge), textColor = text },
            };
            s.onNormal = s.active; s.onHover = s.active; s.onActive = s.active;
            return s;
        }

        static Texture2D KeyTex(Color face, Color edge)
        {
            var t = new Texture2D(5, 6) { hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Point };
            for (int y = 0; y < 6; y++)
                for (int x = 0; x < 5; x++)
                {
                    bool corner = (x == 0 || x == 4) && (y == 0 || y == 5);
                    var c = y == 0 ? edge : face;           // texture row 0 is the bottom
                    if (corner) c = new Color(c.r, c.g, c.b, 0.35f);
                    t.SetPixel(x, y, c);
                }
            t.Apply();
            return t;
        }

        public static GUIStyle Button { get { Ensure(); return _button; } }
        public static GUIStyle Primary { get { Ensure(); return _primary; } }
        public static GUIStyle RowLabel { get { Ensure(); return _rowLabel; } }
        public static GUIStyle Tag { get { Ensure(); return _tag; } }
        public static GUIStyle TileLabel { get { Ensure(); return _tileLabel; } }
        public static GUIStyle Small { get { Ensure(); return _small; } }

        // ---- building blocks

        public static void Masthead(string assetName, string status, bool busy)
        {
            Ensure();
            var r = GUILayoutUtility.GetRect(10, 30, GUILayout.ExpandWidth(true));
            if (Event.current.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(r, Paper);
                EditorGUI.DrawRect(new Rect(r.x, r.yMax - 2, r.width, 2), Clay);
            }
            var word = new GUIContent("critter crafter");
            float ww = _wordmark.CalcSize(word).x;
            GUI.Label(new Rect(r.x + 10, r.y + 6, ww, 18), word, _wordmark);
            if (!string.IsNullOrEmpty(assetName))
                GUI.Label(new Rect(r.x + 16 + ww, r.y + 8, r.width * 0.45f, 16), "/  " + assetName, _sub);
            if (!string.IsNullOrEmpty(status))
            {
                var st = new GUIContent(status);
                float sw = _small.CalcSize(st).x;
                var sr = new Rect(r.xMax - sw - 10, r.y + 9, sw, 14);
                GUI.Label(sr, st, _small);
                if (busy && Event.current.type == EventType.Repaint)
                {
                    // a small pulsing clay dot instead of a spinner
                    float a = 0.35f + 0.65f * Mathf.Abs(Mathf.Sin((float)EditorApplication.timeSinceStartup * 4f));
                    EditorGUI.DrawRect(new Rect(sr.x - 9, sr.y + 5, 5, 5), new Color(Clay.r, Clay.g, Clay.b, a));
                }
            }
        }

        /// <summary>The workflow as numbered steps along a hairline; returns the chosen index.</summary>
        public static int Steps(int current, string[] names)
        {
            Ensure();
            var r = GUILayoutUtility.GetRect(10, 28, GUILayout.ExpandWidth(true));
            float pad = 10f, x = r.x + pad;
            float total = 0f;
            var widths = new float[names.Length];
            for (int i = 0; i < names.Length; i++) { widths[i] = _tab.CalcSize(new GUIContent(names[i])).x + 14f; total += widths[i]; }
            float gap = Mathf.Max(6f, (r.width - pad * 2 - total) / Mathf.Max(1, names.Length - 1));
            if (Event.current.type == EventType.Repaint) EditorGUI.DrawRect(new Rect(r.x, r.yMax - 1, r.width, 1), Rule);
            int result = current;
            for (int i = 0; i < names.Length; i++)
            {
                var cell = new Rect(x, r.y + 4, widths[i], r.height - 5);
                bool active = i == current, hover = cell.Contains(Event.current.mousePosition);
                GUI.Label(new Rect(cell.x, cell.y, 14, cell.height), (i + 1).ToString(), _tabNum);
                var old = _tab.normal.textColor;
                _tab.normal.textColor = active ? Ink : hover ? Ink * 0.85f + Muted * 0.15f : Muted;
                _tab.fontStyle = active ? FontStyle.Bold : FontStyle.Normal;
                GUI.Label(new Rect(cell.x + 14, cell.y, cell.width - 14, cell.height), names[i], _tab);
                _tab.normal.textColor = old;
                if (Event.current.type == EventType.Repaint && (active || hover))
                    EditorGUI.DrawRect(new Rect(cell.x + 14, r.yMax - 2, cell.width - 14, 2), active ? Clay : Rule);
                if (Event.current.type == EventType.MouseDown && cell.Contains(Event.current.mousePosition)) { result = i; Event.current.Use(); }
                x += widths[i] + gap;
            }
            EditorGUIUtility.AddCursorRect(r, MouseCursor.Link);
            return result;
        }

        /// <summary>Lowercase section label followed by a hairline.</summary>
        public static void Section(string title)
        {
            Ensure();
            GUILayout.Space(10);
            var r = GUILayoutUtility.GetRect(10, 16, GUILayout.ExpandWidth(true));
            var c = new GUIContent(title.ToLowerInvariant());
            float w = _section.CalcSize(c).x;
            GUI.Label(new Rect(r.x, r.y, w, r.height), c, _section);
            if (Event.current.type == EventType.Repaint)
                EditorGUI.DrawRect(new Rect(r.x + w + 2, r.y + r.height * 0.55f, r.width - w - 2, 1), Rule);
            GUILayout.Space(2);
        }

        /// <summary>A quiet one- or two-line note (replaces help boxes).</summary>
        public static void Note(string text)
        {
            Ensure();
            GUILayout.Label(text, _note);
        }

        /// <summary>A note with a clay bar on its left, for things that need attention.</summary>
        public static void Attention(string text)
        {
            Ensure();
            var content = new GUIContent(text);
            var r = GUILayoutUtility.GetRect(content, _note, GUILayout.ExpandWidth(true));
            if (Event.current.type == EventType.Repaint) EditorGUI.DrawRect(new Rect(r.x, r.y + 1, 2, r.height - 2), Warn);
            var old = _note.normal.textColor;
            _note.normal.textColor = Ink;
            GUI.Label(new Rect(r.x + 8, r.y, r.width - 8, r.height), content, _note);
            _note.normal.textColor = old;
        }

        public static bool Btn(string text, params GUILayoutOption[] o) => GUILayout.Button(text, Button, o);
        public static bool Btn(GUIContent c, params GUILayoutOption[] o) => GUILayout.Button(c, Button, o);
        public static bool PrimaryBtn(string text, params GUILayoutOption[] o) => GUILayout.Button(text, Primary, o);

        /// <summary>A row of key buttons where exactly one is pressed (replaces toolbars).</summary>
        public static int Choice(int current, params string[] options)
        {
            Ensure();
            int result = current;
            using (new EditorGUILayout.HorizontalScope())
                for (int i = 0; i < options.Length; i++)
                    if (GUILayout.Toggle(i == current, options[i], i == current ? _primary : _button) && i != current) result = i;
            return result;
        }

        /// <summary>Small square colour swatch (part colours in lists).</summary>
        public static void Swatch(Rect r, Color c)
        {
            if (Event.current.type != EventType.Repaint) return;
            EditorGUI.DrawRect(r, KeyEdge);
            EditorGUI.DrawRect(new Rect(r.x + 1, r.y + 1, r.width - 2, r.height - 2), new Color(c.r, c.g, c.b, 1f));
        }

        /// <summary>A list row: highlight when selected, hover tint, returns the row rect.</summary>
        public static Rect RowRect(bool selected, float height = 18f)
        {
            var r = GUILayoutUtility.GetRect(10, height, GUILayout.ExpandWidth(true));
            if (Event.current.type == EventType.Repaint)
            {
                if (selected)
                {
                    EditorGUI.DrawRect(r, ClaySoft);
                    EditorGUI.DrawRect(new Rect(r.x, r.y, 2, r.height), Clay);
                }
                else if (r.Contains(Event.current.mousePosition)) EditorGUI.DrawRect(r, new Color(Rule.r, Rule.g, Rule.b, 0.5f));
            }
            return r;
        }

        /// <summary>Lays out a responsive grid of fixed-size cells and calls draw for each.</summary>
        public static void Grid(int count, float cellW, float cellH, float availableWidth, Action<Rect, int> draw)
        {
            int perRow = Mathf.Max(1, Mathf.FloorToInt((availableWidth + 4) / (cellW + 4)));
            for (int i = 0; i < count; i += perRow)
            {
                var row = GUILayoutUtility.GetRect(10, cellH + 4, GUILayout.ExpandWidth(true));
                for (int j = 0; j < perRow && i + j < count; j++)
                    draw(new Rect(row.x + j * (cellW + 4), row.y, cellW, cellH), i + j);
            }
        }

        /// <summary>A library tile: icon on top, label below. Returns true when clicked.</summary>
        public static bool TileButton(Rect r, Texture icon, string label, bool armed)
        {
            Ensure();
            var e = Event.current;
            bool hover = r.Contains(e.mousePosition);
            if (e.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(r, armed ? ClaySoft : hover ? TileHover : Tile);
                if (armed) DrawOutline(r, Clay);
                if (icon != null)
                {
                    float s = Mathf.Min(r.width - 12, r.height - 22);
                    GUI.DrawTexture(new Rect(r.x + (r.width - s) * 0.5f, r.y + 4, s, s), icon, ScaleMode.ScaleToFit, true);
                }
            }
            GUI.Label(new Rect(r.x + 2, r.yMax - 17, r.width - 4, 16), label.ToLowerInvariant(), _tileLabel);
            EditorGUIUtility.AddCursorRect(r, MouseCursor.Link);
            if (e.type == EventType.MouseDown && e.button == 0 && hover) { e.Use(); return true; }
            return false;
        }

        public static void DrawOutline(Rect r, Color c)
        {
            EditorGUI.DrawRect(new Rect(r.x, r.y, r.width, 1), c);
            EditorGUI.DrawRect(new Rect(r.x, r.yMax - 1, r.width, 1), c);
            EditorGUI.DrawRect(new Rect(r.x, r.y, 1, r.height), c);
            EditorGUI.DrawRect(new Rect(r.xMax - 1, r.y, 1, r.height), c);
        }

        public static string BlendTag(BlendMode b) =>
            b == BlendMode.SmoothUnion ? "clay" : b == BlendMode.HardUnion ? "hard" : b == BlendMode.Subtract ? "cut" : "keep";

        public static Color BlendTagColor(BlendMode b) =>
            b == BlendMode.Subtract ? Cut : b == BlendMode.Intersect ? Keep : Muted;
    }
}
