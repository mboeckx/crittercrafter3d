using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace CritterCrafter.EditorTools
{
    /// <summary>
    /// Library icons rendered from the actual shape definitions (CPU sphere tracing) in a flat,
    /// two-tone clay style with an ink outline — no stock icons.
    /// </summary>
    static class ShapeIcons
    {
        const int Size = 96;
        static readonly Dictionary<string, Texture2D> Cache = new Dictionary<string, Texture2D>();
        static int _skin = -1;

        static void CheckSkin()
        {
            int s = EditorGUIUtility.isProSkin ? 1 : 0;
            if (s == _skin) return;
            _skin = s;
            foreach (var t in Cache.Values) if (t != null) Object.DestroyImmediate(t);
            Cache.Clear();
        }

        public static Texture2D For(ShapeLibrary.Entry entry)
        {
            CheckSkin();
            if (Cache.TryGetValue("shape:" + entry.name, out var t) && t != null) return t;
            var m = new CritterModel();
            var s = entry.create(m);
            s.position = Vector3.zero; s.rotation = Vector3.zero;
            if (s.type == ShapeType.Leaf || s.type == ShapeType.Star) s.rotation = new Vector3(-55f, 0f, 0f); // flat shapes face the camera
            if (s.blend != BlendMode.HardUnion) s.blend = BlendMode.SmoothUnion; // cutters are drawn as solids
            m.shapes.Add(s);
            t = Render(new SdfScene(m), entry.category == "Advanced");
            Cache["shape:" + entry.name] = t;
            return t;
        }

        public static Texture2D ForEye(EyeStyle style)
        {
            CheckSkin();
            string key = "eye:" + style;
            if (Cache.TryGetValue(key, out var t) && t != null) return t;
            t = ToTexture(IconRaster.Eye(style, Ink(), Size));
            Cache[key] = t;
            return t;
        }

        public static Texture2D ForMouth(MouthStyle style)
        {
            CheckSkin();
            string key = "mouth:" + style;
            if (Cache.TryGetValue(key, out var t) && t != null) return t;
            t = ToTexture(IconRaster.Mouth(style, Ink(), Size));
            Cache[key] = t;
            return t;
        }

        static Color Ink() => EditorGUIUtility.isProSkin ? new Color32(24, 21, 19, 255) : new Color32(58, 42, 32, 255);

        static Texture2D Render(SdfScene scene, bool advanced) => ToTexture(IconRaster.Shape(scene, advanced, Ink(), Size));

        static Texture2D ToTexture(Color[] px)
        {
            var t = new Texture2D(Size, Size, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            t.SetPixels(px);
            t.Apply();
            return t;
        }
    }
}
