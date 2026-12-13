using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;
using Debug = UnityEngine.Debug;

namespace CritterCrafter.App
{
    /// <summary>
    /// Auto updater: looks for a newer release on GitHub (at start, at most twice a day, and on request),
    /// shows a banner, downloads this platform's zip, and restarts into the new version. The files are
    /// swapped by a small script once the app has closed, since a running program can't replace itself.
    /// Settings and version are in the export step.
    /// </summary>
    public partial class CritterApp
    {
        enum UpdateState { Idle, Checking, UpToDate, Available, Downloading, Unpacking, Ready, Failed }

        const string AutoCheckKey = "update-auto-check", LastCheckKey = "update-last-check", SkipVersionKey = "update-skip-version";
        UpdateState _upd;
        Updater.Release _updRelease;
        Updater.Asset _updAsset;
        string _updMessage, _updSource, _updApp;
        UnityWebRequest _updRequest;
        bool _updManual;

        static string UpdateFolder => Path.Combine(Application.temporaryCachePath, "update");

        static Updater.Platform? CurrentPlatform
        {
            get
            {
                switch (Application.platform)
                {
                    case RuntimePlatform.WindowsPlayer: case RuntimePlatform.WindowsEditor: return Updater.Platform.Windows;
                    case RuntimePlatform.OSXPlayer: case RuntimePlatform.OSXEditor: return Updater.Platform.MacOS;
                    case RuntimePlatform.LinuxPlayer: case RuntimePlatform.LinuxEditor: return Updater.Platform.Linux;
                    default: return null;
                }
            }
        }

        bool AutoCheck
        {
            get => PlayerPrefs.GetInt(AutoCheckKey, 1) == 1;
            set { PlayerPrefs.SetInt(AutoCheckKey, value ? 1 : 0); PlayerPrefs.Save(); }
        }

        /// <summary>Called once at start: reports how a previous update went, tidies up, checks if it's time.</summary>
        void StartUpdater()
        {
            var args = Environment.GetCommandLineArgs();
            if (Array.IndexOf(args, "--updated") >= 0) Toast("updated to version " + Application.version);
            else if (Array.IndexOf(args, "--update-failed") >= 0) Toast("the update could not be installed, so this is still version " + Application.version + ". You can download it from the releases page.", true);
            try { if (Directory.Exists(UpdateFolder)) Directory.Delete(UpdateFolder, true); } catch (Exception ex) { Debug.LogWarning("update folder: " + ex.Message); }

            if (!AutoCheck || Application.isEditor) return;
            long.TryParse(PlayerPrefs.GetString(LastCheckKey, "0"), out long last);
            if ((DateTime.UtcNow - new DateTime(Math.Max(0, last), DateTimeKind.Utc)).TotalHours >= 12) CheckForUpdates(false);
        }

        void CheckForUpdates(bool manual)
        {
            if (_upd == UpdateState.Checking || _upd == UpdateState.Downloading || _upd == UpdateState.Unpacking) return;
            _upd = UpdateState.Checking; _updManual = manual; _updMessage = null;
            var req = UnityWebRequest.Get(Updater.LatestReleaseApi);
            req.SetRequestHeader("Accept", "application/vnd.github+json");
            req.SetRequestHeader("User-Agent", "CritterCrafter-Updater");
            req.timeout = 20;
            req.SendWebRequest().completed += _ => OnUpdateChecked(req);
        }

        void OnUpdateChecked(UnityWebRequest req)
        {
            try
            {
                PlayerPrefs.SetString(LastCheckKey, DateTime.UtcNow.Ticks.ToString()); PlayerPrefs.Save();
                if (req.result != UnityWebRequest.Result.Success)
                {
                    _upd = UpdateState.Failed;
                    _updMessage = req.responseCode == 404
                        ? "No published release was found. Releases have to be public for the app to see them."
                        : "Could not reach GitHub: " + req.error;
                    if (_updManual) Toast(_updMessage, true);
                    return;
                }
                var r = Updater.ParseRelease(req.downloadHandler.text);
                _updRelease = r;
                _updAsset = CurrentPlatform is Updater.Platform p ? Updater.PickAsset(r, p) : null;
                if (Updater.IsUpdate(r, Application.version))
                {
                    // a version the user chose to skip only comes back when they check by hand
                    _upd = !_updManual && PlayerPrefs.GetString(SkipVersionKey, "") == r.Version ? UpdateState.Idle : UpdateState.Available;
                    _updMessage = $"Version {r.Version} is available (you have {Application.version}).";
                }
                else
                {
                    _upd = UpdateState.UpToDate;
                    _updMessage = $"You have the latest version ({Application.version}).";
                    if (_updManual) Toast(_updMessage);
                }
            }
            catch (Exception ex)
            {
                _upd = UpdateState.Failed;
                _updMessage = "Could not read the release information: " + ex.Message;
                if (_updManual) Toast(_updMessage, true);
            }
            finally { req.Dispose(); }
        }

