using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEngine;

namespace CritterCrafter.EditorTools
{
    /// <summary>
    /// The Critter Crafter editor: Build → Sculpt → Skeleton → Animate → Paint → Export.
    /// The creature is shown (and edited) in the Scene view.
    /// </summary>
    public partial class CritterCrafterWindow : EditorWindow
    {
        enum Tab { Build, Sculpt, Skeleton, Animate, Paint, Export }
        static readonly string[] TabNames = { "build", "sculpt", "skeleton", "animate", "paint", "export" };

        [SerializeField] CritterAsset asset;
        [SerializeField] Tab tab;
        [SerializeField] List<int> selShapes = new List<int>();
        [SerializeField] int selEye = -1;
        [SerializeField] int selMouth = -1;
        [SerializeField] int selBone = -1;
        [SerializeField] int selSplinePoint = -1;
        [SerializeField] bool symmetry = true;
        Vector2 _scroll;
        CritterPreview _preview;
        bool _needsFinalBuild;

        CritterModel M => asset != null ? asset.model : null;

        [MenuItem("Window/Critter Crafter %#k", priority = 2000)]
        public static CritterCrafterWindow Open()
        {
            var w = GetWindow<CritterCrafterWindow>();
            w.titleContent = new GUIContent("Critter Crafter");
            w.minSize = new Vector2(330, 400);
            w.Show();
            return w;
        }

        [OnOpenAsset]
        static bool OnOpenAsset(int instanceId, int line)
        {
#if UNITY_6000_3_OR_NEWER
            // Instance IDs became entity IDs in Unity 6 and the int lookup no longer compiles in 6.6.
            // A double-clicked asset is always the selection, so take it from there.
            var a = Selection.activeObject as CritterAsset;
#else
            var a = EditorUtility.InstanceIDToObject(instanceId) as CritterAsset;
#endif
            if (a == null) return false;
            Open().SetAsset(a);
            return true;
        }

        public void SetAsset(CritterAsset a)
        {
            asset = a;
            selShapes.Clear(); selEye = -1; selBone = -1; selSplinePoint = -1; selMouth = -1;
            _anim = null;
            if (a != null) { a.model.EnsureRootBone(); Rebuild(false); FrameCreatureSoon(); }
        }

        void OnEnable()
        {
            wantsMouseMove = true;
            CritterPreview.ObjectsCreated = root => SceneVisibilityManager.instance.DisablePicking(root, true);
            _preview = new CritterPreview();
            _preview.Rebuilt += OnPreviewRebuilt;
            SceneView.duringSceneGui += OnSceneGUI;
            Undo.undoRedoPerformed += OnUndoRedo;
            EditorApplication.update += Tick;
            if (asset != null) Rebuild(false);
        }

        void OnDisable()
        {
            SceneView.duringSceneGui -= OnSceneGUI;
            Undo.undoRedoPerformed -= OnUndoRedo;
            EditorApplication.update -= Tick;
            _preview?.Dispose();
            _preview = null;
        }

        void OnUndoRedo()
        {
            if (asset == null) return;
            Rebuild(false);
            Repaint();
        }

        void Tick()
        {
            _preview?.Tick();
            // When a drag ends, replace the draft preview with a full quality one.
            if (_needsFinalBuild && GUIUtility.hotControl == 0 && !_strokeActive)
            {
                _needsFinalBuild = false;
                Rebuild(false);
            }
            if (tab == Tab.Animate) AnimateTick();
            else if (SwingTick()) { }
            else if (_previewPosed) { _preview?.ApplyPose(null, null); _previewPosed = false; }
        }

        void OnPreviewRebuilt()
        {
            if (tab == Tab.Animate) ApplyCurrentPose();
            Repaint();
            SceneView.RepaintAll();
        }

        // ------------------------------------------------------------------ change tracking

        /// <summary>Call before modifying the model.</summary>
        void RecordUndo(string what)
        {
            if (asset != null) Undo.RecordObject(asset, what);
        }

        /// <summary>Call after modifying the model.</summary>
        void Changed(bool draft = false)
        {
            if (asset == null) return;
            CritterOps.SyncAllMouths(M);   // mouth bones follow their mouth
            EditorUtility.SetDirty(asset);
            Rebuild(draft);
            Repaint();
        }

        void Rebuild(bool draft)
        {
            if (asset == null || _preview == null) return;
            _preview.Request(M, draft);
            if (draft) _needsFinalBuild = true;
        }

        void FrameCreatureSoon()
        {
            EditorApplication.delayCall += () =>
            {
                _preview?.Flush();
                var sv = SceneView.lastActiveSceneView;
                var b = _preview?.Current?.mesh?.ComputeBounds();
                if (sv != null && b.HasValue && b.Value.size != Vector3.zero) sv.Frame(b.Value, false);
            };
        }

        // ------------------------------------------------------------------ GUI

