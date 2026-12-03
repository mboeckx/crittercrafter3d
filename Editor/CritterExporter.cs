using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace CritterCrafter.EditorTools
{
    public class ExportOptions
    {
        public string folder = "Assets/Critters";
        public string name = "Critter";
        public MeshQuality quality = MeshQuality.High;
        public int textureSize = 1024;
        public bool animator = true;
        public bool blink = true;
    }

    /// <summary>Turns a critter into ordinary Unity assets: mesh, texture, material, clips, controller, prefab.</summary>
    public static class CritterExporter
    {
        public static GameObject ExportPrefab(CritterModel model, ExportOptions o)
        {
            var snapshot = model.Clone();
            snapshot.paint.textureSize = o.textureSize;
            CritterBuild build;
            try
            {
                EditorUtility.DisplayProgressBar("Critter Crafter", "Building mesh, texture and rig...", 0.2f);
                build = CritterBuild.Run(snapshot, (int)o.quality, o.textureSize, CancellationToken.None);
            }
            finally { EditorUtility.ClearProgressBar(); }
            if (build.mesh.VertexCount == 0) throw new InvalidOperationException("The critter has no visible geometry.");

            string dir = $"{o.folder.TrimEnd('/')}/{o.name}";
            EnsureFolder(dir);

            // Mesh
            var mesh = build.CreateUnityMesh(o.name);
            mesh.UploadMeshData(false);
            var meshPath = $"{dir}/{o.name}_Mesh.asset";
            AssetDatabase.DeleteAsset(meshPath);
            AssetDatabase.CreateAsset(mesh, meshPath);

            // Texture (PNG so it can be edited in any paint program)
            var texPath = $"{dir}/{o.name}_Albedo.png";
            var tex = build.CreateTexture(o.name + "_Albedo");
            File.WriteAllBytes(texPath, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(texPath);
            if (AssetImporter.GetAtPath(texPath) is TextureImporter ti)
            {
                ti.wrapMode = TextureWrapMode.Clamp; ti.maxTextureSize = Math.Max(o.textureSize, 256); ti.SaveAndReimport();
            }
            var texAsset = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);

            // Material
            var matPath = $"{dir}/{o.name}_Mat.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                mat = CritterPreview.CreateMaterial();
                mat.hideFlags = HideFlags.None;
                AssetDatabase.CreateAsset(mat, matPath);
            }
            mat.mainTexture = texAsset;
            EditorUtility.SetDirty(mat);

            // Hierarchy
            var root = new GameObject(o.name);
            var armature = new GameObject("Armature");
            armature.transform.SetParent(root.transform, false);
            var rig = build.rig;
            var bones = new Transform[rig.bones.Count];
            for (int i = 0; i < bones.Length; i++)
            {
                var go = new GameObject(rig.bones[i].name);
                bones[i] = go.transform;
                go.transform.SetParent(rig.bones[i].parent >= 0 ? bones[rig.bones[i].parent] : armature.transform, false);
                rig.GetLocalRest(i, out var lp, out var lr);
                go.transform.localPosition = lp; go.transform.localRotation = lr;
            }
            var body = new GameObject("Body");
            body.transform.SetParent(root.transform, false);
            var smr = body.AddComponent<SkinnedMeshRenderer>();
            smr.sharedMesh = mesh; smr.sharedMaterial = mat; smr.bones = bones; smr.rootBone = bones[0];
            smr.localBounds = ToRootSpace(mesh.bounds, bones[0]);

            // Ink outline: a second skinned mesh (inverted hull) with a flat unlit material
            var outlineMesh = build.CreateOutlineMesh(o.name + "_Outline");
            var outlinePath = $"{dir}/{o.name}_Outline.asset";
            var outlineMatPath = $"{dir}/{o.name}_Outline.mat";
            if (outlineMesh != null)
            {
                outlineMesh.UploadMeshData(false);
                AssetDatabase.DeleteAsset(outlinePath);
                AssetDatabase.CreateAsset(outlineMesh, outlinePath);
                var inkMat = AssetDatabase.LoadAssetAtPath<Material>(outlineMatPath);
                if (inkMat == null)
                {
                    inkMat = CritterPreview.CreateInkMaterial(snapshot.style.inkColor);
                    inkMat.hideFlags = HideFlags.None;
                    AssetDatabase.CreateAsset(inkMat, outlineMatPath);
                }
                CritterPreview.SetInkColor(inkMat, snapshot.style.inkColor);
                EditorUtility.SetDirty(inkMat);
                var outlineGo = new GameObject("Outline");
                outlineGo.transform.SetParent(root.transform, false);
                var osmr = outlineGo.AddComponent<SkinnedMeshRenderer>();
                osmr.sharedMesh = outlineMesh; osmr.sharedMaterial = inkMat; osmr.bones = bones; osmr.rootBone = bones[0];
                osmr.localBounds = smr.localBounds;
                osmr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            else AssetDatabase.DeleteAsset(outlinePath);

            // Blinking
            if (o.blink && snapshot.blink.enabled && snapshot.eyes.Count > 0)
            {
                var blink = root.AddComponent<CritterEyeBlink>();
                blink.minInterval = snapshot.blink.minInterval; blink.maxInterval = snapshot.blink.maxInterval;
                blink.duration = snapshot.blink.duration; blink.synchronized = snapshot.blink.synchronized;
                foreach (var kv in rig.eyeToIndex)
                {
                    var eye = new CritterEyeBlink.Eye { eyeBone = bones[kv.Value] };
                    if (rig.lidToIndex.TryGetValue(kv.Key, out int li))
                    {
                        eye.lidBone = bones[li]; eye.lidAxis = rig.bones[li].blinkAxis; eye.lidCloseAngle = rig.bones[li].blinkAngle;
                    }
                    blink.eyes.Add(eye);
                }
            }

            // Animation
            var clips = new List<AnimationClip>();
            foreach (var c in snapshot.clips)
            {
                if (c.keys.Count == 0) continue;
                var clip = BuildClip(c, rig, bones, root.transform);
                var clipPath = $"{dir}/{o.name}_{Sanitize(c.name)}.anim";
                AssetDatabase.DeleteAsset(clipPath);
                AssetDatabase.CreateAsset(clip, clipPath);
                clips.Add(clip);
            }
            if (o.animator && clips.Count > 0)
            {
                var ctrlPath = $"{dir}/{o.name}_Controller.controller";
                AssetDatabase.DeleteAsset(ctrlPath);
                var ctrl = AnimatorController.CreateAnimatorControllerAtPath(ctrlPath);
                var sm = ctrl.layers[0].stateMachine;
                foreach (var clip in clips)
                {
                    var st = sm.AddState(clip.name.Replace(o.name + "_", ""));
                    st.motion = clip;
                }
                var animator = root.AddComponent<Animator>();
                animator.runtimeAnimatorController = ctrl;
            }

            var prefabPath = $"{dir}/{o.name}.prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            UnityEngine.Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();
            return prefab;
        }

        static Bounds ToRootSpace(Bounds b, Transform rootBone)
        {
            var inv = rootBone.worldToLocalMatrix;
            var r = new Bounds(inv.MultiplyPoint3x4(b.center), Vector3.zero);
            for (int i = 0; i < 8; i++)
            {
                var c = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                r.Encapsulate(inv.MultiplyPoint3x4(c));
            }
            r.Expand(r.size.magnitude * 0.25f); // room for poses
            return r;
        }

        static AnimationClip BuildClip(CritterClip c, Rig rig, Transform[] bones, Transform root)
        {
            var clip = new AnimationClip { name = c.name, frameRate = 60 };
            for (int i = 0; i < rig.bones.Count; i++)
            {
                var rb = rig.bones[i];
                if (rb.sourceBoneId < 0) continue;
                string path = AnimationUtility.CalculateTransformPath(bones[i], root);
                rig.GetLocalRest(i, out var lp, out _);
                for (int ch = 0; ch < AnimSampler.ChannelCount; ch++)
                {
                    var keys = AnimSampler.BuildChannel(c, rb.sourceBoneId, ch);
                    if (keys.Length == 0) continue;
                    bool isOffset = ch >= 6;
                    if (isOffset && keys.All(k => Mathf.Abs(k.value) < 1e-5f)) continue;
                    if (ch >= 3 && ch < 6 && keys.All(k => Mathf.Abs(k.value - 1f) < 1e-5f)) continue;
                    var curve = new AnimationCurve(keys.Select(k => new Keyframe(k.time, k.value + (isOffset ? lp[ch - 6] : 0f), k.inSlope, k.outSlope)).ToArray());
                    string prop = ch < 3 ? "localEulerAnglesRaw." + "xyz"[ch] : ch < 6 ? "m_LocalScale." + "xyz"[ch - 3] : "m_LocalPosition." + "xyz"[ch - 6];
                    AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(path, typeof(Transform), prop), curve);
                }
            }
            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = c.loop;
            settings.stopTime = c.length;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            return clip;
        }

        public static void ExportObj(CritterModel model, ExportOptions o, string path)
        {
            var snapshot = model.Clone();
            CritterBuild build;
            try
            {
                EditorUtility.DisplayProgressBar("Critter Crafter", "Building mesh and texture...", 0.3f);
                build = CritterBuild.Run(snapshot, (int)o.quality, o.textureSize, CancellationToken.None);
            }
            finally { EditorUtility.ClearProgressBar(); }
            string baseName = Path.GetFileNameWithoutExtension(path);
            string dir = Path.GetDirectoryName(path);
            File.WriteAllText(path, ObjWriter.Write(build.mesh, baseName + ".mtl", baseName));
            File.WriteAllText(Path.Combine(dir, baseName + ".mtl"), ObjWriter.WriteMtl(baseName + ".png", baseName));
            var tex = build.CreateTexture(baseName);
            File.WriteAllBytes(Path.Combine(dir, baseName + ".png"), tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            AssetDatabase.Refresh();
        }

        /// <summary>Writes a binary glTF 2.0 file: skinned mesh, texture, outline, every clip and a blink clip.</summary>
        public static void ExportGlb(CritterModel model, ExportOptions o, string path)
        {
            var snapshot = model.Clone();
            CritterBuild build;
            try
            {
                EditorUtility.DisplayProgressBar("Critter Crafter", "Building mesh and texture...", 0.3f);
                build = CritterBuild.Run(snapshot, (int)o.quality, o.textureSize, CancellationToken.None);
            }
            finally { EditorUtility.ClearProgressBar(); }
            File.WriteAllBytes(path, build.ToGlb(Path.GetFileNameWithoutExtension(path)));
            AssetDatabase.Refresh();
        }

        /// <summary>Uses Unity's FBX Exporter package (com.unity.formats.fbx) if installed, without a hard dependency.</summary>
        public static Type FbxExporterType =>
            Type.GetType("UnityEditor.Formats.Fbx.Exporter.ModelExporter, Unity.Formats.Fbx.Editor");

        public static bool ExportFbx(GameObject prefab, string path)
        {
            var t = FbxExporterType;
            if (t == null) return false;
            var m = t.GetMethods().FirstOrDefault(x => x.Name == "ExportObject" && x.GetParameters().Length == 2 &&
                                                        x.GetParameters()[1].ParameterType == typeof(UnityEngine.Object));
            if (m == null) return false;
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            try { m.Invoke(null, new object[] { path, instance }); }
            finally { UnityEngine.Object.DestroyImmediate(instance); }
            AssetDatabase.Refresh();
            return true;
        }

        static string Sanitize(string s)
        {
            foreach (var c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            return s.Replace(' ', '_');
        }

        static void EnsureFolder(string path)
        {
            var parts = path.Split('/');
            string cur = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = cur + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(cur, parts[i]);
                cur = next;
            }
        }
    }
}