        /// <summary>"update now": download and unpack, then restart (after asking about unsaved work).</summary>
        void StartUpdate()
        {
            if (_updRelease == null) return;
            if (Application.platform == RuntimePlatform.Android)
            {
                // Android installs apps itself: the new .apk is on the release page
                Application.OpenURL(_updRelease.page ?? Updater.ReleasesPage);
                Toast("download the Android .apk from the page that just opened and open it to update", false);
                _upd = UpdateState.Idle;
                return;
            }
            if (Application.isEditor || _updAsset == null || CurrentPlatform == null)
            {
                // nothing to install here: show the release instead
                Application.OpenURL(_updRelease.page ?? Updater.ReleasesPage);
                if (_updAsset == null && !Application.isEditor) Toast("this release has no download for your system; opened the releases page", true);
                return;
            }
            var platform = CurrentPlatform.Value;
            if (!Updater.CanWrite(InstallFolder(platform)))
            {
                Application.OpenURL(_updRelease.page ?? Updater.ReleasesPage);
                Toast("the app's folder can't be written to (installed for all users?), so download the new version from the page that just opened", true);
                return;
            }
            try { if (Directory.Exists(UpdateFolder)) Directory.Delete(UpdateFolder, true); Directory.CreateDirectory(UpdateFolder); }
            catch (Exception ex) { Fail("could not prepare the download: " + ex.Message); return; }

            string zip = Path.Combine(UpdateFolder, _updAsset.name);
            _updRequest = new UnityWebRequest(_updAsset.url, UnityWebRequest.kHttpVerbGET)
            {
                downloadHandler = new DownloadHandlerFile(zip) { removeFileOnAbort = true },
                timeout = 0,
            };
            _updRequest.SetRequestHeader("User-Agent", "CritterCrafter-Updater");
            _upd = UpdateState.Downloading;
            var req = _updRequest;
            req.SendWebRequest().completed += _ => OnUpdateDownloaded(req, zip, platform);
        }

        async void OnUpdateDownloaded(UnityWebRequest req, string zip, Updater.Platform platform)
        {
            bool ok = req.result == UnityWebRequest.Result.Success;
            string error = req.error;
            req.Dispose();
            if (_updRequest == req) _updRequest = null;
            if (_upd != UpdateState.Downloading) return; // cancelled
            if (!ok) { Fail("the download failed: " + error); return; }

            _upd = UpdateState.Unpacking;
            string unpacked = Path.Combine(UpdateFolder, "new");
            try
            {
                var found = await Task.Run(() =>
                {
                    if (platform == Updater.Platform.MacOS)
                    {
                        // ditto keeps the bundle's symlinks and permissions, which a plain unzip would lose
                        Directory.CreateDirectory(unpacked);
                        using (var p = Process.Start(new ProcessStartInfo("/usr/bin/ditto", $"-x -k \"{zip}\" \"{unpacked}\"") { UseShellExecute = false, CreateNoWindow = true }))
                        {
                            p.WaitForExit();
                            if (p.ExitCode != 0) throw new IOException("ditto could not unpack the download");
                        }
                    }
                    else ZipFile.ExtractToDirectory(zip, unpacked);
                    File.Delete(zip);
                    return Updater.FindApp(unpacked, platform, out var folder, out var app) ? (folder, app) : (null, null);
                });
                if (found.folder == null) { Fail("the download doesn't contain the app"); return; }
                _updSource = found.folder; _updApp = found.app;
                _upd = UpdateState.Ready;
                InstallUpdate();
            }
            catch (Exception ex) { Fail("could not unpack the update: " + ex.Message); }
        }

        void CancelUpdate()
        {
            if (_upd == UpdateState.Downloading) { _upd = UpdateState.Available; _updRequest?.Abort(); }
        }

        /// <summary>Asks about unsaved work, then hands over to the install script and quits.</summary>
        void InstallUpdate()
        {
            if (_upd != UpdateState.Ready) return;
            ConfirmDiscard(() =>
            {
                try
                {
                    var platform = CurrentPlatform.Value;
                    string folder = InstallFolder(platform), oldApp = RunningAppName(platform);
                    string script = Path.Combine(UpdateFolder, Updater.ScriptName(platform));
                    string text = Updater.InstallScript(platform, Process.GetCurrentProcess().Id, _updSource, _updApp, folder, oldApp, UpdateFolder);
                    File.WriteAllText(script, text, new System.Text.UTF8Encoding(false));
                    var psi = platform == Updater.Platform.Windows
                        ? new ProcessStartInfo("cmd.exe", "/c \"\"" + script + "\"\"")
                        : new ProcessStartInfo("/bin/sh", "\"" + script + "\"");
                    psi.UseShellExecute = false; psi.CreateNoWindow = true;
                    Process.Start(psi);
                    _quitConfirmed = true;
                    Application.Quit();
                }
                catch (Exception ex) { Fail("could not start the installer: " + ex.Message); }
            });
        }

        void Fail(string message)
        {
            _upd = UpdateState.Failed;
            _updMessage = message;
            Toast(message, true);
        }

        /// <summary>The folder holding the running app (on macOS: the folder holding the .app bundle).</summary>
        static string InstallFolder(Updater.Platform p)
        {
            var data = new DirectoryInfo(Application.dataPath); // <app>_Data, or <name>.app/Contents on macOS
            return p == Updater.Platform.MacOS ? data.Parent?.Parent?.FullName : data.Parent?.FullName;
        }

