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
        static readonly string[] TabNames = { "Build", "Sculpt", "Skeleton", "Animate", "Paint", "Export" };

        [SerializeField] CritterAsset asset;
        [SerializeField] Tab tab;
        [SerializeField] List<int> selShapes = new List<int>();
        [SerializeField] int selEye = -1;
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
            var a = EditorUtility.InstanceIDToObject(instanceId) as CritterAsset;
            if (a == null) return false;
            Open().SetAsset(a);
            return true;
        }

        public void SetAsset(CritterAsset a)
        {
            asset = a;
            selShapes.Clear(); selEye = -1; selBone = -1; selSplinePoint = -1;
            _anim = null;
            if (a != null) { a.model.EnsureRootBone(); Rebuild(false); FrameCreatureSoon(); }
        }

        void OnEnable()
        {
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
            else if (_previewPosed) { _preview?.ApplyPose(null, null); _previewPosed = false; }
        }

        void OnPreviewRebuilt()
        {
            if (tab == Tab.Animate) ApplyCurrentPose();
            Repaint();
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
            DrawAssetBar();
            if (asset == null)
            {
                EditorGUILayout.HelpBox("Create a new critter or open an existing Critter asset to start.\n\n" +
                    "Tip: work in an empty scene; the creature is shown at the world origin.", MessageType.Info);
                return;
            }

            var newTab = (Tab)GUILayout.Toolbar((int)tab, TabNames, GUILayout.Height(24));
            if (newTab != tab) { OnLeaveTab(tab); tab = newTab; OnEnterTab(tab); SceneView.RepaintAll(); }

            using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
            {
                GUILayout.Label(_preview != null && _preview.Busy ? "⏳ " + _preview.Status : _preview?.Status ?? "", EditorStyles.miniLabel);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("Frame", EditorStyles.miniButton, GUILayout.Width(50))) FrameCreatureSoon();
            }

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            switch (tab)
            {
                case Tab.Build: DrawBuildTab(); break;
                case Tab.Sculpt: DrawSculptTab(); break;
                case Tab.Skeleton: DrawSkeletonTab(); break;
                case Tab.Animate: DrawAnimateTab(); break;
                case Tab.Paint: DrawPaintTab(); break;
                case Tab.Export: DrawExportTab(); break;
            }
            EditorGUILayout.EndScrollView();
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

        void DrawAssetBar()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                var a = (CritterAsset)EditorGUILayout.ObjectField(asset, typeof(CritterAsset), false, GUILayout.MinWidth(120));
                if (a != asset) SetAsset(a);
                if (GUILayout.Button("New", EditorStyles.toolbarButton, GUILayout.Width(40))) CreateNewAsset(false);
                if (GUILayout.Button("Sample", EditorStyles.toolbarButton, GUILayout.Width(55))) CreateNewAsset(true);
            }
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
        BoneNode SelectedBone => selBone >= 0 ? M.FindBone(selBone) : null;

        void SelectShape(int id, bool additive)
        {
            if (!additive) selShapes.Clear();
            if (additive && selShapes.Contains(id)) selShapes.Remove(id);
            else if (id >= 0) selShapes.Add(id);
            selEye = -1; selSplinePoint = -1;
            Repaint(); SceneView.RepaintAll();
        }

        void SelectEye(int id)
        {
            selShapes.Clear(); selEye = id; selSplinePoint = -1;
            Repaint(); SceneView.RepaintAll();
        }

        static Vector3 MirrorX(Vector3 p) => new Vector3(-p.x, p.y, p.z);
        static Vector3 MirrorEuler(Vector3 e) => new Vector3(e.x, -e.y, -e.z);

        /// <summary>Copies the transform/params of a shape onto its mirror partner (if symmetry is on).</summary>
        void SyncMirror(ShapeNode s)
        {
            if (!symmetry || s == null || s.mirrorPartnerId < 0) return;
            var o = M.FindShape(s.mirrorPartnerId);
            if (o == null) { s.mirrorPartnerId = -1; return; }
            int id = o.id, partner = o.mirrorPartnerId, bone = o.boneId;
            string name = o.name;
            var targets = new List<int>(o.cutTargets);
            var c = s.Clone();
            CopyShape(c, o);
            o.id = id; o.mirrorPartnerId = partner; o.name = name; o.boneId = bone; o.cutTargets = targets;
            o.position = MirrorX(s.position);
            o.rotation = MirrorEuler(s.rotation);
            for (int i = 0; i < o.splinePoints.Count; i++) o.splinePoints[i].position = MirrorX(s.splinePoints[i].position);
        }

        static void CopyShape(ShapeNode from, ShapeNode to)
        {
            to.type = from.type; to.visible = from.visible; to.position = from.position; to.rotation = from.rotation; to.scale = from.scale;
            to.roundness = from.roundness; to.thickness = from.thickness; to.taper = from.taper; to.angle = from.angle; to.count = from.count;
            to.blend = from.blend; to.blendRadius = from.blendRadius; to.color = from.color; to.volumeId = from.volumeId;
            to.splineSubdivisions = from.splineSubdivisions;
            to.splinePoints = new List<SplinePoint>();
            foreach (var p in from.splinePoints) to.splinePoints.Add(new SplinePoint(p.position, p.radius));
        }

        void SyncMirror(EyeNode e)
        {
            if (!symmetry || e == null || e.mirrorPartnerId < 0) return;
            var o = M.FindEye(e.mirrorPartnerId);
            if (o == null) { e.mirrorPartnerId = -1; return; }
            int id = o.id, partner = o.mirrorPartnerId, bone = o.boneId; string name = o.name;
            var c = e.Clone();
            c.id = id; c.mirrorPartnerId = partner; c.boneId = bone; c.name = name;
            c.position = MirrorX(e.position); c.rotation = MirrorEuler(e.rotation);
            int idx = M.eyes.IndexOf(o);
            M.eyes[idx] = c;
        }

        void SyncMirror(BoneNode b)
        {
            if (!symmetry || b == null || b.mirrorPartnerId < 0) return;
            var o = M.FindBone(b.mirrorPartnerId);
            if (o == null) { b.mirrorPartnerId = -1; return; }
            o.position = MirrorX(b.position);
            o.joint = b.joint; o.hingeAxis = b.hingeAxis;
            o.minAngles = new Vector3(b.minAngles.x, -b.maxAngles.y, -b.maxAngles.z);
            o.maxAngles = new Vector3(b.maxAngles.x, -b.minAngles.y, -b.minAngles.z);
        }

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
                if (selected && Event.current.type == EventType.Repaint)
                    EditorGUI.DrawRect(r, EditorGUIUtility.isProSkin ? new Color(0.17f, 0.36f, 0.53f) : new Color(0.55f, 0.72f, 0.95f));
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

        static void Header(string text)
        {
            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField(text, EditorStyles.boldLabel);
        }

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
