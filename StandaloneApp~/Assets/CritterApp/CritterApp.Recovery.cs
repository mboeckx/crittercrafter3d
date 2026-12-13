using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace CritterCrafter.App
{
    /// <summary>
    /// Crash recovery: unsaved work is written to a recovery file every few seconds (and straight away when
    /// something goes wrong), the file goes when the work is saved or the app closes normally, and a file left
    /// over from a crash is offered back on the next start. The file handling itself is in <see cref="Recovery"/>.
    /// </summary>
    public partial class CritterApp
    {
        const float AutosaveSeconds = 10f;
        static string RecoveryFolder => Path.Combine(Application.persistentDataPath, "recovery");
        static readonly int Pid = CurrentPid();

        static int CurrentPid()
        {
            try { return System.Diagnostics.Process.GetCurrentProcess().Id; }
            catch (Exception) { return Environment.TickCount & 0x7fffffff; }   // some phones don't say; any number unique to this run does
        }

        int _edits, _editsSaved;          // counts changes, so an unchanged creature isn't written again
        float _nextAutosave;
        bool _hasRecoveryFile, _writingRecovery;
        float _lastEmergencySave = -100f;
        List<Recovery.Entry> _leftOver;

        void StartRecovery()
        {
            Application.quitting += () => { if (!_dirty || _quitConfirmed) ClearRecovery(); };
            Application.logMessageReceived += (msg, stack, type) =>
            {
                // an error may be the start of a crash: keep what there is right now
                if ((type == LogType.Exception || type == LogType.Error) && Time.unscaledTime - _lastEmergencySave > 5f)
                {
                    _lastEmergencySave = Time.unscaledTime;
                    WriteRecovery(true);
                }
            };
            try { _leftOver = Recovery.FindLeftOver(RecoveryFolder, Pid, IsRunning); }
            catch (Exception ex) { Debug.LogWarning("Critter Crafter: could not look for recovery files: " + ex.Message); }
            if (_leftOver != null && _leftOver.Count > 0) _dialog = DialogKind.Recover;
        }

        static bool IsRunning(int pid)
        {
            if (Application.isMobilePlatform) return false;   // one copy of the app at a time, and process ids get reused
            try { return !System.Diagnostics.Process.GetProcessById(pid).HasExited; }
            catch (Exception) { return false; }
        }

        /// <summary>Called every frame: writes unsaved work now and then, and drops the file once it's saved.</summary>
        void RecoveryTick()
        {
            if (!_dirty)
            {
                if (_hasRecoveryFile) ClearRecovery();
                return;
            }
            if (Time.unscaledTime >= _nextAutosave && !Dragging) WriteRecovery(false);
        }

        void OnApplicationFocus(bool focused) { if (!focused) WriteRecovery(false); }
        void OnApplicationPause(bool paused) { if (paused) WriteRecovery(false); }

        void WriteRecovery(bool force)
        {
            if (_writingRecovery || M == null || !_dirty || (!force && _edits == _editsSaved)) return;
            _writingRecovery = true;
            try
            {
                Recovery.Write(RecoveryFolder, Pid, CritterFile.ToJson(M), _name, _path, DateTime.UtcNow);
                _editsSaved = _edits;
                _hasRecoveryFile = true;
            }
            catch (Exception ex) { Debug.LogWarning("Critter Crafter: could not write the recovery file: " + ex.Message); }
            finally { _writingRecovery = false; _nextAutosave = Time.unscaledTime + AutosaveSeconds; }
        }

        void ClearRecovery()
        {
            Recovery.Clear(RecoveryFolder, Pid);
            _hasRecoveryFile = false;
            _editsSaved = _edits;
        }

        void DrawRecoverDialog()
        {
            var e = _leftOver[0];
            GUILayout.Label("restore unsaved work?", Ui.Title);
            string when = e.savedUtc.ToLocalTime().ToString("d MMM yyyy, HH:mm");
            Ui.Note($"Critter Crafter closed without saving \"{e.name}\". The last copy is from {when}." +
                    (e.originalPath != null ? $" It was last saved to {Path.GetFileName(e.originalPath)}; restoring doesn't change that file until you save." : " It was never saved to a file."));
            if (_leftOver.Count > 1) Ui.Note($"{_leftOver.Count - 1} more after this one.");
            GUILayout.FlexibleSpace();
            GUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            if (Ui.Btn("throw it away")) { Recovery.Discard(e); NextLeftOver(); }
            if (Ui.PrimaryBtn("restore"))
            {
                try
                {
                    var m = CritterFile.FromJson(e.modelJson);
                    string path = e.originalPath != null && File.Exists(e.originalPath) ? e.originalPath : null;
                    SetModel(m, path, e.name);
                    _dirty = true; _edits++;
                    WriteRecovery(true);   // our own copy now, before the old one goes
                    Recovery.Discard(e);
                    Toast($"restored \"{e.name}\" from {when}. Save it to keep it.");
                }
                catch (Exception ex) { Toast("could not restore it: " + ex.Message, true); }
                NextLeftOver();
            }
            GUILayout.EndHorizontal();
        }

        void NextLeftOver()
        {
            _leftOver.RemoveAt(0);
            _dialog = _leftOver.Count > 0 ? DialogKind.Recover : (DialogKind?)null;
        }
    }
}
