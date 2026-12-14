using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using UnityEngine;

namespace CritterCrafter.App
{
    public partial class CritterApp
    {
        MeshQuality _exportQuality = MeshQuality.High;
        float _exportSimplify;        // extra "fewer triangles" for this export only, on top of the creature's own
        bool _exportN64;              // export for Pyrite64 even when the mode is off while building
        string _exportName;
        string _lastExportPath;
        bool _exporting;

        static readonly string[] QualityNames = { "draft", "normal", "high", "ultra" };
        static readonly MeshQuality[] Qualities = { MeshQuality.Draft, MeshQuality.Normal, MeshQuality.High, MeshQuality.Ultra };

        void DrawExport()
        {
            if (string.IsNullOrEmpty(_exportName)) _exportName = _name;
            Ui.Section("export");
            Ui.Note("glTF (.glb) carries everything: the skinned mesh, its texture, the outline, every clip and a blink animation. " +
                    "It opens in Blender, Godot, Unreal, three.js and most 3D tools, and imports into Unity with a glTF package.");
            _exportName = Ui.Text("file name", _exportName);
            int q = Mathf.Max(0, Array.IndexOf(Qualities, _exportQuality));
            _exportQuality = Qualities[Ui.LabeledChoice("mesh quality", q, QualityNames)];
            _exportSimplify = Ui.Slider("fewer triangles %", _exportSimplify * 100f, 0f, 95f) / 100f;
            if (M.N64) Ui.Note("Pyrite64 (N64) mode is on: the export keeps its budget and settings (see build > mesh detail).");
            else _exportN64 = Ui.Toggle("for Pyrite64 (N64): budget, one bone per vertex, small texture", _exportN64);
            if (!M.N64 && _exportN64)
            {
                if (M.n64 == null) M.n64 = new N64Settings();
                var n = M.n64;
                bool before = GUI.changed; GUI.changed = false;
                n.triangleBudget = Ui.IntSlider("triangle budget", n.triangleBudget, 150, 5000);
                int ti = Mathf.Max(0, Array.IndexOf(N64Spec.TextureSizes, n.textureSize));
                n.textureSize = N64Spec.TextureSizes[Ui.LabeledChoice("texture", ti, N64TextureNames)];
                n.height = Mathf.Max(1f, Ui.Slider("height (engine units)", n.height, 5f, 2000f));
                if (GUI.changed) _dirty = true;   // saved with the creature
                GUI.changed |= before;
                Ui.Note("Open the .glb in Blender, give its material a fast64 setup and export it for Pyrite64.");
            }
            GUILayout.Label($"texture {M.paint.textureSize} x {M.paint.textureSize} (set it in the paint step)", Ui.MutedLabel);
            GUILayout.Space(6);
            GUI.enabled = !_exporting;
            if (Ui.PrimaryBtn(_exporting ? "exporting..." : "export .glb (rigged and animated)", GUILayout.Height(34))) Export("glb");
            GUILayout.BeginHorizontal();
            if (Ui.Btn("static .obj + .png")) Export("obj");
            if (Ui.Btn("texture .png")) Export("png");
            GUILayout.EndHorizontal();
            GUI.enabled = true;
            if (Files.CanReveal && Ui.Btn("show export folder")) Files.Reveal(Files.Exports);
            if (AndroidFiles.Shares) Ui.Note("Exports are also copied to Download/" + AndroidFiles.Folder + " on this phone.");
            if (_lastExportPath != null) Ui.Note("Last export: " + _lastExportPath);

            DrawGifSettings();

            Ui.Section("your file");
            Ui.Note("Creatures are saved as .critter files (plain JSON) in your Critter Crafter folder. " +
                    "The Unity tool opens them too, so you can move a creature into a Unity project and keep editing it there.");
            GUILayout.BeginHorizontal();
            if (Ui.Btn("save")) Save(false);
            if (Files.CanReveal && Ui.Btn("show creatures folder")) Files.Reveal(Files.Creatures);
            if (AndroidFiles.Shares && _path != null && File.Exists(_path) && Ui.Btn("copy to Download"))
            {
                string shared = AndroidFiles.CopyToDownloads(_path);
                Toast(shared != null ? "copied to " + shared : "could not copy the file", shared == null);
            }
            GUILayout.EndHorizontal();
            if (AndroidFiles.Shares) Ui.Note("On a phone the files live in the app's own folder (Android/data/" + Application.identifier + "/files on a computer over USB).");

            DrawUpdateSettings();

            Ui.Section("licence");
            Ui.Note("Everything you make here is yours, commercial games included. The built-in shapes are made by code, " +
                    "not taken from anyone's art. Meshes you import yourself keep their own licence.");
        }

