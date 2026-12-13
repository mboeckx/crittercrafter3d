using System;
using UnityEngine;

namespace CritterCrafter.App
{
    /// <summary>
    /// The touch layout for phones and tablets. Portrait (taller than wide): a top bar, the 3D view, a sheet
    /// with the step's controls that slides up from the bottom, and the six steps as icons along the bottom.
    /// Square and landscape: the steps run down a rail on the left and the sheet sits on the right. Every
    /// icon shows what it does when held. In the view, one finger uses the tool (or turns the view when it
    /// starts off the creature), two fingers move and zoom, and taps select.
    /// </summary>
    public partial class CritterApp
    {
        const string TouchScaleKey = "ui-scale-touch", TouchHintsKey = "touch-hints-shown";
        const float TTop = 52f, TBar = 60f, TRail = 64f, THead = 46f, TBtn = 46f;

        enum SheetState { Closed, Half, Full }
        SheetState _sheet = SheetState.Half;
        bool _sideOpen = true, _menuOpen;
        float _sheetDrag = -1f, _sheetGrabY, _sheetGrabH;
        bool _sheetMoved;
        Rect _safe, _topRect, _railRect, _sheetRect, _viewRect;

        // tools the keyboard modifiers do on a desktop
        bool _keepPlacing, _multiSelect, _snap, _eyedropper, _pickParts, _gradientEverywhere;

        // two-finger gestures, and undoing what the first finger had just started
        bool _gesture;
        Vector2 _gCenter; float _gSpread;
        int _undoPushes, _pressPushes;
        float _pressTime;

        static readonly UiIcon[] StepIcons = { UiIcon.Build, UiIcon.Sculpt, UiIcon.Skeleton, UiIcon.Animate, UiIcon.Paint, UiIcon.Export };
        static readonly string[] StepTips =
        {
            "1 · build: add shapes, eyes and mouths",
            "2 · sculpt: push and pull the surface",
            "3 · skeleton: bones and joints",
            "4 · animate: pose bones and key clips",
            "5 · paint: colour, texture and look",
            "6 · export: glTF, OBJ, gif and settings",
        };

        bool Portrait => _safe.height >= _safe.width * 1.25f;

        // ------------------------------------------------------------------ layout

        void TouchLayout()
        {
            var sa = Screen.safeArea;
            float s = Ui.Scale;
            _safe = new Rect(sa.x / s, (Screen.height - sa.yMax) / s, sa.width / s, sa.height / s);
            if (_safe.width < 10 || _safe.height < 10) _safe = new Rect(0, 0, Ui.Width, Ui.Height);
            _topRect = new Rect(_safe.x, _safe.y, _safe.width, TTop);
            if (Portrait)
            {
                _railRect = new Rect(_safe.x, _safe.yMax - TBar, _safe.width, TBar);
                float avail = _railRect.y - _topRect.yMax;
                float h = SheetHeight(avail);
                _sheetRect = new Rect(_safe.x, _railRect.y - h, _safe.width, h);
                _viewRect = new Rect(_safe.x, _topRect.yMax, _safe.width, _sheetRect.y - _topRect.yMax);
            }
            else
            {
                float rail = Mathf.Min(TRail, Mathf.Max(52f, _safe.width * 0.12f));
                _railRect = new Rect(_safe.x, _topRect.yMax, rail, _safe.yMax - _topRect.yMax);
                float w = _sideOpen ? Mathf.Clamp((_safe.width - rail) * 0.46f, 250f, 400f) : 0f;
                _sheetRect = new Rect(_safe.xMax - w, _topRect.yMax, w, _safe.yMax - _topRect.yMax);
                _viewRect = new Rect(_railRect.xMax, _topRect.yMax, _sheetRect.x - _railRect.xMax, _safe.yMax - _topRect.yMax);
            }
        }

        float SheetHeight(float avail, SheetState? state = null)
        {
            if (state == null && _sheetDrag >= 0f) return Mathf.Clamp(_sheetDrag, THead, avail - 60f);
            switch (state ?? _sheet)
            {
                case SheetState.Closed: return THead;
                case SheetState.Half: return Mathf.Round(Mathf.Max(THead + 120f, avail * 0.46f));
                default: return Mathf.Round(avail - Mathf.Min(140f, avail * 0.22f));
            }
        }

        void OpenSheet()
        {
            if (Portrait) { if (_sheet == SheetState.Closed) _sheet = SheetState.Half; }
            else _sideOpen = true;
        }

        void ToggleSheet()
        {
            if (Portrait) _sheet = _sheet == SheetState.Closed ? SheetState.Half : SheetState.Closed;
            else _sideOpen = !_sideOpen;
        }

