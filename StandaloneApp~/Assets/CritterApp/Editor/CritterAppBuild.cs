using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
#if UNITY_2021_2_OR_NEWER
using UnityEditor.Build;
#endif

namespace CritterCrafter.App.EditorTools
{
    /// <summary>
    /// Sets up and builds the app (desktop, and Android phones and tablets). On first open it makes the (empty) scene the app boots from,
    /// the two materials the app ships with, and the player settings. Builds go to Builds/&lt;platform&gt;.
    /// From a terminal:
    ///   Unity -batchmode -quit -projectPath StandaloneApp~ -executeMethod CritterCrafter.App.EditorTools.CritterAppBuild.BuildFromCommandLine -target win|mac|linux|android
    /// </summary>
    [InitializeOnLoad]
    public static class CritterAppBuild
    {
        const string ScenePath = "Assets/CritterApp/App.unity";
        const string ResourcesDir = "Assets/CritterApp/Resources";
        const string IconPath = "Assets/CritterApp/Icon/CritterCrafterIcon.png";

        static CritterAppBuild() => EditorApplication.delayCall += () => Setup(false);

        [MenuItem("Critter Crafter App/Set up project")]
        static void SetupMenu() => Setup(true);

        public static void Setup(bool force)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            bool changed = false;
            if (!Directory.Exists(ResourcesDir)) { Directory.CreateDirectory(ResourcesDir); AssetDatabase.Refresh(); }

            if (force || AssetDatabase.LoadAssetAtPath<Material>(ResourcesDir + "/CritterBody.mat") == null)
            {
                AssetDatabase.CreateAsset(BodyMaterial(), ResourcesDir + "/CritterBody.mat");
                changed = true;
            }
            if (force || AssetDatabase.LoadAssetAtPath<Material>(ResourcesDir + "/CritterInk.mat") == null)
            {
                AssetDatabase.CreateAsset(InkMaterial(), ResourcesDir + "/CritterInk.mat");
                changed = true;
            }

            if (!File.Exists(ScenePath))
            {
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                EditorSceneManager.SaveScene(scene, ScenePath);
                changed = true;
            }
            if (EditorBuildSettings.scenes.Length != 1 || EditorBuildSettings.scenes[0].path != ScenePath)
            {
                EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
                changed = true;
            }

            if (force || PlayerSettings.productName != "Critter Crafter")
            {
                PlayerSettings.productName = "Critter Crafter";
                PlayerSettings.companyName = "Critter Crafter";
                PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
                PlayerSettings.defaultScreenWidth = 1440;
                PlayerSettings.defaultScreenHeight = 900;
                PlayerSettings.resizableWindow = true;
                PlayerSettings.runInBackground = true;
                PlayerSettings.visibleInBackground = true;
                PlayerSettings.allowFullscreenSwitch = true;
                PlayerSettings.SplashScreen.showUnityLogo = false; // honoured on plans that allow it
                PlayerSettings.SplashScreen.show = false;
                changed = true;
            }
            changed |= SetUpIcon(force);
            changed |= SetVersion();
            if (changed)
            {
                AssetDatabase.SaveAssets();
                Debug.Log("Critter Crafter App: project set up (scene, materials, player settings).");
            }
        }