        /// <summary>Builds at export quality on a worker thread, then writes the files.</summary>
        async void Export(string kind)
        {
            if (_exporting) return;
            _exporting = true;
            var snapshot = M.Clone();
            if (_exportSimplify > 0f) snapshot.simplify = 1f - (1f - snapshot.simplify) * (1f - _exportSimplify);
            if (_exportN64) snapshot.n64.enabled = true;
            string name = Files.SafeName(string.IsNullOrWhiteSpace(_exportName) ? _name : _exportName);
            int res = (int)_exportQuality, tex = snapshot.paint.textureSize;
            try
            {
                Toast("exporting " + name + "...");
                string path = await System.Threading.Tasks.Task.Run(() =>
                {
                    var b = CritterBuild.Run(snapshot, res, tex, CancellationToken.None);
                    if (b.mesh.VertexCount == 0) throw new InvalidOperationException("there is nothing to export yet");
                    Directory.CreateDirectory(Files.Exports);
                    string basePath = Path.Combine(Files.Exports, name);
                    switch (kind)
                    {
                        case "glb":
                            File.WriteAllBytes(basePath + ".glb", b.ToGlb(name));
                            return basePath + ".glb";
                        case "obj":
                            File.WriteAllText(basePath + ".obj", ObjWriter.Write(b.mesh, name + ".mtl", name));
                            File.WriteAllText(basePath + ".mtl", ObjWriter.WriteMtl(name + ".png", name));
                            File.WriteAllBytes(basePath + ".png", b.ToPng());
                            return basePath + ".obj";
                        default:
                            File.WriteAllBytes(basePath + ".png", b.ToPng());
                            return basePath + ".png";
                    }
                });
                _lastExportPath = path;
                string shared = null;
                foreach (var ext in kind == "obj" ? new[] { ".obj", ".mtl", ".png" } : new[] { Path.GetExtension(path) })
                    shared = AndroidFiles.CopyToDownloads(Path.ChangeExtension(path, ext)) ?? shared;
                if (shared != null) _lastExportPath = shared;
                Toast(shared != null ? "exported to " + shared : "exported " + Path.GetFileName(path));
            }
            catch (Exception ex) { Toast("export failed: " + (ex.InnerException ?? ex).Message, true); }
            finally { _exporting = false; }
        }

        // ================================================================== dialogs

        enum DialogKind { Open, Save, ConfirmDiscard, Recover, Rename }
        DialogKind? _dialog;
        string _dialogName = "";
        string _dialogPath = "";
        List<string> _dialogFiles;
        Action _afterConfirm;
        Vector2 _dialogScroll;

        void OpenDialog(DialogKind kind)
        {
            _dialog = kind;
            _dialogFiles = Files.List(Files.Creatures, CritterFile.Extension);
            _dialogName = _path != null ? Path.GetFileNameWithoutExtension(_path) : _name;
            _dialogPath = "";
            GUIUtility.keyboardControl = 0;
        }

        void DrawDialog()
        {
            float w = 460, h = _dialog == DialogKind.ConfirmDiscard ? 150 : _dialog == DialogKind.Recover ? 210 : _dialog == DialogKind.Rename ? 200 : 420;
            if (Ui.Touch)
            {
                w = Mathf.Min(480f, Ui.Width - 16f);
                h = _dialog == DialogKind.ConfirmDiscard ? 200 : _dialog == DialogKind.Recover ? 300 : _dialog == DialogKind.Rename ? 300 : Mathf.Min(560f, Ui.Height - 40f);
            }
            var r = new Rect((Ui.Width - w) * 0.5f, (Ui.Height - h) * 0.4f, w, h);
            if (Ui.Touch && _dialog == DialogKind.Rename) r.y = _safe.y + 8f;   // above the keyboard
            Ui.Rect(new Rect(r.x + 4, r.y + 5, r.width, r.height), new Color(0, 0, 0, 0.15f));
            GUI.ModalWindow(0x0C417, r, _ => DialogContents(r.size), GUIContent.none, Ui.Window);
        }

        void DialogContents(Vector2 size)
        {
            var e = Event.current;
            Ui.Rect(new Rect(1, 1, size.x - 2, 2), Ui.Clay);
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape && _dialog != DialogKind.Recover) { _dialog = null; e.Use(); return; }