        void OnGUI()
        {
            // Plain IMGUI buttons pick up the tool's flat "key" look while this window draws.
            var oldButton = GUI.skin.button;
            GUI.skin.button = CritterStyles.Button;
            try { DrawWindow(); }
            finally { GUI.skin.button = oldButton; }
        }

        void DrawWindow()
        {
            if (Event.current.type == EventType.Repaint)
                EditorGUI.DrawRect(new Rect(0, 0, position.width, position.height), CritterStyles.Paper);

            bool busy = _preview != null && _preview.Busy;
            CritterStyles.Masthead(asset != null ? asset.name : null, _preview?.Status ?? "", busy);
            if (busy) Repaint(); // keeps the status dot pulsing

            if (asset == null) { DrawWelcome(); return; }

            var newTab = (Tab)CritterStyles.Steps((int)tab, TabNames);
            if (newTab != tab) { OnLeaveTab(tab); tab = newTab; OnEnterTab(tab); SceneView.RepaintAll(); }

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            using (new EditorGUILayout.VerticalScope(new GUIStyle { padding = new RectOffset(10, 10, 2, 12) }))
            {
                switch (tab)
                {
                    case Tab.Build: DrawBuildTab(); break;
                    case Tab.Sculpt: DrawSculptTab(); break;
                    case Tab.Skeleton: DrawSkeletonTab(); break;
                    case Tab.Animate: DrawAnimateTab(); break;
                    case Tab.Paint: DrawPaintTab(); break;
                    case Tab.Export: DrawExportTab(); break;
                }
            }
            EditorGUILayout.EndScrollView();
            DrawFooter();
        }

        void DrawWelcome()
        {
            using (new EditorGUILayout.VerticalScope(new GUIStyle { padding = new RectOffset(14, 14, 16, 12) }))
            {
                CritterStyles.Section("start");
                CritterStyles.Note("Make a new critter from a single egg-shaped body, or start from Blobby, a small finished example " +
                                   "with a skeleton, paint and an idle animation.");
                GUILayout.Space(6);
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (CritterStyles.PrimaryBtn("new critter", GUILayout.Height(26))) CreateNewAsset(false);
                    if (CritterStyles.Btn("open blobby", GUILayout.Height(26))) CreateNewAsset(true);
                }
                CritterStyles.Section("or open one");
                var a = (CritterAsset)EditorGUILayout.ObjectField(asset, typeof(CritterAsset), false);
                if (a != asset) SetAsset(a);
                GUILayout.Space(8);
                CritterStyles.Note("Work in an empty scene: the creature appears at the world origin.");
            }
        }

        void DrawFooter()
        {
            var r = GUILayoutUtility.GetRect(10, 24, GUILayout.ExpandWidth(true));
            if (Event.current.type == EventType.Repaint) EditorGUI.DrawRect(new Rect(r.x, r.y, r.width, 1), CritterStyles.Rule);
            var inner = new Rect(r.x + 8, r.y + 3, r.width - 16, r.height - 5);
            float bw = 52f;
            var field = new Rect(inner.x, inner.y + 1, inner.width - bw * 3 - 8, inner.height - 2);
            var a = (CritterAsset)EditorGUI.ObjectField(field, asset, typeof(CritterAsset), false);
            if (a != asset) SetAsset(a);
            if (GUI.Button(new Rect(inner.xMax - bw * 3, inner.y, bw - 2, inner.height), "frame", CritterStyles.Button)) FrameCreatureSoon();
            if (GUI.Button(new Rect(inner.xMax - bw * 2, inner.y, bw - 2, inner.height), "new", CritterStyles.Button)) CreateNewAsset(false);
            if (GUI.Button(new Rect(inner.xMax - bw, inner.y, bw - 2, inner.height), "blobby", CritterStyles.Button)) CreateNewAsset(true);
        }

        void OnEnterTab(Tab t)
        {
            if (t == Tab.Animate) { EnsureAnimState(); ApplyCurrentPose(); }
            if (t == Tab.Paint) _preview?.Flush();
        }

        void OnLeaveTab(Tab t)
        {
            if (t == Tab.Animate) { _playing = false; _preview?.ApplyPose(null, null); _previewPosed = false; }
        }

        void CreateNewAsset(bool sample)
        {
            var path = EditorUtility.SaveFilePanelInProject("New Critter", sample ? "Blobby" : "New Critter", "asset", "Where should the critter be saved?");
            if (string.IsNullOrEmpty(path)) return;
            var a = CreateInstance<CritterAsset>();
            if (sample) a.model = SampleCritters.Blobby();
            else
            {
                a.model.EnsureRootBone();
                var body = ShapeLibrary.NewShape(a.model, ShapeType.Egg, "Body");
                body.position = new Vector3(0, 0.5f, 0); body.scale = new Vector3(0.5f, 0.6f, 0.5f);
                a.model.shapes.Add(body);
            }
            AssetDatabase.CreateAsset(a, path);
            AssetDatabase.SaveAssets();
            SetAsset(a);
        }

        // ------------------------------------------------------------------ helpers