        static string RunningAppName(Updater.Platform p)
        {
            var data = new DirectoryInfo(Application.dataPath);
            if (p == Updater.Platform.MacOS) return data.Parent?.Name;
            string name = data.Name.EndsWith("_Data") ? data.Name.Substring(0, data.Name.Length - 5) : Application.productName;
            return name + (p == Updater.Platform.Windows ? ".exe" : ".x86_64");
        }

        // ------------------------------------------------------------------ interface

        /// <summary>Banner in the top right of the view while there is news about an update.</summary>
        void DrawUpdateBanner()
        {
            if (_upd != UpdateState.Available && _upd != UpdateState.Downloading && _upd != UpdateState.Unpacking && _upd != UpdateState.Ready) return;
            float w = Mathf.Min(470f, _vp.Area.width - 20f);
            var r = Ui.Touch ? new Rect(_vp.Area.xMax - w - 10, _vp.Area.y + 62, w, 112) : new Rect(_vp.Area.xMax - w - 10, _vp.Area.y + 44, w, 64);
            Ui.Rect(r, Ui.Paper);
            Ui.Rect(new Rect(r.x, r.y, 3, r.height), Ui.Clay);
            Ui.Outline(r, Ui.Muted);
            GUILayout.BeginArea(new Rect(r.x + 12, r.y + 6, r.width - 20, r.height - 10));
            switch (_upd)
            {
                case UpdateState.Available:
                    GUILayout.Label($"Critter Crafter {_updRelease.Version} is available (you have {Application.version})", Ui.Touch ? new GUIStyle(Ui.Label) { wordWrap = true } : Ui.Label);
                    GUILayout.BeginHorizontal();
                    if (Ui.PrimaryBtn(_updAsset != null && !Application.isEditor ? "update now" : "get it")) StartUpdate();
                    if (!Ui.Touch && Ui.Btn("what's new")) Application.OpenURL(_updRelease.page ?? Updater.ReleasesPage);
                    if (Ui.Btn("later")) _upd = UpdateState.Idle;
                    if (Ui.Btn(Ui.Touch ? "skip it" : "skip this version")) { PlayerPrefs.SetString(SkipVersionKey, _updRelease.Version); PlayerPrefs.Save(); _upd = UpdateState.Idle; }
                    GUILayout.EndHorizontal();
                    break;
                case UpdateState.Downloading:
                    float progress = _updRequest != null ? _updRequest.downloadProgress : 0f;
                    long total = _updAsset?.size ?? 0;
                    GUILayout.Label($"downloading {_updRelease.Version}...  {progress * 100f:0}%" + (total > 0 ? $"  of {total / (1024f * 1024f):0} MB" : ""), Ui.Label);
                    GUILayout.BeginHorizontal();
                    var bar = GUILayoutUtility.GetRect(10, 8, GUILayout.ExpandWidth(true));
                    bar.y += 8;
                    Ui.Rect(bar, Ui.Track);
                    Ui.Rect(new Rect(bar.x, bar.y, bar.width * Mathf.Clamp01(progress), bar.height), Ui.Clay);
                    if (Ui.Btn("cancel", GUILayout.Width(70))) CancelUpdate();
                    GUILayout.EndHorizontal();
                    break;
                case UpdateState.Unpacking:
                    GUILayout.Label("unpacking the update...", Ui.Label);
                    break;
                case UpdateState.Ready:
                    GUILayout.Label($"version {_updRelease.Version} is ready: the app restarts to install it", Ui.Label);
                    GUILayout.BeginHorizontal();
                    if (Ui.PrimaryBtn("restart now")) InstallUpdate();
                    GUILayout.EndHorizontal();
                    break;
            }
            GUILayout.EndArea();
            // clicks on the banner itself don't reach the view underneath
            if (Event.current.type == EventType.MouseDown && r.Contains(Event.current.mousePosition)) Event.current.Use();
        }

        /// <summary>Version and update settings, in the export step.</summary>
        void DrawUpdateSettings()
        {
            Ui.Section("updates");
            GUILayout.Label("version " + Application.version, Ui.Label);
            AutoCheck = Ui.Toggle("check for updates when the app starts", AutoCheck);
            GUILayout.BeginHorizontal();
            GUI.enabled = _upd != UpdateState.Checking && _upd != UpdateState.Downloading && _upd != UpdateState.Unpacking;
            if (Ui.Btn(_upd == UpdateState.Checking ? "checking..." : "check now")) CheckForUpdates(true);
            GUI.enabled = true;
            if (Ui.Btn("releases page")) Application.OpenURL(Updater.ReleasesPage);
            GUILayout.EndHorizontal();
            if (_upd == UpdateState.Idle && _updRelease != null && Updater.IsUpdate(_updRelease, Application.version))
            {
                if (Ui.Btn($"update to {_updRelease.Version}")) _upd = UpdateState.Available;
            }
            if (!string.IsNullOrEmpty(_updMessage)) Ui.Note(_updMessage);
        }
    }
}