        // ------------------------------------------------------------------ frame

        void DrawTouchFrame(bool interactive)
        {
            TouchLayout();
            // the strips outside the safe area (notches, rounded corners, navigation bar)
            var c = Ui.Paper;
            Ui.Rect(new Rect(0, 0, Ui.Width, _safe.y), c);
            Ui.Rect(new Rect(0, _safe.yMax, Ui.Width, Ui.Height - _safe.yMax), c);
            Ui.Rect(new Rect(0, _safe.y, _safe.x, _safe.height), c);
            Ui.Rect(new Rect(_safe.xMax, _safe.y, Ui.Width - _safe.xMax, _safe.height), c);

            DrawTouchTop(_topRect);
            if (interactive) DrawUpdateBanner();
            DrawViewport(interactive);
            DrawTouchToast();
            DrawTouchSheet(_sheetRect);
            DrawTouchSteps(_railRect);

            if (interactive && Event.current.type == EventType.Repaint && PlayerPrefs.GetInt(TouchHintsKey, 0) == 0)
            {
                PlayerPrefs.SetInt(TouchHintsKey, 1);
                Toast("one finger turns the view, two fingers move and zoom. Hold any icon to see what it does.");
                _toastUntil = Time.unscaledTime + 9f;
            }
        }

        void DrawTouchTop(Rect r)
        {
            Ui.Rect(r, Ui.Paper);
            Ui.Rect(new Rect(r.x, r.yMax - 2, r.width, 2), Ui.Clay);
            float y = r.y + (r.height - TBtn) * 0.5f - 1;
            if (Ui.IconButton(new Rect(r.x + 4, y, TBtn, TBtn), UiIcon.Menu, "menu: new, open, save, gif, dark mode, size")) _menuOpen = true;

            float right = r.xMax - 4;
            if (!Portrait && !_sideOpen)
            {
                right -= TBtn;
                if (Ui.IconButton(new Rect(right, y, TBtn, TBtn), UiIcon.PanelRight, "show the " + StepNames[(int)_step] + " panel")) _sideOpen = true;
            }
            right -= TBtn;
            GUI.enabled = _redo.Count > 0;
            if (Ui.IconButton(new Rect(right, y, TBtn, TBtn), UiIcon.Redo, "redo")) Redo();
            right -= TBtn;
            GUI.enabled = _undo.Count > 0;
            if (Ui.IconButton(new Rect(right, y, TBtn, TBtn), UiIcon.Undo, "undo")) Undo();
            GUI.enabled = true;

            float x = r.x + TBtn + 10;
            if (_preview.Busy)
            {
                float a = 0.35f + 0.65f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 4f));
                Ui.Dot(new Vector2(right - 10, r.center.y), 4f, new Color(Ui.Clay.r, Ui.Clay.g, Ui.Clay.b, a));
                right -= 18;
            }
            var title = new Rect(x, r.y, Mathf.Max(10, right - x - 4), r.height - 2);
            GUI.Label(title, _name + (_dirty ? "  •" : ""), Ui.Strong);
        }

        void DrawTouchSteps(Rect r)
        {
            Ui.Rect(r, Ui.Paper);
            bool across = Portrait;
            if (across) Ui.Rect(new Rect(r.x, r.y, r.width, 1), Ui.Rule);
            else Ui.Rect(new Rect(r.xMax - 1, r.y, 1, r.height), Ui.Rule);
            int n = StepIcons.Length;
            float cell = (across ? r.width : r.height) / n;
            for (int i = 0; i < n; i++)
            {
                var c = across ? new Rect(r.x + i * cell, r.y + 2, cell, r.height - 4) : new Rect(r.x + 2, r.y + i * cell, r.width - 4, cell);
                float size = Mathf.Min(54f, Mathf.Min(c.width, c.height));
                var b = new Rect(c.center.x - size * 0.5f, c.center.y - size * 0.5f, size, size);
                bool active = i == (int)_step;
                if (active)
                {
                    if (across) Ui.RoundRect(new Rect(c.center.x - 14, r.y + 1, 28, 3), Ui.Clay);
                    else Ui.RoundRect(new Rect(r.x + 1, c.center.y - 14, 3, 28), Ui.Clay);
                }
                if (Ui.IconButton(b, StepIcons[i], StepTips[i], active))
                {
                    if (active) ToggleSheet();
                    else { GoTo((Step)i); OpenSheet(); }
                }
            }
        }

        void DrawTouchSheet(Rect r)
        {
            if (r.width < 1f || r.height < 1f) return;
            Ui.Rect(r, Ui.Panel);
            if (Portrait) Ui.Rect(new Rect(r.x, r.y, r.width, 1), Ui.Rule);
            else Ui.Rect(new Rect(r.x, r.y, 1, r.height), Ui.Rule);

            var head = new Rect(r.x, r.y, r.width, THead);
            var e = Event.current;
            UiIcon chevron; string tip;
            if (!Portrait) { chevron = UiIcon.ChevronRight; tip = "hide the panel (the view gets the room)"; }
            else if (_sheet == SheetState.Full) { chevron = UiIcon.ChevronDown; tip = "make the panel smaller"; }
            else if (_sheet == SheetState.Half) { chevron = UiIcon.ChevronUp; tip = "make the panel taller (or drag its top edge)"; }
            else { chevron = UiIcon.ChevronUp; tip = "open the panel"; }
            if (Ui.IconButton(new Rect(head.xMax - TBtn - 2, head.y, TBtn, THead), chevron, tip))
            {
                if (!Portrait) _sideOpen = false;
                else _sheet = _sheet == SheetState.Full ? SheetState.Half : _sheet == SheetState.Half ? SheetState.Full : SheetState.Half;
            }
            Ui.Icon(new Rect(head.x + 10, head.y, 28, THead), StepIcons[(int)_step], Ui.Clay, 22f);
            GUI.Label(new Rect(head.x + 44, head.y, head.width - 100, THead), StepNames[(int)_step], Ui.Strong);
            if (Portrait)
            {
                // the grip: drag it to size the sheet, tap it to open or close
                Ui.RoundRect(new Rect(head.center.x - 18, head.y + 6, 36, 4), Ui.Rule);
                int id = GUIUtility.GetControlID(FocusType.Passive);
                switch (e.GetTypeForControl(id))
                {
                    case EventType.MouseDown when e.button == 0 && head.Contains(e.mousePosition):
                        GUIUtility.hotControl = id; _sheetGrabY = e.mousePosition.y; _sheetGrabH = r.height; _sheetMoved = false;
                        e.Use();
                        break;
                    case EventType.MouseDrag when GUIUtility.hotControl == id:
                        if (Mathf.Abs(e.mousePosition.y - _sheetGrabY) > 6f) _sheetMoved = true;
                        if (_sheetMoved) _sheetDrag = _sheetGrabH - (e.mousePosition.y - _sheetGrabY);
                        e.Use();
                        break;
                    case EventType.MouseUp when GUIUtility.hotControl == id:
                        GUIUtility.hotControl = 0;
                        if (!_sheetMoved) _sheet = _sheet == SheetState.Closed ? SheetState.Half : SheetState.Closed;
                        else
                        {
                            float avail = _railRect.y - _topRect.yMax, h = _sheetDrag, best = float.MaxValue;
                            foreach (SheetState st in Enum.GetValues(typeof(SheetState)))
                            {
                                float d = Mathf.Abs(SheetHeight(avail, st) - h);
                                if (d < best) { best = d; _sheet = st; }
                            }
                        }
                        _sheetDrag = -1f;
                        e.Use();
                        break;
                }
            }
            if (r.height <= THead + 8f) return;
            Ui.Rect(new Rect(r.x + 12, head.yMax - 1, r.width - 24, 1), Ui.Rule);
            DrawPanelBody(new Rect(r.x + (Portrait ? 0 : 1), head.yMax, r.width - (Portrait ? 0 : 1), r.height - THead));
        }

        void DrawTouchToast()
        {
            if (_toast == null || Time.unscaledTime >= _toastUntil) return;
            var content = new GUIContent(_toast);
            var st = new GUIStyle(Ui.Label) { alignment = TextAnchor.MiddleCenter, wordWrap = true };
            st.normal.textColor = Color.white;
            float w = Mathf.Min(_viewRect.width - 24f, st.CalcSize(content).x + 28f);
            float h = st.CalcHeight(content, w - 20f) + 16f;
            var r = new Rect(_viewRect.center.x - w * 0.5f, _viewRect.yMax - h - 12f - (SelectionBarShown ? TBtn + 10f : 0f), w, h);
            Ui.RoundRect(r, _toastBad ? Ui.Cut : (Ui.Dark ? new Color(0.36f, 0.33f, 0.3f) : Ui.Ink));
            GUI.Label(new Rect(r.x + 10, r.y, r.width - 20, r.height), content, st);
            if (Ui.Clicked(r)) _toastUntil = 0;
        }

        // ------------------------------------------------------------------ menu

        Rect MenuRect
        {
            get
            {
                float w = Mathf.Min(300f, _safe.width - 16f);
                float h = 8 * 48f + 40f;
                h = Mathf.Min(h, _safe.height - TTop);
                return new Rect(_safe.x + 6f, _topRect.yMax - 2f, w, h);
            }
        }

        void DrawTouchMenu()
        {
            var e = Event.current;
            var r = MenuRect;
            if (e.type == EventType.MouseDown && !r.Contains(e.mousePosition)) { _menuOpen = false; e.Use(); return; }
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape) { _menuOpen = false; e.Use(); return; }
            Ui.Rect(new Rect(0, 0, Ui.Width, Ui.Height), new Color(0.17f, 0.15f, 0.13f, 0.25f));
            Ui.RoundRect(new Rect(r.x + 2, r.y + 4, r.width, r.height), new Color(0, 0, 0, 0.18f));
            GUI.ModalWindow(0x0C418, r, _ => MenuContents(r.size), GUIContent.none, Ui.Window);
        }

        void MenuContents(Vector2 size)
        {
            float y = 6f, w = size.x;
            bool Row(UiIcon icon, string label, bool enabled = true)
            {
                var row = new Rect(0, y, w, 48f);
                y += 48f;
                Ui.Icon(new Rect(10, row.y, 32, row.height), icon, enabled ? Ui.Ink : Ui.Muted, 22f);
                var st = enabled ? Ui.Label : Ui.MutedLabel;
                GUI.Label(new Rect(52, row.y, w - 60, row.height), label, new GUIStyle(st) { alignment = TextAnchor.MiddleLeft });
                Ui.Rect(new Rect(52, row.yMax - 1, w - 60, 1), Ui.Rule);
                return enabled && Ui.Clicked(row);
            }
            if (Row(UiIcon.New, "new creature")) { _menuOpen = false; ConfirmDiscard(() => NewCritter(false)); }
            if (Row(UiIcon.Sample, "open the sample creature")) { _menuOpen = false; ConfirmDiscard(() => NewCritter(true)); }
            if (Row(UiIcon.Open, "open...")) { _menuOpen = false; OpenDialog(DialogKind.Open); }
            if (Row(UiIcon.Save, "save")) { _menuOpen = false; Save(false); }
            if (Row(UiIcon.SaveAs, "save as...")) { _menuOpen = false; Save(true); }
            if (Row(UiIcon.Record, _gifBusy ? "saving gif..." : GifRecordsClip ? "record a gif of this clip" : "record a turntable gif", !_gifBusy))
            { _menuOpen = false; CaptureGif(GifRecordsClip); }
            if (Row(Ui.Dark ? UiIcon.Sun : UiIcon.Moon, Ui.Dark ? "light mode" : "dark mode")) SetDarkMode(!Ui.Dark);

            // interface size: - 100% +
            var sr = new Rect(0, y, w, 48f);
            Ui.Icon(new Rect(10, sr.y, 32, sr.height), UiIcon.TextSize, Ui.Ink, 22f);
            GUI.Label(new Rect(52, sr.y, 110, sr.height), $"size {Ui.UserScale * 100f:0}%", new GUIStyle(Ui.Label) { alignment = TextAnchor.MiddleLeft });
            if (Ui.IconButton(new Rect(w - 2 * TBtn - 6, sr.y + 1, TBtn, TBtn), UiIcon.Minus, "smaller interface")) SetUiScale(Ui.UserScale - 0.1f);
            if (Ui.IconButton(new Rect(w - TBtn - 6, sr.y + 1, TBtn, TBtn), UiIcon.Plus, "bigger interface")) SetUiScale(Ui.UserScale + 0.1f);
            y += 48f;
            GUI.Label(new Rect(14, y + 4, w - 28, 24), "critter crafter " + Application.version, Ui.MutedLabel);
        }

        // ------------------------------------------------------------------ tools over the view

        float _stripX, _stripY, _stripTop, _stripBottom;

        Rect NextStripRect()
        {
            if (_stripY + TBtn > _stripBottom && _stripY > _stripTop) { _stripX += TBtn + 6f; _stripY = _stripTop; }
            var r = new Rect(_stripX, _stripY, TBtn, TBtn);
            _stripY += TBtn + 6f;
            return r;
        }

        bool Tool(UiIcon icon, string tip, bool on = false) => Ui.IconButton(NextStripRect(), icon, tip, on, Ui.IconLook.Floating);
        void ToolGap() => _stripY += 8f;

        bool SelectionBarShown => _step == Step.Build && _placing == null && !_airDraw && (selShapes.Count > 0 || selEye >= 0 || selMouth >= 0);

        /// <summary>
        /// The floating tool buttons and sliders of the step. Called twice: before the view's tools with the
        /// input events (so a press on a button isn't a stroke), and after them to paint on top.
        /// </summary>
        void TouchViewControls()
        {
            var v = _viewRect;
            if (v.width < 60f || v.height < 60f) return;
            Ui.BeginFixedIds(0x7C410000);
            try { ViewControls(v); }
            finally { Ui.EndFixedIds(); }
        }

        void ViewControls(Rect v)
        {
            _stripX = v.x + 8f; _stripTop = _stripY = v.y + 8f; _stripBottom = v.yMax - 8f;

            if (Ui.IconButton(new Rect(v.xMax - TBtn - 8f, v.y + 8f, TBtn, TBtn), UiIcon.Frame, "frame the creature", false, Ui.IconLook.Floating))
                FrameCreature();

            switch (_step)
            {
                case Step.Build:
                    if (_placing != null)
                    {
                        if (Tool(UiIcon.Close, "stop placing")) _placing = null;
                        if (Tool(UiIcon.Repeat, "keep placing: every tap puts down another", _keepPlacing)) _keepPlacing = !_keepPlacing;
                        if (Tool(UiIcon.Symmetry, "symmetry: mirror across the middle", symmetry)) symmetry = !symmetry;
                        break;
                    }
                    if (_airDraw)
                    {
                        if (Tool(UiIcon.Close, "stop drawing tubes")) _airDraw = false;
                        break;
                    }
                    GizmoTools(true);
                    ToolGap();
                    if (Tool(UiIcon.BoxSelect, "box select: drag a box around parts", _boxSelect)) _boxSelect = !_boxSelect;
                    if (Tool(UiIcon.MultiSelect, "select several: taps add to the selection", _multiSelect)) _multiSelect = !_multiSelect;
                    if (Tool(UiIcon.Snap, "snap: moves in 5 cm steps, turns in 15°", _snap)) _snap = !_snap;
                    if (Tool(UiIcon.Symmetry, "symmetry: mirror across the middle", symmetry)) symmetry = !symmetry;
                    if (SelectionBarShown) SelectionBar();
                    break;
                case Step.Sculpt:
                    if (Tool(UiIcon.Grab, "grab: drag the surface around", _sculptMode == SculptMode.Grab)) _sculptMode = SculptMode.Grab;
                    if (Tool(UiIcon.Inflate, "inflate: push the surface out", _sculptMode == SculptMode.Inflate)) _sculptMode = SculptMode.Inflate;
                    if (Tool(UiIcon.Deflate, "deflate: push the surface in", _sculptMode == SculptMode.Deflate)) _sculptMode = SculptMode.Deflate;
                    ToolGap();
                    if (Tool(UiIcon.Symmetry, "symmetry: mirror strokes across the middle", symmetry)) symmetry = !symmetry;
                    BrushSliders(ref _brushRadius, SculptMin, SculptMax, "brush size", _sculptMode == SculptMode.Grab ? null : "strength", ref _sculptStrength, 0.05f, 1f);
                    break;
                case Step.Skeleton:
                    if (Tool(UiIcon.Pencil, "draw bones: drag along a leg, tail or tentacle", _boneDraw)) _boneDraw = !_boneDraw;
                    if (Tool(UiIcon.Symmetry, "symmetry: mirror edits to paired bones", symmetry)) symmetry = !symmetry;
                    break;
                case Step.Animate:
                    if (SelectedBone is BoneNode b)
                    {
                        if (b.parentId < 0) GizmoTools(false);
                        else
                        {
                            if (Tool(UiIcon.Rotate, "turn the bone", _gizmoMode != Gizmo.Mode.Scale)) _gizmoMode = Gizmo.Mode.Rotate;
                            if (Tool(UiIcon.Scale, "squash and stretch the bone", _gizmoMode == Gizmo.Mode.Scale)) _gizmoMode = Gizmo.Mode.Scale;
                        }
                        ToolGap();
                    }
                    if (Tool(_playing ? UiIcon.Pause : UiIcon.Play, _playing ? "pause" : "play the clip")) TogglePlay();
                    if (Clip != null && Tool(UiIcon.SetKey, KeyAt(Clip, _time) != null ? "update the keyframe here" : "set a keyframe here", _poseDirty)) SetKey(Clip);
                    break;
                case Step.Paint:
                    if (Tool(UiIcon.Brush, "brush", _paintTool == PaintTool.Brush)) _paintTool = PaintTool.Brush;
                    if (Tool(UiIcon.Eraser, "eraser: brings back the colour under the paint", _paintTool == PaintTool.Erase)) _paintTool = PaintTool.Erase;
                    if (Tool(UiIcon.Gradient, "gradient: drag across a part", _paintTool == PaintTool.Gradient)) _paintTool = PaintTool.Gradient;
                    if (Tool(UiIcon.Fill, "fill: tap a part", _paintTool == PaintTool.Fill)) _paintTool = PaintTool.Fill;
                    ToolGap();
                    if (Tool(UiIcon.Eyedropper, "pick a colour: tap the creature", _eyedropper)) { _eyedropper = !_eyedropper; _pickParts = false; }
                    if (Tool(UiIcon.Target, "paint only on parts you tap (tap again to drop one)", _pickParts)) { _pickParts = !_pickParts; _eyedropper = false; }
                    if (Tool(UiIcon.Symmetry, "mirror: paint both sides", _paintMirror)) _paintMirror = !_paintMirror;
                    if (_paintTool == PaintTool.Brush || _paintTool == PaintTool.Erase)
                        BrushSliders(ref _paintRadius, PaintMin, PaintMax, "brush size", _paintTool == PaintTool.Erase ? "strength" : "opacity", ref _paintOpacity, 0.02f, 1f);
                    break;
            }

            string hint = TouchHint();
            if (hint != null)
            {
                var st = Ui.Label;
                float w = Mathf.Min(v.width - 2 * (TBtn + 20f), st.CalcSize(new GUIContent(hint)).x + 28f);
                if (w > 80f) Ui.Pill(new Rect(v.center.x - w * 0.5f, v.y + 12f, w, 34f), hint);
            }
        }

        void GizmoTools(bool all)
        {
            if (Tool(UiIcon.Move, "move", _gizmoMode == Gizmo.Mode.Move)) _gizmoMode = Gizmo.Mode.Move;
            if (Tool(UiIcon.Rotate, "turn", _gizmoMode == Gizmo.Mode.Rotate)) _gizmoMode = Gizmo.Mode.Rotate;
            if (Tool(UiIcon.Scale, "size (the middle square sizes evenly)", _gizmoMode == Gizmo.Mode.Scale)) _gizmoMode = Gizmo.Mode.Scale;
            if (all && Tool(UiIcon.All, "move, turn and size at once", _gizmoMode == Gizmo.Mode.All)) _gizmoMode = Gizmo.Mode.All;
        }

        /// <summary>Copy, mirror, place copies and delete, along the bottom of the view while parts are selected.</summary>
        void SelectionBar()
        {
            var v = _viewRect;
            float y = v.yMax - TBtn - 8f, x = v.x + 8f;
            Rect Next() { var r = new Rect(x, y, TBtn, TBtn); x += TBtn + 6f; return r; }
            bool eyeOrShapes = selShapes.Count > 0 || SelectedEye != null;
            if (Ui.IconButton(Next(), UiIcon.Copy, "duplicate the selection", false, Ui.IconLook.Floating, eyeOrShapes)) DuplicateSelection();
            if (Ui.IconButton(Next(), UiIcon.Mirror, "mirror copy across the middle", false, Ui.IconLook.Floating, eyeOrShapes)) MirrorSelection();
            if (Ui.IconButton(Next(), UiIcon.PlaceCopy, "place copies: tap where each goes", false, Ui.IconLook.Floating, eyeOrShapes)) StartPlacingCopy();
            if (Ui.IconButton(Next(), UiIcon.Delete, "delete the selection", false, Ui.IconLook.Floating)) DeleteSelection();
        }

        // ------------------------------------------------------------------ brush sliders

        int _vsHot = -1;
        float _vsStartT, _vsStartY;

        /// <summary>Upright sliders on the right of the view for the brush: size (and strength or opacity).</summary>
        void BrushSliders(ref float size, float min, float max, string sizeTip, string secondTip, ref float second, float min2, float max2)
        {
            var v = _viewRect;
            float h = Mathf.Min(220f, v.height - TBtn - 40f);
            if (h < 80f) return;
            float top = v.y + TBtn + 20f;
            float a = Mathf.Log(min), b = Mathf.Log(max);
            float t = (Mathf.Log(Mathf.Clamp(size, min, max)) - a) / (b - a);
            if (VSlider(0, new Rect(v.xMax - 42f, top, 34f, h), ref t, sizeTip, $"size {size:0.###}")) size = Mathf.Exp(Mathf.Lerp(a, b, t));
            if (secondTip == null) return;
            float t2 = Mathf.InverseLerp(min2, max2, second);
            if (VSlider(1, new Rect(v.xMax - 82f, top, 34f, h), ref t2, secondTip, $"{secondTip} {second * 100f:0}%")) second = Mathf.Lerp(min2, max2, t2);
        }

        bool VSlider(int which, Rect r, ref float t, string tip, string value)
        {
            var e = Event.current;
            int id = Ui.NewId();
            bool changed = false;
            switch (e.GetTypeForControl(id))
            {
                case EventType.MouseDown when e.button == 0 && r.Contains(e.mousePosition):
                    GUIUtility.hotControl = id; _vsHot = which; _vsStartT = t; _vsStartY = e.mousePosition.y;
                    e.Use();
                    break;
                case EventType.MouseDrag when GUIUtility.hotControl == id:
                    t = Mathf.Clamp01(_vsStartT - (e.mousePosition.y - _vsStartY) / Mathf.Max(1f, r.height - 20f));
                    changed = true;
                    e.Use();
                    break;
                case EventType.MouseUp when GUIUtility.hotControl == id:
                    GUIUtility.hotControl = 0; _vsHot = -1;
                    e.Use();
                    break;
                case EventType.Repaint:
                {
                    bool held = GUIUtility.hotControl == id;
                    Ui.RoundRect(new Rect(r.x, r.y + 1.5f, r.width, r.height), new Color(0, 0, 0, Ui.Dark ? 0.35f : 0.12f));
                    Ui.RoundRect(r, new Color(Ui.Panel.r, Ui.Panel.g, Ui.Panel.b, 0.94f));
                    float y0 = r.yMax - 10f, y1 = r.y + 10f, y = Mathf.Lerp(y0, y1, t);
                    Ui.RoundRect(new Rect(r.center.x - 2, y1, 4, y0 - y1), Ui.Track);
                    Ui.RoundRect(new Rect(r.center.x - 2, y, 4, y0 - y), Ui.Clay);
                    Ui.Dot(new Vector2(r.center.x, y), held ? 12f : 10f, held ? Ui.ClayDeep : Ui.Clay);
                    if (held) Ui.ShowTip(value, new Rect(r.x - 70f, y - 10f, 60f, 20f));
                    break;
                }
            }
            return changed;
        }

        string TouchHint()
        {
            switch (_step)
            {
                case Step.Build:
                    if (_placing != null) return "tap where it goes: " + _placingLabel.ToLowerInvariant();
                    if (_airDraw) return "draw a tube with one finger";
                    if (_boxSelect) return "drag a box around parts";
                    if (M.shapes.Count == 0 && M.eyes.Count == 0) return "pick a shape in the panel below";
                    return null;
                case Step.Sculpt: return M.sculpt.Count == 0 ? "drag on the creature to sculpt" : null;
                case Step.Skeleton: return _boneDraw ? "draw along a limb to add bones" : null;
                case Step.Animate: return M.bones.Count > 1 && selBone < 0 ? "tap a bone dot to pose it" : null;
                case Step.Paint:
                    if (_eyedropper) return "tap the creature to pick its colour";
                    if (_pickParts) return "tap parts to paint only on them";
                    if (_paintTool == PaintTool.Fill) return "tap a part to fill it";
                    if (_paintTool == PaintTool.Gradient) return "drag across a part";
                    return null;
                default: return null;
            }
        }

        // ------------------------------------------------------------------ taps in the view

        void OnViewTap(Vector2 p)
        {
            bool hasHit = RaycastCreature(p, out var hit);
            switch (_step)
            {
                case Step.Build:
                    if (_placing != null)
                    {
                        var action = _placing;
                        if (!_keepPlacing) _placing = null;
                        action(hasHit ? hit : (MeshHit?)null);
                        return;
                    }
                    if (_airDraw || _boxSelect) return;
                    if (hasHit)
                    {
                        if (hit.partId >= CritterModel.MouthPartOffset) SelectMouth(hit.partId - CritterModel.MouthPartOffset);
                        else if (hit.partId >= CritterModel.EyePartOffset) SelectEye(hit.partId - CritterModel.EyePartOffset);
                        else SelectShape(hit.partId, _multiSelect);
                    }
                    else if (!_multiSelect) { selShapes.Clear(); selEye = -1; selSpline = -1; selMouth = -1; }
                    return;
                case Step.Skeleton:
                    if (_boneDraw) return;
                    if (TagPickAt(hasHit, hit)) return;
                    selBone = -1;   // a tap on a dot selects it before this (see DrawBones)
                    return;
                case Step.Paint:
                    if (!hasHit) return;
                    if (_eyedropper)
                    {
                        var picked = ColorAt(hit);
                        if (_paintTool == PaintTool.Erase) { _eraseColor = picked; _eraseOnlyColor = true; }
                        else _paintColor = picked;
                        _eyedropper = false;
                        Toast("picked the colour of " + PartName(hit.partId).ToLowerInvariant());
                    }
                    else if (_pickParts) { if (!_paintParts.Remove(hit.partId)) _paintParts.Add(hit.partId); }
                    else if (_paintTool == PaintTool.Fill) FillPart(hit.partId);
                    return;
            }
        }

        /// <summary>Paint taps the view handles itself, instead of starting a stroke where the finger lands.</summary>
        bool PaintTapTool => Ui.Touch && (_eyedropper || _pickParts || _paintTool == PaintTool.Fill);

        /// <summary>A label next to the pointer: beside a mouse, above a finger (which hides what is under it).</summary>
        void CursorLabel(string text, float width = 220f)
        {
            var m = Event.current.mousePosition;
            if (!Ui.Touch) { GUI.Label(new Rect(m.x + 14, m.y + 8, width, 20), text, Ui.Label); return; }
            if (!PointerDown) return;
            float w = Mathf.Min(width, Ui.Label.CalcSize(new GUIContent(text)).x + 24f);
            Ui.Pill(new Rect(m.x - w * 0.5f, m.y - 96f, w, 30f), text);
        }

        static bool PointerDown
        {
            get { try { return Input.touchCount > 0 || Input.GetMouseButton(0); } catch (InvalidOperationException) { return true; } }
        }

        // ------------------------------------------------------------------ two fingers

        /// <summary>A finger came down in the view: remember the undo state, so a second finger can take it back.</summary>
        void MarkPress() { _pressPushes = _undoPushes; _pressTime = Time.unscaledTime; }

        void GestureTick()
        {
            int n;
            try { n = Input.touchCount; }
            catch (InvalidOperationException) { return; }   // the project uses the new input system only
            if (n >= 2)
            {
                Vector2 a = ScreenToGui(Input.GetTouch(0).position), b = ScreenToGui(Input.GetTouch(1).position);
                Vector2 c = (a + b) * 0.5f; float spread = Vector2.Distance(a, b);
                if (!_gesture)
                {
                    if (_dialog != null || _menuOpen || !_vp.Area.Contains(a) || !_vp.Area.Contains(b)) return;
                    _gesture = true;
                    AbortViewStroke();
                }
                else
                {
                    _vp.Pan(c - _gCenter);
                    if (_gSpread > 4f && spread > 4f) _vp.Zoom(spread / _gSpread);
                }
                _gCenter = c; _gSpread = spread;
            }
            else if (n == 0 && _gesture)
            {
                _gesture = false;
                if (_needsFinalBuild) Rebuild(false);
            }
        }

        static Vector2 ScreenToGui(Vector2 p) => new Vector2(p.x / Ui.Scale, (Screen.height - p.y) / Ui.Scale);

        /// <summary>
        /// The second finger of a gesture came down: whatever the first finger started stops. A stroke that had
        /// only just begun is taken back (it was the gesture's first finger, not a stroke); a longer one is kept.
        /// </summary>
        void AbortViewStroke()
        {
            bool stroke = _strokeActive || _painting || _dragGradient || _gizmo.Dragging || _airStroking || _boneStroking || _boxing || _padStroking;
            bool young = Time.unscaledTime - _pressTime < 0.35f;
            int pushes = _undoPushes - _pressPushes;
            _strokeActive = _painting = _dragGradient = _boxing = _airStroking = _boneStroking = false;
            _airStroke.Clear(); _airStrokeGui.Clear();
            _gizmo.Cancel();
            _vp.CancelDrag();
            GUIUtility.hotControl = 0;
            Ui.CancelPress();
            if (!stroke) return;
            if (young && pushes > 0)
            {
                for (int i = 0; i < pushes && _undo.Count > 0; i++)
                {
                    Undo();
                    if (_redo.Count > 0) _redo.RemoveAt(_redo.Count - 1);
                }
            }
            else Changed(false);
        }

        // ------------------------------------------------------------------ back button

        /// <summary>Android's back button: closes what is open, one thing at a time, then leaves the app.</summary>
        void BackPressed()
        {
            if (_picker.IsOpen) _picker.Close();
            else if (_placing != null) _placing = null;
            else if (_airDraw) _airDraw = false;
            else if (_boneDraw) _boneDraw = false;
            else if (_eyedropper || _pickParts) _eyedropper = _pickParts = false;
            else if (_boxSelect) _boxSelect = false;
            else if (Portrait && _sheet == SheetState.Full) _sheet = SheetState.Half;
            else ConfirmDiscard(() => { _quitConfirmed = true; Application.Quit(); });
        }
    }
}
