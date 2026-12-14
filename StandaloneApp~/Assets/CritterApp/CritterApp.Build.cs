using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace CritterCrafter.App
{
    public partial class CritterApp
    {
        Func<MeshHit?, bool> _placing;
        string _placingLabel;
        bool _showBasic = true, _showAdvanced, _showEyes = true, _showParts, _showImport, _showDraw, _showMouths = true, _showDetail;
        bool _reuseSize = true;
        // per shape tile: the shape placed from it last (its id, and a copy in case it is gone)
        readonly Dictionary<string, int> _lastPlaced = new Dictionary<string, int>();
        readonly Dictionary<string, ShapeNode> _lastSize = new Dictionary<string, ShapeNode>();
        string _partsName = "My parts";
        int _importResolution = 48;
        string _importPath = "";
        List<string> _partFiles, _importFiles;

        // ------------------------------------------------------------------ panel

        void DrawBuild()
        {
            Ui.Section("add parts");
            if (M.shapes.Count == 0 && M.eyes.Count == 0)
            {
                Ui.Note(Ui.Touch ? "An empty canvas. Pick a shape below and tap the view to put down the first part." : "An empty canvas. Pick a shape below and click in the view to put down the first part.");
                if (Ui.Btn("or open the sample creature")) ConfirmDiscard(() => NewCritter(true));
            }
            if (Ui.Touch) Ui.Note(_placing != null ? $"Tap the creature to place: {_placingLabel.ToLowerInvariant()}. Tap the tile again or the cross over the view to stop."
                                     : "Pick a shape, then tap the creature where it should go. Tapping empty space puts it on top. Drag to turn the view, two fingers to move and zoom.");
            else Ui.Note(_placing != null ? $"Click the creature to place: {_placingLabel.ToLowerInvariant()}. Click the tile again or press esc to stop."
                                     : "Pick a shape, then click on the creature where it should go. Clicking empty space puts it on top. Shift-click keeps placing.");
            symmetry = Ui.Toggle("symmetry (mirror across the middle)", symmetry);
            _reuseSize = Ui.Toggle("new shapes take the size of the last one", _reuseSize);

            if (Fold(ref _showBasic, "basic shapes")) EntryGrid(ShapeLibrary.Entries.Where(x => x.category == "Basic").ToList());
            if (Fold(ref _showAdvanced, "advanced shapes")) EntryGrid(ShapeLibrary.Entries.Where(x => x.category != "Basic").ToList());
            if (Fold(ref _showDraw, "draw a shape")) DrawDrawTools();
            if (Fold(ref _showEyes, "eyes"))
            {
                var styles = (EyeStyle[])Enum.GetValues(typeof(EyeStyle));
                Ui.Grid(styles.Length, 66, 78, ContentWidth, (r, i) =>
                {
                    var st = styles[i];
                    string label = st + " eye";
                    if (Ui.TileButton(r, Icons.ForEye(st), st.ToString(), _placingLabel == label && _placing != null))
                        TogglePlacing(label, hit => PlaceEye(st, hit));
                });
            }
            if (Fold(ref _showMouths, "mouths"))
            {
                var mstyles = (MouthStyle[])Enum.GetValues(typeof(MouthStyle));
                Ui.Grid(mstyles.Length, 66, 78, ContentWidth, (r, i) =>
                {
                    var st = mstyles[i];
                    string label = st + " mouth";
                    if (Ui.TileButton(r, Icons.ForMouth(st), st.ToString(), _placingLabel == label && _placing != null))
                        TogglePlacing(label, hit => PlaceMouth(st, hit));
                });
            }
            if (Fold(ref _showParts, "saved parts")) DrawPartSets();
            if (Fold(ref _showImport, "import a mesh (.obj)")) DrawImport();
            if (M.N64 && !_showDetail) N64Summary();
            if (Fold(ref _showDetail, "mesh detail and Pyrite64 (N64)")) DrawMeshDetail();

            DrawPartsList();
            if (SelectedMouth != null) DrawMouthInspector(SelectedMouth);
            else if (SelectedEye != null) DrawEyeInspector(SelectedEye);
            else if (SelectedShape != null) DrawShapeInspector(SelectedShape);
        }

        static bool Fold(ref bool open, string label)
        {
            GUILayout.Space(4);
            var r = GUILayoutUtility.GetRect(10, Ui.RowH, GUILayout.ExpandWidth(true));
            if (Ui.Touch)
            {
                Ui.Icon(new Rect(r.x, r.y, 30, r.height), open ? UiIcon.ChevronDown : UiIcon.ChevronRight, Ui.Muted, 18f);
                GUI.Label(new Rect(r.x + 32, r.y, r.width - 32, r.height), label, Ui.RowLabel);
                Ui.Rect(new Rect(r.x, r.yMax - 1, r.width, 1), Ui.Rule);
            }
            else GUI.Label(r, (open ? "–  " : "+  ") + label, Ui.RowLabel);
            if (Ui.Clicked(r)) open = !open;
            return open;
        }

        void EntryGrid(List<ShapeLibrary.Entry> entries)
        {
            Ui.Grid(entries.Count, 66, 78, ContentWidth, (r, i) =>
            {
                var entry = entries[i];
                if (Ui.TileButton(r, Icons.For(entry), entry.name, _placing != null && _placingLabel == entry.name))
                    TogglePlacing(entry.name, hit => PlaceShape(entry, hit));
            });
        }

        void TogglePlacing(string label, Func<MeshHit?, bool> action)
        {
            if (_placing != null && _placingLabel == label) { _placing = null; return; }
            _placing = action; _placingLabel = label; _airDraw = false;
        }

        Vector3 DefaultSpawnPoint() => CritterOps.DefaultSpawnPoint(SelectedShape, _preview.Current?.mesh);

        bool PlaceShape(ShapeLibrary.Entry entry, MeshHit? hit)
        {
            Record("add " + entry.name);
            ShapeNode sizeFrom = null;
            if (_reuseSize)
            {
                // the last one from this tile as it is now (so resizing it counts), or as it was placed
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

        bool PlaceEye(EyeStyle style, MeshHit? hit)
        {
            Record("add eye");
            var e = CritterOps.PlaceEye(M, style, hit, DefaultSpawnPoint(), symmetry);
            SelectEye(e.id);
            Changed();
            return true;
        }

        /// <summary>Starts placing copies of the selected parts (or eye): each click on the creature drops one there.</summary>
        void StartPlacingCopy()
        {
            var eye = SelectedEye;
            if (eye != null)
            {
                int eyeId = eye.id;
                TogglePlacing("copy of " + eye.name, hit => PlaceEyeCopy(eyeId, hit));
                return;
            }
            if (selShapes.Count == 0) { Toast(Ui.Touch ? "select the part to copy first (tap it, or box-select several)" : "select the part to copy first (click it, or box-select several)", true); return; }
            var ids = selShapes.ToList();
            var first = M.FindShape(ids[0]);
            TogglePlacing(ids.Count == 1 ? "copy of " + first.name : $"copy of {first.name} + {ids.Count - 1}", hit => PlaceCopy(ids, hit));
        }

        bool PlaceCopy(List<int> ids, MeshHit? hit)
        {
            if (ids.All(id => M.FindShape(id) == null)) { Toast("the part to copy is gone", true); _placing = null; return true; }
            Record("place copy");
            var added = CritterOps.PlaceCopies(M, ids, hit, DefaultSpawnPoint(), symmetry);
            selShapes = added; selEye = -1; selSpline = -1; selMouth = -1;
            Changed();
            return true;
        }

        bool PlaceEyeCopy(int eyeId, MeshHit? hit)
        {
            var src = M.FindEye(eyeId);
            if (src == null) { Toast("the eye to copy is gone", true); _placing = null; return true; }
            Record("place copy");
            SelectEye(CritterOps.PlaceEyeCopy(M, src, hit, DefaultSpawnPoint(), symmetry).id);
            Changed();
            return true;
        }

        static readonly string[] N64TextureNames = { "32", "64", "128", "256" };

        void DrawMeshDetail()
        {
            Ui.Note("Smoothness is how finely the surface is traced. Fewer triangles then thins the mesh where it is flattest, " +
                    "for game-ready models. A single part can get less detail of its own: select it and use its detail slider.");
            GUI.changed = false;
            int res = Ui.IntSlider("smoothness", (int)M.quality, 32, 200);
            float fewer = Ui.Slider("fewer triangles %", M.simplify * 100f, 0f, 95f);
            if (GUI.changed)
            {
                Record("mesh detail");
                M.quality = (MeshQuality)res;
                M.simplify = Mathf.Clamp(fewer, 0f, 95f) / 100f;
                Changed(Dragging);
            }
            var mesh = _preview.Current?.mesh;
            if (mesh != null) GUILayout.Label($"{mesh.TriangleCount:N0} triangles, {mesh.VertexCount:N0} vertices" +
                                              (_preview.Busy ? "  (building...)" : ""), Ui.MutedLabel);

            GUILayout.Space(6);
            if (M.n64 == null) M.n64 = new N64Settings();
            var n = M.n64;
            bool on = Ui.Toggle("Pyrite64 (N64) mode", n.enabled);
            if (on != n.enabled) { Record("pyrite64 mode"); n.enabled = on; Changed(); }
            if (!n.enabled)
            {
                Ui.Note("Keeps the creature inside what the Pyrite64 engine can draw on an N64: a triangle budget, one bone per vertex, " +
                        "a small texture, simple eyes and mouths, no ink outline. You see it the way it will export.");
                return;
            }
            GUI.changed = false;
            int budget = Ui.IntSlider("triangle budget", n.triangleBudget, 150, 5000);
            int ti = Mathf.Max(0, Array.IndexOf(N64Spec.TextureSizes, n.textureSize));
            int tex = N64Spec.TextureSizes[Ui.LabeledChoice("texture", ti, N64TextureNames)];
            bool vcol = Ui.Toggle("paint in vertex colours too", n.vertexColors);
            float height = Ui.Slider("height (engine units)", n.height, 5f, 2000f);
            if (GUI.changed)
            {
                Record("pyrite64 settings");
                n.triangleBudget = budget; n.textureSize = tex; n.vertexColors = vcol; n.height = Mathf.Max(1f, height);
                Changed(Dragging);
            }
            N64Checks();
            Ui.Note("Pyrite64 imports glTF from Blender with fast64 materials: export the .glb, open it in Blender, " +
                    "give its material a fast64 setup (the texture and vertex colours are already in it), and export it for Pyrite64.");
        }

        void N64Summary()
        {
            var b = _preview.Current;
            if (b == null || b.mesh == null) return;
            int tris = b.mesh.TriangleCount;
            Ui.Note($"Pyrite64 (N64) mode: {tris:N0} of {M.n64.triangleBudget:N0} triangles, texture {b.textureSize} px. Settings under mesh detail.");
        }

        void N64Checks()
        {
            var b = _preview.Current;
            if (b == null || _preview.Busy) { GUILayout.Label("checking...", Ui.MutedLabel); return; }
            foreach (var c in b.N64Report())
                GUILayout.Label((c.ok ? "✓  " : "✗  ") + c.text, c.ok ? Ui.MutedLabel : Ui.Label);
        }

        void SelectShape(int id, bool additive)
        {
            if (!additive) selShapes.Clear();
            if (additive && selShapes.Contains(id)) selShapes.Remove(id);
            else if (id >= 0) selShapes.Add(id);
            selEye = -1; selSpline = -1; selMouth = -1;
        }

        void SelectEye(int id) { selShapes.Clear(); selEye = id; selSpline = -1; selMouth = -1; }
        void SelectMouth(int id) { selShapes.Clear(); selEye = -1; selSpline = -1; selMouth = id; }

        bool PlaceMouth(MouthStyle style, MeshHit? hit)
        {
            Record("add mouth");
            var mo = CritterOps.PlaceMouth(M, style, hit, DefaultSpawnPoint());
            SelectMouth(mo.id);
            Changed();
            return true;
        }

        // ------------------------------------------------------------------ part sets and import

        void DrawPartSets()
        {
            Ui.Note("Parts you save here can be dropped onto any creature, like a prefab.");
            if (_partFiles == null) _partFiles = Files.List(Files.Parts, CritterFile.PartsExtension);
            foreach (var f in _partFiles)
            {
                var r = Ui.RowRect(_placingLabel == f && _placing != null);
                GUI.Label(new Rect(r.x + 8, r.y, r.width - 60, r.height), Path.GetFileNameWithoutExtension(f), Ui.RowLabel);
                if (Ui.Clicked(r))
                {
                    try
                    {
                        var set = CritterFile.PartsFromJson(File.ReadAllText(f));
                        string label = f;
                        TogglePlacing(label, hit => InsertParts(set, hit));
                    }
                    catch (Exception ex) { Toast(ex.Message, true); }
                }
            }
            if (_partFiles.Count == 0) Ui.Note("No saved parts yet.");
            GUILayout.BeginHorizontal();
            _partsName = GUILayout.TextField(_partsName, Ui.Field, GUILayout.ExpandWidth(true));
            GUI.enabled &= selShapes.Count > 0 || SelectedEye != null;
            if (Ui.Btn("save selection")) SaveParts();
            GUI.enabled = _dialog == null;
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (Ui.Btn("refresh")) _partFiles = null;
            if (Ui.Btn("show folder")) Files.Reveal(Files.Parts);
            GUILayout.EndHorizontal();
        }

        void SaveParts()
        {
            var set = new CritterFile.PartSet { name = _partsName };
            CritterOps.ExtractParts(M, selShapes, SelectedEye, set.shapes, set.eyes, set.volumes);
            try
            {
                var path = Files.InFolder(Files.Parts, _partsName, CritterFile.PartsExtension);
                File.WriteAllText(path, CritterFile.PartsToJson(set));
                _partFiles = null;
                Toast("saved parts " + Path.GetFileName(path));
            }
            catch (Exception ex) { Toast("could not save parts: " + ex.Message, true); }
        }

        bool InsertParts(CritterFile.PartSet set, MeshHit? hit)
        {
            Record("insert " + set.name);
            var at = hit.HasValue ? hit.Value.point : DefaultSpawnPoint();
            int bone = hit.HasValue ? M.FindShape(hit.Value.partId)?.boneId ?? -1 : -1;
            selShapes = CritterOps.InsertParts(M, set.shapes, set.eyes, set.volumes, at, bone);
            selEye = -1;
            Changed();
            return true;
        }

        void DrawImport()
        {
            Ui.Note("Turns a mesh into a shape that blends, cuts and sculpts like the rest. Closed, watertight meshes work best. " +
                    "Put .obj files in the import folder, or paste a full path. Imported meshes keep their own licence.");
            if (_importFiles == null) _importFiles = Files.List(Files.Import, ".obj");
            foreach (var f in _importFiles)
            {
                var r = Ui.RowRect(_importPath == f);
                GUI.Label(new Rect(r.x + 8, r.y, r.width - 16, r.height), Path.GetFileName(f), Ui.RowLabel);
                if (Ui.Clicked(r)) _importPath = f;
            }
            _importPath = Ui.Text("file", _importPath);
            _importResolution = Ui.IntSlider("voxels", _importResolution, 16, 96);
            GUILayout.BeginHorizontal();
            if (Ui.PrimaryBtn("import")) ImportObj(_importPath);
            if (Ui.Btn("refresh")) _importFiles = null;
            if (Ui.Btn("show folder")) Files.Reveal(Files.Import);
            GUILayout.EndHorizontal();
        }

        void ImportObj(string path)
        {
            try
            {
                path = path.Trim().Trim('"');
                var verts = new List<Vector3>(); var tris = new List<int>();
                if (ObjReader.Read(File.ReadAllText(path), verts, tris) == 0) { Toast("no triangles found in that file", true); return; }
                string name = Path.GetFileNameWithoutExtension(path);
                var vol = MeshVolume.Build(name, verts, tris, _importResolution);
                Record("import mesh");
                vol.id = M.NewId();
                M.volumes.Add(vol);
                var s = ShapeLibrary.NewShape(M, ShapeType.ImportedMesh, name);
                s.volumeId = vol.id;
                s.position = DefaultSpawnPoint();
                M.shapes.Add(s);
                SelectShape(s.id, false);
                Changed();
            }
            catch (Exception ex) { Toast("could not import: " + ex.Message, true); }
        }

        // ------------------------------------------------------------------ parts list

        void DrawPartsList()
        {
            Ui.Section($"parts ({M.shapes.Count + M.eyes.Count + M.mouths.Count})");
            Ui.Note("Order matters: each shape blends into, or cuts, the ones above it. " + (Ui.Touch ? "The pencil renames a part." : "Double-click a part to rename it."));
            foreach (var s in M.shapes.ToList())
            {
                bool sel = selShapes.Contains(s.id);
                var r = Ui.RowRect(sel);
                var eye = VisibilityDot(r, s.visible);
                Ui.Swatch(SwatchIn(r), s.color);
                GUI.Label(NameIn(r), s.name, Ui.RowLabel);
                var tag = Ui.BlendTag(s.blend);
                var old = Ui.Tag.normal.textColor; Ui.Tag.normal.textColor = Ui.BlendTagColor(s.blend);
                GUI.Label(new Rect(r.xMax - 60, r.y, 54, r.height), tag, Ui.Tag);
                Ui.Tag.normal.textColor = old;
                if (Ui.Clicked(eye)) { Record("visibility"); s.visible = !s.visible; Changed(); }
                else if (RenameTapped(r)) OpenRename(RenameKind.Shape, s.id);
                else if (Ui.Clicked(r))
                {
                    if (Event.current.clickCount >= 2) OpenRename(RenameKind.Shape, s.id);
                    else SelectShape(s.id, Event.current.shift || Event.current.control || Event.current.command || _multiSelect);
                }
            }
            foreach (var e in M.eyes.ToList())
            {
                var r = Ui.RowRect(selEye == e.id);
                var vis = VisibilityDot(r, e.visible);
                Ui.Swatch(SwatchIn(r), e.irisColor);
                GUI.Label(NameIn(r), e.name, Ui.RowLabel);
                GUI.Label(new Rect(r.xMax - 60, r.y, 54, r.height), "eye", Ui.Tag);
                if (Ui.Clicked(vis)) { Record("visibility"); e.visible = !e.visible; Changed(); }
                else if (RenameTapped(r)) OpenRename(RenameKind.Eye, e.id);
                else if (Ui.Clicked(r)) { if (Event.current.clickCount >= 2) OpenRename(RenameKind.Eye, e.id); else SelectEye(e.id); }
            }
            foreach (var mo in M.mouths.ToList())
            {
                var r = Ui.RowRect(selMouth == mo.id);
                var vis = VisibilityDot(r, mo.visible);
                Ui.Swatch(SwatchIn(r), mo.lipColor);
                GUI.Label(NameIn(r), mo.name, Ui.RowLabel);
                GUI.Label(new Rect(r.xMax - 60, r.y, 54, r.height), "mouth", Ui.Tag);
                if (Ui.Clicked(vis)) { Record("visibility"); mo.visible = !mo.visible; Changed(); }
                else if (RenameTapped(r)) OpenRename(RenameKind.Mouth, mo.id);
                else if (Ui.Clicked(r)) { if (Event.current.clickCount >= 2) OpenRename(RenameKind.Mouth, mo.id); else SelectMouth(mo.id); }
            }
            bool any = selShapes.Count > 0 || SelectedEye != null || SelectedMouth != null;
            GUI.enabled = any;
            bool placingCopy = _placing != null && _placingLabel != null && _placingLabel.StartsWith("copy of ");
            if (Ui.Touch)
            {
                GUILayout.BeginHorizontal();
                if (Ui.IconBtn(UiIcon.Up, "move up the list")) MoveSelected(-1);
                if (Ui.IconBtn(UiIcon.Down, "move down the list")) MoveSelected(1);
                if (Ui.IconBtn(UiIcon.Copy, "duplicate")) DuplicateSelection();
                if (Ui.IconBtn(UiIcon.Mirror, "mirror copy across the middle")) MirrorSelection();
                GUI.enabled = selShapes.Count > 0 || SelectedEye != null;
                if (Ui.IconBtn(UiIcon.PlaceCopy, placingCopy ? "stop placing copies" : "place copies: tap where each goes", placingCopy))
                {
                    if (placingCopy) _placing = null; else StartPlacingCopy();
                }
                GUI.enabled = any;
                if (Ui.IconBtn(UiIcon.Delete, "delete")) DeleteSelection();
                GUILayout.EndHorizontal();
                GUI.enabled = true;
                return;
            }
            GUILayout.BeginHorizontal();
            if (Ui.Btn("up")) MoveSelected(-1);
            if (Ui.Btn("down")) MoveSelected(1);
            if (Ui.Btn("copy")) DuplicateSelection();
            if (Ui.Btn("mirror")) MirrorSelection();
            if (Ui.Btn("delete")) DeleteSelection();
            GUILayout.EndHorizontal();
            GUI.enabled = selShapes.Count > 0 || SelectedEye != null;
            if (Ui.Btn(placingCopy ? "stop placing copies" : Ui.Touch ? "place a copy: tap where it goes" : "place a copy: click where it goes  (ctrl+shift+d)"))
            {
                if (placingCopy) _placing = null; else StartPlacingCopy();
            }
            GUI.enabled = true;
        }

        /// <summary>The show/hide dot at the start of a parts row (an eye icon with a finger-sized target on touch screens).</summary>
        static Rect VisibilityDot(Rect r, bool visible)
        {
            if (!Ui.Touch)
            {
                var dot = new Rect(r.x + 6, r.y + 3, 16, r.height - 6);
                GUI.Label(dot, visible ? "●" : "○", Ui.MutedLabel);
                return dot;
            }
            var hit = new Rect(r.x, r.y, 40, r.height);
            Ui.Icon(hit, visible ? UiIcon.Eye : UiIcon.EyeOff, visible ? Ui.Ink : Ui.Muted, 20f);
            return hit;
        }

        /// <summary>The pencil at the end of a parts row on a touch screen (a mouse double-clicks the row instead).</summary>
        static bool RenameTapped(Rect row)
        {
            if (!Ui.Touch) return false;
            var pen = new Rect(row.xMax - 104, row.y, 40, row.height);
            Ui.Icon(pen, UiIcon.Pencil, Ui.Muted, 18f);
            return Ui.Clicked(pen);
        }

        static Rect SwatchIn(Rect r) => Ui.Touch ? new Rect(r.x + 42, r.center.y - 7, 14, 14) : new Rect(r.x + 24, r.y + 6, 10, 10);
        static Rect NameIn(Rect r) => Ui.Touch ? new Rect(r.x + 64, r.y, r.width - 172, r.height) : new Rect(r.x + 40, r.y, r.width - 100, r.height);

        void MoveSelected(int dir)
        {
            var s = SelectedShape;
            if (s == null) return;
            int j = M.shapes.IndexOf(s) + dir;
            if (j < 0 || j >= M.shapes.Count) return;
            Record("reorder");
            CritterOps.MoveShape(M, s, dir);
            Changed();
        }

        void DuplicateSelection()
        {
            if (selShapes.Count == 0 && SelectedEye == null) return;
            Record("duplicate");
            if (SelectedEye != null) SelectEye(CritterOps.DuplicateEye(M, SelectedEye).id);
            else selShapes = CritterOps.DuplicateShapes(M, selShapes);
            Changed();
        }

        void MirrorSelection()
        {
            Record("mirror copy");
            if (SelectedEye != null) CritterOps.MirrorEye(M, SelectedEye);
            else CritterOps.MirrorShapes(M, selShapes);
            Changed();
        }

        void DeleteSelection()
        {
            if (selShapes.Count == 0 && SelectedEye == null && SelectedMouth == null) return;
            Record("delete");
            if (SelectedMouth != null) { CritterOps.DeleteMouth(M, SelectedMouth); selMouth = -1; }
            if (SelectedEye != null) { CritterOps.DeleteEye(M, SelectedEye); selEye = -1; }
            CritterOps.DeleteShapes(M, selShapes);
            selShapes.Clear();
            Changed();
        }

        // ------------------------------------------------------------------ inspectors

        static readonly string[] BlendNames = { "clay", "hard", "cut", "keep" };

        void DrawShapeInspector(ShapeNode s)
        {
            var others = selShapes.Select(M.FindShape).Where(o => o != null && o != s).ToList();
            Ui.Section(others.Count > 0 ? $"shape: {s.name} (+{others.Count})" : "shape: " + s.name);
            if (others.Count > 0) Ui.Note("Changes go to every selected shape that has the setting.");
            GUI.changed = false;
            string name = s.name;
            if (Ui.Touch) { if (Ui.BoxButton("name", s.name)) OpenRename(RenameKind.Shape, s.id); }
            else name = Ui.Text("name", s.name);
            var oldRot = CritterMath.Wrap180(s.rotation);
            var pos = Ui.Vec3("position", s.position);
            var rot = Ui.Vec3("rotation", oldRot);
            var scl = Ui.Vec3("size", s.scale);
            float uni = Ui.Slider("even size", s.scale.x, 0.01f, 3f);
            bool uniChanged = !Mathf.Approximately(uni, s.scale.x) && s.scale.x > 1e-4f;
            float round = s.roundness, thick = s.thickness, taper = s.taper, angle = s.angle; int count = s.count;
            if (ShapeLibrary.UsesRoundness(s.type)) round = Ui.Slider("roundness", s.roundness, 0f, 0.5f);
            if (ShapeLibrary.UsesThickness(s.type)) thick = Ui.Slider(ShapeLibrary.ThicknessLabel(s.type), s.thickness, 0.01f, 0.49f);
            if (ShapeLibrary.UsesTaper(s.type)) taper = Ui.Slider("taper", s.taper, 0f, 1f);
            if (ShapeLibrary.UsesAngle(s.type)) angle = Ui.Slider(ShapeLibrary.AngleLabel(s.type), s.angle, 1f, ShapeLibrary.MaxAngle(s.type));
            if (ShapeLibrary.UsesCount(s.type)) count = Ui.IntSlider(ShapeLibrary.CountLabel(s.type), s.count, s.type == ShapeType.Bolt ? 1 : 3, 12);
            GUILayout.Space(4);
            var blend = (BlendMode)Ui.LabeledChoice("blend", (int)s.blend, BlendNames);
            float k = s.blendRadius;
            if (blend != BlendMode.HardUnion) k = Ui.Slider(blend == BlendMode.SmoothUnion ? "clay blend" : "edge softness", s.blendRadius, 0f, 0.5f);

            Ui.Section("bend and taper");
            float bend = Ui.Slider("bend", s.bend, -270f, 270f);
            float bendDir = s.bendDirection;
            if (s.bend != 0f || bend != 0f) bendDir = Ui.Slider("bend towards", CritterMath.Wrap180(s.bendDirection), -180f, 180f);
            float topW = Ui.Slider("top width (x)", 1f - s.topTaper.x, 0.03f, 3f);
            float topD = Ui.Slider("top depth (z)", 1f - s.topTaper.y, 0.03f, 3f);
            Ui.Note("Bend curls the shape along its height. Top width/depth scale the top of the shape (1 = same as the bottom, 0.5 = half).");
            if (s.HasDeform && Ui.Btn("straighten")) { bend = 0f; topW = 1f; topD = 1f; GUI.changed = true; }
            float detail = Ui.Slider("detail %", (1f - s.simplify) * 100f, 5f, 100f);

            if (GUI.changed)
            {
                Record("edit shape");
                var delta = pos - s.position;
                var old = s.Clone(); // compare against the values before this edit
                s.name = name;
                foreach (var t in others.Prepend(s))
                {
                    bool self = t == s;
                    if (self) t.position = pos; else t.position += delta;
                    var tr = CritterMath.Wrap180(t.rotation);
                    for (int i = 0; i < 3; i++) if (!Mathf.Approximately(rot[i], oldRot[i])) tr[i] = rot[i];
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
                    if (blend != old.blend) t.blend = blend;
                    if (k != old.blendRadius) t.blendRadius = k;
                    if (bend != old.bend) t.bend = bend;
                    if (bendDir != old.bendDirection) t.bendDirection = bendDir;
                    var tt = t.topTaper;
                    if (!Mathf.Approximately(topW, 1f - old.topTaper.x)) tt.x = 1f - topW;
                    if (!Mathf.Approximately(topD, 1f - old.topTaper.y)) tt.y = 1f - topD;
                    t.topTaper = tt;
                    if (!Mathf.Approximately(detail, (1f - old.simplify) * 100f)) t.simplify = 1f - Mathf.Clamp(detail, 5f, 100f) / 100f;
                }
                foreach (var t in others.Prepend(s)) Sync(t);
                Changed(Dragging);
            }
            ColorField("colour", s.color, "shape colour", c => { foreach (var t in others.Prepend(s)) { t.color = c; Sync(t); } });
            Ui.Note(blend == BlendMode.SmoothUnion ? "Clay melts into the shapes above it." :
                    blend == BlendMode.HardUnion ? "Hard keeps its own edges." :
                    blend == BlendMode.Subtract ? "A cutter: carves the shapes above it." : "Keep: only the overlap with the shapes above it stays.");
            if (s.blend == BlendMode.Subtract) DrawCutTargets(s);
            if (s.type == ShapeType.Spline) DrawSplineInspector(s);
        }

        void Sync(ShapeNode s) { if (symmetry) CritterOps.SyncMirror(M, s); }
        void Sync(EyeNode e) { if (symmetry) CritterOps.SyncMirror(M, e); }
        void Sync(BoneNode b) { if (symmetry) CritterOps.SyncMirror(M, b); }

        void DrawCutTargets(ShapeNode s)
        {
            Ui.Section("cuts");
            bool all = s.cutTargets.Count == 0;
            bool newAll = Ui.Toggle("everything above it in the list", all);
            if (newAll && !all) { Record("cut targets"); s.cutTargets.Clear(); Changed(); }
            if (!newAll && all)
            {
                Record("cut targets");
                var first = M.shapes.FirstOrDefault(o => o != s && o.IsAdditive);
                if (first != null) s.cutTargets.Add(first.id);
                Changed();
            }
            if (s.cutTargets.Count == 0) return;
            foreach (var o in M.shapes.Where(o => o != s && o.IsAdditive).ToList())
            {
                bool on = s.cutTargets.Contains(o.id);
                GUILayout.BeginHorizontal(); GUILayout.Space(16);
                bool n = Ui.Toggle(o.name, on);
                GUILayout.EndHorizontal();
                if (n == on) continue;
                Record("cut targets");
                if (n) s.cutTargets.Add(o.id); else s.cutTargets.Remove(o.id);
                Changed();
            }
        }

        void DrawSplineInspector(ShapeNode s)
        {
            Ui.Section("spline points");
            Ui.Note(Ui.Touch ? "Tap a point's dot in the view to move it." : "Click a point's dot in the view to move it.");
            GUI.changed = false;
            int sub = Ui.IntSlider("smoothness", s.splineSubdivisions, 1, 12);
            var radii = s.splinePoints.Select(p => p.radius).ToArray();
            for (int i = 0; i < radii.Length; i++)
            {
                GUILayout.BeginHorizontal();
                if (GUILayout.Toggle(i == selSpline, (i + 1).ToString(), i == selSpline ? Ui.Primary : Ui.Button, GUILayout.Width(34)) && i != selSpline) selSpline = i;
                GUILayout.BeginVertical();
                radii[i] = Ui.Slider("thickness", radii[i], 0.001f, 0.5f);
                GUILayout.EndVertical();
                GUILayout.EndHorizontal();
            }
            if (GUI.changed)
            {
                Record("edit spline");
                s.splineSubdivisions = sub;
                for (int i = 0; i < radii.Length; i++) s.splinePoints[i].radius = radii[i];
                Sync(s);
                Changed(Dragging);
            }
            GUILayout.BeginHorizontal();
            if (Ui.Btn("add at end"))
            {
                Record("add spline point");
                var pts = s.splinePoints;
                var last = pts[pts.Count - 1];
                var dir = pts.Count > 1 ? last.position - pts[pts.Count - 2].position : new Vector3(0, 0.1f, 0);
                pts.Add(new SplinePoint(last.position + dir, last.radius * 0.8f));
                selSpline = pts.Count - 1;
                Sync(s); Changed();
            }
            GUI.enabled = selSpline >= 0 && selSpline < s.splinePoints.Count;
            if (Ui.Btn("insert after"))
            {
                Record("insert spline point");
                int i = selSpline;
                var a = s.splinePoints[i];
                var b = i + 1 < s.splinePoints.Count ? s.splinePoints[i + 1] : new SplinePoint(a.position + new Vector3(0, 0.1f, 0), a.radius);
                s.splinePoints.Insert(i + 1, new SplinePoint((a.position + b.position) * 0.5f, (a.radius + b.radius) * 0.5f));
                selSpline = i + 1;
                Sync(s); Changed();
            }
            if (Ui.Btn("remove") && s.splinePoints.Count > 2)
            {
                Record("remove spline point");
                s.splinePoints.RemoveAt(selSpline);
                selSpline = Mathf.Min(selSpline, s.splinePoints.Count - 1);
                Sync(s); Changed();
            }
            GUI.enabled = true;
            GUILayout.EndHorizontal();
        }

        static readonly string[] EyeStyleNames = { "round", "slit", "goat", "cartoon", "bug", "almond", "serious", "angry", "anime", "anime star" };

        void DrawEyeInspector(EyeNode e)
        {
            Ui.Section("eye: " + e.name);
            GUI.changed = false;
            string name = e.name;
            if (Ui.Touch) { if (Ui.BoxButton("name", e.name)) OpenRename(RenameKind.Eye, e.id); }
            else name = Ui.Text("name", e.name);
            var pos = Ui.Vec3("position", e.position);
            var rot = Ui.Vec3("looks", CritterMath.Wrap180(e.rotation));
            float size = Ui.Slider("size", e.size, 0.01f, 1f);
            GUILayout.Label("style", Ui.Label);
            var style = (EyeStyle)Ui.ChoiceRows((int)e.style, EyeStyleNames, 3);
            float irisSize = Ui.Slider("iris size", e.irisSize, 0.05f, 0.95f);
            float pupilSize = Ui.Slider("pupil size", e.pupilSize, 0.05f, 0.95f);
            bool lid = Ui.Toggle("eyelid (blinks)", e.hasLid);
            float open = e.hasLid ? Ui.Slider("lid open", e.lidOpenAngle, 0f, 90f) : e.lidOpenAngle;
            float tilt = e.hasLid ? Ui.Slider("lid slant", e.lidTilt, -45f, 45f) : e.lidTilt;
            if (e.hasLid) Ui.Note("Slant: positive lowers the inner corner (angry), negative raises it (sad).");
            if (GUI.changed)
            {
                Record("edit eye");
                bool styleChanged = style != e.style;
                e.name = name; e.position = pos; e.rotation = rot; e.size = size; e.style = style;
                e.irisSize = irisSize; e.pupilSize = pupilSize; e.hasLid = lid; e.lidOpenAngle = open; e.lidTilt = tilt;
                if (styleChanged) CritterOps.ApplyEyeStyleDefaults(e);
                Sync(e);
                Changed(Dragging);
            }
            ColorField("white", e.scleraColor, "eye colour", c => { e.scleraColor = c; Sync(e); });
            ColorField("iris", e.irisColor, "eye colour", c => { e.irisColor = c; Sync(e); });
            ColorField("pupil", e.pupilColor, "eye colour", c => { e.pupilColor = c; Sync(e); });
            if (e.hasLid) ColorField("lid", e.lidColor, "eye colour", c => { e.lidColor = c; Sync(e); });
        }

        static readonly string[] MouthStyleNames = ((MouthStyle[])Enum.GetValues(typeof(MouthStyle))).Select(x => x.ToString().ToLowerInvariant()).ToArray();

        void DrawMouthInspector(MouthNode m)
        {
            Ui.Section("mouth: " + m.name);
            Ui.Note("This is the mouth at rest. Talking, screaming and grinning are posed in the animate step.");
            GUI.changed = false;
            string name = m.name;
            if (Ui.Touch) { if (Ui.BoxButton("name", m.name)) OpenRename(RenameKind.Mouth, m.id); }
            else name = Ui.Text("name", m.name);
            var pos = Ui.Vec3("position", m.position);
            var rot = Ui.Vec3("faces", CritterMath.Wrap180(m.rotation));
            float size = Ui.LogSlider("width", m.size, 0.02f, 2f);
            GUILayout.Label("style", Ui.Label);
            var style = (MouthStyle)Ui.ChoiceRows((int)m.style, MouthStyleNames, 4);
            float open = Ui.Slider("open", m.open, 0f, 1f);
            float wide = Ui.Slider("wide", m.wide, -1f, 1f);
            float smile = Ui.Slider("smile", m.smile, -1f, 1f);
            float round = Ui.Slider("round (oo)", m.round, 0f, 1f);
            float lip = Ui.Slider("lip thickness", m.lipThickness, 0.01f, 0.4f);
            bool teeth = Ui.Toggle("teeth", m.teeth);
            bool tongue = Ui.Toggle("tongue", m.tongue);
            if (GUI.changed)
            {
                Record("edit mouth");
                bool styleChanged = style != m.style;
                m.name = name; m.position = pos; m.rotation = rot; m.size = size; m.style = style;
                m.open = open; m.wide = wide; m.smile = smile; m.round = round; m.lipThickness = lip; m.teeth = teeth; m.tongue = tongue;
                if (styleChanged) MouthMesher.ApplyStyleDefaults(m);
                Changed(Dragging);
            }
            ColorField("lips", m.lipColor, "mouth colour", c => m.lipColor = c);
            ColorField("inside", m.insideColor, "mouth colour", c => m.insideColor = c);
            if (m.teeth) ColorField("teeth", m.teethColor, "mouth colour", c => m.teethColor = c);
            if (m.tongue) ColorField("tongue", m.tongueColor, "mouth colour", c => m.tongueColor = c);
        }

        // ------------------------------------------------------------------ view

        void BuildView()
        {
            var e = Event.current;
            GizmoModeBar();
            if (_airDraw && DrawStrokeInView(e)) return;
            if (_placing != null)
            {
                bool hasHit = RaycastCreature(e.mousePosition, out var hit);
                if (e.type == EventType.Repaint && _vp.Area.Contains(e.mousePosition) && (!Ui.Touch || PointerDown))
                {
                    if (hasHit)
                    {
                        _vp.WorldCircle(hit.point, hit.normal, _vp.WorldSize(hit.point, 12), 2f, Ui.Clay);
                        _vp.WorldLine(hit.point, hit.point + hit.normal * _vp.WorldSize(hit.point, 24), 2f, Ui.Clay);
                    }
                    CursorLabel(_placingLabel.ToLowerInvariant(), 200);
                }
                if (!Ui.Touch && LeftDownInView(e))   // with a finger it is a tap (see OnViewTap), so dragging still turns the view
                {
                    var action = _placing;
                    if (!e.shift) _placing = null;   // shift keeps placing
                    action(hasHit ? hit : (MeshHit?)null);
                    e.Use();
                }
                return;
            }

            // selection outlines
            foreach (var id in selShapes) { var s = M.FindShape(id); if (s != null) DrawShapeBox(s, id == selShapes[0] ? Ui.Clay : Ui.Muted); }
            var eye = SelectedEye;
            if (eye != null) _vp.WorldCircle(eye.position, CritterMath.Rotate(CritterMath.Euler(eye.rotation), Vector3.forward), eye.size * 0.55f, 2f, Ui.Clay);

            var shape = SelectedShape;
            // spline points
            if (shape != null && shape.type == ShapeType.Spline)
            {
                var xf = shape.GetXform();
                for (int i = 0; i < shape.splinePoints.Count; i++)
                {
                    var wp = xf.TransformPoint(shape.splinePoints[i].position);
                    var g = _vp.ToGui(wp);
                    if (g.z <= 0) continue;
                    if (i > 0) _vp.WorldLine(xf.TransformPoint(shape.splinePoints[i - 1].position), wp, 1.5f, Ui.Clay);
                    Ui.Dot(g, i == selSpline ? 7 : 5, i == selSpline ? Ui.Clay : Ui.Ink);
                    if (LeftDownInView(e) && ((Vector2)g - e.mousePosition).magnitude < (Ui.Touch ? 24 : 9) && !_gizmo.Dragging)
                    { selSpline = i; e.Use(); }
                }
                if (selSpline >= 0 && selSpline < shape.splinePoints.Count)
                {
                    var p = xf.TransformPoint(shape.splinePoints[selSpline].position);
                    var q = Quaternion.identity; var sc = Vector3.one;
                    if (_gizmo.Do(_vp, Gizmo.Mode.Move, ref p, ref q, ref sc))
                    {
                        Record("move spline point");
                        shape.splinePoints[selSpline].position = xf.InverseTransformPoint(p);
                        Sync(shape);
                        Changed(true);
                    }
                    if (_gizmo.Dragging || e.type == EventType.Used) return;
                }
            }

            // transform gizmo
            var mouth = SelectedMouth;
            if (mouth != null)
            {
                var xfm = new Xform(mouth.position, mouth.rotation, Vector3.one);
                _vp.WorldLine(xfm.TransformPoint(new Vector3(-mouth.size * 0.5f, 0, 0)), xfm.TransformPoint(new Vector3(mouth.size * 0.5f, 0, 0)), 2f, Ui.Clay);
                var p = mouth.position; var q = CritterMath.Euler(mouth.rotation); var sc = Vector3.one * mouth.size;
                if (_gizmo.Do(_vp, _gizmoMode, ref p, ref q, ref sc))
                {
                    Record("move mouth");
                    mouth.position = p; mouth.rotation = CritterMath.ToEuler(q);
                    if (sc != Vector3.one * mouth.size) mouth.size = Mathf.Clamp(sc.x != mouth.size ? sc.x : sc.y != mouth.size ? sc.y : sc.z, 0.01f, 2f);
                    Changed(true);
                }
            }
            else if (eye != null)
            {
                var p = eye.position; var q = CritterMath.Euler(eye.rotation); var sc = Vector3.one * eye.size;
                var mode = _gizmoMode;
                if (_gizmo.Do(_vp, mode, ref p, ref q, ref sc))
                {
                    Record("move eye");
                    eye.position = p; eye.rotation = CritterMath.ToEuler(q);
                    if (sc != Vector3.one * eye.size) eye.size = Mathf.Clamp(sc.x != eye.size ? sc.x : sc.y != eye.size ? sc.y : sc.z, 0.01f, 1f);
                    Sync(eye);
                    Changed(true);
                }
            }
            else if (shape != null)
            {
                var p = shape.position; var q = CritterMath.Euler(shape.rotation); var sc = shape.scale;
                if (_gizmo.Do(_vp, _gizmoMode, ref p, ref q, ref sc))
                {
                    Record("transform");
                    var delta = p - shape.position;
                    shape.position = p; shape.rotation = CritterMath.ToEuler(q); shape.scale = CritterMath.Max(sc, 0.005f);
                    foreach (var other in selShapes.Select(M.FindShape).Where(o => o != null && o != shape)) { other.position += delta; Sync(other); }
                    Sync(shape);
                    Changed(true);
                }
            }
            if (_gizmo.Dragging || e.type == EventType.Used) return;
            if (BoxSelectInView(e)) return;

            // click to select (a finger taps instead: see OnViewTap)
            if (!Ui.Touch && LeftDownInView(e))
            {
                if (RaycastCreature(e.mousePosition, out var hit))
                {
                    if (hit.partId >= CritterModel.MouthPartOffset) SelectMouth(hit.partId - CritterModel.MouthPartOffset);
                    else if (hit.partId >= CritterModel.EyePartOffset) SelectEye(hit.partId - CritterModel.EyePartOffset);
                    else SelectShape(hit.partId, e.shift || e.control || e.command);
                }
                else { selShapes.Clear(); selEye = -1; selSpline = -1; selMouth = -1; }
                e.Use();
            }
        }

        /// <summary>Move / rotate / scale / all-at-once switch in the corner of the view.</summary>
        void GizmoModeBar()
        {
            if (_placing != null || _airDraw || Ui.Touch) return;
            _gizmoMode = (Gizmo.Mode)Ui.ChoiceAt(new Rect(_vp.Area.x + 10, _vp.Area.y + 10, 290, 26), (int)_gizmoMode, "move", "rotate", "scale", "all");
            _boxSelect = Ui.ToggleAt(new Rect(_vp.Area.x + 308, _vp.Area.y + 10, 96, 26), _boxSelect, "box select");
        }

        // ------------------------------------------------------------------ box selection

        bool _boxSelect, _boxing, _boxAdd;
        Vector2 _boxStart;

        Rect BoxRect(Vector2 to) => Rect.MinMaxRect(Mathf.Min(_boxStart.x, to.x), Mathf.Min(_boxStart.y, to.y), Mathf.Max(_boxStart.x, to.x), Mathf.Max(_boxStart.y, to.y));

        /// <summary>
        /// Drag a rectangle to select every part whose middle falls inside it: from empty space at any time,
        /// or from anywhere with the box select tool (B). Shift or Ctrl adds to the selection.
        /// Returns true while it is handling the mouse.
        /// </summary>
        bool BoxSelectInView(Event e)
        {
            if (!_boxing)
            {
                // with a finger, dragging over empty space turns the view: boxes need the box select tool
                if (!LeftDownInView(e) || (!_boxSelect && (Ui.Touch || RaycastCreature(e.mousePosition, out _)))) return false;
                _boxing = true; _boxStart = e.mousePosition; _boxAdd = e.shift || e.control || e.command || _multiSelect;
                e.Use();
                return true;
            }
            var r = BoxRect(e.mousePosition);
            if (e.type == EventType.Repaint)
            {
                Ui.Rect(r, new Color(Ui.Clay.r, Ui.Clay.g, Ui.Clay.b, 0.12f));
                Ui.Outline(r, Ui.Clay);
                foreach (var id in CritterOps.ShapesInRect(M, p => _vp.ToGui(p), r))
                    if (!selShapes.Contains(id)) DrawShapeBox(M.FindShape(id), Ui.ClayDeep);
            }
            else if (e.type == EventType.MouseDrag) e.Use();
            else if (e.type == EventType.MouseUp && e.button == 0)
            {
                _boxing = false;
                e.Use();
                if (r.width < 4f && r.height < 4f)
                {
                    // a click, not a drag: pick what is under the mouse, or clear the selection
                    if (RaycastCreature(e.mousePosition, out var hit))
                    {
                        if (hit.partId >= CritterModel.MouthPartOffset) SelectMouth(hit.partId - CritterModel.MouthPartOffset);
                        else if (hit.partId >= CritterModel.EyePartOffset) SelectEye(hit.partId - CritterModel.EyePartOffset);
                        else SelectShape(hit.partId, _boxAdd);
                    }
                    else if (!_boxAdd) { selShapes.Clear(); selEye = -1; selSpline = -1; selMouth = -1; }
                    return true;
                }
                var ids = CritterOps.ShapesInRect(M, p => _vp.ToGui(p), r);
                if (!_boxAdd) selShapes.Clear();
                foreach (var id in ids) if (!selShapes.Contains(id)) selShapes.Add(id);
                selEye = -1; selSpline = -1; selMouth = -1;
            }
            return true;
        }

        void DrawShapeBox(ShapeNode s, Color c)
        {
            if (Event.current.type != EventType.Repaint) return;
            var xf = s.GetXform();
            if (s.type == ShapeType.Spline)
            {
                for (int i = 1; i < s.splinePoints.Count; i++)
                    _vp.WorldLine(xf.TransformPoint(s.splinePoints[i - 1].position), xf.TransformPoint(s.splinePoints[i].position), 1.5f, c);
                return;
            }
            var corners = new Vector3[8];
            for (int i = 0; i < 8; i++)
                corners[i] = xf.TransformPoint(new Vector3((i & 1) == 0 ? -0.5f : 0.5f, (i & 2) == 0 ? -0.5f : 0.5f, (i & 4) == 0 ? -0.5f : 0.5f));
            int[] edges = { 0, 1, 2, 3, 4, 5, 6, 7, 0, 2, 1, 3, 4, 6, 5, 7, 0, 4, 1, 5, 2, 6, 3, 7 };
            for (int i = 0; i < edges.Length; i += 2) _vp.WorldLine(corners[edges[i]], corners[edges[i + 1]], 1f, c);
        }
    }
}
