using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace CritterCrafter.App
{
    /// <summary>
    /// "gif" button: records an animated GIF from the current view. In the animate step it records one pass
    /// of the current clip; everywhere else the camera circles the creature once.
    /// </summary>
    public partial class CritterApp
    {
        static readonly int[] GifWidths = { 320, 480, 640, 800 };
        static readonly int[] GifRates = { 10, 15, 20, 30 };
        readonly GifCapture.Settings _gifSettings = new GifCapture.Settings();
        bool _gifBusy, _gifGrid;
        string _lastGifPath;

        bool GifRecordsClip => _step == Step.Animate && Clip != null && M.bones.Count > 1;

        void DrawGifSettings()
        {
            Ui.Section("animated gif");
            Ui.Note("The gif button in the top bar records the view as it is. In the animate step it records one pass of the current clip; in the other steps the camera goes once around the creature.");
            _gifSettings.width = GifWidths[Ui.LabeledChoice("width", Mathf.Max(0, Array.IndexOf(GifWidths, _gifSettings.width)), "320", "480", "640", "800")];
            _gifSettings.fps = GifRates[Ui.LabeledChoice("frames / s", Mathf.Max(0, Array.IndexOf(GifRates, _gifSettings.fps)), "10", "15", "20", "30")];
            _gifSettings.turntableSeconds = Mathf.Round(Ui.Slider("turn time (s)", _gifSettings.turntableSeconds, 1f, 10f) * 2f) / 2f;
            _gifGrid = Ui.Toggle("show the floor grid", _gifGrid);
            GUI.enabled = !_gifBusy;
            if (Ui.Btn(_gifBusy ? "saving gif..." : "record turntable gif")) CaptureGif(false);
            GUI.enabled = !_gifBusy && Clip != null && M.bones.Count > 1;
            if (Ui.Btn("record gif of clip: " + (Clip?.name ?? "-"))) CaptureGif(true);
            GUI.enabled = true;
            if (_lastGifPath != null) Ui.Note("Last gif: " + _lastGifPath);
        }

        /// <summary>The top-bar button: a key with a small record dot.</summary>
        void GifButton(Rect r)
        {
            string tip = GifRecordsClip ? "Record the current clip as an animated GIF" : "Record a turntable GIF of the creature";
            GUI.enabled = !_gifBusy;
            if (GUI.Button(r, new GUIContent("     gif", tip), Ui.Button)) CaptureGif(GifRecordsClip);
            GUI.enabled = true;
            var c = new Vector2(r.x + 15, r.center.y);
            Ui.Dot(c, 6f, _gifBusy ? Ui.Muted : new Color(0.85f, 0.2f, 0.15f));
            Ui.Dot(c, 2.5f, Ui.Paper);
        }

        async void CaptureGif(bool clip)
        {
            if (_gifBusy || _preview?.Root == null || _vp.Cam == null) return;
            if (_preview.Current == null || _preview.Current.mesh.VertexCount == 0) { Toast("there is nothing to record yet", true); return; }
            _gifBusy = true;
            int w = _gifSettings.width, h = GifCapture.HeightFor(_vp.Cam, w), fps = _gifSettings.fps;
            var c = clip ? Clip : null;
            int count = Mathf.Clamp(Mathf.RoundToInt((c != null ? c.length : _gifSettings.turntableSeconds) * fps), 2, 300);
            bool gridWas = _grid != null && _grid.activeSelf;
            float time = _time;
            List<Color32[]> frames;
            try
            {
                if (_grid != null) _grid.SetActive(_gifGrid);
                var rest = new Dictionary<int, BonePose>();
                frames = GifCapture.Render(_vp.Cam, _preview.Root, w, h, count, (i, cam) =>
                {
                    if (c != null)
                    {
                        // a looping clip leaves out its last frame, which is the same as the first
                        float t = c.length * i / (c.loop ? count : Math.Max(1, count - 1));
                        var pose = new Dictionary<int, BonePose>();
                        foreach (var b in M.bones) pose[b.id] = AnimSampler.Sample(c, b.id, t);
                        _preview.ApplyPose(pose, null);
                    }
                    else
                    {
                        if (i == 0) _preview.ApplyPose(rest, null);
                        GifCapture.Orbit(cam, _vp.Cam, _vp.Pivot, 360f * i / count);
                    }
                });
            }
            catch (Exception ex) { Toast("could not record: " + ex.Message, true); _gifBusy = false; return; }
            finally
            {
                if (_grid != null) _grid.SetActive(gridWas);
                _time = time; _anim = null; _posed = true; // the normal preview pose comes back on the next frame
            }

            string name = Files.SafeName(_name) + (c != null ? "-" + Files.SafeName(c.name) : "-turntable") + DateTime.Now.ToString("-yyyyMMdd-HHmmss") + ".gif";
            try
            {
                Toast($"saving gif ({count} frames)...");
                string path = await System.Threading.Tasks.Task.Run(() =>
                {
                    var bytes = GifWriter.Encode(frames, w, h, Mathf.Max(2, Mathf.RoundToInt(100f / fps)), bottomUp: true);
                    Directory.CreateDirectory(Files.Exports);
                    var p = Path.Combine(Files.Exports, name);
                    File.WriteAllBytes(p, bytes);
                    return p;
                });
                _lastGifPath = path;
                string shared = AndroidFiles.CopyToDownloads(path);
                Toast(shared != null ? "saved " + shared : "saved " + Path.GetFileName(path) + " in your exports folder");
            }
            catch (Exception ex) { Toast("could not save the gif: " + ex.Message, true); }
            finally { _gifBusy = false; }
        }
    }
}
