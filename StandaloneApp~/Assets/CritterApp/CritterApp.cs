using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace CritterCrafter.App
{
    /// <summary>
    /// Critter Crafter as a desktop app. The same six steps as the Unity tool (build, sculpt, skeleton,
    /// animate, paint, export) on the same core, with a runtime IMGUI interface, its own camera and handles,
    /// .critter files and glTF / OBJ export. It boots itself, so the scene can be empty.
    /// </summary>
    public partial class CritterApp : MonoBehaviour
    {
        enum Step { Build, Sculpt, Skeleton, Animate, Paint, Export }
        static readonly string[] StepNames = { "build", "sculpt", "skeleton", "animate", "paint", "export" };

        const float TopBarH = 40f, StepsH = 30f, FooterH = 26f;
        float PanelW => Mathf.Clamp(Ui.Width * 0.3f, 330f, 420f);

        CritterModel M;
        string _path;                 // .critter file, null until saved
        string _name = "Untitled critter";
        bool _dirty;

        CritterPreview _preview;
        readonly Viewport _vp = new Viewport();
        readonly Gizmo _gizmo = new Gizmo();
        readonly ColorPicker _picker = new ColorPicker();
        Gizmo.Mode _gizmoMode = Gizmo.Mode.Move;
        Step _step;
        Vector2 _scroll;
        bool _needsFinalBuild;
        bool _framePending = true;
        bool _quitConfirmed;

        List<int> selShapes = new List<int>();
        int selEye = -1, selBone = -1, selSpline = -1, selMouth = -1;
        bool symmetry = true;

        string _toast; float _toastUntil; bool _toastBad;

        ShapeNode SelectedShape => selShapes.Count > 0 ? M.FindShape(selShapes[0]) : null;
        EyeNode SelectedEye => selEye >= 0 ? M.FindEye(selEye) : null;
        MouthNode SelectedMouth => selMouth >= 0 ? M.FindMouth(selMouth) : null;
        BoneNode SelectedBone => selBone >= 0 ? M.FindBone(selBone) : null;

        static T FindAny<T>() where T : UnityEngine.Object
        {
#if UNITY_2022_2_OR_NEWER
            return FindAnyObjectByType<T>();
#else
            return FindObjectOfType<T>();
#endif
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (FindAny<CritterApp>() == null) new GameObject("Critter Crafter").AddComponent<CritterApp>();
        }

        void Awake()
        {
            Application.targetFrameRate = 60;
            QualitySettings.vSyncCount = 1;
            var cam = Camera.main;
            if (cam == null) { cam = new GameObject("Camera").AddComponent<Camera>(); cam.tag = "MainCamera"; }
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color32(226, 220, 210, 255);
            cam.fieldOfView = 35f;
            _vp.Cam = cam;
            if (FindAny<Light>() == null)
            {
                var light = new GameObject("Light").AddComponent<Light>();
                light.type = LightType.Directional;
                light.intensity = 1.0f;
                light.color = new Color(1f, 0.97f, 0.92f);
                light.shadows = LightShadows.None;
                light.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            }
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.62f, 0.61f, 0.6f);
            RenderSettings.ambientEquatorColor = new Color(0.5f, 0.48f, 0.45f);
            RenderSettings.ambientGroundColor = new Color(0.35f, 0.32f, 0.3f);

            // shipped materials, so the build keeps the shaders they use (see Editor/CritterAppBuild.cs)
            CritterPreview.BodyMaterialTemplate = Resources.Load<Material>("CritterBody");
            CritterPreview.InkMaterialTemplate = Resources.Load<Material>("CritterInk");
            _preview = new CritterPreview { Flags = HideFlags.DontSave };
            _grid = MakeGrid();
            _preview.Rebuilt += OnRebuilt;

            Ui.SetDark(PlayerPrefs.GetInt("dark-mode", 0) == 1);
            ApplyTheme();
            // phones and tablets get the touch layout; --touch-ui (or the editor menu toggle) tries it on a desktop
            Ui.SetTouch(Application.isMobilePlatform || Array.IndexOf(Environment.GetCommandLineArgs(), "--touch-ui") >= 0
                        || PlayerPrefs.GetInt("touch-ui", 0) == 1);
            _vp.TouchMode = Ui.Touch;
            if (Ui.Touch)
            {
                Input.multiTouchEnabled = true;
                Ui.UserScale = PlayerPrefs.GetFloat(TouchScaleKey, 1f);
            }
            else
                Ui.UserScale = Ui.Scale = PlayerPrefs.HasKey("ui-scale") ? PlayerPrefs.GetFloat("ui-scale")
                         : Mathf.Clamp(Mathf.Round((Screen.dpi > 0 ? Screen.dpi / 96f : 1f) * 4f) / 4f, 1f, 2f);
            Files.EnsureFolders();
            Application.wantsToQuit += () =>
            {
                if (!_dirty || _quitConfirmed) return true;
                ConfirmDiscard(() => { _quitConfirmed = true; Application.Quit(); });
                return false;
            };
            NewCritter(false);   // start on an empty canvas; the sample is one click away (new > sample)
            StartUpdater();
            StartRecovery();
        }

        void OnDestroy() => _preview?.Dispose();

        GameObject _grid;

        /// <summary>A 20 x 20 line grid (a real mesh, so the creature hides it properly).</summary>
        static GameObject MakeGrid()
        {
            var verts = new List<Vector3>(); var idx = new List<int>();
            for (int i = -10; i <= 10; i++)
            {
                verts.Add(new Vector3(i, 0, -10)); verts.Add(new Vector3(i, 0, 10));
                verts.Add(new Vector3(-10, 0, i)); verts.Add(new Vector3(10, 0, i));
            }
            for (int i = 0; i < verts.Count; i++) idx.Add(i);
            var mesh = new Mesh { name = "Grid" };
            mesh.SetVertices(verts);
            mesh.SetIndices(idx, MeshTopology.Lines, 0);
            var go = new GameObject("Grid");
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = CritterPreview.CreateInkMaterial(Ui.GridLine);
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        // ------------------------------------------------------------------ model & undo

        readonly List<CritterModel> _undo = new List<CritterModel>(), _redo = new List<CritterModel>();
        string _lastRecord; bool _coalesce;

        void SetModel(CritterModel m, string path, string name)
        {
            _picker.Close();
            M = m; _path = path; _name = name; _dirty = false;
            M.EnsureRootBone();
            _undo.Clear(); _redo.Clear();
            selShapes.Clear(); selEye = selBone = selSpline = selMouth = -1;
            _anim = null; _clipIndex = 0; _time = 0; _playing = false;
            _paintParts.Clear();
            _framePending = true;
            _lastPlaced.Clear();
            if (m.shapes.Count == 0 && m.eyes.Count == 0 && (m.mouths == null || m.mouths.Count == 0))
            {
                // nothing to frame yet: look at the spot where the first part will go, over a small floor grid
                _framePending = false;
                _vp.Frame(new Bounds(new Vector3(0, 0.5f, 0), Vector3.one * 1.2f));
                if (_grid != null) { _grid.transform.position = Vector3.zero; _grid.transform.localScale = Vector3.one * 0.1f; }
            }
            Rebuild(false);
        }

        /// <summary>Stores an undo step before a change. Repeats while one drag or edit goes on are merged.</summary>
        void Record(string what)
        {
            _dirty = true; _edits++;
            if (_coalesce && what == _lastRecord) return;
            _undoPushes++;
            _undo.Add(M.Clone());
            if (_undo.Count > 120) _undo.RemoveAt(0);
            _redo.Clear();
            _lastRecord = what; _coalesce = true;
        }

        void Undo() => Restore(_undo, _redo);
        void Redo() => Restore(_redo, _undo);

        void Restore(List<CritterModel> from, List<CritterModel> to)
        {
            if (from.Count == 0) return;
            _picker.Close();
            to.Add(M.Clone());
            M = from[from.Count - 1];
            from.RemoveAt(from.Count - 1);
            _coalesce = false; _dirty = true; _edits++;
            selShapes.RemoveAll(id => M.FindShape(id) == null);
            if (SelectedEye == null) selEye = -1;
            if (SelectedMouth == null) selMouth = -1;
            if (SelectedBone == null) selBone = -1;
            _anim = null;
            Rebuild(false);
        }

        void Changed(bool draft = false)
        {
            _dirty = true; _edits++;
            CritterOps.SyncAllMouths(M);   // mouth bones follow their mouth
            Rebuild(draft);
        }

        void Rebuild(bool draft)
        {
            _preview.Request(M, draft);
            if (draft) _needsFinalBuild = true;
        }

        bool Dragging => GUIUtility.hotControl != 0 || _gizmo.Dragging || _strokeActive || _gesture;

        Bounds _meshBounds;

        void OnRebuilt()
        {
            var built = _preview.Current?.mesh;
            if (built != null && built.VertexCount > 0)
            {
                _meshBounds = built.ComputeBounds();
                // the floor grid sits under the creature and grows with it
                float size = Mathf.Max(_meshBounds.size.x, _meshBounds.size.z) * 2.5f;
                float step = Mathf.Pow(10f, Mathf.Floor(Mathf.Log10(Mathf.Max(size, 0.01f)))) * 0.1f;
                _grid.transform.position = new Vector3(_meshBounds.center.x, _meshBounds.min.y, _meshBounds.center.z);
                _grid.transform.localScale = Vector3.one * (step * Mathf.Ceil(size / step / 2f) * 2f / 20f);
            }
            if (_framePending && _preview.Current?.mesh?.VertexCount > 0)
            {
                _framePending = false;
                FrameCreature();
            }
            if (_step == Step.Animate) ApplyCurrentPose();
        }

        void FrameCreature()
        {
            var mesh = _preview.Current?.mesh;
            if (mesh == null || mesh.VertexCount == 0) return;
            _vp.Frame(mesh.ComputeBounds());
        }

        void Toast(string text, bool bad = false)
        {
            _toast = text; _toastBad = bad; _toastUntil = Time.unscaledTime + (bad ? 8f : 5f);
            if (bad) Debug.LogWarning(text);
        }

        // ------------------------------------------------------------------ loop

        void Update()
        {
            _preview.Tick();
            RecoveryTick();
            if (_needsFinalBuild && !Dragging)
            {
                _needsFinalBuild = false;
                Rebuild(false);
            }
            if (_step == Step.Animate) AnimateTick();
            else if (SwingTick()) { }
            else if (_posed) { _preview.ApplyPose(null, null); _posed = false; }
            if (Ui.Touch)
            {
                TouchLayout();
                _vp.Area = new Rect(_viewRect.x, _viewRect.y, Mathf.Max(10, _viewRect.width), Mathf.Max(10, _viewRect.height));
                GestureTick();
            }
            else _vp.Area = new Rect(PanelW, TopBarH, Mathf.Max(10, Ui.Width - PanelW), Mathf.Max(10, Ui.Height - TopBarH - FooterH));
            _vp.Apply();
            GlowTick();
        }

        void OnGUI()
        {
            Ui.BeginFrame();
            var e = Event.current;
            if (e.type == EventType.MouseDown) _coalesce = false;

            if (_dialog != null)
            {
                // a modal window takes all input; the app is only painted underneath
                DrawFrame(false);
                Ui.Rect(new Rect(0, 0, Ui.Width, Ui.Height), new Color(0.17f, 0.15f, 0.13f, 0.35f));
                DrawDialog();
                Ui.EndFrame();
                return;
            }
            if (Ui.Touch && _menuOpen)
            {
                DrawFrame(false);
                DrawTouchMenu();
                Ui.EndFrame();
                return;
            }

            _picker.OnGUI(true);
            if (e.type == EventType.KeyDown && GUIUtility.keyboardControl == 0) Shortcuts(e);
            var type = e.type;
            try { DrawFrame(true); }
            catch (ArgumentException) when (type != EventType.Layout && type != EventType.Repaint)
            {
                // A click changed what the panel shows (new selection, opened section...), so the rest of this
                // pass no longer matches its layout. End the pass; the next frame lays out the new state.
                GUIUtility.ExitGUI();
            }
            _picker.OnGUI(false);
            Ui.EndFrame();
        }

        void DrawFrame(bool interactive)
        {
            if (Ui.Touch) { DrawTouchFrame(interactive); return; }
            var top = new Rect(0, 0, Ui.Width, TopBarH);
            var panel = new Rect(0, TopBarH, PanelW, Ui.Height - TopBarH);
            DrawTopBar(top);
            if (interactive) DrawUpdateBanner(); // before the view, so its buttons get the clicks
            DrawViewport(interactive);
            DrawPanel(panel);
            DrawFooter(new Rect(PanelW, Ui.Height - FooterH, Ui.Width - PanelW, FooterH));
        }

        void Shortcuts(Event e)
        {
            bool mod = e.control || e.command;
            switch (e.keyCode)
            {
                case KeyCode.Equals when mod: case KeyCode.Plus when mod: case KeyCode.KeypadPlus when mod: SetUiScale(Ui.UserScale + 0.25f); break;
                case KeyCode.Minus when mod: case KeyCode.KeypadMinus when mod: SetUiScale(Ui.UserScale - 0.25f); break;
                case KeyCode.Alpha0 when mod: case KeyCode.Keypad0 when mod: SetUiScale(1f); break;
                case KeyCode.Z when mod && e.shift: Redo(); break;
                case KeyCode.Z when mod: Undo(); break;
                case KeyCode.C when mod && _step == Step.Animate && Clip != null: CopyKey(Clip); break;
                case KeyCode.V when mod && _step == Step.Animate && Clip != null: PasteKey(Clip); break;
                case KeyCode.Y when mod: Redo(); break;
                case KeyCode.S when mod: Save(e.shift); break;
                case KeyCode.O when mod: OpenDialog(DialogKind.Open); break;
                case KeyCode.N when mod: ConfirmDiscard(() => NewCritter(false)); break;
                case KeyCode.D when mod && e.shift && _step == Step.Build: StartPlacingCopy(); break;
                case KeyCode.D when mod && _step == Step.Build: DuplicateSelection(); break;
                case KeyCode.Delete when _step == Step.Build:
                case KeyCode.Backspace when _step == Step.Build: DeleteSelection(); break;
                case KeyCode.W: _gizmoMode = Gizmo.Mode.Move; break;
                case KeyCode.E: _gizmoMode = Gizmo.Mode.Rotate; break;
                case KeyCode.R: _gizmoMode = Gizmo.Mode.Scale; break;
                case KeyCode.Y: _gizmoMode = Gizmo.Mode.All; break;
                case KeyCode.B when _step == Step.Build: _boxSelect = !_boxSelect; break;
                case KeyCode.F: FrameCreature(); break;
                case KeyCode.Escape when Ui.Touch: BackPressed(); break;   // Android's back button
                case KeyCode.Escape: _placing = null; break;
                case KeyCode.LeftBracket: ScaleBrush(0.85f); break;
                case KeyCode.RightBracket: ScaleBrush(1.18f); break;
                case KeyCode.Space when _step == Step.Animate: TogglePlay(); break;
                default:
                    if (e.keyCode >= KeyCode.Alpha1 && e.keyCode <= KeyCode.Alpha6 && !mod) GoTo((Step)(e.keyCode - KeyCode.Alpha1));
                    else return;
                    break;
            }
            e.Use();
        }

        void ScaleBrush(float f)
        {
            if (_step == Step.Sculpt) _brushRadius = Mathf.Clamp(_brushRadius * f, SculptMin, SculptMax);
            if (_step == Step.Paint) _paintRadius = Mathf.Clamp(_paintRadius * f, PaintMin, PaintMax);
        }

        void GoTo(Step s)
        {
            if (s == _step) return;
            _placing = null; _playing = false; _eyedropper = _pickParts = false;
            if (_step == Step.Animate) { _preview.ApplyPose(null, null); _posed = false; }
            _step = s;
            if (s == Step.Animate) { EnsureAnimState(); SamplePose(); ApplyCurrentPose(); }
            _scroll = Vector2.zero;
        }

        // ------------------------------------------------------------------ frame

        void DrawTopBar(Rect r)
        {
            Ui.Rect(r, Ui.Paper);
            Ui.Rect(new Rect(r.x, r.yMax - 2, r.width, 2), Ui.Clay);
            GUI.Label(new Rect(14, 9, 140, 22), "critter crafter", Ui.Title);
            float left = Mathf.Min(460f, Mathf.Max(160f, r.width - 630f));
            if (left > 200f) GUI.Label(new Rect(150, 11, left - 160f, 20), "/  " + _name + (_dirty ? "  *" : ""), Ui.MutedLabel);

            // the ui-size button sits at a fixed spot on the right, so it can always be reached
            var uiBtn = new Rect(r.xMax - 82, r.y + 6, 72, 26);
            string scaleText = Mathf.Approximately(Ui.UserScale, 1f) ? "ui 1x" : $"ui {Ui.UserScale:0.##}x";
            if (!Mathf.Approximately(Ui.Scale, Ui.UserScale)) scaleText += "*";
            if (GUI.Button(uiBtn, new GUIContent(scaleText, "Interface size (ctrl + / ctrl - / ctrl 0). * = shrunk to fit the window."), Ui.Button))
                SetUiScale(Ui.UserScale >= 2f ? 1f : Ui.UserScale + 0.25f);

            var themeBtn = new Rect(uiBtn.x - 62, r.y + 6, 56, 26);
            if (GUI.Button(themeBtn, new GUIContent(Ui.Dark ? "light" : "dark", "Switch between light and dark mode"), Ui.Button))
                SetDarkMode(!Ui.Dark);

            var gifBtn = new Rect(themeBtn.x - 70, r.y + 6, 64, 26);
            GifButton(gifBtn);

            GUILayout.BeginArea(new Rect(r.x + left, r.y + 6, gifBtn.x - left - 8, 28));
            GUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            if (Ui.Btn("new")) ConfirmDiscard(() => NewCritter(false));
            if (Ui.Btn("open")) OpenDialog(DialogKind.Open);
            if (Ui.Btn("save")) Save(false);
            if (Ui.Btn("save as")) Save(true);
            GUILayout.Space(12);
            GUI.enabled &= _undo.Count > 0;
            if (Ui.Btn("undo")) Undo();
            GUI.enabled = true;
            GUI.enabled &= _redo.Count > 0;
            if (Ui.Btn("redo")) Redo();
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        /// <summary>Switches light / dark mode (saved between runs).</summary>
        void SetDarkMode(bool dark)
        {
            Ui.SetDark(dark);
            PlayerPrefs.SetInt("dark-mode", dark ? 1 : 0);
            ApplyTheme();
        }

        /// <summary>Colours outside the IMGUI styles: the 3D view background and its grid.</summary>
        void ApplyTheme()
        {
            if (_vp.Cam != null) _vp.Cam.backgroundColor = Ui.ViewBg;
            var mr = _grid != null ? _grid.GetComponent<MeshRenderer>() : null;
            if (mr != null)
            {
                var old = mr.sharedMaterial;
                mr.sharedMaterial = CritterPreview.CreateInkMaterial(Ui.GridLine);
                if (old != null) Destroy(old);
            }
        }

        void SetUiScale(float s)
        {
            if (Ui.Touch)
            {
                Ui.UserScale = Mathf.Clamp(Mathf.Round(s * 20f) / 20f, 0.8f, 1.5f);
                PlayerPrefs.SetFloat(TouchScaleKey, Ui.UserScale);
                return;
            }
            Ui.UserScale = Mathf.Clamp(Mathf.Round(s * 4f) / 4f, 1f, 2f);
            PlayerPrefs.SetFloat("ui-scale", Ui.UserScale);
        }

        void DrawPanel(Rect r)
        {
            Ui.Rect(r, Ui.Panel);
            Ui.Rect(new Rect(r.xMax - 1, r.y, 1, r.height), Ui.Rule);
            var steps = new Rect(r.x + 12, r.y + 4, r.width - 24, StepsH);
            int s = Ui.Steps(steps, (int)_step, StepNames);
            if (s != (int)_step) GoTo((Step)s);

            DrawPanelBody(new Rect(r.x, steps.yMax + 4, r.width - 1, r.height - StepsH - 8));
        }

        /// <summary>The current step's controls, scrolling (by finger in touch mode), in <paramref name="body"/>.</summary>
        void DrawPanelBody(Rect body)
        {
            _panelOrigin = body.position;
            _contentW = body.width - 24 - (Ui.Touch ? 6 : 14);
            Ui.ContentWidth = _contentW;
            GUILayout.BeginArea(body);
            if (Ui.Touch)
            {
                Ui.DragScroll(1, new Rect(0, 0, body.width, body.height), ref _scroll, _panelContentH - body.height);
                _scroll = GUILayout.BeginScrollView(_scroll, false, false, GUIStyle.none, GUIStyle.none);
            }
            else _scroll = GUILayout.BeginScrollView(_scroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar);
            GUILayout.BeginHorizontal();
            GUILayout.Space(12);
            GUILayout.BeginVertical(GUILayout.Width(_contentW));
            switch (_step)
            {
                case Step.Build: DrawBuild(); break;
                case Step.Sculpt: DrawSculpt(); break;
                case Step.Skeleton: DrawSkeleton(); break;
                case Step.Animate: DrawAnimate(); break;
                case Step.Paint: DrawPaint(); break;
                case Step.Export: DrawExport(); break;
            }
            GUILayout.Space(Ui.Touch ? 40 : 20);
            GUILayout.EndVertical();
            if (Event.current.type == EventType.Repaint) _panelContentH = GUILayoutUtility.GetLastRect().height;
            GUILayout.EndHorizontal();
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        float _contentW = 300f, _panelContentH;
        float ContentWidth => _contentW;
        Vector2 _panelOrigin;

        void DrawFooter(Rect r)
        {
            Ui.Rect(r, Ui.Paper);
            Ui.Rect(new Rect(r.x, r.y, r.width, 1), Ui.Rule);
            string status = _preview.Busy ? "building..." : _preview.Status;
            if (_preview.Busy)
            {
                float a = 0.35f + 0.65f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 4f));
                Ui.Rect(new Rect(r.x + 10, r.y + 11, 5, 5), new Color(Ui.Clay.r, Ui.Clay.g, Ui.Clay.b, a));
            }
            GUI.Label(new Rect(r.x + 20, r.y + 4, r.width * 0.45f, 20), status, Ui.MutedLabel);
            string hint = ViewHint();
            var hc = new GUIContent(hint);
            float hw = Ui.MutedLabel.CalcSize(hc).x;
            GUI.Label(new Rect(r.xMax - hw - 10, r.y + 4, hw, 20), hc, Ui.MutedLabel);

            if (_toast != null && Time.unscaledTime < _toastUntil)
            {
                var c = new GUIContent(_toast);
                var size = Ui.Label.CalcSize(c);
                var tr = new Rect(r.x + (r.width - size.x) * 0.5f - 12, r.y - 40, size.x + 24, 30);
                Ui.Rect(tr, _toastBad ? Ui.Cut : Ui.Ink);
                var st = new GUIStyle(Ui.Label) { alignment = TextAnchor.MiddleCenter, normal = { textColor = Color.white } };
                GUI.Label(tr, c, st);
                if (Ui.Clicked(tr)) _toastUntil = 0;
            }
        }

        string ViewHint()
        {
            switch (_step)
            {
                case Step.Build: return _placing != null ? "click the creature to place  ·  esc cancels" : (_boxing ? "release to select the parts inside  ·  shift adds" : "w move  e rotate  r scale  ·  drag on empty space (or b) box-selects  ·  right-drag turn  ·  f frame");
                case Step.Sculpt: return "drag on the creature  ·  [ ] brush size  ·  right-drag turn";
                case Step.Skeleton: return _boneDraw ? "drag to draw a chain of bones  ·  click a dot to pick the parent" : "click a bone dot  ·  drag the arrows to move it";
                case Step.Animate: return "click a bone dot, drag the rings to pose  ·  space plays";
                case Step.Paint: return _paintTool == PaintTool.Fill ? "click a part to fill  ·  shift-click fills all" : "drag to paint  ·  ctrl-click picks parts  ·  [ ] size";
                default: return "right-drag turn  ·  middle-drag pan  ·  wheel zoom";
            }
        }

        // ------------------------------------------------------------------ viewport

        void DrawViewport(bool interactive)
        {
            var e = Event.current;
            var area = _vp.Area;
            if (_vp.Cam == null) return;
            if (!interactive) { DrawOverlays(false); return; }
            bool over = area.Contains(e.mousePosition) && !(_picker.IsOpen && _picker.Rect.Contains(e.mousePosition));
            if (over && e.type == EventType.MouseDown) GUIUtility.keyboardControl = 0; // leave text boxes so shortcuts work
            if (Ui.Touch)
            {
                // two fingers move the camera: the view's tools see none of it
                if (_gesture && e.isMouse) { e.Use(); return; }
                if (over && e.type == EventType.MouseDown) MarkPress();
                if (e.type != EventType.Repaint) TouchViewControls();
                if (e.type == EventType.Used) return;
            }
            // tools first (they use the left button), then the camera
            if (over || e.type == EventType.Repaint || e.type == EventType.Layout || Dragging || e.rawType == EventType.MouseUp)
                DrawOverlays(true);
            if (e.type != EventType.Used) _vp.HandleInput();
            if (Ui.Touch)
            {
                if (_vp.TakeTap(out var tap)) OnViewTap(tap);
                if (e.type == EventType.Repaint) TouchViewControls();
            }
        }

        void DrawOverlays(bool input)
        {
            if (!input && Event.current.type != EventType.Repaint) return;
            switch (_step)
            {
                case Step.Build: BuildView(); break;
                case Step.Sculpt: SculptView(); break;
                case Step.Skeleton: SkeletonView(); break;
                case Step.Animate: AnimateView(); break;
                case Step.Paint: PaintView(); break;
            }
        }

        bool RaycastCreature(Vector2 gui, out MeshHit hit)
        {
            hit = default;
            var mesh = _preview.Current?.mesh;
            if (mesh == null || mesh.VertexCount == 0 || !_vp.Area.Contains(gui)) return false;
            return MeshRaycaster.Raycast(mesh, _vp.RayAt(gui), out hit);
        }

        bool LeftDownInView(Event e) => e.type == EventType.MouseDown && e.button == 0 && !e.alt && _vp.Area.Contains(e.mousePosition);

        string PartName(int partId)
        {
            if (partId >= CritterModel.MouthPartOffset) return M.FindMouth(partId - CritterModel.MouthPartOffset)?.name ?? "?";
            if (partId >= CritterModel.EyePartOffset) return M.FindEye(partId - CritterModel.EyePartOffset)?.name ?? "?";
            return M.FindShape(partId)?.name ?? "?";
        }

        // ------------------------------------------------------------------ colour helper

        /// <summary>A colour row that opens the picker; <paramref name="set"/> gets the chosen colour.</summary>
        void ColorField(string label, Color c, string undoLabel, Action<Color> set, bool rebuild = true)
        {
            if (!Ui.ColorRow(label, c, out var swatch)) return;
            // the swatch rect is in the panel's scrolled coordinates
            var anchor = new Rect(swatch.position + _panelOrigin - _scroll, swatch.size);
            _picker.Open(anchor, c, (col, final) =>
            {
                Record(undoLabel);
                set(col);
                if (rebuild) Changed(!final);
            });
        }

        // ------------------------------------------------------------------ new / open / save

        void NewCritter(bool sample)
        {
            if (sample) { SetModel(SampleCritters.Blobby(), null, "Blobby"); return; }
            // an empty canvas: the first shape goes where the view is looking (see DefaultSpawnPoint)
            var m = new CritterModel();
            m.EnsureRootBone();
            SetModel(m, null, "Untitled critter");
        }

        void Save(bool askName)
        {
            if (_path == null || askName) { OpenDialog(DialogKind.Save); return; }
            try
            {
                File.WriteAllText(_path, CritterFile.ToJson(M));
                _dirty = false;
                Toast("saved " + Path.GetFileName(_path));
            }
            catch (Exception ex) { Toast("could not save: " + ex.Message, true); }
        }

        void SaveAs(string fileName)
        {
            _path = Files.InFolder(Files.Creatures, fileName, CritterFile.Extension);
            _name = Path.GetFileNameWithoutExtension(_path);
            Save(false);
        }

        void Open(string path)
        {
            try
            {
                var m = CritterFile.FromJson(File.ReadAllText(path));
                SetModel(m, path, Path.GetFileNameWithoutExtension(path));
                Toast("opened " + Path.GetFileName(path));
            }
            catch (Exception ex) { Toast("could not open: " + ex.Message, true); }
        }
    }
}
