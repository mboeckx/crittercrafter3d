using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace CritterCrafter.App
{
    /// <summary>
    /// A small HSV picker that floats next to the swatch that opened it: a saturation/value square,
    /// a hue strip, a hex box and the colours used most recently. Click outside to close.
    /// </summary>
    public sealed class ColorPicker
    {
        public bool IsOpen { get; private set; }
        public Rect Rect { get; private set; }

        float _h, _s, _v;
        Action<Color, bool> _onChange;      // colour, final (mouse released)
        Texture2D _sv, _hue;
        float _svHue = -1;
        int _drag;                          // 0 none, 1 square, 2 hue
        string _hex = "";
        static readonly List<Color> Recent = new List<Color>();

        const float W = 236, H = 262;
        float _k = 1f;                      // bigger for fingers

        /// <summary>Opens beside <paramref name="anchor"/>; onChange gets every change and a final call on release.</summary>
        public void Open(Rect anchor, Color c, Action<Color, bool> onChange)
        {
            Color.RGBToHSV(c, out _h, out _s, out _v);
            _onChange = onChange;
            _hex = ColorUtility.ToHtmlStringRGB(c);
            _k = Ui.Touch ? Mathf.Clamp(Mathf.Min((Ui.Width - 16f) / W, (Ui.Height - 16f) / H), 1f, 1.45f) : 1f;
            float w = W * _k, h = H * _k;
            float x = Mathf.Min(anchor.x, Ui.Width - w - 8), y = anchor.yMax + 4;
            if (y + h > Ui.Height - 8) y = Mathf.Max(8, anchor.y - h - 4);
            if (Ui.Touch && y + h > Ui.Height - 8) y = Mathf.Max(8, Ui.Height - h - 8);
            Rect = new Rect(Mathf.Max(8, x), y, w, h);
            IsOpen = true;
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            var c = Current;
            Recent.RemoveAll(r => (r - c).maxColorComponent < 0.004f);
            Recent.Insert(0, c);
            if (Recent.Count > 10) Recent.RemoveAt(Recent.Count - 1);
        }

        Color Current => Color.HSVToRGB(_h, _s, _v);

        /// <summary>
        /// Draw/handle. Call twice per OnGUI: first (inputOnly) before the rest of the UI so the picker gets
        /// mouse events before the controls underneath it, then again at the end to paint on top.
        /// </summary>
        public void OnGUI(bool inputPass)
        {
            if (!IsOpen) return;
            var e = Event.current;
            if (inputPass == (e.type == EventType.Repaint)) return;
            if (inputPass && e.type == EventType.MouseDown && !Rect.Contains(e.mousePosition)) { Close(); e.Use(); return; }
            if (inputPass && e.type == EventType.KeyDown && (e.keyCode == KeyCode.Escape || e.keyCode == KeyCode.Return)) { Close(); e.Use(); return; }

            EnsureTextures();
            var r = Rect;
            Ui.Rect(new Rect(r.x + 3, r.y + 4, r.width, r.height), new Color(0, 0, 0, 0.12f));
            Ui.Rect(r, Ui.KeyEdge);
            Ui.Rect(new Rect(r.x + 1, r.y + 1, r.width - 2, r.height - 2), Ui.Panel);

            float k = _k;
            var sq = new Rect(r.x + 10 * k, r.y + 10 * k, 180 * k, 150 * k);
            var hue = new Rect(sq.xMax + 10 * k, sq.y, 26 * k, sq.height);
            if (e.type == EventType.Repaint)
            {
                GUI.DrawTexture(sq, _sv);
                GUI.DrawTexture(hue, _hue);
            }
            Ui.Ring(new Vector2(sq.x + _s * sq.width, sq.yMax - _v * sq.height), 6 * k, _v > 0.5f ? Ui.Ink : Color.white);
            Ui.Rect(new Rect(hue.x - 2, hue.yMax - _h * hue.height - 1, hue.width + 4, 3), Ui.Ink);

            bool changed = false, final = false;
            if (e.type == EventType.MouseDown && e.button == 0)
            {
                if (sq.Contains(e.mousePosition)) _drag = 1;
                else if (hue.Contains(e.mousePosition)) _drag = 2;
            }
            if (_drag != 0 && (e.type == EventType.MouseDown || e.type == EventType.MouseDrag))
            {
                if (_drag == 1)
                {
                    _s = Mathf.Clamp01((e.mousePosition.x - sq.x) / sq.width);
                    _v = Mathf.Clamp01((sq.yMax - e.mousePosition.y) / sq.height);
                }
                else _h = Mathf.Clamp01((hue.yMax - e.mousePosition.y) / hue.height);
                changed = true;
                e.Use();
            }
            if (_drag != 0 && e.rawType == EventType.MouseUp) { _drag = 0; changed = final = true; e.Use(); }

            // hex and the current colour
            var preview = new Rect(r.x + 10 * k, sq.yMax + 10 * k, 36 * k, 22 * k);
            Ui.Swatch(preview, Current);
            GUI.SetNextControlName("ccpicker-hex");
            var hexR = new Rect(preview.xMax + 6, preview.y, 90 * k, 22 * k);
            string hex = GUI.TextField(hexR, changed ? ColorUtility.ToHtmlStringRGB(Current) : _hex, 7, Ui.Field);
            if (changed) _hex = ColorUtility.ToHtmlStringRGB(Current);
            else if (hex != _hex)
            {
                _hex = hex;
                if (ColorUtility.TryParseHtmlString("#" + hex.TrimStart('#'), out var parsed))
                {
                    Color.RGBToHSV(parsed, out _h, out _s, out _v);
                    changed = final = true;
                }
            }
            GUI.Label(new Rect(hexR.xMax + 6, hexR.y + 2, 40, hexR.height - 4), "hex", Ui.MutedLabel);
            if (Ui.Touch)
            {
                Ui.BeginFixedIds(0x7C420000);
                bool done = Ui.IconButton(new Rect(r.xMax - 46, preview.y + (preview.height - 42) * 0.5f, 40, 42), UiIcon.Check, "done");
                Ui.EndFixedIds();
                if (done) { Close(); return; }
            }

            // recent colours
            float x = r.x + 10 * k, y = preview.yMax + 10 * k;
            for (int i = 0; i < Recent.Count; i++)
            {
                var sw = new Rect(x + i * 21 * k, y, 18 * k, 18 * k);
                Ui.Swatch(sw, Recent[i]);
                if (Ui.Clicked(sw)) { Color.RGBToHSV(Recent[i], out _h, out _s, out _v); _hex = ColorUtility.ToHtmlStringRGB(Current); changed = final = true; }
            }

            if (changed) _onChange?.Invoke(Current, final);
            // swallow clicks inside the picker so nothing underneath reacts
            if (inputPass && e.isMouse && Rect.Contains(e.mousePosition) && e.type != EventType.Used && e.type != EventType.MouseMove) e.Use();
        }

        void EnsureTextures()
        {
            if (_hue == null)
            {
                _hue = new Texture2D(1, 64, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
                for (int y = 0; y < 64; y++) _hue.SetPixel(0, y, Color.HSVToRGB(y / 63f, 1, 1));
                _hue.Apply();
            }
            if (_sv == null) _sv = new Texture2D(48, 48, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
            if (Mathf.Abs(_svHue - _h) < 1e-4f) return;
            _svHue = _h;
            for (int y = 0; y < 48; y++)
                for (int x = 0; x < 48; x++)
                    _sv.SetPixel(x, y, Color.HSVToRGB(_h, x / 47f, y / 47f));
            _sv.Apply();
        }
    }
}
