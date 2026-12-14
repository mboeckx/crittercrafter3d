using System;
using System.IO;
using UnityEngine;

namespace CritterCrafter.App
{
    /// <summary>
    /// On Android the app keeps its files in its own storage, which other apps can't see. Exports and gifs are
    /// also copied to Download/Critter Crafter through the media store, where the files app, the gallery and a
    /// computer on USB find them. Does nothing on other systems.
    /// </summary>
    public static class AndroidFiles
    {
        public const string Folder = "Critter Crafter";

        /// <summary>True where exports are copied to the phone's Download folder.</summary>
        public static bool Shares => Application.platform == RuntimePlatform.Android;

        /// <summary>
        /// Copies <paramref name="path"/> to Download/Critter Crafter. Returns where it went for the user
        /// ("Download/Critter Crafter/x.glb"), or null when there is no such copy on this system or it failed.
        /// Call it on the main thread.
        /// </summary>
        public static string CopyToDownloads(string path)
        {
            if (!Shares || !File.Exists(path)) return null;
#if UNITY_ANDROID
            try
            {
                string name = Path.GetFileName(path);
                var bytes = File.ReadAllBytes(path);
                using (var version = new AndroidJavaClass("android.os.Build$VERSION"))
                {
                    if (version.GetStatic<int>("SDK_INT") >= 29) WriteMediaStore(name, MimeOf(name), bytes);
                    else WriteLegacy(name, bytes);
                }
                return "Download/" + Folder + "/" + name;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("Critter Crafter: could not copy " + path + " to Download: " + ex.Message);
                return null;
            }
#else
            return null;
#endif
        }

#if UNITY_ANDROID
        /// <summary>Android 10 and later: a new Downloads entry, no permission needed.</summary>
        static void WriteMediaStore(string name, string mime, byte[] bytes)
        {
            using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
            using (var resolver = activity.Call<AndroidJavaObject>("getContentResolver"))
            using (var downloads = new AndroidJavaClass("android.provider.MediaStore$Downloads"))
            using (var collection = downloads.GetStatic<AndroidJavaObject>("EXTERNAL_CONTENT_URI"))
            using (var values = new AndroidJavaObject("android.content.ContentValues"))
            {
                values.Call("put", "_display_name", name);
                values.Call("put", "mime_type", mime);
                values.Call("put", "relative_path", "Download/" + Folder);
                using (var uri = resolver.Call<AndroidJavaObject>("insert", collection, values))
                {
                    if (uri == null) throw new IOException("the media store gave no place for " + name);
                    using (var stream = resolver.Call<AndroidJavaObject>("openOutputStream", uri))
                    {
                        if (stream == null) throw new IOException("could not open " + name);
                        stream.Call("write", ToJava(bytes));
                        stream.Call("close");
                    }
                }
            }
        }

        /// <summary>Android 9 and earlier: the public Download folder (WRITE_EXTERNAL_STORAGE is in the manifest there).</summary>
        static void WriteLegacy(string name, byte[] bytes)
        {
            using (var env = new AndroidJavaClass("android.os.Environment"))
            using (var dir = env.CallStatic<AndroidJavaObject>("getExternalStoragePublicDirectory", env.GetStatic<string>("DIRECTORY_DOWNLOADS")))
            {
                string folder = Path.Combine(dir.Call<string>("getAbsolutePath"), Folder);
                Directory.CreateDirectory(folder);
                File.WriteAllBytes(Path.Combine(folder, name), bytes);
            }
        }

        static sbyte[] ToJava(byte[] bytes)
        {
            var s = new sbyte[bytes.Length];
            Buffer.BlockCopy(bytes, 0, s, 0, bytes.Length);
            return s;
        }
#endif

        public static string MimeOf(string name)
        {
            switch (Path.GetExtension(name).ToLowerInvariant())
            {
                case ".glb": return "model/gltf-binary";
                case ".obj": return "model/obj";
                case ".mtl": return "model/mtl";
                case ".png": return "image/png";
                case ".gif": return "image/gif";
                case ".critter": return "application/json";
                default: return "application/octet-stream";
            }
        }
    }
}