            GUILayout.BeginArea(new Rect(16, 14, size.x - 32, size.y - 28));
            switch (_dialog)
            {
                case DialogKind.Open:
                case DialogKind.Save:
                {
                    bool save = _dialog == DialogKind.Save;
                    GUILayout.Label(save ? "save creature" : "open creature", Ui.Title);
                    if (!Ui.Touch) Ui.Note("In " + Files.Creatures);
                    float listH = Ui.Touch ? Mathf.Max(120f, size.y - (save ? 260f : 200f)) : 220f;
                    if (Ui.Touch)
                    {
                        // the list gets a fixed spot, so a finger drag on it scrolls it
                        var listArea = GUILayoutUtility.GetRect(10, listH, GUILayout.ExpandWidth(true));
                        Ui.DragScroll(2, listArea, ref _dialogScroll, _dialogFiles.Count * (Ui.RowH + 2) - listH);
                        GUILayout.BeginArea(listArea);
                        _dialogScroll = GUILayout.BeginScrollView(_dialogScroll, false, false, GUIStyle.none, GUIStyle.none);
                    }
                    else _dialogScroll = GUILayout.BeginScrollView(_dialogScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUILayout.Height(220));
                    foreach (var f in _dialogFiles)
                    {
                        string n = Path.GetFileNameWithoutExtension(f);
                        var row = Ui.RowRect(n == _dialogName);
                        GUI.Label(new Rect(row.x + 8, row.y, row.width - 150, row.height), n, Ui.RowLabel);
                        GUI.Label(new Rect(row.xMax - 140, row.y, 134, row.height), File.GetLastWriteTime(f).ToString("d MMM yyyy, HH:mm"), Ui.Tag);
                        if (Ui.Clicked(row))
                        {
                            // a double click opens; on a touch screen, a tap on the chosen one
                            if (!save && (Ui.Touch ? n == _dialogName : e.clickCount >= 2)) { var p = f; CloseDialog(); ConfirmDiscard(() => Open(p)); GUILayout.EndScrollView(); if (Ui.Touch) GUILayout.EndArea(); GUILayout.EndArea(); return; }
                            _dialogName = n;
                        }
                    }
                    if (_dialogFiles.Count == 0) Ui.Note("No creatures saved yet.");
                    GUILayout.EndScrollView();
                    if (Ui.Touch) GUILayout.EndArea();
                    if (save) _dialogName = Ui.Text("name", _dialogName);
                    else if (!Ui.Touch) _dialogPath = Ui.Text("or a path", _dialogPath);
                    else Ui.Note("Tap a creature, then open (or tap it again).");
                    GUILayout.FlexibleSpace();
                    GUILayout.BeginHorizontal();
                    if (Files.CanReveal && Ui.Btn("show folder")) Files.Reveal(Files.Creatures);
                    GUILayout.FlexibleSpace();
                    if (Ui.Btn("cancel")) _dialog = null;
                    bool go = Ui.PrimaryBtn(save ? "save" : "open") || e.type == EventType.KeyDown && e.keyCode == KeyCode.Return;
                    GUILayout.EndHorizontal();
                    if (go)
                    {
                        if (save)
                        {
                            if (string.IsNullOrWhiteSpace(_dialogName)) break;
                            var name = _dialogName;
                            CloseDialog();
                            SaveAs(name);
                        }
                        else
                        {
                            string p = !string.IsNullOrWhiteSpace(_dialogPath) ? _dialogPath.Trim().Trim('"')
                                     : Files.InFolder(Files.Creatures, _dialogName, CritterFile.Extension);
                            CloseDialog();
                            ConfirmDiscard(() => Open(p));
                        }
                    }
                    break;
                }
                case DialogKind.Recover:
                    DrawRecoverDialog();
                    break;
                case DialogKind.Rename:
                    DrawRenameDialog();
                    break;
                case DialogKind.ConfirmDiscard:
                    GUILayout.Label("unsaved changes", Ui.Title);
                    Ui.Note($"\"{_name}\" has changes that are not saved. Throw them away?");
                    GUILayout.FlexibleSpace();
                    GUILayout.BeginHorizontal();
                    GUILayout.FlexibleSpace();
                    if (Ui.Btn("keep editing")) { _dialog = null; _afterConfirm = null; }
                    if (Ui.PrimaryBtn("discard changes")) { var a = _afterConfirm; _dialog = null; _afterConfirm = null; _dirty = false; a?.Invoke(); }
                    GUILayout.EndHorizontal();
                    break;
            }
            GUILayout.EndArea();
        }

        void CloseDialog() { _dialog = null; GUIUtility.keyboardControl = 0; }

