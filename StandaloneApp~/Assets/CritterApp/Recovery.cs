using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace CritterCrafter.App
{
    /// <summary>
    /// Crash recovery files, kept apart from Unity so the headless tests cover them. While a creature has
    /// unsaved changes the app writes it every few seconds to autosave-&lt;process id&gt;.critter in the recovery
    /// folder, and deletes that file when the work is saved, thrown away, or the app closes normally. A file
    /// whose process is no longer running is left over from a crash (or a forced close): the next start offers
    /// to restore it. Several windows of the app each keep their own file.
    /// </summary>
    public static class Recovery
    {
        const string Magic = "critter-recovery 1";

        public sealed class Entry
        {
            public int pid;
            public string file;           // the recovery file itself
            public string name;           // the creature's name when it was written
            public string originalPath;   // the .critter it was opened from or saved to (null: never saved)
            public DateTime savedUtc;
            public string modelJson;      // the creature, as a normal .critter file's contents
        }

        public static string FileFor(string folder, int pid) => Path.Combine(folder, "autosave-" + pid + ".critter");

        /// <summary>
        /// Writes the recovery file. The new contents go to a temporary file first and then replace the old
        /// one, so a crash in the middle of writing leaves the previous copy intact.
        /// </summary>
        public static void Write(string folder, int pid, string modelJson, string name, string originalPath, DateTime utcNow)
        {
            Directory.CreateDirectory(folder);
            string path = FileFor(folder, pid), tmp = path + ".tmp";
            var sb = new StringBuilder(modelJson.Length + 256);
            sb.Append(Magic).Append('\n');
            sb.Append(utcNow.Ticks.ToString(CultureInfo.InvariantCulture)).Append('\n');
            sb.Append(OneLine(name)).Append('\n');
            sb.Append(OneLine(originalPath ?? "")).Append('\n');
            sb.Append(modelJson);
            File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(tmp, path, null);
            else File.Move(tmp, path);
        }

        /// <summary>Deletes this process's recovery file (after a save, a discard, or a normal close).</summary>
        public static void Clear(string folder, int pid)
        {
            string path = FileFor(folder, pid);
            TryDelete(path);
            TryDelete(path + ".tmp");
        }

        public static Entry Read(string file)
        {
            string text = File.ReadAllText(file, Encoding.UTF8);
            var lines = new string[4];
            int at = 0;
            for (int i = 0; i < 4; i++)
            {
                int nl = text.IndexOf('\n', at);
                if (nl < 0) throw new FormatException("not a recovery file");
                lines[i] = text.Substring(at, nl - at).TrimEnd('\r');
                at = nl + 1;
            }
            if (lines[0] != Magic) throw new FormatException("not a recovery file");
            return new Entry
            {
                file = file,
                pid = PidOf(file),
                savedUtc = new DateTime(long.Parse(lines[1], CultureInfo.InvariantCulture), DateTimeKind.Utc),
                name = lines[2],
                originalPath = lines[3].Length > 0 ? lines[3] : null,
                modelJson = text.Substring(at),
            };
        }

        /// <summary>
        /// Recovery files left behind by app windows that are no longer running, newest first. Files that
        /// can't be read are deleted; <paramref name="isRunning"/> tells whether a process id is still alive.
        /// </summary>
        public static List<Entry> FindLeftOver(string folder, int ownPid, Func<int, bool> isRunning)
        {
            var found = new List<Entry>();
            if (!Directory.Exists(folder)) return found;
            foreach (var f in Directory.GetFiles(folder, "autosave-*.critter"))
            {
                int pid = PidOf(f);
                if (pid == ownPid || pid > 0 && isRunning(pid)) continue;
                try { found.Add(Read(f)); }
                catch (Exception) { TryDelete(f); }
            }
            found.Sort((a, b) => b.savedUtc.CompareTo(a.savedUtc));
            return found;
        }

        public static void Discard(Entry e) { if (e != null) { TryDelete(e.file); TryDelete(e.file + ".tmp"); } }

        static int PidOf(string file)
        {
            string n = Path.GetFileNameWithoutExtension(file);
            return n.StartsWith("autosave-") && int.TryParse(n.Substring(9), NumberStyles.Integer, CultureInfo.InvariantCulture, out int pid) ? pid : -1;
        }

        static string OneLine(string s) => (s ?? "").Replace('\r', ' ').Replace('\n', ' ');

        static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch (Exception) { }
        }
    }
}