        ShapeNode SelectedShape => selShapes.Count > 0 ? M.FindShape(selShapes[selShapes.Count - 1]) : null;
        EyeNode SelectedEye => selEye >= 0 ? M.FindEye(selEye) : null;
        MouthNode SelectedMouth => selMouth >= 0 ? M.FindMouth(selMouth) : null;
        BoneNode SelectedBone => selBone >= 0 ? M.FindBone(selBone) : null;

        void SelectShape(int id, bool additive)
        {
            if (!additive) selShapes.Clear();
            if (additive && selShapes.Contains(id)) selShapes.Remove(id);
            else if (id >= 0) selShapes.Add(id);
            selEye = -1; selSplinePoint = -1; selMouth = -1;
            Repaint(); SceneView.RepaintAll();
        }

        void SelectEye(int id)
        {
            selShapes.Clear(); selEye = id; selSplinePoint = -1; selMouth = -1;
            Repaint(); SceneView.RepaintAll();
        }

        void SelectMouth(int id)
        {
            selShapes.Clear(); selEye = -1; selSplinePoint = -1; selMouth = id;
            Repaint(); SceneView.RepaintAll();
        }

        static Vector3 MirrorX(Vector3 p) => CritterOps.MirrorX(p);

        /// <summary>Copies the transform/params of a shape onto its mirror partner (if symmetry is on).</summary>
        void SyncMirror(ShapeNode s) { if (symmetry) CritterOps.SyncMirror(M, s); }

        static void CopyShape(ShapeNode from, ShapeNode to) => CritterOps.CopyShape(from, to);

        void SyncMirror(EyeNode e) { if (symmetry) CritterOps.SyncMirror(M, e); }

        void SyncMirror(BoneNode b) { if (symmetry) CritterOps.SyncMirror(M, b); }

        string[] BonePopupNames(out int[] ids, string noneLabel)
        {
            var names = new List<string> { noneLabel };
            var idl = new List<int> { -1 };
            foreach (var b in M.bones) { names.Add(b.name); idl.Add(b.id); }
            ids = idl.ToArray();
            return names.ToArray();
        }

        int BonePopup(string label, int current, string noneLabel = "Automatic (smooth)")
        {
            var names = BonePopupNames(out var ids, noneLabel);
            int idx = System.Array.IndexOf(ids, current);
            if (idx < 0) idx = 0;
            idx = EditorGUILayout.Popup(label, idx, names);
            return ids[idx];
        }

        /// <summary>Horizontal row that is highlighted when selected.</summary>
        sealed class Row : System.IDisposable
        {
            public Row(bool selected)
            {
                var r = EditorGUILayout.BeginHorizontal();
                if (Event.current.type != EventType.Repaint) return;
                if (selected)
                {
                    EditorGUI.DrawRect(r, CritterStyles.ClaySoft);
                    EditorGUI.DrawRect(new Rect(r.x, r.y, 2, r.height), CritterStyles.Clay);
                }
                else if (r.Contains(Event.current.mousePosition))
                    EditorGUI.DrawRect(r, new Color(CritterStyles.Rule.r, CritterStyles.Rule.g, CritterStyles.Rule.b, 0.5f));
            }
            public void Dispose() => EditorGUILayout.EndHorizontal();
        }

        /// <summary>Marks the asset dirty without rebuilding the mesh (animation / blink edits).</summary>
        void DataChanged()
        {
            if (asset == null) return;
            EditorUtility.SetDirty(asset);
            Repaint();
        }

        static void Header(string text) => CritterStyles.Section(text);
        static int Choice(int current, params string[] options) => CritterStyles.Choice(current, options);

        bool RaycastCreature(Vector2 mousePos, out MeshHit hit)
        {
            hit = default;
            var mesh = _preview?.Current?.mesh;
            if (mesh == null) return false;
            var ray = HandleUtility.GUIPointToWorldRay(mousePos);
            return MeshRaycaster.Raycast(mesh, ray, out hit);
        }

        string PartName(int partId)
        {
            if (partId >= CritterModel.MouthPartOffset) return M.FindMouth(partId - CritterModel.MouthPartOffset)?.name ?? "?";
            if (partId >= CritterModel.EyePartOffset) return M.FindEye(partId - CritterModel.EyePartOffset)?.name ?? "?";
            return M.FindShape(partId)?.name ?? "?";
        }

        // ------------------------------------------------------------------ scene GUI

        void OnSceneGUI(SceneView sv)
        {
            if (asset == null || _preview == null) return;
            switch (tab)
            {
                case Tab.Build: BuildSceneGUI(sv); break;
                case Tab.Sculpt: SculptSceneGUI(sv); break;
                case Tab.Skeleton: SkeletonSceneGUI(sv); break;
                case Tab.Animate: AnimateSceneGUI(sv); break;
                case Tab.Paint: PaintSceneGUI(sv); break;
            }
        }

        /// <summary>True while the user drags a handle (use draft quality builds then).</summary>
        static bool Dragging => GUIUtility.hotControl != 0;
    }
}
