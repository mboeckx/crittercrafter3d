using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace CritterCrafter.App
{
    /// <summary>
    /// The parts of the auto updater that don't need Unity: reading a GitHub release, comparing versions,
    /// picking the download for this platform, finding the app in an unpacked download, and writing the
    /// small script that swaps the files once the app has closed. Covered by the headless tests.
    /// </summary>
    public static class Updater
    {
        /// <summary>Where releases are published (GitHub owner/repository). Releases must be public to be seen.</summary>
        public const string Repository = "mboeckx/crittercrafter3d";
        public static string LatestReleaseApi => $"https://api.github.com/repos/{Repository}/releases/latest";
        public static string ReleasesPage => $"https://github.com/{Repository}/releases";

        public enum Platform { Windows, MacOS, Linux }

        /// <summary>Name part of the release zips (see .github/workflows/build.yml): CritterCrafter-&lt;version&gt;-&lt;this&gt;.zip</summary>
        public static string AssetSuffix(Platform p) => p == Platform.Windows ? "Windows" : p == Platform.MacOS ? "macOS" : "Linux";

        public sealed class Asset { public string name, url; public long size; }

        public sealed class Release
        {
            public string tag, name, notes, page;
            public bool prerelease, draft;
            public List<Asset> assets = new List<Asset>();
            public string Version => tag != null && tag.StartsWith("v", StringComparison.OrdinalIgnoreCase) ? tag.Substring(1) : tag;
        }

        /// <summary>Reads the JSON of GitHub's "get a release" API.</summary>
        public static Release ParseRelease(string json)
        {
            if (!(MiniJson.Parse(json) is Dictionary<string, object> o)) throw new FormatException("not a release");
            string S(Dictionary<string, object> d, string k) => d.TryGetValue(k, out var v) ? v as string : null;
            bool B(Dictionary<string, object> d, string k) => d.TryGetValue(k, out var v) && v is bool b && b;
            var r = new Release { tag = S(o, "tag_name"), name = S(o, "name"), notes = S(o, "body"), page = S(o, "html_url"), prerelease = B(o, "prerelease"), draft = B(o, "draft") };
            if (string.IsNullOrEmpty(r.tag)) throw new FormatException("release has no tag");
            if (o.TryGetValue("assets", out var a) && a is List<object> list)
                foreach (var item in list.OfType<Dictionary<string, object>>())
                    r.assets.Add(new Asset { name = S(item, "name"), url = S(item, "browser_download_url"), size = item.TryGetValue("size", out var sz) && sz is double d ? (long)d : 0 });
            return r;
        }

        /// <summary>
        /// Compares versions like 0.5.0, v1.2, 1.0.0-beta.2 (numbers part by part; a version with a pre-release
        /// suffix comes before the same version without one). Returns &lt;0, 0 or &gt;0.
        /// </summary>
        public static int CompareVersions(string a, string b)
        {
            Split(a, out var na, out var pa); Split(b, out var nb, out var pb);
            for (int i = 0; i < Math.Max(na.Count, nb.Count); i++)
            {
                int x = i < na.Count ? na[i] : 0, y = i < nb.Count ? nb[i] : 0;
                if (x != y) return x.CompareTo(y);
            }
            if (pa == pb) return 0;
            if (pa == null) return 1;
            if (pb == null) return -1;
            return string.CompareOrdinal(pa, pb);
        }

        static void Split(string v, out List<int> numbers, out string pre)
        {
            v = (v ?? "").Trim();
            if (v.StartsWith("v", StringComparison.OrdinalIgnoreCase)) v = v.Substring(1);
            int dash = v.IndexOfAny(new[] { '-', '+' });
            pre = dash >= 0 && v[dash] == '-' ? v.Substring(dash + 1) : null;
            if (dash >= 0) v = v.Substring(0, dash);
            numbers = v.Split('.').Select(p => int.TryParse(p, NumberStyles.None, CultureInfo.InvariantCulture, out int n) ? n : 0).ToList();
        }

        /// <summary>True if the release is a newer, published, non-test version than the running one.</summary>
        public static bool IsUpdate(Release r, string currentVersion) =>
            r != null && !r.draft && !r.prerelease && CompareVersions(r.Version, currentVersion) > 0;

        /// <summary>The release's zip for this platform, or null.</summary>
        public static Asset PickAsset(Release r, Platform p)
        {
            string suffix = "-" + AssetSuffix(p) + ".zip";
            return r.assets.FirstOrDefault(a => a.name != null && a.url != null && a.name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// Finds the app in an unpacked download: the folder holding it, and its name in that folder
        /// (Windows: the .exe next to its _Data folder; macOS: the .app; Linux: the .x86_64 next to its _Data).
        /// A zip that wraps everything in one folder is looked into. Returns false if there is no app.
        /// </summary>
        public static bool FindApp(string root, Platform p, out string folder, out string app)
        {
            folder = root; app = null;
            for (int depth = 0; depth < 3; depth++)
            {
                app = AppIn(folder, p);
                if (app != null) return true;
                var dirs = Directory.GetDirectories(folder);
                if (dirs.Length != 1 || Directory.GetFiles(folder).Length > 0) return false;
                folder = dirs[0];
            }
            return false;
        }

        static string AppIn(string dir, Platform p)
        {
            if (p == Platform.MacOS)
                return Directory.GetDirectories(dir, "*.app").Select(Path.GetFileName).OrderBy(n => n).FirstOrDefault();
            string pattern = p == Platform.Windows ? "*.exe" : "*.x86_64";
            return Directory.GetFiles(dir, pattern).Select(Path.GetFileName)
                .Where(n => Directory.Exists(Path.Combine(dir, Path.GetFileNameWithoutExtension(n) + "_Data")))
                .OrderBy(n => n).FirstOrDefault();
        }

        /// <summary>
        /// Script that waits for the running app (process id) to close, copies the new files over the
        /// installed ones, starts the new app with --updated (or the old one with --update-failed if copying
        /// failed) and removes the download. sourceFolder/app come from FindApp; installFolder holds the
        /// running app (macOS: the folder holding the .app).
        /// </summary>
        public static string InstallScript(Platform p, int processId, string sourceFolder, string app, string installFolder, string oldApp, string cleanup)
        {
            var sb = new StringBuilder();
            if (p == Platform.Windows)
            {
                string Q(string s) => s.Replace("%", "%%");
                sb.Append("@echo off\r\n");
                sb.Append("chcp 65001 >NUL\r\n");
                sb.Append($"set \"SRC={Q(sourceFolder)}\"\r\n");
                sb.Append($"set \"DST={Q(installFolder)}\"\r\n");
                sb.Append($"set \"CLEAN={Q(cleanup)}\"\r\n");
                sb.Append(":wait\r\n");
                sb.Append($"tasklist /NH /FI \"PID eq {processId}\" 2>NUL | find \" {processId} \" >NUL\r\n");
                sb.Append("if not errorlevel 1 (\r\n  ping -n 2 127.0.0.1 >NUL\r\n  goto wait\r\n)\r\n");
                // robocopy exit codes below 8 mean success; retry a little in case a file is still held
                sb.Append("robocopy \"%SRC%\" \"%DST%\" /E /R:10 /W:1 /NFL /NDL /NJH /NJS /NP >NUL\r\n");
                sb.Append("if errorlevel 8 goto failed\r\n");
                sb.Append($"start \"\" \"%DST%\\{Q(app)}\" --updated\r\n");
                // the script lives in the folder it removes, so removing and leaving go on one line
                sb.Append("(rmdir /S /Q \"%CLEAN%\" >NUL 2>&1) & exit /b 0\r\n");
                sb.Append(":failed\r\n");
                sb.Append($"start \"\" \"%DST%\\{Q(oldApp)}\" --update-failed\r\n");
                sb.Append("exit /b 1\r\n");
                return sb.ToString();
            }

            string S(string s) => "'" + s.Replace("'", "'\\''") + "'";
            sb.Append("#!/bin/sh\n");
            sb.Append($"SRC={S(sourceFolder)}\nDST={S(installFolder)}\nCLEAN={S(cleanup)}\n");
            sb.Append($"while kill -0 {processId} 2>/dev/null; do sleep 0.5; done\n");
            if (p == Platform.MacOS)
            {
                // swap the whole bundle, keeping the old one until the new one is in place
                sb.Append($"NEW=\"$DST\"/{S(app)}\nOLD=\"$DST\"/{S(oldApp)}\n");
                sb.Append("rm -rf \"$OLD.old\"\n");
                sb.Append("if mv \"$OLD\" \"$OLD.old\" && ditto \"$SRC\"/" + S(app) + " \"$NEW\"; then\n");
                sb.Append("  rm -rf \"$OLD.old\"\n  xattr -dr com.apple.quarantine \"$NEW\" 2>/dev/null\n  open \"$NEW\" --args --updated\n");
                sb.Append("else\n  rm -rf \"$NEW\"; mv \"$OLD.old\" \"$OLD\"\n  open \"$OLD\" --args --update-failed\nfi\n");
            }
            else
            {
                sb.Append("if cp -Rf \"$SRC\"/. \"$DST\"/; then\n");
                sb.Append($"  chmod +x \"$DST\"/{S(app)}\n");
                sb.Append($"  nohup \"$DST\"/{S(app)} --updated >/dev/null 2>&1 &\n");
                sb.Append("else\n");
                sb.Append($"  nohup \"$DST\"/{S(oldApp)} --update-failed >/dev/null 2>&1 &\n");
                sb.Append("fi\n");
            }
            sb.Append("rm -rf \"$CLEAN\"\n");
            return sb.ToString();
        }

        public static string ScriptName(Platform p) => p == Platform.Windows ? "install-update.cmd" : "install-update.sh";

        /// <summary>True if files can be written in the folder (an app installed for all users may not be).</summary>
        public static bool CanWrite(string folder)
        {
            try
            {
                var probe = Path.Combine(folder, ".critter-update-probe");
                File.WriteAllText(probe, "");
                File.Delete(probe);
                return true;
            }
            catch { return false; }
        }
    }

    /// <summary>A small JSON reader: objects become Dictionary&lt;string, object&gt;, arrays List&lt;object&gt;, numbers double.</summary>
    public static class MiniJson
    {
        public static object Parse(string json)
        {
            int i = 0;
            var v = Value(json, ref i);
            Ws(json, ref i);
            if (i != json.Length) throw new FormatException("trailing characters at " + i);
            return v;
        }

        static void Ws(string s, ref int i) { while (i < s.Length && char.IsWhiteSpace(s[i])) i++; }

        static object Value(string s, ref int i)
        {
            Ws(s, ref i);
            if (i >= s.Length) throw new FormatException("unexpected end");
            char c = s[i];
            if (c == '{')
            {
                var d = new Dictionary<string, object>();
                i++; Ws(s, ref i);
                if (i < s.Length && s[i] == '}') { i++; return d; }
                while (true)
                {
                    Ws(s, ref i);
                    var key = Str(s, ref i);
                    Ws(s, ref i);
                    Expect(s, ref i, ':');
                    d[key] = Value(s, ref i);
                    Ws(s, ref i);
                    if (i < s.Length && s[i] == ',') { i++; continue; }
                    Expect(s, ref i, '}');
                    return d;
                }
            }
            if (c == '[')
            {
                var l = new List<object>();
                i++; Ws(s, ref i);
                if (i < s.Length && s[i] == ']') { i++; return l; }
                while (true)
                {
                    l.Add(Value(s, ref i));
                    Ws(s, ref i);
                    if (i < s.Length && s[i] == ',') { i++; continue; }
                    Expect(s, ref i, ']');
                    return l;
                }
            }
            if (c == '"') return Str(s, ref i);
            if (Word(s, ref i, "true")) return true;
            if (Word(s, ref i, "false")) return false;
            if (Word(s, ref i, "null")) return null;
            int start = i;
            while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++;
            if (i == start) throw new FormatException("unexpected '" + c + "' at " + i);
            return double.Parse(s.Substring(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture);
        }

        static bool Word(string s, ref int i, string w)
        {
            if (string.CompareOrdinal(s, i, w, 0, w.Length) != 0) return false;
            i += w.Length; return true;
        }

        static void Expect(string s, ref int i, char c)
        {
            if (i >= s.Length || s[i] != c) throw new FormatException($"expected '{c}' at {i}");
            i++;
        }

        static string Str(string s, ref int i)
        {
            Expect(s, ref i, '"');
            var sb = new StringBuilder();
            while (true)
            {
                if (i >= s.Length) throw new FormatException("unterminated string");
                char c = s[i++];
                if (c == '"') return sb.ToString();
                if (c != '\\') { sb.Append(c); continue; }
                char e = s[i++];
                switch (e)
                {
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'u': sb.Append((char)int.Parse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture)); i += 4; break;
                    default: sb.Append(e); break;
                }
            }
        }
    }
}
