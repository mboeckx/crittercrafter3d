using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace CritterCrafter.EditorTools
{
    public partial class CritterCrafterWindow
    {
        // Pending "click on the body to place" action.
        Func<MeshHit?, bool> _placing;
        string _placingLabel;
        bool _showBasic = true, _showAdvanced = true, _showEyes = true, _showPrefabs = true, _showImport, _showDraw, _showMouths = true;
        UnityEngine.Object _importSource;
        int _importResolution = 48;
        List<CritterPartPrefab> _prefabs;
        string _newPrefabName = "My Part";
        [SerializeField] bool _reuseSize = true;
        bool _showDetail;
        readonly Dictionary<string, int> _lastPlaced = new Dictionary<string, int>();
        readonly Dictionary<string, ShapeNode> _lastSize = new Dictionary<string, ShapeNode>();

        void DrawBuildTab()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUI.BeginChangeCheck();
                var q = (MeshQuality)EditorGUILayout.EnumPopup("Mesh quality", M.quality);
                if (EditorGUI.EndChangeCheck()) { RecordUndo("Quality"); M.quality = q; Changed(); }
                symmetry = GUILayout.Toggle(symmetry, new GUIContent("symmetry", "Edits are mirrored to linked left/right parts (X axis)"), CritterStyles.Button, GUILayout.Width(80));
            }
            EditorGUI.BeginChangeCheck();
            float hard = EditorGUILayout.Slider(new GUIContent("Hard edge angle", "Edges sharper than this get crisp shading"), M.hardEdgeAngle, 10f, 180f);
            if (EditorGUI.EndChangeCheck()) { RecordUndo("Hard edge angle"); M.hardEdgeAngle = hard; Changed(Dragging); }
            _reuseSize = EditorGUILayout.ToggleLeft(new GUIContent("New shapes take the size of the last one", "Placing a shape again uses the size and settings of the last one placed from the same tile"), _reuseSize);
            _showDetail = Fold(_showDetail, M.N64 ? "mesh detail and Pyrite64 (N64): on" : "mesh detail and Pyrite64 (N64)");
            if (_showDetail) DrawMeshDetail();

            if (_placing != null)
                CritterStyles.Attention($"Click the creature in the Scene view to place the {_placingLabel.ToLowerInvariant()}. Empty space puts it at the default spot; Esc cancels.");

            DrawLibrary();
            DrawPartsList();
            if (SelectedMouth != null) DrawMouthInspector(SelectedMouth);
            else if (SelectedShape != null) DrawShapeInspector(SelectedShape);
            else if (SelectedEye != null) DrawEyeInspector(SelectedEye);
        }

        // ------------------------------------------------------------------ library

        void DrawLibrary()
        {
            Header("Library");
            _showBasic = Fold(_showBasic, "basic shapes");
            if (_showBasic) DrawEntryGrid(ShapeLibrary.Entries.Where(e => e.category == "Basic").ToList());
            _showAdvanced = Fold(_showAdvanced, "advanced shapes");
            if (_showAdvanced) DrawEntryGrid(ShapeLibrary.Entries.Where(e => e.category == "Advanced").ToList());

            _showDraw = Fold(_showDraw, "draw a shape");
            if (_showDraw) DrawDrawTools();

            _showEyes = Fold(_showEyes, "eyes");
            if (_showEyes)
            {
                var styles = (EyeStyle[])Enum.GetValues(typeof(EyeStyle));
                CritterStyles.Grid(styles.Length, TileW, TileH, LibraryWidth, (r, i) =>
                {
                    var st = styles[i];
                    string label = st + " eye";
                    if (CritterStyles.TileButton(r, ShapeIcons.ForEye(st), st.ToString(), _placing != null && _placingLabel == label))
                        TogglePlacing(label, hit => PlaceEye(st, hit));
                });
            }

            _showMouths = Fold(_showMouths, "mouths");
            if (_showMouths)
            {
                var mstyles = (MouthStyle[])Enum.GetValues(typeof(MouthStyle));
                CritterStyles.Grid(mstyles.Length, TileW, TileH, LibraryWidth, (r, i) =>
                {
                    var st = mstyles[i];
                    string label = st + " mouth";
                    if (CritterStyles.TileButton(r, ShapeIcons.ForMouth(st), st.ToString(), _placing != null && _placingLabel == label))
                        TogglePlacing(label, hit =>
                        {
                            RecordUndo("Add mouth");
                            var mo = CritterOps.PlaceMouth(M, st, hit, DefaultSpawnPoint());
                            SelectMouth(mo.id);
                            Changed();
                            return true;
                        });
                });
            }

            _showPrefabs = Fold(_showPrefabs, "my part prefabs");
            if (_showPrefabs) DrawPrefabs();

            _showImport = Fold(_showImport, "import a mesh");
            if (_showImport) DrawImport();
        }

        const float TileW = 68f, TileH = 80f;
        float LibraryWidth => position.width - 20f - 16f; // window padding and scrollbar

        /// <summary>A plain lowercase disclosure line: "+ name" closed, "- name" open.</summary>
        static bool Fold(bool open, string label)
        {
            var r = GUILayoutUtility.GetRect(10, 18, GUILayout.ExpandWidth(true));
            GUI.Label(r, (open ? "-  " : "+  ") + label, CritterStyles.RowLabel);
            EditorGUIUtility.AddCursorRect(r, MouseCursor.Link);
            var e = Event.current;
            if (e.type == EventType.MouseDown && e.button == 0 && r.Contains(e.mousePosition)) { e.Use(); return !open; }
            return open;
        }

        void DrawEntryGrid(List<ShapeLibrary.Entry> entries)
        {
            CritterStyles.Grid(entries.Count, TileW, TileH, LibraryWidth, (r, i) =>
            {
                var entry = entries[i];
                if (CritterStyles.TileButton(r, ShapeIcons.For(entry), entry.name, _placing != null && _placingLabel == entry.name))
                    TogglePlacing(entry.name, hit => PlaceShape(entry, hit));
            });
        }

        /// <summary>Clicking an armed tile again disarms it.</summary>
        void TogglePlacing(string label, Func<MeshHit?, bool> action)
        {
            if (_placing != null && _placingLabel == label) { _placing = null; SceneView.RepaintAll(); return; }
            BeginPlacing(label, action);
        }

        void BeginPlacing(string label, Func<MeshHit?, bool> action)
        {
            _placing = action; _placingLabel = label; _airDraw = false;
            SceneView.lastActiveSceneView?.Focus();
            SceneView.RepaintAll();
        }

        Vector3 DefaultSpawnPoint() => CritterOps.DefaultSpawnPoint(SelectedShape, _preview?.Current?.mesh);

        bool PlaceShape(ShapeLibrary.Entry entry, MeshHit? hit)
        {
            RecordUndo("Add " + entry.name);
            ShapeNode sizeFrom = null;
            if (_reuseSize)
            {
                if (_lastPlaced.TryGetValue(entry.name, out int last)) sizeFrom = M.FindShape(last);
                if (sizeFrom == null) _lastSize.TryGetValue(entry.name, out sizeFrom);
            }
            var s = CritterOps.PlaceShape(M, entry, hit, DefaultSpawnPoint(), symmetry, sizeFrom);
            _lastPlaced[entry.name] = s.id;
            _lastSize[entry.name] = s.Clone();
            SelectShape(s.id, false);
            Changed();
            return true;
        }

        /// <summary>Starts placing copies of the selected parts (or eye) where the creature is clicked.</summary>
        void StartPlacingCopy()
        {
            var eye = SelectedEye;
            if (eye != null)
            {
                int eyeId = eye.id;
                TogglePlacing("copy of " + eye.name, hit =>
                {
                    var src = M.FindEye(eyeId);
                    if (src == null) return true;
                    RecordUndo("Place copy");
                    SelectEye(CritterOps.PlaceEyeCopy(M, src, hit, DefaultSpawnPoint(), symmetry).id);
                    Changed();
                    return false;   // keep placing until Esc or the button again
                });
                return;
            }
            if (selShapes.Count == 0) return;
            var ids = selShapes.ToList();
            TogglePlacing("copy of " + M.FindShape(ids[0])?.name, hit =>
            {
                if (ids.All(id => M.FindShape(id) == null)) return true;
                RecordUndo("Place copy");
                selShapes = CritterOps.PlaceCopies(M, ids, hit, DefaultSpawnPoint(), symmetry);
                selEye = -1; selMouth = -1;
                Changed();
                return false;
            });
        }

        static readonly GUIContent[] N64TextureNames = { new GUIContent("32"), new GUIContent("64"), new GUIContent("128"), new GUIContent("256") };

        void DrawMeshDetail()
        {
            EditorGUI.BeginChangeCheck();
            float fewer = EditorGUILayout.Slider(new GUIContent("Fewer triangles %", "Thins the mesh where it is flattest (0 = every triangle)"), M.simplify * 100f, 0f, 95f);
            if (EditorGUI.EndChangeCheck()) { RecordUndo("Fewer triangles"); M.simplify = fewer / 100f; Changed(Dragging); }
            var mesh = _preview?.Current?.mesh;
            if (mesh != null) EditorGUILayout.LabelField($"{mesh.TriangleCount:N0} triangles, {mesh.VertexCount:N0} vertices", EditorStyles.miniLabel);

            if (M.n64 == null) M.n64 = new N64Settings();
            var n = M.n64;
            EditorGUI.BeginChangeCheck();
            bool on = EditorGUILayout.ToggleLeft(new GUIContent("Pyrite64 (N64) mode", "Triangle budget, one bone per vertex, small texture, simple eyes and mouths, no outline"), n.enabled);
            int budget = n.triangleBudget, tex = n.textureSize; bool vcol = n.vertexColors; float height = n.height;
            if (on)
            {
                budget = EditorGUILayout.IntSlider("Triangle budget", n.triangleBudget, 150, 5000);
                int ti = Mathf.Max(0, Array.IndexOf(N64Spec.TextureSizes, n.textureSize));
                tex = N64Spec.TextureSizes[EditorGUILayout.Popup(new GUIContent("Texture size"), ti, N64TextureNames)];
                vcol = EditorGUILayout.Toggle("Paint in vertex colours", n.vertexColors);
                height = EditorGUILayout.Slider("Height (engine units)", n.height, 5f, 2000f);
            }
            if (EditorGUI.EndChangeCheck())
            {
                RecordUndo("Pyrite64 settings");
                n.enabled = on; n.triangleBudget = budget; n.textureSize = tex; n.vertexColors = vcol; n.height = Mathf.Max(1f, height);
                Changed(Dragging);
            }
            if (!on) return;
            var b = _preview?.Current;
            if (b != null && !_preview.Busy)
                foreach (var c in b.N64Report())
                    EditorGUILayout.LabelField((c.ok ? "✓  " : "✗  ") + c.text, c.ok ? EditorStyles.miniLabel : EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Pyrite64 imports glTF from Blender with fast64 materials: export a .glb, open it in Blender, give its material a fast64 setup and export it for Pyrite64.", MessageType.None);
        }





        bool PlaceEye(EyeStyle style, MeshHit? hit)
        {
            RecordUndo("Add eye");
            var e = CritterOps.PlaceEye(M, style, hit, DefaultSpawnPoint(), symmetry);
            SelectEye(e.id);
            Changed();
            return true;
        }

        // ------------------------------------------------------------------ prefabs

        void RefreshPrefabs()
        {
            _prefabs = AssetDatabase.FindAssets("t:CritterPartPrefab")
                .Select(g => AssetDatabase.LoadAssetAtPath<CritterPartPrefab>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(p => p != null).ToList();
        }

        void DrawPrefabs()
        {
            if (_prefabs == null) RefreshPrefabs();
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label($"{_prefabs.Count} found in project", EditorStyles.miniLabel);
                if (GUILayout.Button("refresh", GUILayout.Width(60))) RefreshPrefabs();
            }
            foreach (var p in _prefabs)
            {
                if (p == null) continue;
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button(new GUIContent(p.name, p.description), GUILayout.MinWidth(100)))
                    {
                        var prefab = p;
                        BeginPlacing(p.name, hit => InsertPrefab(prefab, hit));
                    }
                    if (GUILayout.Button("find", GUILayout.Width(40))) EditorGUIUtility.PingObject(p);
                }
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                _newPrefabName = EditorGUILayout.TextField(_newPrefabName);
                using (new EditorGUI.DisabledScope(selShapes.Count == 0 && selEye < 0 && selMouth < 0))
                    if (GUILayout.Button("save selection as prefab", GUILayout.Width(170))) SaveSelectionAsPrefab();
            }
            CritterStyles.Note("Ctrl/Cmd-click parts to select several, then save them as a reusable part.");
        }

        void SaveSelectionAsPrefab()
        {
            var path = EditorUtility.SaveFilePanelInProject("Save part prefab", _newPrefabName, "asset", "Save the selected parts as a reusable prefab");
            if (string.IsNullOrEmpty(path)) return;
            var p = CreateInstance<CritterPartPrefab>();
            CritterOps.ExtractParts(M, selShapes, SelectedEye, p.shapes, p.eyes, p.volumes);
            AssetDatabase.CreateAsset(p, path);
            AssetDatabase.SaveAssets();
            RefreshPrefabs();
        }

        bool InsertPrefab(CritterPartPrefab p, MeshHit? hit)
        {
            RecordUndo("Insert " + p.name);
            var at = hit.HasValue ? hit.Value.point : DefaultSpawnPoint();
            int bone = hit.HasValue ? M.FindShape(hit.Value.partId)?.boneId ?? -1 : -1;
            selShapes = CritterOps.InsertParts(M, p.shapes, p.eyes, p.volumes, at, bone);
            selEye = -1;
            Changed();
            return true;
        }

        // ------------------------------------------------------------------ import

        void DrawImport()
        {
            CritterStyles.Note("Turns any mesh already in your project (FBX, OBJ...) into a shape that blends, cuts and sculpts like the rest. " +
                "Closed, watertight meshes work best. Imported meshes keep their own licence.");
            _importSource = EditorGUILayout.ObjectField("Mesh or model", _importSource, typeof(UnityEngine.Object), false);
            _importResolution = EditorGUILayout.IntSlider("Voxel resolution", _importResolution, 16, 96);
            using (new EditorGUI.DisabledScope(_importSource == null))
                if (GUILayout.Button("import as shape")) ImportMesh();
        }

        void ImportMesh()
        {
            var verts = new List<Vector3>(); var tris = new List<int>();
            if (!CollectMesh(_importSource, verts, tris)) return;
            if (tris.Count == 0) { EditorUtility.DisplayDialog("Critter Crafter", "No triangles found in that object.", "OK"); return; }
            MeshVolume vol;
            try
            {
                EditorUtility.DisplayProgressBar("Critter Crafter", "Voxelising mesh...", 0.3f);
                vol = MeshVolume.Build(_importSource.name, verts, tris, _importResolution);
            }
            finally { EditorUtility.ClearProgressBar(); }
            RecordUndo("Import mesh");
            vol.id = M.NewId();
            M.volumes.Add(vol);
            var s = ShapeLibrary.NewShape(M, ShapeType.ImportedMesh, _importSource.name);
            s.volumeId = vol.id;
            s.position = DefaultSpawnPoint();
            M.shapes.Add(s);
            SelectShape(s.id, false);
            Changed();
        }

        static bool CollectMesh(UnityEngine.Object src, List<Vector3> verts, List<int> tris)
        {
            var parts = new List<(Mesh mesh, Matrix4x4 m)>();
            if (src is Mesh mesh) parts.Add((mesh, Matrix4x4.identity));
            else if (src is GameObject go)
            {
                foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
                    if (mf.sharedMesh) parts.Add((mf.sharedMesh, go.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix));
                foreach (var sk in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    if (sk.sharedMesh) parts.Add((sk.sharedMesh, go.transform.worldToLocalMatrix * sk.transform.localToWorldMatrix));
            }
            if (parts.Count == 0) { EditorUtility.DisplayDialog("Critter Crafter", "Pick a Mesh asset or a model / prefab containing meshes.", "OK"); return false; }
            foreach (var (m, mat) in parts)
            {
                if (!m.isReadable && !MakeReadable(m)) return false;
                int b = verts.Count;
                foreach (var v in m.vertices) verts.Add(mat.MultiplyPoint3x4(v));
                for (int sub = 0; sub < m.subMeshCount; sub++)
                {
                    if (m.GetTopology(sub) != MeshTopology.Triangles) continue;
                    foreach (var t in m.GetTriangles(sub)) tris.Add(t + b);
                }
            }
            return true;
        }

        static bool MakeReadable(Mesh m)
        {
            var path = AssetDatabase.GetAssetPath(m);
            var importer = AssetImporter.GetAtPath(path) as ModelImporter;
            if (importer == null)
            {
                EditorUtility.DisplayDialog("Critter Crafter", $"Mesh '{m.name}' is not readable. Enable Read/Write in its import settings.", "OK");
                return false;
            }
            if (!EditorUtility.DisplayDialog("Critter Crafter", $"'{path}' has Read/Write disabled. Enable it so the mesh can be imported?", "Enable", "Cancel"))
                return false;
            importer.isReadable = true;
            importer.SaveAndReimport();
            return true;
        }

        // ------------------------------------------------------------------ parts list

        void DrawPartsList()
        {
            Header("Parts, in build order");
            _boxSelect = GUILayout.Toggle(_boxSelect, new GUIContent(_boxSelect ? "box select: drag anywhere in the Scene view (click to stop)" : "box select",
                "Drag a rectangle in the Scene view to select every part whose middle falls inside it. Dragging on empty space always does this. Shift or Ctrl/Cmd adds to the selection."), CritterStyles.Button);
            foreach (var s in M.shapes.ToList())
            {
                bool cutter = s.blend == BlendMode.Subtract || s.blend == BlendMode.Intersect;
                string tag = CritterStyles.BlendTag(s.blend)
                             + (s.mirrorPartnerId >= 0 ? ", paired" : "")
                             + (s.boneId >= 0 ? ", on " + M.FindBone(s.boneId)?.name : "");
                if (PartRow(s.name, tag, CritterStyles.BlendTagColor(s.blend), cutter ? (Color?)null : s.color, null,
                        selShapes.Contains(s.id), s.visible, out bool vis))
                    SelectShape(s.id, Event.current.control || Event.current.command || Event.current.shift);
                if (vis != s.visible) { RecordUndo("Visibility"); s.visible = vis; Changed(); }
            }
            foreach (var e in M.eyes.ToList())
            {
                string tag = e.style.ToString().ToLowerInvariant() + " eye" + (e.mirrorPartnerId >= 0 ? ", paired" : "");
                if (PartRow(e.name, tag, CritterStyles.Muted, null, ShapeIcons.ForEye(e.style), selEye == e.id, e.visible, out bool vis))
                    SelectEye(e.id);
                if (vis != e.visible) { RecordUndo("Visibility"); e.visible = vis; Changed(); }
            }

            foreach (var mo in M.mouths.ToList())
            {
                if (PartRow(mo.name, mo.style.ToString().ToLowerInvariant() + " mouth", CritterStyles.Muted, null, ShapeIcons.ForMouth(mo.style), selMouth == mo.id, mo.visible, out bool vis))
                    SelectMouth(mo.id);
                if (vis != mo.visible) { RecordUndo("Visibility"); mo.visible = vis; Changed(); }
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                bool any = SelectedShape != null || SelectedEye != null || SelectedMouth != null;
                using (new EditorGUI.DisabledScope(!any))
                {
                    if (GUILayout.Button("duplicate")) DuplicateSelection();
                    if (GUILayout.Button("mirror copy")) MirrorSelection();
                    if (GUILayout.Button("delete")) DeleteSelection();
                }
                using (new EditorGUI.DisabledScope(SelectedShape == null && SelectedEye == null))
                    if (GUILayout.Button(new GUIContent("place copy", "Click the creature to put copies of the selection there (Esc stops)"))) StartPlacingCopy();
                using (new EditorGUI.DisabledScope(SelectedShape == null))
                {
                    if (GUILayout.Button("up", GUILayout.Width(34))) MoveSelected(-1);
                    if (GUILayout.Button("down", GUILayout.Width(44))) MoveSelected(1);
                }
            }
        }

        /// <summary>
        /// One line in the parts list: a visibility tick, a colour swatch (or a hollow square for cutters,
        /// or a tiny icon for eyes), the name, and a quiet tag on the right. Returns true when clicked.
        /// </summary>
        bool PartRow(string name, string tag, Color tagColor, Color? swatch, Texture icon, bool selected, bool visible, out bool newVisible)
        {
            var r = CritterStyles.RowRect(selected, 20f);
            newVisible = GUI.Toggle(new Rect(r.x + 4, r.y + 2, 16, 16), visible, GUIContent.none);
            var mark = new Rect(r.x + 24, r.y + 5, 10, 10);
            if (Event.current.type == EventType.Repaint)
            {
                if (icon != null) GUI.DrawTexture(new Rect(r.x + 22, r.y + 2, 15, 15), icon, ScaleMode.ScaleToFit, true);
                else if (swatch.HasValue) CritterStyles.Swatch(mark, swatch.Value);
                else CritterStyles.DrawOutline(mark, tagColor);
            }
            var nameStyle = CritterStyles.RowLabel;
            var oldColor = nameStyle.normal.textColor;
            if (!visible) nameStyle.normal.textColor = CritterStyles.Muted;
            float tagW = Mathf.Min(CritterStyles.Tag.CalcSize(new GUIContent(tag)).x + 4, r.width * 0.5f);
            GUI.Label(new Rect(r.x + 42, r.y + 1, r.width - 48 - tagW, r.height - 2), name, nameStyle);
            nameStyle.normal.textColor = oldColor;
            var tagStyle = CritterStyles.Tag;
            var oldTag = tagStyle.normal.textColor;
            tagStyle.normal.textColor = tagColor;
            GUI.Label(new Rect(r.xMax - tagW - 4, r.y + 1, tagW, r.height - 2), tag, tagStyle);
            tagStyle.normal.textColor = oldTag;
            var e = Event.current;
            if (e.type == EventType.MouseDown && e.button == 0 && r.Contains(e.mousePosition) && e.mousePosition.x > r.x + 22)
            { e.Use(); return true; }
            return false;
        }

        void MoveSelected(int dir)
        {
            var s = SelectedShape; int j = M.shapes.IndexOf(s) + dir;
            if (s == null || j < 0 || j >= M.shapes.Count) return;
            RecordUndo("Reorder");
            CritterOps.MoveShape(M, s, dir);
            Changed();
        }

        void DuplicateSelection()
        {
            RecordUndo("Duplicate");
            if (SelectedEye != null) SelectEye(CritterOps.DuplicateEye(M, SelectedEye).id);
            else selShapes = CritterOps.DuplicateShapes(M, selShapes);
            Changed();
        }

        void MirrorSelection()
        {
            RecordUndo("Mirror copy");
            if (SelectedEye != null) CritterOps.MirrorEye(M, SelectedEye);
            else CritterOps.MirrorShapes(M, selShapes);
            Changed();
        }

        void DeleteSelection()
        {
            RecordUndo("Delete");
            if (SelectedMouth != null) { CritterOps.DeleteMouth(M, SelectedMouth); selMouth = -1; }
            if (SelectedEye != null) { CritterOps.DeleteEye(M, SelectedEye); selEye = -1; }
            CritterOps.DeleteShapes(M, selShapes);
            selShapes.Clear();
            Changed();
        }

        // ------------------------------------------------------------------ inspectors

        static string Cap(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);

        void DrawShapeInspector(ShapeNode s)
        {
            var others = selShapes.Select(M.FindShape).Where(o => o != null && o != s).ToList();
            Header(others.Count > 0 ? $"Shape: {s.name} (+{others.Count} more selected)" : "Shape: " + s.name);
            if (others.Count > 0) CritterStyles.Note("Changes go to every selected shape that has the setting.");
            EditorGUI.BeginChangeCheck();
            string name = EditorGUILayout.TextField("Name", s.name);
            var pos = EditorGUILayout.Vector3Field("Position", s.position);
            var rot = EditorGUILayout.Vector3Field("Rotation", s.rotation);
            var scl = EditorGUILayout.Vector3Field("Size", s.scale);
            float uni = EditorGUILayout.Slider("Uniform size", s.scale.x, 0.01f, 3f);
            bool uniChanged = !Mathf.Approximately(uni, s.scale.x) && s.scale.x > 1e-4f;

            float round = s.roundness, thick = s.thickness, taper = s.taper, angle = s.angle; int count = s.count;
            if (ShapeLibrary.UsesRoundness(s.type)) round = EditorGUILayout.Slider("Roundness", s.roundness, 0f, 0.5f);
            if (ShapeLibrary.UsesThickness(s.type)) thick = EditorGUILayout.Slider(Cap(ShapeLibrary.ThicknessLabel(s.type)), s.thickness, 0.01f, 0.49f);
            if (ShapeLibrary.UsesTaper(s.type)) taper = EditorGUILayout.Slider("Taper", s.taper, 0f, 1f);
            if (ShapeLibrary.UsesAngle(s.type)) angle = EditorGUILayout.Slider(Cap(ShapeLibrary.AngleLabel(s.type)), s.angle, 1f, ShapeLibrary.MaxAngle(s.type));
            if (ShapeLibrary.UsesCount(s.type)) count = EditorGUILayout.IntSlider(Cap(ShapeLibrary.CountLabel(s.type)), s.count, s.type == ShapeType.Bolt ? 1 : 3, 12);

            EditorGUILayout.Space(4);
            float bend = EditorGUILayout.Slider(new GUIContent("Bend", "Curls the shape along its height, in degrees"), s.bend, -270f, 270f);
            float bendDir = EditorGUILayout.Slider(new GUIContent("Bend towards", "Direction of the bend around the shape's own up axis"), CritterMath.Wrap180(s.bendDirection), -180f, 180f);
            float topW = EditorGUILayout.Slider(new GUIContent("Top width (X)", "Size of the top relative to the bottom: 0.5 = half as wide"), 1f - s.topTaper.x, 0.03f, 3f);
            float topD = EditorGUILayout.Slider(new GUIContent("Top depth (Z)", "Size of the top relative to the bottom: 0.5 = half as deep"), 1f - s.topTaper.y, 0.03f, 3f);
            float detail = EditorGUILayout.Slider(new GUIContent("Detail %", "Fewer triangles on this part only (100 = all of them)"), (1f - s.simplify) * 100f, 5f, 100f);

            EditorGUILayout.Space(4);
            var blend = (BlendMode)EditorGUILayout.EnumPopup(new GUIContent("Blend", "Smooth = melts like clay, Hard = keeps its corners, Subtract = cutting tool, Intersect = keep overlap"), s.blend);
            float k = s.blendRadius;
            if (blend != BlendMode.HardUnion) k = EditorGUILayout.Slider(new GUIContent(blend == BlendMode.SmoothUnion ? "Clay blend" : "Edge softness", "How far the blend reaches"), s.blendRadius, 0f, 0.5f);
            var col = EditorGUILayout.ColorField("Base colour", s.color);
            int bone = BonePopup("Attached to bone", s.boneId);

            if (EditorGUI.EndChangeCheck())
            {
                RecordUndo("Edit shape");
                var delta = pos - s.position;
                var old = s.Clone();
                s.name = name;
                foreach (var t in others.Prepend(s))
                {
                    if (t == s) t.position = pos; else t.position += delta;
                    var tr = t.rotation;
                    for (int i = 0; i < 3; i++) if (!Mathf.Approximately(rot[i], old.rotation[i])) tr[i] = rot[i];
                    t.rotation = tr;
                    if (uniChanged) t.scale *= uni / old.scale.x;
                    else
                    {
                        var ts = t.scale;
                        for (int i = 0; i < 3; i++) if (!Mathf.Approximately(scl[i], old.scale[i])) ts[i] = scl[i];
                        t.scale = ts;
                    }
                    if (round != old.roundness && ShapeLibrary.UsesRoundness(t.type)) t.roundness = round;
                    if (thick != old.thickness && ShapeLibrary.UsesThickness(t.type)) t.thickness = thick;
                    if (taper != old.taper && ShapeLibrary.UsesTaper(t.type)) t.taper = taper;
                    if (angle != old.angle && ShapeLibrary.UsesAngle(t.type)) t.angle = angle;
                    if (count != old.count && ShapeLibrary.UsesCount(t.type)) t.count = count;
                    if (bend != old.bend) t.bend = bend;
                    if (!Mathf.Approximately(bendDir, CritterMath.Wrap180(old.bendDirection))) t.bendDirection = bendDir;
                    var tt = t.topTaper;
                    if (!Mathf.Approximately(topW, 1f - old.topTaper.x)) tt.x = 1f - topW;
                    if (!Mathf.Approximately(topD, 1f - old.topTaper.y)) tt.y = 1f - topD;
                    t.topTaper = tt;
                    if (!Mathf.Approximately(detail, (1f - old.simplify) * 100f)) t.simplify = 1f - detail / 100f;
                    if (blend != old.blend) t.blend = blend;
                    if (k != old.blendRadius) t.blendRadius = k;
                    if (col != old.color) t.color = col;
                    if (bone != old.boneId) t.boneId = bone;
                }
                foreach (var t in others.Prepend(s)) SyncMirror(t);
                Changed(GUIUtility.hotControl != 0);
            }

            if (s.blend == BlendMode.Subtract) DrawCutTargets(s);
            if (s.type == ShapeType.Spline) DrawSplineInspector(s);
            if (s.type == ShapeType.ImportedMesh)
            {
                var v = M.FindVolume(s.volumeId);
                EditorGUILayout.LabelField("Imported mesh", v != null ? $"{v.name} ({v.nx} x {v.ny} x {v.nz} voxels)" : "missing!");
            }
        }

        void DrawCutTargets(ShapeNode s)
        {
            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField("Cuts", EditorStyles.miniBoldLabel);
            bool all = s.cutTargets.Count == 0;
            bool newAll = EditorGUILayout.ToggleLeft("Everything above it in the list", all);
            if (newAll && !all) { RecordUndo("Cut targets"); s.cutTargets.Clear(); Changed(); }
            if (!newAll && all)
            {
                RecordUndo("Cut targets");
                var first = M.shapes.FirstOrDefault(o => o != s && o.IsAdditive);
                if (first != null) s.cutTargets.Add(first.id);
                Changed();
            }
            if (s.cutTargets.Count > 0)
            {
                EditorGUI.indentLevel++;
                foreach (var o in M.shapes.Where(o => o != s && o.IsAdditive))
                {
                    bool on = s.cutTargets.Contains(o.id);
                    bool n = EditorGUILayout.ToggleLeft(o.name, on);
                    if (n != on)
                    {
                        RecordUndo("Cut targets");
                        if (n) s.cutTargets.Add(o.id); else s.cutTargets.Remove(o.id);
                        Changed();
                    }
                }
                EditorGUI.indentLevel--;
            }
        }

        void DrawSplineInspector(ShapeNode s)
        {
            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField("Spline points (drag them in the Scene view)", EditorStyles.miniBoldLabel);
            EditorGUI.BeginChangeCheck();
            int sub = EditorGUILayout.IntSlider("Smoothness", s.splineSubdivisions, 1, 12);
            var radii = s.splinePoints.Select(p => p.radius).ToArray();
            for (int i = 0; i < radii.Length; i++)
            {
                using (new Row(i == selSplinePoint))
                {
                    if (GUILayout.Button((i + 1).ToString(), GUILayout.Width(32))) { selSplinePoint = i; SceneView.RepaintAll(); }
                    radii[i] = EditorGUILayout.Slider("Thickness", radii[i], 0.001f, 0.5f);
                }
            }
            if (EditorGUI.EndChangeCheck())
            {
                RecordUndo("Edit spline");
                s.splineSubdivisions = sub;
                for (int i = 0; i < radii.Length; i++) s.splinePoints[i].radius = radii[i];
                SyncMirror(s);
                Changed(GUIUtility.hotControl != 0);
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("add point at end"))
                {
                    RecordUndo("Add spline point");
                    var pts = s.splinePoints;
                    var last = pts[pts.Count - 1];
                    var dir = pts.Count > 1 ? last.position - pts[pts.Count - 2].position : new Vector3(0, 0.1f, 0);
                    pts.Add(new SplinePoint(last.position + dir, last.radius * 0.8f));
                    selSplinePoint = pts.Count - 1;
                    SyncMirror(s); Changed();
                }
                using (new EditorGUI.DisabledScope(selSplinePoint < 0 || selSplinePoint >= s.splinePoints.Count))
                {
                    if (GUILayout.Button("insert after selected"))
                    {
                        RecordUndo("Insert spline point");
                        int i = selSplinePoint;
                        var a = s.splinePoints[i];
                        var b = i + 1 < s.splinePoints.Count ? s.splinePoints[i + 1] : new SplinePoint(a.position + new Vector3(0, 0.1f, 0), a.radius);
                        s.splinePoints.Insert(i + 1, new SplinePoint((a.position + b.position) * 0.5f, (a.radius + b.radius) * 0.5f));
                        selSplinePoint = i + 1;
                        SyncMirror(s); Changed();
                    }
                    if (GUILayout.Button("remove selected") && s.splinePoints.Count > 1)
                    {
                        RecordUndo("Remove spline point");
                        s.splinePoints.RemoveAt(selSplinePoint);
                        selSplinePoint = Mathf.Min(selSplinePoint, s.splinePoints.Count - 1);
                        SyncMirror(s); Changed();
                    }
                }
            }
        }

        void DrawEyeInspector(EyeNode e)
        {
            Header("Eye: " + e.name);
            EditorGUI.BeginChangeCheck();
            string name = EditorGUILayout.TextField("Name", e.name);
            var pos = EditorGUILayout.Vector3Field("Position", e.position);
            var rot = EditorGUILayout.Vector3Field("Look rotation", e.rotation);
            float size = EditorGUILayout.Slider("Size", e.size, 0.01f, 1f);
            var style = (EyeStyle)EditorGUILayout.EnumPopup("Style", e.style);
            var sclera = EditorGUILayout.ColorField("Sclera", e.scleraColor);
            var iris = EditorGUILayout.ColorField("Iris", e.irisColor);
            var pupil = EditorGUILayout.ColorField("Pupil", e.pupilColor);
            float irisSize = EditorGUILayout.Slider("Iris size", e.irisSize, 0.05f, 0.95f);
            float pupilSize = EditorGUILayout.Slider("Pupil size", e.pupilSize, 0.05f, 0.95f);
            bool lid = EditorGUILayout.Toggle("Eyelid", e.hasLid);
            var lidCol = e.lidColor; float open = e.lidOpenAngle, tilt = e.lidTilt;
            if (lid)
            {
                lidCol = EditorGUILayout.ColorField("Lid colour", e.lidColor);
                open = EditorGUILayout.Slider("Lid openness", e.lidOpenAngle, 0f, 90f);
                tilt = EditorGUILayout.Slider(new GUIContent("Lid slant", "Positive lowers the inner corner (angry), negative raises it (sad)"), e.lidTilt, -45f, 45f);
            }
            int bone = BonePopup("Attached to bone", e.boneId, "Nearest bone");
            if (EditorGUI.EndChangeCheck())
            {
                RecordUndo("Edit eye");
                bool styleChanged = style != e.style;
                e.name = name; e.position = pos; e.rotation = rot; e.size = size; e.style = style; e.scleraColor = sclera; e.irisColor = iris; e.pupilColor = pupil;
                e.irisSize = irisSize; e.pupilSize = pupilSize; e.hasLid = lid; e.lidColor = lidCol; e.lidOpenAngle = open; e.lidTilt = tilt; e.boneId = bone;
                if (styleChanged) CritterOps.ApplyEyeStyleDefaults(e);
                SyncMirror(e);
                Changed(GUIUtility.hotControl != 0);
            }
            if (GUILayout.Button("move eye: click on the body"))
            {
                int id = e.id;
                BeginPlacing("move " + e.name, hit =>
                {
                    if (!hit.HasValue) return false;
                    var ee = M.FindEye(id);
                    if (ee == null) return true;
                    RecordUndo("Move eye");
                    ee.position = hit.Value.point - hit.Value.normal * ee.size * 0.2f;
                    ee.rotation = Quaternion.LookRotation(hit.Value.normal, Vector3.up).eulerAngles;
                    SyncMirror(ee);
                    Changed();
                    return true;
                });
            }
        }

        // ------------------------------------------------------------------ scene

        void BuildSceneGUI(SceneView sv)
        {
            var e = Event.current;
            int id = GUIUtility.GetControlID(FocusType.Passive);

            // Ghosts for cutters / intersectors (they are invisible in the result).
            foreach (var s in M.shapes)
            {
                if (!s.visible) continue;
                if (s.blend == BlendMode.Subtract) DrawShapeWire(s, CritterStyles.Cut);
                else if (s.blend == BlendMode.Intersect) DrawShapeWire(s, CritterStyles.Keep);
            }
            foreach (var sid in selShapes)
            {
                var s = M.FindShape(sid);
                if (s != null) DrawShapeWire(s, CritterStyles.Clay);
            }

            if (_airDraw) { AirDrawSceneGUI(sv, e, id); return; }

            // Placing mode
            if (_placing != null)
            {
                HandleUtility.AddDefaultControl(id);
                bool hasHit = RaycastCreature(e.mousePosition, out var hit);
                if (hasHit && e.type == EventType.Repaint)
                {
                    Handles.color = CritterStyles.Clay;
                    Handles.DrawWireDisc(hit.point, hit.normal, HandleUtility.GetHandleSize(hit.point) * 0.1f);
                }
                if (e.type == EventType.MouseMove) sv.Repaint();
                if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape) { _placing = null; e.Use(); Repaint(); }
                if (e.type == EventType.MouseDown && e.button == 0 && !e.alt)
                {
                    var action = _placing;
                    if (action(hasHit ? hit : (MeshHit?)null)) _placing = null;
                    e.Use(); Repaint();
                }
                return;
            }

            // Selected shape handles
            var sel = SelectedShape;
            if (sel != null)
            {
                if (sel.type == ShapeType.Spline) SplineHandles(sel);
                if (selSplinePoint < 0 || sel.type != ShapeType.Spline) ShapeTransformHandles(sel);
            }
            var eye = SelectedEye;
            if (eye != null) EyeHandles(eye);
            var mouth = SelectedMouth;
            if (mouth != null) MouthHandles(mouth);

            // Click to select a part, or drag a box to select several
            if (e.type == EventType.Layout) HandleUtility.AddDefaultControl(id);
            if (_boxing) { BoxSelectSceneGUI(sv, id); return; }
            if (e.type == EventType.MouseDown && e.button == 0 && !e.alt && HandleUtility.nearestControl == id)
            {
                bool onCreature = RaycastCreature(e.mousePosition, out var hit);
                if (_boxSelect || !onCreature)
                {
                    _boxing = true; _boxStart = e.mousePosition; _boxAdd = e.control || e.command || e.shift;
                    GUIUtility.hotControl = id;
                    e.Use();
                    return;
                }
                if (onCreature)
                {
                    if (hit.partId >= CritterModel.MouthPartOffset) SelectMouth(hit.partId - CritterModel.MouthPartOffset);
                    else if (hit.partId >= CritterModel.EyePartOffset) SelectEye(hit.partId - CritterModel.EyePartOffset);
                    else SelectShape(hit.partId, e.control || e.command || e.shift);
                }
                else if (!(e.control || e.command || e.shift)) { selShapes.Clear(); selEye = -1; selSplinePoint = -1; selMouth = -1; Repaint(); }
                e.Use();
            }
        }

        [SerializeField] bool _boxSelect;
        [NonSerialized] bool _boxing, _boxAdd;
        [NonSerialized] Vector2 _boxStart;

        Rect BoxRect(Vector2 to) => Rect.MinMaxRect(Mathf.Min(_boxStart.x, to.x), Mathf.Min(_boxStart.y, to.y), Mathf.Max(_boxStart.x, to.x), Mathf.Max(_boxStart.y, to.y));

        static Vector3 ToScreen(SceneView sv, Vector3 world)
        {
            var g = HandleUtility.WorldToGUIPoint(world);
            return new Vector3(g.x, g.y, sv.camera.WorldToScreenPoint(world).z);
        }

        /// <summary>The rectangle being dragged in the Scene view; selects the parts inside on release.</summary>
        void BoxSelectSceneGUI(SceneView sv, int id)
        {
            var e = Event.current;
            var r = BoxRect(e.mousePosition);
            switch (e.type)
            {
                case EventType.Repaint:
                    foreach (var sid in CritterOps.ShapesInRect(M, p => ToScreen(sv, p), r))
                    {
                        var bb = AutoRig.PartBounds(M.FindShape(sid));
                        Handles.color = CritterStyles.Clay;
                        Handles.DrawWireCube(bb.center, bb.size);
                    }
                    Handles.BeginGUI();
                    var c = CritterStyles.Clay;
                    EditorGUI.DrawRect(r, new Color(c.r, c.g, c.b, 0.12f));
                    EditorGUI.DrawRect(new Rect(r.x, r.y, r.width, 1), c); EditorGUI.DrawRect(new Rect(r.x, r.yMax - 1, r.width, 1), c);
                    EditorGUI.DrawRect(new Rect(r.x, r.y, 1, r.height), c); EditorGUI.DrawRect(new Rect(r.xMax - 1, r.y, 1, r.height), c);
                    Handles.EndGUI();
                    break;
                case EventType.MouseDrag:
                    e.Use(); sv.Repaint();
                    break;
                case EventType.MouseUp when e.button == 0:
                    _boxing = false;
                    if (GUIUtility.hotControl == id) GUIUtility.hotControl = 0;
                    e.Use();
                    if (r.width < 4f && r.height < 4f)
                    {
                        // a click, not a drag
                        if (RaycastCreature(e.mousePosition, out var hit))
                        {
                            if (hit.partId >= CritterModel.MouthPartOffset) SelectMouth(hit.partId - CritterModel.MouthPartOffset);
                            else if (hit.partId >= CritterModel.EyePartOffset) SelectEye(hit.partId - CritterModel.EyePartOffset);
                            else SelectShape(hit.partId, _boxAdd);
                        }
                        else if (!_boxAdd) { selShapes.Clear(); selEye = -1; selSplinePoint = -1; selMouth = -1; }
                    }
                    else
                    {
                        if (!_boxAdd) selShapes.Clear();
                        foreach (var sid in CritterOps.ShapesInRect(M, p => ToScreen(sv, p), r)) if (!selShapes.Contains(sid)) selShapes.Add(sid);
                        selEye = -1; selSplinePoint = -1; selMouth = -1;
                    }
                    Repaint(); sv.Repaint();
                    break;
            }
        }

        void ShapeTransformHandles(ShapeNode s)
        {
            var rot = Quaternion.Euler(s.rotation);
            EditorGUI.BeginChangeCheck();
            Vector3 pos = s.position; Quaternion r = rot; Vector3 scl = s.scale;
            var handleRot = Tools.pivotRotation == PivotRotation.Local ? rot : Quaternion.identity;
            switch (Tools.current)
            {
                case Tool.Rotate: r = Handles.RotationHandle(rot, s.position); break;
                case Tool.Scale: scl = Handles.ScaleHandle(s.scale, s.position, rot, HandleUtility.GetHandleSize(s.position)); break;
                case Tool.Transform: Handles.TransformHandle(ref pos, ref r, ref scl); break;
                default: pos = Handles.PositionHandle(s.position, handleRot); break;
            }
            if (EditorGUI.EndChangeCheck())
            {
                RecordUndo("Transform shape");
                var delta = pos - s.position;
                s.position = pos; s.scale = scl;
                if (Quaternion.Angle(r, rot) > 1e-3f) s.rotation = r.eulerAngles;
                foreach (var other in selShapes.Select(M.FindShape).Where(o => o != null && o != s)) { other.position += delta; SyncMirror(other); }
                SyncMirror(s);
                Changed(true);
            }
        }

        void SplineHandles(ShapeNode s)
        {
            var xf = s.GetXform();
            var mtx = Matrix4x4.TRS(s.position, Quaternion.Euler(s.rotation), s.scale);
            for (int i = 0; i < s.splinePoints.Count; i++)
            {
                var wp = mtx.MultiplyPoint3x4(s.splinePoints[i].position);
                float size = HandleUtility.GetHandleSize(wp) * 0.08f;
                Handles.color = i == selSplinePoint ? Color.white : CritterStyles.Clay;
                if (Handles.Button(wp, Quaternion.identity, size, size * 1.3f, Handles.SphereHandleCap)) { selSplinePoint = i; Repaint(); }
                if (i > 0) Handles.DrawLine(mtx.MultiplyPoint3x4(s.splinePoints[i - 1].position), wp);
            }
            if (selSplinePoint >= 0 && selSplinePoint < s.splinePoints.Count)
            {
                var p = s.splinePoints[selSplinePoint];
                var wp = mtx.MultiplyPoint3x4(p.position);
                EditorGUI.BeginChangeCheck();
                var np = Handles.PositionHandle(wp, Quaternion.Euler(s.rotation));
                Handles.color = CritterStyles.Clay;
                float worldR = p.radius * Mathf.Min(s.scale.x, Mathf.Min(s.scale.y, s.scale.z));
                float nr = Handles.RadiusHandle(Quaternion.Euler(s.rotation), wp, worldR, true);
                if (EditorGUI.EndChangeCheck())
                {
                    RecordUndo("Edit spline point");
                    p.position = mtx.inverse.MultiplyPoint3x4(np);
                    float minS = Mathf.Max(1e-4f, Mathf.Min(s.scale.x, Mathf.Min(s.scale.y, s.scale.z)));
                    p.radius = Mathf.Max(0.001f, nr / minS);
                    SyncMirror(s);
                    Changed(true);
                }
                if (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Escape) { selSplinePoint = -1; Event.current.Use(); Repaint(); }
            }
        }

        void EyeHandles(EyeNode eye)
        {
            var rot = Quaternion.Euler(eye.rotation);
            Handles.color = CritterStyles.Clay;
            Handles.ArrowHandleCap(0, eye.position, rot, eye.size * 1.5f, EventType.Repaint);
            EditorGUI.BeginChangeCheck();
            Vector3 pos = eye.position; Quaternion r = rot;
            if (Tools.current == Tool.Rotate) r = Handles.RotationHandle(rot, eye.position);
            else if (Tools.current == Tool.Scale)
            {
                float s = Handles.ScaleSlider(eye.size, eye.position, rot * Vector3.up, rot, HandleUtility.GetHandleSize(eye.position), 0f);
                if (!Mathf.Approximately(s, eye.size)) { RecordUndo("Eye size"); eye.size = Mathf.Max(0.01f, s); SyncMirror(eye); Changed(true); }
            }
            else pos = Handles.PositionHandle(eye.position, Tools.pivotRotation == PivotRotation.Local ? rot : Quaternion.identity);
            if (EditorGUI.EndChangeCheck())
            {
                RecordUndo("Move eye");
                eye.position = pos;
                if (Quaternion.Angle(r, rot) > 1e-3f) eye.rotation = r.eulerAngles;
                SyncMirror(eye);
                Changed(true);
            }
        }

        void MouthHandles(MouthNode mo)
        {
            var rot = Quaternion.Euler(mo.rotation);
            Handles.color = CritterStyles.Clay;
            Handles.DrawLine(mo.position - rot * Vector3.right * mo.size * 0.5f, mo.position + rot * Vector3.right * mo.size * 0.5f);
            EditorGUI.BeginChangeCheck();
            Vector3 pos = mo.position; Quaternion r = rot;
            if (Tools.current == Tool.Rotate) r = Handles.RotationHandle(rot, mo.position);
            else if (Tools.current == Tool.Scale)
            {
                float s = Handles.ScaleSlider(mo.size, mo.position, rot * Vector3.right, rot, HandleUtility.GetHandleSize(mo.position), 0f);
                if (!Mathf.Approximately(s, mo.size)) { RecordUndo("Mouth size"); mo.size = Mathf.Max(0.01f, s); Changed(true); }
            }
            else pos = Handles.PositionHandle(mo.position, Tools.pivotRotation == PivotRotation.Local ? rot : Quaternion.identity);
            if (EditorGUI.EndChangeCheck())
            {
                RecordUndo("Move mouth");
                mo.position = pos;
                if (Quaternion.Angle(r, rot) > 1e-3f) mo.rotation = r.eulerAngles;
                Changed(true);
            }
        }

        void DrawMouthInspector(MouthNode m)
        {
            Header("Mouth: " + m.name);
            CritterStyles.Note("The mouth at rest. Talking, screaming and grinning are posed in the Animate tab.");
            EditorGUI.BeginChangeCheck();
            string name = EditorGUILayout.TextField("Name", m.name);
            var pos = EditorGUILayout.Vector3Field("Position", m.position);
            var rot = EditorGUILayout.Vector3Field("Rotation", m.rotation);
            float size = EditorGUILayout.Slider("Width", m.size, 0.02f, 2f);
            var style = (MouthStyle)EditorGUILayout.EnumPopup("Style", m.style);
            float open = EditorGUILayout.Slider("Open", m.open, 0f, 1f);
            float wide = EditorGUILayout.Slider("Wide", m.wide, -1f, 1f);
            float smile = EditorGUILayout.Slider("Smile", m.smile, -1f, 1f);
            float round = EditorGUILayout.Slider("Round (oo)", m.round, 0f, 1f);
            float lip = EditorGUILayout.Slider("Lip thickness", m.lipThickness, 0.01f, 0.4f);
            bool teeth = EditorGUILayout.Toggle("Teeth", m.teeth);
            bool tongue = EditorGUILayout.Toggle("Tongue", m.tongue);
            var lipC = EditorGUILayout.ColorField("Lips", m.lipColor);
            var insC = EditorGUILayout.ColorField("Inside", m.insideColor);
            var teeC = EditorGUILayout.ColorField("Teeth colour", m.teethColor);
            var tonC = EditorGUILayout.ColorField("Tongue colour", m.tongueColor);
            int bone = BonePopup("Rides on bone", m.boneId, "Nearest bone");
            if (EditorGUI.EndChangeCheck())
            {
                RecordUndo("Edit mouth");
                bool styleChanged = style != m.style;
                m.name = name; m.position = pos; m.rotation = rot; m.size = size; m.style = style;
                m.open = open; m.wide = wide; m.smile = smile; m.round = round; m.lipThickness = lip; m.teeth = teeth; m.tongue = tongue;
                m.lipColor = lipC; m.insideColor = insC; m.teethColor = teeC; m.tongueColor = tonC; m.boneId = bone;
                if (styleChanged) MouthMesher.ApplyStyleDefaults(m);
                Changed(GUIUtility.hotControl != 0);
            }
        }

        static void DrawShapeWire(ShapeNode s, Color c)
        {
            if (Event.current.type != EventType.Repaint) return;
            var old = Handles.matrix;
            Handles.color = c;
            Handles.matrix = Matrix4x4.TRS(s.position, Quaternion.Euler(s.rotation), s.scale);
            if (s.type == ShapeType.Spline)
            {
                for (int i = 0; i < s.splinePoints.Count; i++)
                {
                    var p = s.splinePoints[i];
                    Handles.DrawWireDisc(p.position, Vector3.up, p.radius);
                    Handles.DrawWireDisc(p.position, Vector3.right, p.radius);
                    if (i > 0) Handles.DrawLine(s.splinePoints[i - 1].position, p.position);
                }
            }
            else if (s.type == ShapeType.Sphere || s.type == ShapeType.Egg)
            {
                Handles.DrawWireDisc(Vector3.zero, Vector3.up, 0.5f);
                Handles.DrawWireDisc(Vector3.zero, Vector3.right, 0.5f);
                Handles.DrawWireDisc(Vector3.zero, Vector3.forward, 0.5f);
            }
            else Handles.DrawWireCube(Vector3.zero, Vector3.one);
            Handles.matrix = old;
        }
    }
}
