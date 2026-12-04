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
        /// <summary>Scale the user picked (saved between runs).</summary>
        public static float UserScale = 1f;
        /// <summary>Smallest window, in logical pixels, the layout needs (panel, view and top bar).</summary>
        public const float MinLogicalWidth = 1000f, MinLogicalHeight = 600f;
        public const float LabelWidth = 112f;

        static Texture2D _white, _dot, _ring;
        static GUIStyle _window;
        public static GUIStyle Window { get { Ensure(); return _window; } }
        static GUIStyle _label, _muted, _section, _note, _button, _primary, _field, _tag, _rowLabel, _tileLabel, _title, _step, _stepNum, _thumb, _track;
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

        /// <summary>Call at the top of OnGUI.</summary>
        public static void BeginFrame()
        {
            Ensure();
            _field_n = 0;
            // Never scale so far that the layout runs off the window (that used to push the ui-size
            // button off screen, locking you out); below 1x only if the window itself is that small.
            float fit = Mathf.Min(Screen.width / MinLogicalWidth, Screen.height / MinLogicalHeight);
            Scale = Mathf.Max(Mathf.Min(1f, UserScale), Mathf.Min(UserScale, fit));
            GUI.matrix = Matrix4x4.Scale(new Vector3(Scale, Scale, 1f));
            var o = GUIUtility.GUIToScreenPoint(Vector2.zero);
            float k = Mathf.Max(1e-4f, GUIUtility.GUIToScreenPoint(Vector2.right).x - o.x);
            _frameOrigin = o / k;
            GUI.skin.settings.cursorColor = Ink;
            GUI.skin.settings.selectionColor = new Color(Clay.r, Clay.g, Clay.b, 0.35f);
        }

        public static float Width => Screen.width / Scale;
        public static float Height => Screen.height / Scale;

        static void Ensure()
        {
            if (_button != null && _white != null) return;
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
            _font = GUI.skin.font;

            _label = Style(13, Ink);
            _muted = Style(12, Muted);
            _section = Style(11, Muted); _section.fontStyle = FontStyle.Bold;
            _note = Style(12, Muted); _note.wordWrap = true; _note.richText = true;
            _tag = Style(11, Muted); _tag.alignment = TextAnchor.MiddleRight;
            _rowLabel = Style(13, Ink); _rowLabel.clipping = TextClipping.Clip; _rowLabel.alignment = TextAnchor.MiddleLeft;
            _tileLabel = Style(11, Ink); _tileLabel.alignment = TextAnchor.UpperCenter; _tileLabel.clipping = TextClipping.Clip;
            _title = Style(16, Ink); _title.fontStyle = FontStyle.Bold;
            _step = Style(13, Muted); _step.alignment = TextAnchor.MiddleLeft;
            _stepNum = Style(10, Muted); _stepNum.alignment = TextAnchor.MiddleRight; _stepNum.padding = new RectOffset(0, 3, 2, 0);

            _button = KeyStyle(Key, Tile, KeyEdge, Ink);
            _primary = KeyStyle(Clay, new Color(0.84f, 0.45f, 0.29f), ClayDeep, Color.white);
            _primary.fontStyle = FontStyle.Bold;

            _field = Style(13, Ink);
            _field.normal.background = Tex(3, 3, (x, y) => x == 1 && y == 1 ? FieldBg : KeyEdge);
            _field.focused.background = Tex(3, 3, (x, y) => x == 1 && y == 1 ? FieldBg : Clay);
            _field.hover.background = _field.normal.background;
            _field.focused.textColor = _field.hover.textColor = Ink;
            _field.border = new RectOffset(1, 1, 1, 1);
            _field.padding = new RectOffset(5, 5, 3, 3);
            _field.margin = new RectOffset(2, 2, 2, 2);
            _field.clipping = TextClipping.Clip;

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
            var s = Style(13, text);
            s.alignment = TextAnchor.MiddleCenter;
            s.padding = new RectOffset(10, 10, 4, 6);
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
            GUILayout.Space(12);
            var r = GUILayoutUtility.GetRect(10, 16, GUILayout.ExpandWidth(true));
            var c = new GUIContent(title.ToLowerInvariant());
            float w = _section.CalcSize(c).x;
            GUI.Label(new Rect(r.x, r.y, w, r.height), c, _section);
            Rect(new Rect(r.x + w + 2, r.y + r.height * 0.55f, r.width - w - 2, 1), Rule);
            GUILayout.Space(2);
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
            int result = current;
            GUILayout.BeginHorizontal();
            for (int i = 0; i < options.Length; i++)
                if (GUILayout.Toggle(i == current, options[i], i == current ? _primary : _button) && i != current) result = i;
            GUILayout.EndHorizontal();
            return result;
        }

        /// <summary>Choice laid out over several rows.</summary>
        public static int ChoiceRows(int current, string[] options, int perRow)
        {
            Ensure();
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
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, _label, GUILayout.Width(LabelWidth));
            int r = Choice(current, options);
            GUILayout.EndHorizontal();
            return r;
        }

        public static float Slider(string label, float value, float min, float max)
        {
            Ensure();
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
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, _label, GUILayout.Width(LabelWidth));
            v.x = FloatField(v.x, GUILayout.MinWidth(40));
            v.y = FloatField(v.y, GUILayout.MinWidth(40));
            v.z = FloatField(v.z, GUILayout.MinWidth(40));
            GUILayout.EndHorizontal();
            return v;
        }

        public static string Text(string label, string value)
        {
            GUILayout.BeginHorizontal();
            if (label != null) GUILayout.Label(label, _label, GUILayout.Width(LabelWidth));
            value = GUILayout.TextField(value ?? "", _field);
            GUILayout.EndHorizontal();
            return value;
        }

        /// <summary>A square check box drawn in the palette, followed by its label.</summary>
        public static bool Toggle(string label, bool value)
        {
            Ensure();
            var content = new GUIContent(label);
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
            GUILayout.Label(label, _label, GUILayout.Width(LabelWidth));
            swatch = GUILayoutUtility.GetRect(40, 20, GUILayout.ExpandWidth(true));
            GUILayout.EndHorizontal();
            Rect(swatch, KeyEdge);
            Rect(new Rect(swatch.x + 1, swatch.y + 1, swatch.width - 2, swatch.height - 2), new Color(c.r, c.g, c.b, 1));
            var e = Event.current;
            if (e.type == EventType.MouseDown && e.button == 0 && swatch.Contains(e.mousePosition)) { e.Use(); return true; }
            return false;
        }

        /// <summary>A list row: highlight when selected, hover tint. Returns the row rect.</summary>
        public static Rect RowRect(bool selected, float height = 22f)
        {
            var r = GUILayoutUtility.GetRect(10, height, GUILayout.ExpandWidth(true));
            if (selected) { Rect(r, ClaySoft); Rect(new Rect(r.x, r.y, 2, r.height), Clay); }
            else if (r.Contains(Event.current.mousePosition)) Rect(r, new Color(Rule.r, Rule.g, Rule.b, 0.5f));
            return r;
        }

        public static bool Clicked(Rect r)
        {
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
            Rect(r, armed ? ClaySoft : hover ? TileHover : Tile);
            if (armed) Outline(r, Clay);
            if (icon != null && e.type == EventType.Repaint)
            {
                float s = Mathf.Min(r.width - 12, r.height - 22);
                GUI.DrawTexture(new Rect(r.x + (r.width - s) * 0.5f, r.y + 4, s, s), icon, ScaleMode.ScaleToFit, true);
            }
            GUI.Label(new Rect(r.x + 2, r.yMax - 17, r.width - 4, 16), label.ToLowerInvariant(), _tileLabel);
            if (e.type == EventType.MouseDown && e.button == 0 && hover) { e.Use(); return true; }
            return false;
        }

        /// <summary>Lays out a grid of fixed-size cells across the given width.</summary>
        public static void Grid(int count, float cellW, float cellH, float width, Action<Rect, int> draw)
        {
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

        public static string BlendTag(BlendMode b) =>
            b == BlendMode.SmoothUnion ? "clay" : b == BlendMode.HardUnion ? "hard" : b == BlendMode.Subtract ? "cut" : "keep";

        public static Color BlendTagColor(BlendMode b) =>
            b == BlendMode.Subtract ? Cut : b == BlendMode.Intersect ? Keep : Muted;
    }
}