        /// <summary>Runs <paramref name="action"/> now, or after asking when there are unsaved changes.</summary>
        void ConfirmDiscard(Action action)
        {
            if (!_dirty) { action(); return; }
            _afterConfirm = action;
            _dialog = DialogKind.ConfirmDiscard;
        }
    }

    /// <summary>Where the app keeps things: Documents/Critter Crafter/{Creatures, Parts, Exports, Import}.</summary>
    public static class Files
    {
        static string _root;
        public static string Root
        {
            get
            {
                if (_root != null) return _root;
                // phones: the app's own storage (Documents isn't the app's to write there)
                if (Application.isMobilePlatform) return _root = Path.Combine(Application.persistentDataPath, "Critter Crafter");
                string docs = "";
                try { docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments); } catch { }
                _root = Path.Combine(string.IsNullOrEmpty(docs) ? Application.persistentDataPath : docs, "Critter Crafter");
                return _root;
            }
        }
        public static string Creatures => Path.Combine(Root, "Creatures");
        public static string Parts => Path.Combine(Root, "Parts");
        public static string Exports => Path.Combine(Root, "Exports");
        public static string Import => Path.Combine(Root, "Import");

        public static void EnsureFolders()
        {
            try { foreach (var d in new[] { Creatures, Parts, Exports, Import }) Directory.CreateDirectory(d); }
            catch (Exception ex)
            {
                Debug.LogWarning("Critter Crafter: cannot use " + Root + " (" + ex.Message + "), using the app data folder.");
                _root = Path.Combine(Application.persistentDataPath, "Critter Crafter");
                foreach (var d in new[] { Creatures, Parts, Exports, Import }) Directory.CreateDirectory(d);
            }
        }

        public static List<string> List(string folder, string ext)
        {
            try
            {
                return Directory.Exists(folder)
                    ? Directory.GetFiles(folder, "*" + ext).OrderByDescending(File.GetLastWriteTime).ToList()
                    : new List<string>();
            }
            catch { return new List<string>(); }
        }

        public static string SafeName(string name)
        {
            foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            name = name.Trim().TrimEnd('.');
            return string.IsNullOrEmpty(name) ? "critter" : name;
        }

        public static string InFolder(string folder, string name, string ext)
        {
            name = SafeName(name);
            if (name.EndsWith(ext, StringComparison.OrdinalIgnoreCase)) name = name.Substring(0, name.Length - ext.Length);
            return Path.Combine(folder, name + ext);
        }

        /// <summary>Whether <see cref="Reveal"/> can show a folder here (phones have no file browser to open).</summary>
        public static bool CanReveal => !Application.isMobilePlatform;

        /// <summary>Opens the folder in the system's file browser.</summary>
        public static void Reveal(string folder)
        {
            Directory.CreateDirectory(folder);
            Application.OpenURL(new Uri(folder).AbsoluteUri);
        }
    }

    /// <summary>
    /// Library icons drawn from the real shape definitions (CPU sphere tracing in the core), a few per
    /// frame so the library opens instantly.
    /// </summary>
    public static class Icons
    {
        const int Size = 96;
        static readonly Dictionary<string, Texture2D> Cache = new Dictionary<string, Texture2D>();
        static int _frame = -1, _budget;
        static Color Ink => Ui.Dark ? new Color32(236, 226, 212, 255) : new Color32(58, 42, 32, 255);

        public static Texture2D For(ShapeLibrary.Entry entry) => Get("shape:" + entry.name, () =>
        {
            var m = new CritterModel();
            var s = entry.create(m);
            s.position = Vector3.zero; s.rotation = Vector3.zero;
            if (s.type == ShapeType.Leaf || s.type == ShapeType.Star) s.rotation = new Vector3(-55f, 0f, 0f);
            if (s.blend != BlendMode.HardUnion) s.blend = BlendMode.SmoothUnion;
            m.shapes.Add(s);
            return IconRaster.Shape(new SdfScene(m), entry.category == "Advanced", Ink, Size);
        });

        public static Texture2D ForEye(EyeStyle style) => Get("eye:" + style, () => IconRaster.Eye(style, Ink, Size));
        public static Texture2D ForMouth(MouthStyle style) => Get("mouth:" + style, () => IconRaster.Mouth(style, Ink, Size));

        static Texture2D Get(string key, Func<Color[]> render)
        {
            key = (Ui.Dark ? "d:" : "l:") + key;
            if (Cache.TryGetValue(key, out var t)) return t;
            if (Event.current == null || Event.current.type != EventType.Repaint) return null;
            if (_frame != Time.frameCount) { _frame = Time.frameCount; _budget = 4; }
            if (_budget-- <= 0) return null;
            t = new Texture2D(Size, Size, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
            t.SetPixels(render());
            t.Apply();
            Cache[key] = t;
            return t;
        }
    }
}