        /// <summary>
        /// The app icon (window, taskbar, executable): the sample creature drawn by code, see AppIcon.
        /// Made once, then set as the default icon for every desktop platform.
        /// </summary>
        static bool SetUpIcon(bool force)
        {
            bool changed = false;
            if (force || !File.Exists(IconPath))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(IconPath));
                const int size = 512;
                File.WriteAllBytes(IconPath, CritterCrafter.PngWriter.Encode(CritterCrafter.AppIcon.Render(size), size, size));
                AssetDatabase.ImportAsset(IconPath, ImportAssetOptions.ForceUpdate);
                if (AssetImporter.GetAtPath(IconPath) is TextureImporter ti)
                {
                    ti.textureType = TextureImporterType.Default;
                    ti.alphaIsTransparency = true;
                    ti.mipmapEnabled = false;
                    ti.npotScale = TextureImporterNPOTScale.None;
                    ti.textureCompression = TextureImporterCompression.Uncompressed;
                    ti.SaveAndReimport();
                }
                changed = true;
            }
            var icon = AssetDatabase.LoadAssetAtPath<Texture2D>(IconPath);
            if (icon == null) return changed;
            var current = PlayerSettings.GetIconsForTargetGroup(BuildTargetGroup.Unknown);
            if (current == null || current.Length == 0 || current[0] != icon)
            {
                PlayerSettings.SetIconsForTargetGroup(BuildTargetGroup.Unknown, new[] { icon });
                changed = true;
            }
            return changed;
        }

        /// <summary>The app's version (Application.version, which the updater compares) follows the package's.</summary>
        static bool SetVersion()
        {
            var path = Path.Combine("..", "package.json"); // the project sits inside the package
            if (!File.Exists(path)) return false;
            var m = System.Text.RegularExpressions.Regex.Match(File.ReadAllText(path), "\"version\"\\s*:\\s*\"([^\"]+)\"");
            if (!m.Success || PlayerSettings.bundleVersion == m.Groups[1].Value) return false;
            PlayerSettings.bundleVersion = m.Groups[1].Value;
            return true;
        }

        static Material BodyMaterial()
        {
            var m = new Material(CritterCrafter.CritterPreview.LitShader());
            m.name = "CritterBody";
            m.color = Color.white;
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.25f);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.25f);
            return m;
        }

        static Material InkMaterial()
        {
            var rp = GraphicsSettings.currentRenderPipeline;
            string n = rp != null ? rp.GetType().Name : "";
            Shader sh = null;
            if (n.Contains("Universal")) sh = Shader.Find("Universal Render Pipeline/Unlit");
            else if (n.Contains("HDRenderPipeline") || n.Contains("HighDefinition")) sh = Shader.Find("HDRP/Unlit");
            if (sh == null) sh = Shader.Find("Unlit/Color");
            var m = new Material(sh) { name = "CritterInk" };
            m.color = Color.black;
            return m;
        }

        // ------------------------------------------------------------------ builds

        [MenuItem("Critter Crafter App/Build for Windows")] static void BuildWin() => Build(BuildTarget.StandaloneWindows64);
        [MenuItem("Critter Crafter App/Build for macOS")] static void BuildMac() => Build(BuildTarget.StandaloneOSX);
        [MenuItem("Critter Crafter App/Build for Linux")] static void BuildLinux() => Build(BuildTarget.StandaloneLinux64);
        [MenuItem("Critter Crafter App/Build for Android (.apk)")] static void BuildAndroid() => Build(BuildTarget.Android);

        const string TouchUiPref = "touch-ui";

        /// <summary>Try the phone interface in play mode (a desktop build takes --touch-ui on its command line).</summary>
        [MenuItem("Critter Crafter App/Touch interface on desktop")]
        static void ToggleTouchUi()
        {
            PlayerPrefs.SetInt(TouchUiPref, PlayerPrefs.GetInt(TouchUiPref, 0) == 1 ? 0 : 1);
            PlayerPrefs.Save();
        }

        [MenuItem("Critter Crafter App/Touch interface on desktop", true)]
        static bool ToggleTouchUiCheck()
        {
            Menu.SetChecked("Critter Crafter App/Touch interface on desktop", PlayerPrefs.GetInt(TouchUiPref, 0) == 1);
            return true;
        }

        public const string AndroidId = "com.crittercrafter.app";

        /// <summary>
        /// Player settings for phones and tablets: 64-bit ARM with IL2CPP, every orientation (the interface
        /// rearranges itself for tall, square and wide screens), drawing under notches (it keeps to the safe
        /// area itself) and a plain .apk to install. A release keystore is used when one is given
        /// (-androidKeystoreName, -androidKeystorePass, -androidKeyaliasName, -androidKeyaliasPass, as GameCI passes them).
        /// </summary>
        static void SetUpAndroid(Func<string, string> arg)
        {
#if UNITY_2021_2_OR_NEWER
            var android = NamedBuildTarget.Android;
            PlayerSettings.SetApplicationIdentifier(android, AndroidId);
            PlayerSettings.SetScriptingBackend(android, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetManagedStrippingLevel(android, ManagedStrippingLevel.Low);
#else
            PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, AndroidId);
            PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetManagedStrippingLevel(BuildTargetGroup.Android, ManagedStrippingLevel.Low);
#endif
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            if (PlayerSettings.Android.minSdkVersion < AndroidSdkVersions.AndroidApiLevel26) PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel26;   // Android 8
            PlayerSettings.Android.forceSDCardPermission = true;   // copies to Download on Android 9 and older
            PlayerSettings.Android.renderOutsideSafeArea = true;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToPortrait = true;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            PlayerSettings.Android.bundleVersionCode = VersionCode(PlayerSettings.bundleVersion);
            EditorUserBuildSettings.buildAppBundle = false;

            string keystore = arg("-androidKeystoreName");
            if (!string.IsNullOrEmpty(keystore) && File.Exists(keystore))
            {
                PlayerSettings.Android.useCustomKeystore = true;
                PlayerSettings.Android.keystoreName = Path.GetFullPath(keystore);
                PlayerSettings.Android.keystorePass = arg("-androidKeystorePass") ?? "";
                PlayerSettings.Android.keyaliasName = arg("-androidKeyaliasName") ?? "";
                PlayerSettings.Android.keyaliasPass = arg("-androidKeyaliasPass") ?? "";
            }
            else PlayerSettings.Android.useCustomKeystore = false;   // debug-signed: installs, but can't update a release-signed copy
        }

        /// <summary>1.2.3 -> 10203: Android only installs over a copy with a lower number.</summary>
        public static int VersionCode(string version)
        {
            var parts = (version ?? "").Split('.', '-', '+');
            int Part(int i) => i < parts.Length && int.TryParse(parts[i], out int v) ? Mathf.Clamp(v, 0, 99) : 0;
            return Math.Max(1, Part(0) * 10000 + Part(1) * 100 + Part(2));
        }

        static string ArgOf(string name)
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }

        public static bool Build(BuildTarget target)
        {
            Setup(false);
            string dir, exe;
            switch (target)
            {
                case BuildTarget.StandaloneWindows64: dir = "Builds/Windows"; exe = "Critter Crafter.exe"; break;
                case BuildTarget.StandaloneOSX: dir = "Builds/macOS"; exe = "Critter Crafter.app"; break;
                case BuildTarget.Android: dir = "Builds/Android"; exe = "CritterCrafter.apk"; SetUpAndroid(ArgOf); break;
                default: dir = "Builds/Linux"; exe = "CritterCrafter.x86_64"; break;
            }
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = Path.Combine(dir, exe),
                target = target,
                options = BuildOptions.None,
            });
            bool ok = report.summary.result == BuildResult.Succeeded;
            if (ok) Debug.Log($"Critter Crafter App: built {Path.Combine(dir, exe)} ({report.summary.totalSize / (1024 * 1024)} MB)");
            else Debug.LogError($"Critter Crafter App: build for {target} failed ({report.summary.totalErrors} errors, see above). " +
                                "If the platform is missing, add its Build Support module in Unity Hub.");
            if (ok && !Application.isBatchMode) EditorUtility.RevealInFinder(dir);
            return ok;
        }

        /// <summary>For batch mode: -target win|mac|linux (default: the platform Unity runs on).</summary>
        public static void BuildFromCommandLine()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-target");
            string t = i >= 0 && i + 1 < args.Length ? args[i + 1].ToLowerInvariant()
                     : Application.platform == RuntimePlatform.OSXEditor ? "mac" : Application.platform == RuntimePlatform.LinuxEditor ? "linux" : "win";
            var target = t.StartsWith("and") ? BuildTarget.Android : t.StartsWith("mac") || t == "osx" ? BuildTarget.StandaloneOSX : t.StartsWith("lin") ? BuildTarget.StandaloneLinux64 : BuildTarget.StandaloneWindows64;
            EditorApplication.Exit(Build(target) ? 0 : 1);
        }

        /// <summary>
        /// For GameCI's unity-builder (buildMethod). It passes -buildTarget and -customBuildPath; the player is
        /// written exactly there so the action can pick it up.
        /// </summary>
        public static void BuildForCI()
        {
            var args = Environment.GetCommandLineArgs();
            string Arg(string name)
            {
                int i = Array.IndexOf(args, name);
                return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
            }
            var target = EditorUserBuildSettings.activeBuildTarget;
            string t = Arg("-buildTarget");
            if (!string.IsNullOrEmpty(t) && Enum.TryParse(t, true, out BuildTarget parsed)) target = parsed;
            string path = Arg("-customBuildPath");
            if (string.IsNullOrEmpty(path))
                path = Path.Combine("Builds", target.ToString(), target == BuildTarget.StandaloneWindows64 ? "Critter Crafter.exe"
                                                               : target == BuildTarget.StandaloneOSX ? "Critter Crafter.app"
                                                               : target == BuildTarget.Android ? "CritterCrafter.apk" : "CritterCrafter.x86_64");
            if (target == BuildTarget.Android && !path.EndsWith(".apk", StringComparison.OrdinalIgnoreCase)) path += ".apk";

            Setup(false);
            if (target == BuildTarget.Android) SetUpAndroid(Arg);
            AssetDatabase.Refresh();
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = path,
                target = target,
                options = BuildOptions.None,
            });
            var sum = report.summary;
            bool ok = sum.result == BuildResult.Succeeded;
            Console.WriteLine(ok ? $"Critter Crafter App: built {path}" : $"Critter Crafter App: build for {target} failed ({sum.totalErrors} errors)");
            // GameCI checks the log for this block and for the "Build succeeded!" line (same text as its own build script).
            string eol = Environment.NewLine;
            Console.WriteLine($"{eol}###########################{eol}#      Build results      #{eol}###########################{eol}{eol}" +
                              $"Duration: {sum.totalTime}{eol}Warnings: {sum.totalWarnings}{eol}Errors: {sum.totalErrors}{eol}Size: {sum.totalSize} bytes{eol}");
            Console.WriteLine(ok ? "Build succeeded!" : $"Build failed! ({sum.result})");
            EditorApplication.Exit(ok ? 0 : 101);
        }
    }
}
