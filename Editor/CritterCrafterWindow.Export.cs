using System.IO;
using UnityEditor;
using UnityEngine;

namespace CritterCrafter.EditorTools
{
    public partial class CritterCrafterWindow
    {
        [SerializeField] string _exportFolder = "Assets/Critters";
        [SerializeField] MeshQuality _exportQuality = MeshQuality.High;
        [SerializeField] bool _exportAnimator = true, _exportBlink = true;
        GameObject _lastExport;

        ExportOptions Options => new ExportOptions
        {
            folder = _exportFolder, name = asset.name, quality = _exportQuality, textureSize = M.paint.textureSize,
            animator = _exportAnimator, blink = _exportBlink,
        };

        void DrawExportTab()
        {
            Header("Export to your game");
            CritterStyles.Note("Makes ordinary Unity assets: a prefab with a skinned mesh, its texture and material, " +
                "one animation clip per clip, an animator controller and the blink component.");
            using (new EditorGUILayout.HorizontalScope())
            {
                _exportFolder = EditorGUILayout.TextField("Folder", _exportFolder);
                if (GUILayout.Button("pick", GUILayout.Width(40)))
                {
                    var abs = EditorUtility.OpenFolderPanel("Export folder (inside Assets)", Application.dataPath, "");
                    if (!string.IsNullOrEmpty(abs) && abs.StartsWith(Application.dataPath)) _exportFolder = "Assets" + abs.Substring(Application.dataPath.Length);
                }
            }
            EditorGUILayout.LabelField("Name", asset.name);
            _exportQuality = (MeshQuality)EditorGUILayout.EnumPopup("Mesh quality", _exportQuality);
            EditorGUILayout.LabelField("Texture size", $"{M.paint.textureSize} (change it in the Paint tab)");
            _exportAnimator = EditorGUILayout.Toggle("Animator + controller", _exportAnimator);
            _exportBlink = EditorGUILayout.Toggle("Eye blink component", _exportBlink);

            EditorGUILayout.Space();
            if (CritterStyles.PrimaryBtn("export prefab", GUILayout.Height(32)))
            {
                try
                {
                    _lastExport = CritterExporter.ExportPrefab(M, Options);
                    EditorGUIUtility.PingObject(_lastExport);
                }
                catch (System.Exception ex)
                {
                    Debug.LogException(ex);
                    EditorUtility.DisplayDialog("Critter Crafter", "Export failed: " + ex.Message, "OK");
                }
            }
            if (_lastExport != null) EditorGUILayout.ObjectField("Last export", _lastExport, typeof(GameObject), false);

            Header("Other formats");
            if (GUILayout.Button("gltf (.glb), rigged and animated, for blender, godot, the web..."))
            {
                var path = EditorUtility.SaveFilePanel("Export glTF", Application.dataPath, asset.name, "glb");
                if (!string.IsNullOrEmpty(path)) CritterExporter.ExportGlb(M, Options, path);
            }
            if (GUILayout.Button("static obj + png, for other 3d tools"))
            {
                var path = EditorUtility.SaveFilePanel("Export OBJ", Application.dataPath, asset.name, "obj");
                if (!string.IsNullOrEmpty(path)) CritterExporter.ExportObj(M, Options, path);
            }
            if (CritterExporter.FbxExporterType != null)
            {
                using (new EditorGUI.DisabledScope(_lastExport == null))
                    if (GUILayout.Button("last prefab as fbx, with rig and animation"))
                    {
                        var path = EditorUtility.SaveFilePanel("Export FBX", Application.dataPath, asset.name, "fbx");
                        if (!string.IsNullOrEmpty(path)) CritterExporter.ExportFbx(_lastExport, path);
                    }
            }
            else
                CritterStyles.Note("Install Unity's FBX Exporter package (Package Manager) to also export rigged, animated FBX files.");

            DrawGifSection();

            Header("Critter Crafter app");
            CritterStyles.Note("Swap creatures with the standalone Critter Crafter app through .critter files (plain JSON).");
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("save as .critter"))
                {
                    var path = EditorUtility.SaveFilePanel("Save .critter", "", asset.name, "critter");
                    if (!string.IsNullOrEmpty(path)) System.IO.File.WriteAllText(path, CritterFile.ToJson(M));
                }
                if (GUILayout.Button("replace with a .critter file"))
                {
                    var path = EditorUtility.OpenFilePanel("Open .critter", "", "critter");
                    if (!string.IsNullOrEmpty(path))
                    {
                        try
                        {
                            var model = CritterFile.FromJson(System.IO.File.ReadAllText(path));
                            RecordUndo("Load .critter");
                            asset.model = model;
                            SetAsset(asset);
                            EditorUtility.SetDirty(asset);
                        }
                        catch (System.Exception ex) { EditorUtility.DisplayDialog("Critter Crafter", ex.Message, "OK"); }
                    }
                }
            }

            Header("Licence");
            CritterStyles.Note("Everything you build here is yours, commercial games included. The built-in shapes are made by code, " +
                "not taken from anyone's art. Meshes you import yourself keep their own licence.");
        }
    }
}
