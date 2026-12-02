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
        bool _showBasic = true, _showAdvanced = true, _showEyes = true, _showPrefabs = true, _showImport;
        UnityEngine.Object _importSource;
        int _importResolution = 48;
        List<CritterPartPrefab> _prefabs;
        string _newPrefabName = "My Part";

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

            if (_placing != null)
                CritterStyles.Attention($"Click the creature in the Scene view to place the {_placingLabel.ToLowerInvariant()}. Empty space puts it at the default spot; Esc cancels.");

            DrawLibrary();
            DrawPartsList();
            if (SelectedShape != null) DrawShapeInspector(SelectedShape);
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
            _placing = action; _placingLabel = label;
            SceneView.lastActiveSceneView?.Focus();
            SceneView.RepaintAll();
        }

        Vector3 DefaultSpawnPoint()
        {
            var s = SelectedShape;
            if (s != null) return s.position + new Vector3(0, 0.1f, 0);
            var b = _preview?.Current?.mesh?.ComputeBounds();
            return b.HasValue && b.Value.size != Vector3.zero ? b.Value.center + new Vector3(0, b.Value.extents.y, 0) : new Vector3(0, 0.5f, 0);
        }

        bool PlaceShape(ShapeLibrary.Entry entry, MeshHit? hit)
        {
            RecordUndo("Add " + entry.name);
            var s = entry.create(M);
            if (hit.HasValue)
            {
                var h = hit.Value;
                s.position = h.point;
                // Orient so the shape's local up follows the surface normal (splines grow outwards).
                var rot = Quaternion.FromToRotation(s.type == ShapeType.Spline ? DominantDirection(s) : Vector3.up, h.normal);
                s.rotation = rot.eulerAngles;
                var parent = M.FindShape(h.partId);
                if (parent != null && s.color == new ShapeNode().color) s.color = parent.color;
                if (parent != null) s.boneId = parent.boneId;
            }
            else s.position = DefaultSpawnPoint();
            M.shapes.Add(s);
            if (symmetry && Mathf.Abs(s.position.x) > 0.02f)
            {
                if (!s.name.EndsWith(".L") && !s.name.EndsWith(".R")) s.name += s.position.x > 0 ? ".L" : ".R";
                var m = SampleCritters.MirrorCopy(M, s);
                m.name = s.name.EndsWith(".L") ? s.name.Substring(0, s.name.Length - 2) + ".R" : s.name.Substring(0, s.name.Length - 2) + ".L";
                MirrorBoneAssignment(s, m);
            }
            SelectShape(s.id, false);
            Changed();
            return true;
        }

        void MirrorBoneAssignment(ShapeNode s, ShapeNode m)
        {
            var b = M.FindBone(s.boneId);
            if (b != null && b.mirrorPartnerId >= 0) m.boneId = b.mirrorPartnerId;
        }

        static Vector3 DominantDirection(ShapeNode s)
        {
            if (s.splinePoints.Count < 2) return Vector3.up;
            var d = s.splinePoints[s.splinePoints.Count - 1].position - s.splinePoints[0].position;
            return d.sqrMagnitude > 1e-8f ? d.normalized : Vector3.up;
        }

        bool PlaceEye(EyeStyle style, MeshHit? hit)
        {
            RecordUndo("Add eye");
            var e = new EyeNode { id = M.NewId(), name = "Eye", style = style };
            if (style == EyeStyle.Bug) { e.irisColor = new Color(0.4f, 0.1f, 0.1f); e.pupilColor = new Color(0.05f, 0.02f, 0.02f); e.hasLid = false; }
            if (style == EyeStyle.Cartoon) e.hasLid = false;
            if (style == EyeStyle.Goat || style == EyeStyle.Slit) e.irisColor = new Color(0.85f, 0.65f, 0.1f);
            if (hit.HasValue)
            {
                var h = hit.Value;
                e.position = h.point - h.normal * e.size * 0.2f;
                e.rotation = Quaternion.LookRotation(h.normal, Vector3.up).eulerAngles;
                var parent = M.FindShape(h.partId);
                if (parent != null) { e.lidColor = parent.color; e.boneId = parent.boneId; }
            }
            else e.position = DefaultSpawnPoint();
            M.eyes.Add(e);
            if (symmetry && Mathf.Abs(e.position.x) > 0.01f)
            {
                e.name = e.position.x > 0 ? "Eye.L" : "Eye.R";
                var m = e.Clone();
                m.id = M.NewId(); m.name = e.position.x > 0 ? "Eye.R" : "Eye.L";
                m.position = MirrorX(e.position); m.rotation = MirrorEuler(e.rotation);
                m.mirrorPartnerId = e.id; e.mirrorPartnerId = m.id;
                var b = M.FindBone(e.boneId);
                if (b != null && b.mirrorPartnerId >= 0) m.boneId = b.mirrorPartnerId;
                M.eyes.Add(m);
            }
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
                using (new EditorGUI.DisabledScope(selShapes.Count == 0 && selEye < 0))
                    if (GUILayout.Button("save selection as prefab", GUILayout.Width(170))) SaveSelectionAsPrefab();
            }
            CritterStyles.Note("Ctrl/Cmd-click parts to select several, then save them as a reusable part.");
        }

        void SaveSelectionAsPrefab()
        {
            var path = EditorUtility.SaveFilePanelInProject("Save part prefab", _newPrefabName, "asset", "Save the selected parts as a reusable prefab");
            if (string.IsNullOrEmpty(path)) return;
            var p = CreateInstance<CritterPartPrefab>();
            var shapes = selShapes.Select(M.FindShape).Where(s => s != null).ToList();
            var eye = SelectedEye;
            var pts = shapes.Select(s => s.position).ToList();
            if (eye != null) pts.Add(eye.position);
            var pivot = pts.Count > 0 ? pts.Aggregate(Vector3.zero, (a, b) => a + b) / pts.Count : Vector3.zero;
            var ids = new HashSet<int>(shapes.Select(s => s.id));
            foreach (var s in shapes)
            {
                var c = s.Clone();
                c.position -= pivot; c.boneId = -1;
                if (!ids.Contains(c.mirrorPartnerId)) c.mirrorPartnerId = -1;
                c.cutTargets = c.cutTargets.Where(ids.Contains).ToList();
                p.shapes.Add(c);
                if (s.type == ShapeType.ImportedMesh)
                {
                    var v = M.FindVolume(s.volumeId);
                    if (v != null && !p.volumes.Contains(v)) p.volumes.Add(v.Clone());
                }
            }
            if (eye != null) { var c = eye.Clone(); c.position -= pivot; c.boneId = -1; c.mirrorPartnerId = -1; p.eyes.Add(c); }
            AssetDatabase.CreateAsset(p, path);
            AssetDatabase.SaveAssets();
            RefreshPrefabs();
        }

        bool InsertPrefab(CritterPartPrefab p, MeshHit? hit)
        {
            RecordUndo("Insert " + p.name);
            var at = hit.HasValue ? hit.Value.point : DefaultSpawnPoint();
            var remap = new Dictionary<int, int>();
            var volRemap = new Dictionary<int, int>();
            foreach (var v in p.volumes)
            {
                var c = v.Clone(); c.id = M.NewId(); volRemap[v.id] = c.id; M.volumes.Add(c);
            }
            foreach (var s in p.shapes) remap[s.id] = M.NewId();
            selShapes.Clear();
            foreach (var s in p.shapes)
            {
                var c = s.Clone();
                c.id = remap[s.id];
                c.position += at;
                c.mirrorPartnerId = remap.TryGetValue(s.mirrorPartnerId, out int mp) ? mp : -1;
                c.cutTargets = c.cutTargets.Where(remap.ContainsKey).Select(t => remap[t]).ToList();
                if (c.type == ShapeType.ImportedMesh && volRemap.TryGetValue(c.volumeId, out int nv)) c.volumeId = nv;
                if (hit.HasValue) { var parent = M.FindShape(hit.Value.partId); if (parent != null) c.boneId = parent.boneId; }
                M.shapes.Add(c);
                selShapes.Add(c.id);
            }
            foreach (var e in p.eyes)
            {
                var c = e.Clone(); c.id = M.NewId(); c.position += at; M.eyes.Add(c);
            }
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

            using (new EditorGUILayout.HorizontalScope())
            {
                bool any = SelectedShape != null || SelectedEye != null;
                using (new EditorGUI.DisabledScope(!any))
                {
                    if (GUILayout.Button("duplicate")) DuplicateSelection();
                    if (GUILayout.Button("mirror copy")) MirrorSelection();
                    if (GUILayout.Button("delete")) DeleteSelection();
                }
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
            var s = SelectedShape; int i = M.shapes.IndexOf(s), j = i + dir;
            if (j < 0 || j >= M.shapes.Count) return;
            RecordUndo("Reorder");
            M.shapes[i] = M.shapes[j]; M.shapes[j] = s;
            Changed();
        }

        void DuplicateSelection()
        {
            RecordUndo("Duplicate");
            if (SelectedEye != null)
            {
                var c = SelectedEye.Clone(); c.id = M.NewId(); c.mirrorPartnerId = -1; c.position += new Vector3(0, 0.05f, 0);
                M.eyes.Add(c); SelectEye(c.id);
            }
            else
            {
                var newSel = new List<int>();
                foreach (var s in selShapes.Select(M.FindShape).Where(x => x != null).ToList())
                {
                    var c = s.Clone(); c.id = M.NewId(); c.mirrorPartnerId = -1; c.name = s.name + " copy"; c.position += new Vector3(0, 0.05f, 0);
                    M.shapes.Add(c); newSel.Add(c.id);
                }
                selShapes = newSel;
            }
            Changed();
        }

        void MirrorSelection()
        {
            RecordUndo("Mirror copy");
            if (SelectedEye != null)
            {
                var e = SelectedEye;
                if (e.mirrorPartnerId >= 0 && M.FindEye(e.mirrorPartnerId) != null) return;
                var c = e.Clone(); c.id = M.NewId(); c.position = MirrorX(e.position); c.rotation = MirrorEuler(e.rotation);
                c.name = e.name.EndsWith(".L") ? e.name.Replace(".L", ".R") : e.name + ".R";
                c.mirrorPartnerId = e.id; e.mirrorPartnerId = c.id;
                M.eyes.Add(c);
            }
            else
                foreach (var s in selShapes.Select(M.FindShape).Where(x => x != null && (x.mirrorPartnerId < 0 || M.FindShape(x.mirrorPartnerId) == null)).ToList())
                {
                    var m = SampleCritters.MirrorCopy(M, s);
                    MirrorBoneAssignment(s, m);
                }
            Changed();
        }

        void DeleteSelection()
        {
            RecordUndo("Delete");
            if (SelectedEye != null)
            {
                var e = SelectedEye;
                M.eyes.Remove(e);
                var partner = M.FindEye(e.mirrorPartnerId); if (partner != null) partner.mirrorPartnerId = -1;
                selEye = -1;
            }
            foreach (var id in selShapes.ToList())
            {
                var s = M.FindShape(id);
                if (s == null) continue;
                M.shapes.Remove(s);
                var partner = M.FindShape(s.mirrorPartnerId); if (partner != null) partner.mirrorPartnerId = -1;
                foreach (var o in M.shapes) o.cutTargets.Remove(id);
                M.paint.dabs.RemoveAll(d => d.anchorPartId == id || d.filterPartId == id);
                if (s.type == ShapeType.ImportedMesh && !M.shapes.Any(o => o.volumeId == s.volumeId)) M.volumes.RemoveAll(v => v.id == s.volumeId);
            }
            selShapes.Clear();
            Changed();
        }

        // ------------------------------------------------------------------ inspectors

        void DrawShapeInspector(ShapeNode s)
        {
            Header(selShapes.Count > 1 ? $"Shape: {s.name} (+{selShapes.Count - 1} more selected)" : "Shape: " + s.name);
            EditorGUI.BeginChangeCheck();
            string name = EditorGUILayout.TextField("Name", s.name);
            var pos = EditorGUILayout.Vector3Field("Position", s.position);
            var rot = EditorGUILayout.Vector3Field("Rotation", s.rotation);
            var scl = EditorGUILayout.Vector3Field("Size", s.scale);
            float uni = EditorGUILayout.Slider("Uniform size", s.scale.x, 0.01f, 3f);
            if (!Mathf.Approximately(uni, s.scale.x) && s.scale.x > 1e-4f) scl = s.scale * (uni / s.scale.x);

            float round = s.roundness, thick = s.thickness, taper = s.taper, angle = s.angle; int count = s.count;
            if (ShapeLibrary.UsesRoundness(s.type)) round = EditorGUILayout.Slider("Roundness", s.roundness, 0f, 0.5f);
            if (ShapeLibrary.UsesThickness(s.type)) thick = EditorGUILayout.Slider("Thickness", s.thickness, 0.01f, 0.49f);
            if (ShapeLibrary.UsesTaper(s.type)) taper = EditorGUILayout.Slider("Taper", s.taper, 0f, 1f);
            if (ShapeLibrary.UsesAngle(s.type)) angle = EditorGUILayout.Slider("Angle", s.angle, 1f, s.type == ShapeType.Bean ? 180f : 360f);
            if (ShapeLibrary.UsesCount(s.type)) count = EditorGUILayout.IntSlider("Points", s.count, 3, 12);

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
                s.name = name; s.position = pos; s.rotation = rot; s.scale = scl;
                s.roundness = round; s.thickness = thick; s.taper = taper; s.angle = angle; s.count = count;
                s.blend = blend; s.blendRadius = k; s.color = col; s.boneId = bone;
                foreach (var other in selShapes.Select(M.FindShape).Where(o => o != null && o != s)) { other.position += delta; SyncMirror(other); }
                SyncMirror(s);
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
            var lidCol = e.lidColor; float open = e.lidOpenAngle;
            if (lid)
            {
                lidCol = EditorGUILayout.ColorField("Lid colour", e.lidColor);
                open = EditorGUILayout.Slider("Lid openness", e.lidOpenAngle, 0f, 90f);
            }
            int bone = BonePopup("Attached to bone", e.boneId, "Nearest bone");
            if (EditorGUI.EndChangeCheck())
            {
                RecordUndo("Edit eye");
                e.name = name; e.position = pos; e.rotation = rot; e.size = size; e.style = style; e.scleraColor = sclera; e.irisColor = iris; e.pupilColor = pupil;
                e.irisSize = irisSize; e.pupilSize = pupilSize; e.hasLid = lid; e.lidColor = lidCol; e.lidOpenAngle = open; e.boneId = bone;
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

            // Click to select a part
            if (e.type == EventType.Layout) HandleUtility.AddDefaultControl(id);
            if (e.type == EventType.MouseDown && e.button == 0 && !e.alt && HandleUtility.nearestControl == id)
            {
                if (RaycastCreature(e.mousePosition, out var hit))
                {
                    if (hit.partId >= CritterModel.EyePartOffset) SelectEye(hit.partId - CritterModel.EyePartOffset);
                    else SelectShape(hit.partId, e.control || e.command || e.shift);
                }
                else if (!(e.control || e.command || e.shift)) { selShapes.Clear(); selEye = -1; selSplinePoint = -1; Repaint(); }
                e.Use();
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
