using System;
using System.Collections.Generic;
using UnityEngine;

namespace CritterCrafter
{
    /// <summary>
    /// Records frames of the creature for an animated GIF: renders a copy of a view camera into a texture once
    /// per frame, after a callback poses the creature (or moves the camera) for that frame. Shared by the
    /// editor window and the app.
    /// </summary>
    public static class GifCapture
    {
        public sealed class Settings
        {
            public int width = 480;           // height follows the view's shape
            public int fps = 20;
            public float turntableSeconds = 4f;
        }

        /// <summary>Height for a GIF of the given width with the camera's shape (even, at least 16).</summary>
        public static int HeightFor(Camera view, int width)
        {
            float aspect = view.pixelHeight > 0 ? (float)view.pixelWidth / view.pixelHeight : 4f / 3f;
            return Mathf.Max(16, Mathf.RoundToInt(width / aspect / 2f) * 2);
        }

        /// <summary>
        /// Renders frameCount frames. prepare(i, camera) is called before each frame to pose the creature or
        /// move the (temporary) camera. Rows come back bottom-up, as GifWriter.Encode(..., bottomUp: true) expects.
        /// </summary>
        public static List<Color32[]> Render(Camera view, GameObject creature, int width, int height, int frameCount, Action<int, Camera> prepare)
        {
            var frames = new List<Color32[]>(frameCount);
            var go = new GameObject("Critter GIF camera") { hideFlags = HideFlags.HideAndDontSave };
            var cam = go.AddComponent<Camera>();
            cam.CopyFrom(view);
            cam.enabled = false;
            cam.rect = new Rect(0, 0, 1, 1);
            var rt = RenderTexture.GetTemporary(new RenderTextureDescriptor(width, height, RenderTextureFormat.ARGB32, 24) { msaaSamples = 4, sRGB = QualitySettings.activeColorSpace == ColorSpace.Linear });
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
            // re-skin on every render: the bones move between renders within one frame
            var skinned = creature != null ? creature.GetComponentsInChildren<SkinnedMeshRenderer>() : new SkinnedMeshRenderer[0];
            var wasForced = new bool[skinned.Length];
            for (int i = 0; i < skinned.Length; i++) { wasForced[i] = skinned[i].forceMatrixRecalculationPerRender; skinned[i].forceMatrixRecalculationPerRender = true; }
            var previous = RenderTexture.active;
            try
            {
                cam.targetTexture = rt;
                for (int f = 0; f < frameCount; f++)
                {
                    prepare?.Invoke(f, cam);
                    cam.Render();
                    RenderTexture.active = rt;
                    tex.ReadPixels(new Rect(0, 0, width, height), 0, 0, false);
                    tex.Apply(false);
                    var px = tex.GetPixels32();
                    for (int i = 0; i < px.Length; i++) px[i].a = 255;
                    frames.Add(px);
                }
            }
            finally
            {
                RenderTexture.active = previous;
                cam.targetTexture = null;
                for (int i = 0; i < skinned.Length; i++) if (skinned[i] != null) skinned[i].forceMatrixRecalculationPerRender = wasForced[i];
                RenderTexture.ReleaseTemporary(rt);
                UnityEngine.Object.DestroyImmediate(tex);
                UnityEngine.Object.DestroyImmediate(go);
            }
            return frames;
        }

        /// <summary>Puts the camera on a circle around the pivot, turned by the given angle from where the view camera is.</summary>
        public static void Orbit(Camera cam, Camera view, Vector3 pivot, float degrees)
        {
            var q = Quaternion.AngleAxis(degrees, Vector3.up);
            cam.transform.position = pivot + q * (view.transform.position - pivot);
            cam.transform.rotation = q * view.transform.rotation;
        }
    }
}
