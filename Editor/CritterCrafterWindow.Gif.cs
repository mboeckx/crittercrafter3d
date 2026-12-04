using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace CritterCrafter.EditorTools
{
    /// <summary>Export tab: record an animated GIF of the creature from the Scene view's angle.</summary>
    public partial class CritterCrafterWindow
    {
        static readonly int[] GifWidths = { 320, 480, 640, 800 };
        static readonly string[] GifWidthNames = { "320", "480", "640", "800" };
        static readonly int[] GifRates = { 10, 15, 20, 30 };
        static readonly string[] GifRateNames = { "10", "15", "20", "30" };
        [SerializeField] int _gifWidth = 480, _gifFps = 20;
        [SerializeField] float _gifTurnSeconds = 4f;

        void DrawGifSection()
        {
            Header("Animated GIF");
            CritterStyles.Note("Records the creature from the Scene view's angle: one pass of a clip, or the camera going once around it.");
            _gifWidth = GifWidths[Mathf.Max(0, EditorGUILayout.Popup("Width", Mathf.Max(0, Array.IndexOf(GifWidths, _gifWidth)), GifWidthNames))];
            _gifFps = GifRates[Mathf.Max(0, EditorGUILayout.Popup("Frames per second", Mathf.Max(0, Array.IndexOf(GifRates, _gifFps)), GifRateNames))];
            _gifTurnSeconds = EditorGUILayout.Slider("Turntable time (s)", _gifTurnSeconds, 1f, 10f);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("record turntable gif")) CaptureGif(null);
                using (new EditorGUI.DisabledScope(Clip == null || M.bones.Count <= 1))
                    if (GUILayout.Button("record gif of clip: " + (Clip?.name ?? "-"))) CaptureGif(Clip);
            }
        }

        void CaptureGif(CritterClip clip)
        {
            var sv = SceneView.lastActiveSceneView;
            if (sv == null || sv.camera == null) { EditorUtility.DisplayDialog("Critter Crafter", "Open a Scene view first: the GIF is recorded from its angle.", "OK"); return; }
            if (_preview?.Root == null || _preview.Current == null || _preview.Current.mesh.VertexCount == 0) { EditorUtility.DisplayDialog("Critter Crafter", "There is nothing to record yet.", "OK"); return; }
            string suffix = clip != null ? "-" + clip.name : "-turntable";
            var path = EditorUtility.SaveFilePanel("Save animated GIF", Application.dataPath, asset.name + suffix, "gif");
            if (string.IsNullOrEmpty(path)) return;

            int w = _gifWidth, h = GifCapture.HeightFor(sv.camera, w), fps = _gifFps;
            int count = Mathf.Clamp(Mathf.RoundToInt((clip != null ? clip.length : _gifTurnSeconds) * fps), 2, 300);
            try
            {
                EditorUtility.DisplayProgressBar("Critter Crafter", "Recording frames...", 0.2f);
                var rest = new Dictionary<int, BonePose>();
                var frames = GifCapture.Render(sv.camera, _preview.Root, w, h, count, (i, cam) =>
                {
                    if (clip != null)
                    {
                        float t = clip.length * i / (clip.loop ? count : Math.Max(1, count - 1));
                        var pose = new Dictionary<int, BonePose>();
                        foreach (var b in M.bones) pose[b.id] = AnimSampler.Sample(clip, b.id, t);
                        _preview.ApplyPose(pose, null);
                    }
                    else
                    {
                        if (i == 0) _preview.ApplyPose(rest, null);
                        GifCapture.Orbit(cam, sv.camera, sv.pivot, 360f * i / count);
                    }
                });
                EditorUtility.DisplayProgressBar("Critter Crafter", "Saving the GIF...", 0.7f);
                File.WriteAllBytes(path, GifWriter.Encode(frames, w, h, Mathf.Max(2, Mathf.RoundToInt(100f / fps)), bottomUp: true));
                if (path.StartsWith(Application.dataPath)) AssetDatabase.Refresh();
                EditorUtility.RevealInFinder(path);
            }
            catch (Exception ex) { EditorUtility.DisplayDialog("Critter Crafter", "Could not record the GIF: " + ex.Message, "OK"); }
            finally
            {
                EditorUtility.ClearProgressBar();
                // put the normal preview pose back
                _anim = null;
                if (tab == Tab.Animate) ApplyCurrentPose(); else { _preview.ApplyPose(null, null); _previewPosed = false; }
                SceneView.RepaintAll();
            }
        }
    }
}
