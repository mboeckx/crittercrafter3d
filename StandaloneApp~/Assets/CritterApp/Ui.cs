using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace CritterCrafter.App
{
    /// <summary>
    /// The app's look, drawn with plain runtime IMGUI: warm paper, one terracotta "clay" accent, hairlines
    /// instead of boxes, flat key-like buttons with a darker bottom edge and lowercase labels. It matches
    /// the Unity editor tool. All sizes are in logical pixels; <see cref="Scale"/> maps them to the screen.
    /// </summary>
    public static class Ui
    {
        // ---- palette (light: warm paper; dark: warm charcoal; the clay accent stays)
        /// <summary>Dark mode. Change it with <see cref="SetDark"/> so the styles are rebuilt.</summary>
        public static bool Dark { get; private set; }
        public static void SetDark(bool dark)
        {
            if (dark == Dark && _button != null) return;
            Dark = dark;
            _button = null;   // Ensure() rebuilds every style with the new colours
        }
        static Color L(byte r, byte g, byte b) => new Color32(r, g, b, 255);
        public static Color Clay => L(200, 100, 60);
        public static Color ClayDeep => L(160, 74, 40);
        public static Color ClaySoft => Dark ? new Color(0.84f, 0.45f, 0.29f, 0.24f) : new Color(0.78f, 0.39f, 0.24f, 0.16f);
        public static Color Ink => Dark ? L(226, 218, 206) : L(43, 38, 34);
        public static Color Muted => Dark ? L(150, 142, 131) : L(122, 113, 104);
        public static Color Rule => Dark ? L(70, 65, 59) : L(207, 199, 187);
        public static Color Paper => Dark ? L(38, 35, 32) : L(238, 233, 225);
        public static Color Panel => Dark ? L(46, 43, 39) : L(244, 240, 233);
        public static Color Tile => Dark ? L(56, 52, 47) : L(228, 221, 210);
        public static Color TileHover => Dark ? L(68, 63, 57) : L(218, 209, 196);
        public static Color Key => Dark ? L(66, 61, 55) : L(222, 215, 204);
        public static Color KeyEdge => Dark ? L(28, 26, 24) : L(178, 168, 154);
        /// <summary>Inside of text fields and tick boxes.</summary>
        public static Color FieldBg => Dark ? L(32, 30, 27) : Color.white;
        /// <summary>Slider track line.</summary>
        public static Color Track => Dark ? L(98, 91, 83) : L(178, 168, 154);
        /// <summary>Background of the 3D view and its floor grid.</summary>
        public static Color ViewBg => Dark ? L(30, 28, 26) : L(226, 220, 210);
        public static Color GridLine => Dark ? L(58, 54, 50) : L(196, 187, 174);
        public static Color Warn => L(214, 120, 64);
        public static Color Cut => L(196, 82, 72);
        public static Color Keep => Dark ? L(120, 165, 196) : L(98, 140, 170);
        // gizmo axes: muted, so they sit with the palette but stay readable
        public static Color AxisX => Dark ? L(222, 100, 84) : L(203, 84, 70);
        public static Color AxisY => Dark ? L(132, 182, 98) : L(112, 160, 82);
        public static Color AxisZ => Dark ? L(96, 146, 214) : L(74, 122, 186);

        /// <summary>Scale in use this frame: the chosen one, made smaller if the window can't fit the layout.</summary>
        public static float Scale = 1f;
        /// <summary>Scale the user picked (saved between runs). In touch mode it multiplies the screen density.</summary>
        public static float UserScale = 1f;
        /// <summary>Smallest window, in logical pixels, the layout needs (panel, view and top bar).</summary>
        public const float MinLogicalWidth = 1000f, MinLogicalHeight = 600f;
        /// <summary>Smallest side, in logical pixels, the touch layout needs (a small phone is about 320 wide).</summary>
        public const float MinTouchSide = 320f;
        public const float LabelWidth = 112f;

        // ---- touch
        /// <summary>
        /// Touch mode (phones and tablets): bigger targets, a tap instead of a press, drag to scroll, sliders
        /// that only move once the finger slides sideways, and icon buttons that show a tooltip when held.
        /// Change it with <see cref="SetTouch"/> so the styles are rebuilt.
        /// </summary>
        public static bool Touch { get; private set; }
        public static void SetTouch(bool touch)
        {
            if (touch == Touch && _button != null) return;
            Touch = touch;
            _button = null;
        }
        /// <summary>Height of a list row or tick box.</summary>
        public static float RowH => Touch ? 44f : 22f;
        /// <summary>Width of the label column in front of a control.</summary>
        public static float LabelW => Touch ? 108f : LabelWidth;
        /// <summary>Width of the number box after a slider.</summary>
        public static float NumberW => Touch ? 64f : 52f;
        /// <summary>Width the panel gives its contents this frame (set by the app before it draws the panel).</summary>
        public static float ContentWidth = 300f;
        /// <summary>Screen density in touch mode: logical pixels are about Android's dp.</summary>
        public static float Density => Screen.dpi > 0 ? Mathf.Clamp(Screen.dpi / 160f, 0.75f, 5f) : Mathf.Max(1f, Mathf.Min(Screen.width, Screen.height) / 400f);

        static Texture2D _white, _dot, _ring, _round;
        static GUIStyle _roundStyle;
        static GUIStyle _window;
        public static GUIStyle Window { get { Ensure(); return _window; } }
        static GUIStyle _label, _muted, _section, _note, _button, _primary, _field, _tag, _rowLabel, _tileLabel, _title, _step, _stepNum, _thumb, _track, _tip, _strong;
        static Font _font;
        static int _field_n;
        static readonly Dictionary<string, string> _editing = new Dictionary<string, string>();

        public static Texture2D White => _white;
        public static GUIStyle Label { get { Ensure(); return _label; } }
        public static GUIStyle MutedLabel { get { Ensure(); return _muted; } }
        public static GUIStyle Button { get { Ensure(); return _button; } }
        public static GUIStyle Primary { get { Ensure(); return _primary; } }
        public static GUIStyle Tag { get { Ensure(); return _tag; } }
        public static GUIStyle RowLabel { get { Ensure(); return _rowLabel; } }
        public static GUIStyle TileLabel { get { Ensure(); return _tileLabel; } }
        public static GUIStyle Title { get { Ensure(); return _title; } }
        public static GUIStyle Field { get { Ensure(); return _field; } }
        /// <summary>Bold label (the title of the touch panel, menu rows).</summary>
        public static GUIStyle Strong { get { Ensure(); return _strong; } }

        /// <summary>Call at the top of OnGUI.</summary>
        public static void BeginFrame()
        {
            Ensure();
            _field_n = 0; _text_n = 0;
            if (Touch)
            {
                // logical pixels follow the screen density (like Android's dp), times the chosen size,
                // but never so big that a small phone's narrow side holds less than MinTouchSide
                float fitTouch = Mathf.Min(Screen.width, Screen.height) / MinTouchSide;
                Scale = Mathf.Max(0.5f, Mathf.Min(Density * UserScale, fitTouch));
            }
            else
            {
                // Never scale so far that the layout runs off the window (that used to push the ui-size
                // button off screen, locking you out); below 1x only if the window itself is that small.
                float fit = Mathf.Min(Screen.width / MinLogicalWidth, Screen.height / MinLogicalHeight);
                Scale = Mathf.Max(Mathf.Min(1f, UserScale), Mathf.Min(UserScale, fit));
            }
            GUI.matrix = Matrix4x4.Scale(new Vector3(Scale, Scale, 1f));
            var o = GUIUtility.GUIToScreenPoint(Vector2.zero);
            float k = Mathf.Max(1e-4f, GUIUtility.GUIToScreenPoint(Vector2.right).x - o.x);
            _frameOrigin = o / k;
            GUI.skin.settings.cursorColor = Ink;
            GUI.skin.settings.selectionColor = new Color(Clay.r, Clay.g, Clay.b, 0.35f);

            var e = Event.current;
            if (e.type == EventType.MouseDown)
            {
                // a new press: nothing has scrolled, slid or tapped yet. Where it started is recorded by each
                // control that sees it, in that control's own coordinates (at this point, outside every group,
                // the mouse position need not be in the same space as inside the panel or a window).
                _pressAt = Time.unscaledTime;
                _pressCancelled = _pressClaimed = false;
                _tapArmed = false;
                _scrollKey = -1; _scrolling = false;
            }
            if (e.type == EventType.Repaint)
            {
                _tipShown = null;
                if (!_hoverSeen) _hoverId = 0;
                _hoverSeen = false;
            }
        }

        /// <summary>
        /// Call at the end of OnGUI, outside every group: draws the tooltip of the icon that is held down
        /// (touch) or hovered (mouse).
        /// </summary>
        public static void EndFrame()
        {
            if (Event.current.type != EventType.Repaint) return;
            string text = _tipShown ?? (Time.unscaledTime < _tipUntil ? _tipText : null);
            if (string.IsNullOrEmpty(text)) return;
            var anchor = _tipShown != null ? _tipAnchor : _tipLastAnchor;
            var content = new GUIContent(text);
            float maxW = Mathf.Min(300f, Width - 16f);
            float w = Mathf.Min(maxW, _tip.CalcSize(content).x + 4f);
            float h = _tip.CalcHeight(content, w);
            // above the finger when there is room (the finger hides what is below it), else below
            float y = anchor.y - h - 8f;
            if (y < 4f) y = anchor.yMax + 8f;
            float x = Mathf.Clamp(anchor.center.x - w * 0.5f, 8f, Width - w - 8f);
            var r = new Rect(x, y, w, h);
            RoundRect(new Rect(r.x + 1, r.y + 2, r.width, r.height), new Color(0, 0, 0, 0.18f));
            RoundRect(r, Dark ? L(236, 228, 216) : L(43, 38, 34));
            GUI.Label(r, content, _tip);
        }

        public static float Width => Screen.width / Scale;
        public static float Height => Screen.height / Scale;

        static void Ensure()
        {
            if (_button != null && _white != null) return;
            int F(int size) => Touch ? size + 2 : size;
            _white = Tex(1, 1, (x, y) => Color.white);
            _dot = Tex(32, 32, (x, y) =>
            {
                float d = new Vector2(x - 15.5f, y - 15.5f).magnitude;
                return new Color(1, 1, 1, Mathf.Clamp01(15.5f - d));
            });
            _ring = Tex(32, 32, (x, y) =>
            {
                float d = new Vector2(x - 15.5f, y - 15.5f).magnitude;
                return new Color(1, 1, 1, Mathf.Clamp01(15.5f - d) * Mathf.Clamp01(d - 11.5f));
            });
            _round = Tex(16, 16, (x, y) =>
            {
                // a rounded square (radius 6) for 9-sliced backgrounds
                float dx = Mathf.Max(0f, Mathf.Abs(x - 7.5f) - 1.5f), dy = Mathf.Max(0f, Mathf.Abs(y - 7.5f) - 1.5f);
                return new Color(1, 1, 1, Mathf.Clamp01(6.5f - new Vector2(dx, dy).magnitude));
            });
            _round.filterMode = FilterMode.Bilinear;
            _roundStyle = new GUIStyle { border = new RectOffset(7, 7, 7, 7) };
            _roundStyle.normal.background = _round;
            _font = GUI.skin.font;

            _label = Style(F(13), Ink);
            _muted = Style(F(12), Muted);
            _section = Style(F(11), Muted); _section.fontStyle = FontStyle.Bold;
            _note = Style(F(12), Muted); _note.wordWrap = true; _note.richText = true;
            _tag = Style(F(11), Muted); _tag.alignment = TextAnchor.MiddleRight;
            _rowLabel = Style(F(13), Ink); _rowLabel.clipping = TextClipping.Clip; _rowLabel.alignment = TextAnchor.MiddleLeft;
            _tileLabel = Style(F(11), Ink); _tileLabel.alignment = TextAnchor.UpperCenter; _tileLabel.clipping = TextClipping.Clip;
            _title = Style(F(16), Ink); _title.fontStyle = FontStyle.Bold;
            _strong = Style(F(13), Ink); _strong.fontStyle = FontStyle.Bold; _strong.alignment = TextAnchor.MiddleLeft; _strong.clipping = TextClipping.Clip;
            _step = Style(13, Muted); _step.alignment = TextAnchor.MiddleLeft;
            _stepNum = Style(10, Muted); _stepNum.alignment = TextAnchor.MiddleRight; _stepNum.padding = new RectOffset(0, 3, 2, 0);
            _tip = Style(F(12), Dark ? L(38, 35, 32) : Color.white); _tip.wordWrap = true; _tip.padding = new RectOffset(10, 10, 7, 7);
            if (Touch) { _label.alignment = TextAnchor.MiddleLeft; _label.fixedHeight = 0; }

            _button = KeyStyle(Key, Tile, KeyEdge, Ink);
            _primary = KeyStyle(Clay, new Color(0.84f, 0.45f, 0.29f), ClayDeep, Color.white);
            _primary.fontStyle = FontStyle.Bold;

            _field = Style(F(13), Ink);
            _field.normal.background = Tex(3, 3, (x, y) => x == 1 && y == 1 ? FieldBg : KeyEdge);
            _field.focused.background = Tex(3, 3, (x, y) => x == 1 && y == 1 ? FieldBg : Clay);
            _field.hover.background = _field.normal.background;
            _field.focused.textColor = _field.hover.textColor = Ink;
            _field.border = new RectOffset(1, 1, 1, 1);
            _field.padding = Touch ? new RectOffset(8, 8, 9, 9) : new RectOffset(5, 5, 3, 3);
            _field.margin = new RectOffset(2, 2, 2, 2);
            _field.clipping = TextClipping.Clip;
            if (Touch) { _field.fixedHeight = 38; _field.alignment = TextAnchor.MiddleLeft; }

            _window = new GUIStyle { border = new RectOffset(1, 1, 1, 1), padding = new RectOffset(0, 0, 0, 0) };
            _window.normal.background = _window.onNormal.background = Tex(3, 3, (x, y) => x == 1 && y == 1 ? Panel : KeyEdge);

            _track = new GUIStyle { fixedHeight = 16, margin = new RectOffset(4, 4, 4, 4) };
            _track.normal.background = Tex(1, 5, (x, y) => y == 2 ? Track : Color.clear);
            _track.border = new RectOffset(0, 0, 0, 0);
            _thumb = new GUIStyle { fixedWidth = 12, fixedHeight = 16 };
            _thumb.normal.background = Tex(12, 16, (x, y) =>
            {
                float d = new Vector2(x - 5.5f, y - 7.5f).magnitude;
                return d < 5.6f ? Clay : new Color(Clay.r, Clay.g, Clay.b, Mathf.Clamp01(6.4f - d));
            });
            _thumb.hover.background = _thumb.active.background = Tex(12, 16, (x, y) =>
            {
                float d = new Vector2(x - 5.5f, y - 7.5f).magnitude;
                return d < 5.6f ? ClayDeep : new Color(ClayDeep.r, ClayDeep.g, ClayDeep.b, Mathf.Clamp01(6.4f - d));
            });
        }

        static GUIStyle Style(int size, Color c)
        {
            var s = new GUIStyle { font = _font, fontSize = size, padding = new RectOffset(2, 2, 2, 2), margin = new RectOffset(2, 2, 2, 2) };
            s.normal.textColor = c;
            return s;
        }

        static GUIStyle KeyStyle(Color face, Color hover, Color edge, Color text)
        {
            var s = Style(Touch ? 15 : 13, text);
            s.alignment = TextAnchor.MiddleCenter;
            s.padding = Touch ? new RectOffset(12, 12, 8, 10) : new RectOffset(10, 10, 4, 6);
            if (Touch) { s.fixedHeight = 42; s.margin = new RectOffset(3, 3, 3, 3); s.clipping = TextClipping.Clip; }
            s.border = new RectOffset(2, 2, 2, 3);
            s.normal.background = KeyTex(face, edge);
            s.hover.background = KeyTex(hover, edge);
            s.active.background = KeyTex(edge, edge);
            s.hover.textColor = s.active.textColor = text;
            s.onNormal = s.active; s.onHover = s.active; s.onActive = s.active;
            return s;
        }

        static Texture2D KeyTex(Color face, Color edge) => Tex(5, 6, (x, y) =>
        {
            bool corner = (x == 0 || x == 4) && (y == 0 || y == 5);
            var c = y == 0 ? edge : face;
            return corner ? new Color(c.r, c.g, c.b, 0.35f) : c;
        });

        static Texture2D Tex(int w, int h, Func<int, int, Color> f)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = w <= 5 ? FilterMode.Point : FilterMode.Bilinear };
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) t.SetPixel(x, y, f(x, y));
            t.Apply();
            return t;
        }

        // ------------------------------------------------------------------ drawing

        public static void Rect(Rect r, Color c)
        {
            if (Event.current.type != EventType.Repaint) return;
            var old = GUI.color; GUI.color = c;
            GUI.DrawTexture(r, _white);
            GUI.color = old;
        }

        public static void Outline(Rect r, Color c)
        {
            Rect(new Rect(r.x, r.y, r.width, 1), c); Rect(new Rect(r.x, r.yMax - 1, r.width, 1), c);
            Rect(new Rect(r.x, r.y, 1, r.height), c); Rect(new Rect(r.xMax - 1, r.y, 1, r.height), c);
        }

        public static void Line(Vector2 a, Vector2 b, float width, Color c)
        {
            if (Event.current.type != EventType.Repaint) return;
            var d = b - a;
            float len = d.magnitude;
            if (len < 0.01f) return;
            var m = GUI.matrix;
            float ang = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
            // GUIUtility.RotateAroundPivot treats the pivot as unscaled screen pixels, which puts lines in the
            // wrong place once the UI is scaled. Rotate inside the current matrix instead, around the pivot
            // in unclipped (but still scaled) GUI space.
            var u = a + ClipOffset();
            GUI.matrix = m * Matrix4x4.TRS(u, Quaternion.Euler(0, 0, ang), Vector3.one) * Matrix4x4.TRS(-u, Quaternion.identity, Vector3.one);
            var old = GUI.color; GUI.color = c;
            GUI.DrawTexture(new Rect(a.x, a.y - width * 0.5f, len, width), _white);
            GUI.color = old;
            GUI.matrix = m;
        }

        static Vector2 _frameOrigin;

        /// <summary>
        /// Offset of the current group or area from the window, in logical (unscaled) pixels. Measured with
        /// GUIToScreenPoint, against the same measurement made at the top of the frame (outside every group),
        /// so it works whether or not that call includes the GUI matrix or a window offset.
        /// </summary>
        static Vector2 ClipOffset()
        {
            var p0 = GUIUtility.GUIToScreenPoint(Vector2.zero);
            float k = Mathf.Max(1e-4f, GUIUtility.GUIToScreenPoint(Vector2.right).x - p0.x);
            return p0 / k - _frameOrigin;
        }

        public static void Dot(Vector2 p, float radius, Color c)
        {
            if (Event.current.type != EventType.Repaint) return;
            var old = GUI.color; GUI.color = c;
            GUI.DrawTexture(new Rect(p.x - radius, p.y - radius, radius * 2, radius * 2), _dot);
            GUI.color = old;
        }

        public static void Ring(Vector2 p, float radius, Color c)
        {
            if (Event.current.type != EventType.Repaint) return;
            var old = GUI.color; GUI.color = c;
            GUI.DrawTexture(new Rect(p.x - radius, p.y - radius, radius * 2, radius * 2), _ring);
            GUI.color = old;
        }

        public static void Polyline(IList<Vector2> pts, float width, Color c, bool closed)
        {
            for (int i = 0; i + 1 < pts.Count; i++) Line(pts[i], pts[i + 1], width, c);
            if (closed && pts.Count > 2) Line(pts[pts.Count - 1], pts[0], width, c);
        }

        // ------------------------------------------------------------------ layout controls

        /// <summary>Lowercase section label followed by a hairline.</summary>
        public static void Section(string title)
        {
            Ensure();
            GUILayout.Space(Touch ? 18 : 12);
            var r = GUILayoutUtility.GetRect(10, Touch ? 20 : 16, GUILayout.ExpandWidth(true));
            var c = new GUIContent(title.ToLowerInvariant());
            float w = _section.CalcSize(c).x;
            GUI.Label(new Rect(r.x, r.y, w, r.height), c, _section);
            Rect(new Rect(r.x + w + 2, r.y + r.height * 0.55f, r.width - w - 2, 1), Rule);
            GUILayout.Space(Touch ? 4 : 2);
        }

        public static void Note(string text) { Ensure(); GUILayout.Label(text, _note); }

        public static void Attention(string text)
        {
            Ensure();
            var content = new GUIContent(text);
            var r = GUILayoutUtility.GetRect(content, _note, GUILayout.ExpandWidth(true));
            Rect(new Rect(r.x, r.y + 1, 2, r.height - 2), Warn);
            var old = _note.normal.textColor; _note.normal.textColor = Ink;
            GUI.Label(new Rect(r.x + 8, r.y, r.width - 8, r.height), content, _note);
            _note.normal.textColor = old;
        }

        public static bool Btn(string text, params GUILayoutOption[] o) { Ensure(); return GUILayout.Button(text, _button, o); }
        public static bool PrimaryBtn(string text, params GUILayoutOption[] o) { Ensure(); return GUILayout.Button(text, _primary, o); }

        /// <summary>Key buttons where exactly one is pressed.</summary>
        public static int Choice(int current, params string[] options)
        {
            Ensure();
            if (Touch) return ChoiceRows(current, options, PerRow(options, ContentWidth));
            int result = current;
            GUILayout.BeginHorizontal();
            for (int i = 0; i < options.Length; i++)
                if (GUILayout.Toggle(i == current, options[i], i == current ? _primary : _button) && i != current) result = i;
            GUILayout.EndHorizontal();
            return result;
        }

        /// <summary>How many of these keys fit side by side in <paramref name="width"/> (touch layout).</summary>
        static int PerRow(string[] options, float width)
        {
            float widest = 0f;
            foreach (var o in options) widest = Mathf.Max(widest, _button.CalcSize(new GUIContent(o)).x + 6f);
            int n = Mathf.Max(1, Mathf.FloorToInt(width / Mathf.Max(1f, widest)));
            if (n >= options.Length) return options.Length;
            // even rows: 5 in rows of 3 becomes 3 + 2 rather than 4 + 1
            int rows = (options.Length + n - 1) / n;
            return (options.Length + rows - 1) / rows;
        }

        /// <summary>Choice laid out over several rows.</summary>
        public static int ChoiceRows(int current, string[] options, int perRow)
        {
            Ensure();
            if (Touch) perRow = Mathf.Min(perRow, PerRow(options, ContentWidth));
            int result = current;
            for (int i = 0; i < options.Length; i += perRow)
            {
                GUILayout.BeginHorizontal();
                for (int j = i; j < Mathf.Min(options.Length, i + perRow); j++)
                    if (GUILayout.Toggle(j == current, options[j], j == current ? _primary : _button) && j != current) result = j;
                GUILayout.EndHorizontal();
            }
            return result;
        }

        /// <summary>Choice at a fixed rect (no layout), for overlays in the 3D view.</summary>
        public static int ChoiceAt(Rect r, int current, params string[] options)
        {
            Ensure();
            int result = current;
            float w = r.width / options.Length;
            for (int i = 0; i < options.Length; i++)
                if (GUI.Toggle(new Rect(r.x + i * w, r.y, w - 2, r.height), i == current, options[i], i == current ? _primary : _button) && i != current) result = i;
            return result;
        }

        /// <summary>An on/off key at a fixed rect (no layout), for overlays in the 3D view.</summary>
        public static bool ToggleAt(Rect r, bool on, string label)
        {
            Ensure();
            return GUI.Toggle(r, on, label, on ? _primary : _button);
        }

        /// <summary>Choice with a label on the left, for enum-like settings.</summary>
        public static int LabeledChoice(string label, int current, params string[] options)
        {
            Ensure();
            if (Touch)
            {
                // the keys get the full width when they don't fit next to the label
                if (PerRow(options, ContentWidth - LabelW) < options.Length)
                {
                    GUILayout.Label(label, _label);
                    return Choice(current, options);
                }
                GUILayout.BeginHorizontal();
                GUILayout.Label(label, _label, GUILayout.Width(LabelW), GUILayout.Height(48));
                int t = ChoiceRows(current, options, options.Length);
                GUILayout.EndHorizontal();
                return t;
            }
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, _label, GUILayout.Width(LabelWidth));
            int r = Choice(current, options);
            GUILayout.EndHorizontal();
            return r;
        }

        public static float Slider(string label, float value, float min, float max)
        {
            Ensure();
            if (Touch) return TouchSlider(label, value, min, max, v => Mathf.InverseLerp(min, max, v), t => Mathf.Lerp(min, max, t), false);
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, _label, GUILayout.Width(LabelWidth));
            bool before = GUI.changed; GUI.changed = false;
            float v = GUILayout.HorizontalSlider(value, min, max, _track, _thumb, GUILayout.ExpandWidth(true));
            v = FloatField(v, GUILayout.Width(52));
            GUILayout.EndHorizontal();
            bool changed = GUI.changed; GUI.changed |= before;
            // only a value the user changed is clamped; one already outside the range stays as it is
            return changed ? Mathf.Clamp(v, min, max) : value;
        }

        /// <summary>A slider whose track is logarithmic, so tiny values are as easy to set as big ones.</summary>
        public static float LogSlider(string label, float value, float min, float max)
        {
            Ensure();
            if (Touch)
            {
                float a = Mathf.Log(min), b = Mathf.Log(max);
                return TouchSlider(label, value, min, max, v => (Mathf.Log(Mathf.Clamp(v, min, max)) - a) / (b - a), t => Mathf.Exp(Mathf.Lerp(a, b, t)), false);
            }
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, _label, GUILayout.Width(LabelWidth));
            bool before = GUI.changed; GUI.changed = false;
            float lmin = Mathf.Log(min), lmax = Mathf.Log(max);
            float pos = (Mathf.Log(Mathf.Clamp(value, min, max)) - lmin) / (lmax - lmin);
            float np = GUILayout.HorizontalSlider(pos, 0f, 1f, _track, _thumb, GUILayout.ExpandWidth(true));
            float v = GUI.changed ? Mathf.Exp(lmin + np * (lmax - lmin)) : value;
            GUI.changed = false;
            float typed = FloatField(v, GUILayout.Width(52));
            if (GUI.changed) v = typed;
            bool changed = v != value;
            GUILayout.EndHorizontal();
            GUI.changed = before | changed;
            return changed ? Mathf.Clamp(v, min, max) : value;
        }

        public static int IntSlider(string label, int value, int min, int max)
        {
            Ensure();
            if (Touch) return Mathf.RoundToInt(TouchSlider(label, value, min, max, v => Mathf.InverseLerp(min, max, v), t => Mathf.Lerp(min, max, t), true));
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, _label, GUILayout.Width(LabelWidth));
            bool before = GUI.changed; GUI.changed = false;
            float v = GUILayout.HorizontalSlider(value, min, max, _track, _thumb, GUILayout.ExpandWidth(true));
            int i = Mathf.RoundToInt(FloatField(Mathf.Round(v), GUILayout.Width(52)));
            GUILayout.EndHorizontal();
            bool changed = GUI.changed; GUI.changed |= before;
            return changed ? Mathf.Clamp(i, min, max) : value;
        }

        /// <summary>Two-handled range on one track (joint limits, blink interval).</summary>
        public static void Range(string label, ref float lo, ref float hi, float min, float max)
        {
            Ensure();
            if (Touch) { TouchRange(label, ref lo, ref hi, min, max); return; }
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, _label, GUILayout.Width(LabelWidth));
            lo = FloatField(lo, GUILayout.Width(44));
            var r = GUILayoutUtility.GetRect(40, 18, GUILayout.ExpandWidth(true));
            hi = FloatField(hi, GUILayout.Width(44));
            GUILayout.EndHorizontal();

            int id = GUIUtility.GetControlID(FocusType.Passive);
            var e = Event.current;
            float X(float v) => r.x + 6 + (r.width - 12) * Mathf.InverseLerp(min, max, v);
            float V(float x) => Mathf.Lerp(min, max, Mathf.InverseLerp(r.x + 6, r.xMax - 6, x));
            Rect(new Rect(r.x + 6, r.center.y, r.width - 12, 1), KeyEdge);
            Rect(new Rect(X(lo), r.center.y - 1, Mathf.Max(1, X(hi) - X(lo)), 3), Clay);
            Dot(new Vector2(X(lo), r.center.y), 6, Clay);
            Dot(new Vector2(X(hi), r.center.y), 6, Clay);
            if (e.type == EventType.MouseDown && e.button == 0 && r.Contains(e.mousePosition))
            {
                GUIUtility.hotControl = id;
                _rangeHi = Mathf.Abs(e.mousePosition.x - X(hi)) < Mathf.Abs(e.mousePosition.x - X(lo));
                e.Use();
            }
            if (GUIUtility.hotControl == id)
            {
                if (e.type == EventType.MouseDrag || e.type == EventType.MouseDown)
                {
                    float v = Mathf.Round(V(e.mousePosition.x) * 100f) / 100f;
                    if (_rangeHi) hi = v; else lo = v;
                    GUI.changed = true;
                    e.Use();
                }
                else if (e.rawType == EventType.MouseUp) { GUIUtility.hotControl = 0; e.Use(); }
            }
            lo = Mathf.Clamp(lo, min, max); hi = Mathf.Clamp(hi, lo, max);
        }
        static bool _rangeHi;

        /// <summary>A number box that lets you type freely and commits when the text parses.</summary>
        public static float FloatField(float value, params GUILayoutOption[] o)
        {
            Ensure();
            string key = "ccf" + (_field_n++);
            if (UseKeyboard)
            {
                // phones: the system keyboard, with the number shown live in the box
                string text = FormatNumber(value);
                var r = GUILayoutUtility.GetRect(new GUIContent(text), _field, o);
                string typed = KeyboardBox(r, text, key, TouchScreenKeyboardType.NumbersAndPunctuation, null);
                if (typed != text && float.TryParse(typed.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out float tv))
                {
                    GUI.changed = true;
                    return tv;
                }
                return value;
            }
            bool focused = GUI.GetNameOfFocusedControl() == key;
            string shown = focused && _editing.TryGetValue(key, out var t) ? t : value.ToString(Math.Abs(value) >= 100 ? "0.#" : Math.Abs(value) < 0.01f && value != 0f ? "0.#####" : "0.###", CultureInfo.InvariantCulture);
            GUI.SetNextControlName(key);
            string s = GUILayout.TextField(shown, _field, o);
            if (s != shown)
            {
                _editing[key] = s;
                if (float.TryParse(s.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out float v)) return v;
            }
            else if (!focused) _editing.Remove(key);
            return value;
        }

        public static Vector3 Vec3(string label, Vector3 v)
        {
            if (Touch)
            {
                // the label on its own line, so the three boxes get the width
                GUILayout.Label(label, _label);
                GUILayout.BeginHorizontal();
                v.x = FloatField(v.x, GUILayout.MinWidth(40));
                v.y = FloatField(v.y, GUILayout.MinWidth(40));
                v.z = FloatField(v.z, GUILayout.MinWidth(40));
                GUILayout.EndHorizontal();
                return v;
            }
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, _label, GUILayout.Width(LabelWidth));
            v.x = FloatField(v.x, GUILayout.MinWidth(40));
            v.y = FloatField(v.y, GUILayout.MinWidth(40));
            v.z = FloatField(v.z, GUILayout.MinWidth(40));
            GUILayout.EndHorizontal();
            return v;
        }

        public static string Text(string label, string value, string key = null)
        {
            Ensure();
            GUILayout.BeginHorizontal();
            if (label != null) GUILayout.Label(label, _label, GUILayout.Width(LabelW), GUILayout.Height(Touch ? 42 : 20));
            if (UseKeyboard)
            {
                var r = GUILayoutUtility.GetRect(10, _field.fixedHeight > 0 ? _field.fixedHeight : 38, GUILayout.ExpandWidth(true));
                string typed = KeyboardBox(r, value ?? "", key ?? "cct" + label + "#" + (_text_n++), TouchScreenKeyboardType.Default, label);
                if (typed != (value ?? "")) { GUI.changed = true; value = typed; }
            }
            else value = GUILayout.TextField(value ?? "", _field);
            GUILayout.EndHorizontal();
            return value;
        }

        static string FormatNumber(float value) =>
            value.ToString(Math.Abs(value) >= 100 ? "0.#" : Math.Abs(value) < 0.01f && value != 0f ? "0.#####" : "0.###", CultureInfo.InvariantCulture);

        // ------------------------------------------------------------------ the phone's keyboard

        static TouchScreenKeyboard _kb;
        static string _kbKey, _kbOriginal;
        static int _text_n;

        /// <summary>
        /// Text boxes on a phone: IMGUI's own text field doesn't reliably reach the system keyboard, so a tap
        /// opens it directly and the box shows what is being typed, live.
        /// </summary>
        static bool UseKeyboard => Touch && TouchScreenKeyboard.isSupported;

        /// <summary>True while the system keyboard is up for one of these boxes.</summary>
        public static bool KeyboardOpen => _kb != null && _kbKey != null;

        /// <summary>
        /// A box that opens the system keyboard when tapped. Returns the text as it stands: what is being typed
        /// while the keyboard is up, the original again if it was cancelled. <paramref name="key"/> names the box
        /// from frame to frame.
        /// </summary>
        public static string KeyboardBox(Rect r, string value, string key, TouchScreenKeyboardType type, string placeholder)
        {
            Ensure();
            bool active = _kb != null && _kbKey == key;
            if (active)
            {
                var status = _kb.status;
                if (status == TouchScreenKeyboard.Status.Visible) value = _kb.text ?? "";
                else
                {
                    // finished: done or tapped away keeps the text, back throws it away
                    value = status == TouchScreenKeyboard.Status.Canceled ? _kbOriginal : _kb.text ?? value;
                    _kb = null; _kbKey = null;
                    active = false;
                }
            }
            if (Event.current.type == EventType.Repaint)
            {
                RoundRect(r, active ? Clay : KeyEdge);
                RoundRect(new Rect(r.x + (active ? 2 : 1), r.y + (active ? 2 : 1), r.width - (active ? 4 : 2), r.height - (active ? 4 : 2)), FieldBg);
                var st = new GUIStyle(_label) { alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Clip };
                bool empty = string.IsNullOrEmpty(value);
                if (empty) { st = new GUIStyle(_muted) { alignment = TextAnchor.MiddleLeft }; }
                GUI.Label(new Rect(r.x + 8, r.y, r.width - 12, r.height), empty ? placeholder ?? "" : value, st);
            }
            if (Tap(r))
            {
                _kb = TouchScreenKeyboard.Open(value ?? "", type, false, false, false, false, placeholder ?? "");
                _kbKey = key; _kbOriginal = value;
            }
            return value;
        }

        /// <summary>Opens the keyboard for the box named <paramref name="key"/> straight away (a dialog that is all about typing).</summary>
        public static void OpenKeyboard(string key, string value, string placeholder)
        {
            if (!UseKeyboard) return;
            _kb = TouchScreenKeyboard.Open(value ?? "", TouchScreenKeyboardType.Default, false, false, false, false, placeholder ?? "");
            _kbKey = key; _kbOriginal = value;
        }

        /// <summary>A box showing <paramref name="text"/> that looks like a text box; true when tapped (or clicked).</summary>
        public static bool BoxButton(string label, string text)
        {
            Ensure();
            GUILayout.BeginHorizontal();
            if (label != null) GUILayout.Label(label, _label, GUILayout.Width(LabelW), GUILayout.Height(Touch ? 42 : 20));
            var r = GUILayoutUtility.GetRect(10, Touch ? 38 : 20, GUILayout.ExpandWidth(true));
            if (Event.current.type == EventType.Repaint)
            {
                RoundRect(r, KeyEdge);
                RoundRect(new Rect(r.x + 1, r.y + 1, r.width - 2, r.height - 2), FieldBg);
                GUI.Label(new Rect(r.x + 8, r.y, r.width - 40, r.height), text, new GUIStyle(_label) { alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Clip });
                Icon(new Rect(r.xMax - 30, r.y, 26, r.height), UiIcon.Pencil, Muted, Touch ? 16f : 12f);
            }
            bool hit = Clicked(r);
            GUILayout.EndHorizontal();
            return hit;
        }

        /// <summary>Closes the keyboard (the box keeps what was typed).</summary>
        public static void CloseKeyboard()
        {
            if (_kb != null) _kb.active = false;
            _kb = null; _kbKey = null;
        }

        /// <summary>A square check box drawn in the palette, followed by its label.</summary>
        public static bool Toggle(string label, bool value)
        {
            Ensure();
            var content = new GUIContent(label);
            if (Touch)
            {
                // a bigger box, a full-width row to tap, and the label wraps instead of running off
                float textW = Mathf.Max(40f, ContentWidth - 34f);
                float h = Mathf.Max(RowH, _label.CalcHeight(content, textW) + 12f);
                var tr = GUILayoutUtility.GetRect(10, h, GUILayout.ExpandWidth(true));
                var tb = new Rect(tr.x + 2, tr.y + (tr.height - 20) * 0.5f, 20, 20);
                RoundRect(tb, value ? Clay : KeyEdge);
                if (!value) RoundRect(new Rect(tb.x + 1.5f, tb.y + 1.5f, 17, 17), FieldBg);
                else Icon(tb, UiIcon.Check, Color.white);
                var wrap = new GUIStyle(_label) { wordWrap = true, alignment = TextAnchor.MiddleLeft };
                GUI.Label(new Rect(tr.x + 32, tr.y, tr.width - 32, tr.height), content, wrap);
                if (Tap(tr)) { GUI.changed = true; return !value; }
                return value;
            }
            var r = GUILayoutUtility.GetRect(content, _label, GUILayout.ExpandWidth(true));
            var box = new Rect(r.x + 2, r.y + (r.height - 12) * 0.5f, 12, 12);
            Rect(box, value ? Clay : KeyEdge);
            if (!value) Rect(new Rect(box.x + 1, box.y + 1, 10, 10), FieldBg);
            else { Line(new Vector2(box.x + 2.5f, box.y + 6), new Vector2(box.x + 5, box.y + 9), 1.6f, Color.white); Line(new Vector2(box.x + 5, box.y + 9), new Vector2(box.x + 10, box.y + 3), 1.6f, Color.white); }
            GUI.Label(new Rect(r.x + 20, r.y, r.width - 20, r.height), content, _label);
            var e = Event.current;
            if (e.type == EventType.MouseDown && e.button == 0 && r.Contains(e.mousePosition)) { e.Use(); GUI.changed = true; return !value; }
            return value;
        }

        /// <summary>A labelled colour swatch; returns the swatch rect when clicked (to open the picker there).</summary>
        public static bool ColorRow(string label, Color c, out Rect swatch)
        {
            Ensure();
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, _label, GUILayout.Width(LabelW), GUILayout.Height(Touch ? 40 : 20));
            swatch = GUILayoutUtility.GetRect(40, Touch ? 34 : 20, GUILayout.ExpandWidth(true));
            GUILayout.EndHorizontal();
            if (Touch) swatch.y += 3;
            Rect(swatch, KeyEdge);
            Rect(new Rect(swatch.x + 1, swatch.y + 1, swatch.width - 2, swatch.height - 2), new Color(c.r, c.g, c.b, 1));
            if (Touch) return Tap(swatch);
            var e = Event.current;
            if (e.type == EventType.MouseDown && e.button == 0 && swatch.Contains(e.mousePosition)) { e.Use(); return true; }
            return false;
        }

        /// <summary>A list row: highlight when selected, hover tint. Returns the row rect.</summary>
        public static Rect RowRect(bool selected, float height = 22f)
        {
            if (Touch) height = Mathf.Max(height, RowH);
            var r = GUILayoutUtility.GetRect(10, height, GUILayout.ExpandWidth(true));
            if (selected) { Rect(r, ClaySoft); Rect(new Rect(r.x, r.y, Touch ? 3 : 2, r.height), Clay); }
            else if (Touch) Rect(new Rect(r.x + 8, r.yMax - 1, r.width - 8, 1), new Color(Rule.r, Rule.g, Rule.b, 0.6f));
            else if (r.Contains(Event.current.mousePosition)) Rect(r, new Color(Rule.r, Rule.g, Rule.b, 0.5f));
            return r;
        }

        /// <summary>A press in <paramref name="r"/>; in touch mode a tap (press and release there, without a drag or scroll).</summary>
        public static bool Clicked(Rect r)
        {
            if (Touch) return Tap(r);
            var e = Event.current;
            if (e.type == EventType.MouseDown && e.button == 0 && r.Contains(e.mousePosition)) { e.Use(); return true; }
            return false;
        }

        public static void Swatch(Rect r, Color c)
        {
            Rect(r, KeyEdge);
            Rect(new Rect(r.x + 1, r.y + 1, r.width - 2, r.height - 2), new Color(c.r, c.g, c.b, 1f));
        }

        /// <summary>A library tile: icon on top, label below. Returns true when clicked.</summary>
        public static bool TileButton(Rect r, Texture icon, string label, bool armed)
        {
            Ensure();
            var e = Event.current;
            bool hover = r.Contains(e.mousePosition);
            if (Touch) hover = false;
            Rect(r, armed ? ClaySoft : hover ? TileHover : Tile);
            if (armed) Outline(r, Clay);
            float lh = Touch ? 19f : 16f;
            if (icon != null && e.type == EventType.Repaint)
            {
                float s = Mathf.Min(r.width - 12, r.height - lh - 6);
                GUI.DrawTexture(new Rect(r.x + (r.width - s) * 0.5f, r.y + 4, s, s), icon, ScaleMode.ScaleToFit, true);
            }
            GUI.Label(new Rect(r.x + 2, r.yMax - lh - 1, r.width - 4, lh), label.ToLowerInvariant(), _tileLabel);
            if (Touch) return Tap(r);
            if (e.type == EventType.MouseDown && e.button == 0 && hover) { e.Use(); return true; }
            return false;
        }

        /// <summary>Lays out a grid of fixed-size cells across the given width.</summary>
        public static void Grid(int count, float cellW, float cellH, float width, Action<Rect, int> draw)
        {
            if (Touch) { cellW *= 1.12f; cellH *= 1.15f; }
            int perRow = Mathf.Max(1, Mathf.FloorToInt((width + 4) / (cellW + 4)));
            float w = (width - (perRow - 1) * 4) / perRow;
            for (int i = 0; i < count; i += perRow)
            {
                var row = GUILayoutUtility.GetRect(10, cellH + 4, GUILayout.ExpandWidth(true));
                for (int j = 0; j < perRow && i + j < count; j++)
                    draw(new Rect(row.x + j * (w + 4), row.y, w, cellH), i + j);
            }
        }

        /// <summary>The workflow as numbered steps along a hairline; returns the chosen index.</summary>
        public static int Steps(Rect r, int current, string[] names)
        {
            Ensure();
            float x = r.x;
            Rect(new Rect(r.x, r.yMax - 1, r.width, 1), Rule);
            float total = 0f;
            var widths = new float[names.Length];
            for (int i = 0; i < names.Length; i++) { widths[i] = _step.CalcSize(new GUIContent(names[i])).x + 16f; total += widths[i]; }
            float gap = Mathf.Max(4f, (r.width - total) / Mathf.Max(1, names.Length - 1));
            int result = current;
            for (int i = 0; i < names.Length; i++)
            {
                var cell = new Rect(x, r.y, widths[i], r.height - 2);
                bool active = i == current, hover = cell.Contains(Event.current.mousePosition);
                GUI.Label(new Rect(cell.x, cell.y, 16, cell.height), (i + 1).ToString(), _stepNum);
                _step.normal.textColor = active || hover ? Ink : Muted;
                _step.fontStyle = active ? FontStyle.Bold : FontStyle.Normal;
                GUI.Label(new Rect(cell.x + 16, cell.y, cell.width - 16, cell.height), names[i], _step);
                if (active || hover) Rect(new Rect(cell.x + 16, r.yMax - 2, cell.width - 16, 2), active ? Clay : Rule);
                if (Clicked(cell)) result = i;
                x += widths[i] + gap;
            }
            return result;
        }

        // ================================================================== touch

        static Vector2 _tapDown;           // where the current press started, as a Tap saw it (window coordinates)
        static bool _tapArmed;             // a Tap saw the press start inside its rect
        static Vector2 _scrollStart;       // where the current press started, as the scroll area saw it
        static float _slideStartX;         // where the current press started, as the slider saw it
        static float _pressAt;
        static bool _pressCancelled;       // the press became a scroll (or a gesture): it is no tap
        static bool _pressClaimed;         // a control took the press (a slider sliding): it can't become a scroll
        static int _scrollKey = -1;        // the scroll area the press started in
        static bool _scrolling;
        static float _scrollVel, _lastDragAt;
        static Vector2 _lastDrag;

        /// <summary>A point in the current group, in window coordinates (the ones a press is recorded in).</summary>
        public static Vector2 ToWindow(Vector2 local) => local + ClipOffset();

        /// <summary>The finger (or mouse) left the press: no tap, no long press. For two-finger gestures.</summary>
        public static void CancelPress() { _pressCancelled = true; _scrolling = false; _scrollKey = -1; }

        /// <summary>True while a finger drag is scrolling a panel.</summary>
        public static bool Scrolling => _scrolling;

        /// <summary>
        /// A tap in <paramref name="r"/>: pressed and released inside it without sliding away or scrolling.
        /// Taps fire on release, so a finger that lands on a row can still scroll the list.
        /// </summary>
        public static bool Tap(Rect r)
        {
            var e = Event.current;
            if (e.type == EventType.MouseDown && e.button == 0 && r.Contains(e.mousePosition))
            {
                // the press and the release are measured in the same group, so they compare even when
                // this group's offset from the window is not known exactly
                _tapDown = ToWindow(e.mousePosition); _tapArmed = true;
                return false;
            }
            if (e.type != EventType.MouseUp || e.button != 0 || !_tapArmed || _pressCancelled || !r.Contains(e.mousePosition)) return false;
            var start = _tapDown - ClipOffset();
            if (!r.Contains(start) || (e.mousePosition - start).magnitude > 16f) return false;
            _tapArmed = false;
            e.Use();
            return true;
        }

        /// <summary>
        /// Touch: lets a finger drag the contents of <paramref name="area"/> (a scroll view's rect, in the
        /// current coordinates) up and down, with a little momentum. Call it just before the scroll view, so it
        /// sees the drag before the controls inside. A mostly sideways drag is left to the controls (sliders).
        /// </summary>
        public static void DragScroll(int key, Rect area, ref Vector2 scroll, float maxScroll)
        {
            if (!Touch) return;
            var e = Event.current;
            var win = ToWindow(e.mousePosition);
            switch (e.type)
            {
                case EventType.MouseDown when e.button == 0 && area.Contains(e.mousePosition):
                    _scrollKey = key; _scrollVel = 0f; _lastDrag = _scrollStart = win; _lastDragAt = Time.unscaledTime;
                    break;
                case EventType.MouseDrag when _scrollKey == key:
                    if (!_scrolling && !_pressClaimed)
                    {
                        var d = win - _scrollStart;
                        if (Mathf.Abs(d.y) > 10f && Mathf.Abs(d.y) > Mathf.Abs(d.x) * 1.2f)
                        {
                            // it is a scroll: whatever control the finger landed on lets go
                            _scrolling = true; _pressCancelled = true;
                            GUIUtility.hotControl = 0; GUIUtility.keyboardControl = 0;
                        }
                    }
                    if (_scrolling)
                    {
                        float dy = win.y - _lastDrag.y, dt = Mathf.Max(1e-3f, Time.unscaledTime - _lastDragAt);
                        scroll.y -= dy;
                        _scrollVel = Mathf.Lerp(_scrollVel, -dy / dt, 0.5f);
                        e.Use();
                    }
                    _lastDrag = win; _lastDragAt = Time.unscaledTime;
                    break;
                case EventType.MouseUp when _scrollKey == key:
                    if (_scrolling) e.Use();
                    if (Time.unscaledTime - _lastDragAt > 0.08f) _scrollVel = 0f;   // the finger had stopped
                    _scrolling = false; _scrollKey = -1;
                    break;
                case EventType.Repaint when !_scrolling && _scrollKey < 0 && Mathf.Abs(_scrollVel) > 5f && _momentumKey == key:
                {
                    float dt = Mathf.Min(0.05f, Time.unscaledDeltaTime);
                    scroll.y += _scrollVel * dt;
                    _scrollVel *= Mathf.Exp(-dt * 4.5f);
                    if (scroll.y <= 0f || scroll.y >= maxScroll) _scrollVel = 0f;
                    break;
                }
            }
            if (_scrollKey == key) _momentumKey = key;
            scroll.y = Mathf.Clamp(scroll.y, 0f, Mathf.Max(0f, maxScroll));
            // a thin bar while it moves
            if (e.type == EventType.Repaint && maxScroll > 1f && (_scrolling && _scrollKey == key || Mathf.Abs(_scrollVel) > 5f && _momentumKey == key))
            {
                float frac = area.height / (area.height + maxScroll), h = Mathf.Max(24f, area.height * frac);
                float y = area.y + (area.height - h) * (scroll.y / maxScroll);
                RoundRect(new Rect(area.xMax - 5, y, 3, h), new Color(Muted.r, Muted.g, Muted.b, 0.6f));
            }
        }
        static int _momentumKey = -1;

        static bool _sliding;
        static float _slideStartT;

        /// <summary>
        /// A touch slider track: a finger that lands on it and slides sideways moves the value from where it
        /// was (so it never jumps); a tap puts it where you tapped; an up/down drag scrolls the panel instead.
        /// </summary>
        public static float TouchTrack(Rect r, float t, out bool changed)
        {
            Ensure();
            changed = false;
            int id = GUIUtility.GetControlID(FocusType.Passive);
            var e = Event.current;
            float x0 = r.x + 11f, x1 = r.xMax - 11f;
            switch (e.GetTypeForControl(id))
            {
                case EventType.MouseDown when e.button == 0 && r.Contains(e.mousePosition):
                    GUIUtility.hotControl = id; _sliding = false; _slideStartT = t; _slideStartX = ToWindow(e.mousePosition).x;
                    e.Use();
                    break;
                case EventType.MouseDrag when GUIUtility.hotControl == id:
                {
                    float dx = ToWindow(e.mousePosition).x - _slideStartX;
                    if (!_sliding && Mathf.Abs(dx) > 6f) { _sliding = true; _pressClaimed = true; }
                    if (_sliding) { t = Mathf.Clamp01(_slideStartT + dx / Mathf.Max(1f, x1 - x0)); changed = true; }
                    e.Use();
                    break;
                }
                case EventType.MouseUp when GUIUtility.hotControl == id:
                    GUIUtility.hotControl = 0;
                    if (!_sliding && !_pressCancelled && r.Contains(e.mousePosition)) { t = Mathf.Clamp01(Mathf.InverseLerp(x0, x1, e.mousePosition.x)); changed = true; }
                    _sliding = false;
                    e.Use();
                    break;
                case EventType.Repaint:
                {
                    float cy = r.center.y, x = Mathf.Lerp(x0, x1, t);
                    RoundRect(new Rect(x0, cy - 2, x1 - x0, 4), Track);
                    RoundRect(new Rect(x0, cy - 2, x - x0, 4), Clay);
                    bool active = GUIUtility.hotControl == id && _sliding;
                    Dot(new Vector2(x, cy), active ? 13f : 11f, active ? ClayDeep : Clay);
                    Dot(new Vector2(x, cy), 4f, Panel);
                    break;
                }
            }
            return t;
        }

        static float TouchSlider(string label, float value, float min, float max, Func<float, float> toT, Func<float, float> fromT, bool whole)
        {
            // label and number on one line, the track below it at the full width of the panel
            bool before = GUI.changed; GUI.changed = false;
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, _label, GUILayout.Height(40), GUILayout.ExpandWidth(true));
            float typed = FloatField(whole ? Mathf.Round(value) : value, GUILayout.Width(NumberW));
            GUILayout.EndHorizontal();
            bool typedChanged = GUI.changed;
            var r = GUILayoutUtility.GetRect(10, 34, GUILayout.ExpandWidth(true));
            float nt = TouchTrack(r, Mathf.Clamp01(toT(Mathf.Clamp(value, min, max))), out bool slid);
            float result = value; bool changed = false;
            if (typedChanged) { result = Mathf.Clamp(typed, min, max); changed = true; }
            else if (slid) { result = fromT(nt); changed = true; }
            if (whole) result = Mathf.Round(result);
            GUI.changed = before | changed;
            return changed ? result : value;
        }

        static void TouchRange(string label, ref float lo, ref float hi, float min, float max)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, _label, GUILayout.Height(40), GUILayout.ExpandWidth(true));
            lo = FloatField(lo, GUILayout.Width(NumberW));
            hi = FloatField(hi, GUILayout.Width(NumberW));
            GUILayout.EndHorizontal();
            var r = GUILayoutUtility.GetRect(10, 34, GUILayout.ExpandWidth(true));
            int id = GUIUtility.GetControlID(FocusType.Passive);
            var e = Event.current;
            float x0 = r.x + 11f, x1 = r.xMax - 11f;
            float X(float v) => Mathf.Lerp(x0, x1, Mathf.InverseLerp(min, max, v));
            float V(float x) => Mathf.Round(Mathf.Lerp(min, max, Mathf.InverseLerp(x0, x1, x)) * 100f) / 100f;
            switch (e.GetTypeForControl(id))
            {
                case EventType.MouseDown when e.button == 0 && r.Contains(e.mousePosition):
                    GUIUtility.hotControl = id; _sliding = false; _slideStartX = ToWindow(e.mousePosition).x;
                    _rangeHi = Mathf.Abs(e.mousePosition.x - X(hi)) < Mathf.Abs(e.mousePosition.x - X(lo));
                    e.Use();
                    break;
                case EventType.MouseDrag when GUIUtility.hotControl == id:
                    if (!_sliding && Mathf.Abs(ToWindow(e.mousePosition).x - _slideStartX) > 6f) { _sliding = true; _pressClaimed = true; }
                    if (_sliding) { if (_rangeHi) hi = V(e.mousePosition.x); else lo = V(e.mousePosition.x); GUI.changed = true; }
                    e.Use();
                    break;
                case EventType.MouseUp when GUIUtility.hotControl == id:
                    GUIUtility.hotControl = 0;
                    if (!_sliding && !_pressCancelled && r.Contains(e.mousePosition))
                    {
                        if (_rangeHi) hi = V(e.mousePosition.x); else lo = V(e.mousePosition.x);
                        GUI.changed = true;
                    }
                    _sliding = false;
                    e.Use();
                    break;
                case EventType.Repaint:
                    RoundRect(new Rect(x0, r.center.y - 2, x1 - x0, 4), Track);
                    RoundRect(new Rect(X(lo), r.center.y - 2, Mathf.Max(2, X(hi) - X(lo)), 4), Clay);
                    foreach (var v in new[] { lo, hi }) { Dot(new Vector2(X(v), r.center.y), 11f, Clay); Dot(new Vector2(X(v), r.center.y), 4f, Panel); }
                    break;
            }
            lo = Mathf.Clamp(lo, min, max); hi = Mathf.Clamp(hi, lo, max);
        }

        // ------------------------------------------------------------------ icons and tooltips

        /// <summary>How an icon button looks: on a bar, floating over the 3D view, or as the main action.</summary>
        public enum IconLook { Bar, Floating, Primary }

        static readonly Dictionary<long, Texture2D> IconCache = new Dictionary<long, Texture2D>();
        static int _hoverId; static float _hoverSince; static bool _hoverSeen;
        static int _heldId; static bool _longFired;
        static int _fixedNext;

        /// <summary>
        /// Controls drawn between these calls take ids counted from <paramref name="first"/> instead of IMGUI's
        /// running count. For a block that takes input at one point of the frame and paints at another.
        /// </summary>
        public static void BeginFixedIds(int first) => _fixedNext = first;
        public static void EndFixedIds() => _fixedNext = 0;
        public static int NewId() => _fixedNext != 0 ? _fixedNext++ : GUIUtility.GetControlID(FocusType.Passive);
        static string _tipShown, _tipText; static Rect _tipAnchor, _tipLastAnchor; static float _tipUntil;
        const float LongPress = 0.42f;

        /// <summary>The icon as a white mask at exactly the pixel size it is shown at, made once per size.</summary>
        public static Texture2D IconTexture(UiIcon icon, int px)
        {
            px = Mathf.Clamp(px, 8, 256);
            long key = (long)icon * 1000 + px;
            if (IconCache.TryGetValue(key, out var t) && t != null) return t;
            var a = UiIconArt.Render(icon, px);
            var cols = new Color32[px * px];
            for (int y = 0; y < px; y++)
                for (int x = 0; x < px; x++)
                    cols[x + (px - 1 - y) * px] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a[x + y * px] * 255f));
            t = new Texture2D(px, px, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            t.SetPixels32(cols);
            t.Apply();
            IconCache[key] = t;
            return t;
        }

        /// <summary>Draws an icon centred in <paramref name="r"/>, <paramref name="size"/> logical pixels big.</summary>
        public static void Icon(Rect r, UiIcon icon, Color c, float size = 0f)
        {
            if (Event.current.type != EventType.Repaint) return;
            if (size <= 0f) size = Mathf.Min(r.width, r.height) * (r.width >= 30f ? 0.6f : 0.9f);
            int px = Mathf.RoundToInt(size * Scale);
            float s = px / Scale;
            var dst = new Rect(Mathf.Round((r.center.x - s * 0.5f) * Scale) / Scale, Mathf.Round((r.center.y - s * 0.5f) * Scale) / Scale, s, s);
            var old = GUI.color; GUI.color = c;
            GUI.DrawTexture(dst, IconTexture(icon, px));
            GUI.color = old;
        }

        /// <summary>A filled rounded rectangle.</summary>
        public static void RoundRect(Rect r, Color c)
        {
            if (Event.current.type != EventType.Repaint || r.width <= 0f || r.height <= 0f) return;
            Ensure();
            var old = GUI.color; GUI.color = c;
            if (r.width < 14f || r.height < 14f) GUI.DrawTexture(r, _white);
            else _roundStyle.Draw(r, false, false, false, false);
            GUI.color = old;
        }

        /// <summary>Shows a tooltip for <paramref name="anchor"/> (current coordinates) this frame.</summary>
        public static void ShowTip(string text, Rect anchor)
        {
            if (string.IsNullOrEmpty(text)) return;
            _tipShown = text; _tipText = text;
            _tipAnchor = _tipLastAnchor = new Rect(ToWindow(anchor.position), anchor.size);
        }

        /// <summary>
        /// An icon button with a tooltip: hold it (touch) or hover it (mouse) to read what it does. A long
        /// press only shows the tooltip; it doesn't press the button. <paramref name="on"/> shows it pressed in.
        /// </summary>
        public static bool IconButton(Rect r, UiIcon icon, string tip, bool on = false, IconLook look = IconLook.Bar, bool enabled = true)
        {
            Ensure();
            enabled &= GUI.enabled;
            int id = NewId();
            var e = Event.current;
            bool clicked = false;
            switch (e.GetTypeForControl(id))
            {
                case EventType.MouseDown when e.button == 0 && r.Contains(e.mousePosition):
                    GUIUtility.hotControl = id; _heldId = id; _longFired = false;
                    e.Use();
                    break;
                case EventType.MouseDrag when GUIUtility.hotControl == id:
                    e.Use();
                    break;
                case EventType.MouseUp when GUIUtility.hotControl == id:
                    GUIUtility.hotControl = 0;
                    clicked = enabled && !_longFired && !_pressCancelled && r.Contains(e.mousePosition);
                    if (_longFired) _tipUntil = Time.unscaledTime + 1.4f;   // let it be read after letting go
                    _heldId = 0;
                    e.Use();
                    break;
                case EventType.Repaint:
                {
                    bool held = GUIUtility.hotControl == id && _heldId == id;
                    bool pressed = held && r.Contains(e.mousePosition) && !_longFired;
                    bool hover = !Touch && r.Contains(e.mousePosition) && GUIUtility.hotControl == 0;
                    Color bg, fg;
                    if (look == IconLook.Primary || (on && look == IconLook.Floating))
                    {
                        bg = pressed ? ClayDeep : Clay; fg = Color.white;
                    }
                    else if (look == IconLook.Floating)
                    {
                        bg = pressed ? TileHover : hover ? Tile : new Color(Panel.r, Panel.g, Panel.b, 0.94f); fg = Ink;
                    }
                    else
                    {
                        bg = on ? ClaySoft : pressed ? TileHover : hover ? Tile : Color.clear; fg = on ? Clay : Ink;
                    }
                    if (!enabled) fg = new Color(Muted.r, Muted.g, Muted.b, 0.55f);
                    if (look == IconLook.Floating)
                    {
                        RoundRect(new Rect(r.x, r.y + 1.5f, r.width, r.height), new Color(0, 0, 0, Dark ? 0.35f : 0.12f));
                        RoundRect(r, Dark ? new Color(0.27f, 0.25f, 0.23f) : KeyEdge);
                        RoundRect(new Rect(r.x + 1, r.y + 1, r.width - 2, r.height - 2), bg);
                    }
                    else if (bg.a > 0f) RoundRect(new Rect(r.x + 2, r.y + 2, r.width - 4, r.height - 4), bg);
                    Icon(r, icon, fg, Mathf.Min(24f, Mathf.Min(r.width, r.height) * 0.56f));
                    if (held && Time.unscaledTime - _pressAt > LongPress && !_pressCancelled) { _longFired = true; ShowTip(tip, r); }
                    if (hover)
                    {
                        if (_hoverId != id) { _hoverId = id; _hoverSince = Time.unscaledTime; }
                        else if (Time.unscaledTime - _hoverSince > 0.6f) ShowTip(tip, r);
                        _hoverSeen = true;
                    }
                    break;
                }
            }
            return clicked;
        }

        /// <summary>An icon button in a GUILayout row.</summary>
        public static bool IconBtn(UiIcon icon, string tip, bool on = false, params GUILayoutOption[] o)
        {
            float s = Touch ? 46f : 28f;
            var r = GUILayoutUtility.GetRect(s, s, o.Length > 0 ? o : new[] { GUILayout.ExpandWidth(true), GUILayout.Height(s) });
            return IconButton(r, icon, tip, on);
        }

        /// <summary>A rounded label, for hints over the 3D view.</summary>
        public static void Pill(Rect r, string text, bool strong = false)
        {
            Ensure();
            RoundRect(r, strong ? Ink : new Color(Panel.r, Panel.g, Panel.b, 0.94f));
            var st = new GUIStyle(_label) { alignment = TextAnchor.MiddleCenter, clipping = TextClipping.Clip, wordWrap = false };
            st.normal.textColor = strong ? Paper : Ink;
            GUI.Label(r, text, st);
        }

        public static string BlendTag(BlendMode b) =>
            b == BlendMode.SmoothUnion ? "clay" : b == BlendMode.HardUnion ? "hard" : b == BlendMode.Subtract ? "cut" : "keep";

        public static Color BlendTagColor(BlendMode b) =>
            b == BlendMode.Subtract ? Cut : b == BlendMode.Intersect ? Keep : Muted;
    }
}
