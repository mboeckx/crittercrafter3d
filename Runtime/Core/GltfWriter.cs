using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace CritterCrafter
{
    /// <summary>
    /// Writes a creature as one binary glTF 2.0 file (.glb): skinned mesh, embedded PNG texture, skeleton,
    /// one animation per clip plus a "Blink" animation, and the optional ink outline as a second skinned mesh
    /// with an unlit material. Godot, Blender and Unreal import .glb directly; Unity does with glTFast.
    ///
    /// glTF is right-handed and Unity is left-handed, so X is mirrored (positions, normals, translations,
    /// rotations) and the triangle winding is reversed, the same conversion glTFast undoes on import.
    /// Clips are resampled at a fixed rate with linear interpolation, which every importer supports.
    /// </summary>
    public static class GltfWriter
    {
        public sealed class Input
        {
            public string name = "Critter";
            public CritterModel model;
            public MeshData mesh;
            public VertexWeights[] weights;
            public Rig rig;
            public byte[] png;            // base colour texture (may be null)
            public MeshData outline;      // inverted hull sharing the mesh's skin weights (may be null)
            public Color inkColor = Color.black;
            public int fps = 30;
            public float scale = 1f;      // multiplies every position (mesh, bones, animation)
            public Color32[] colors;      // optional vertex colours (COLOR_0)
        }

        [ThreadStatic] static float _scale;
        static Vector3 Pos(Vector3 v) => ToGltf(v) * (_scale > 0f ? _scale : 1f);

        const int Float = 5126, UShort = 5123, UInt = 5125, UByte = 5121;
        const int ArrayBuffer = 34962, ElementBuffer = 34963;

        public static byte[] Write(Input input)
        {
            var w = new Builder();
            _scale = input.scale > 0f ? input.scale : 1f;
            var mesh = input.mesh;
            var rig = input.rig;
            int vc = mesh.VertexCount;
            if (vc == 0) throw new ArgumentException("The mesh is empty.");

            // ---- geometry (shared joints/weights accessors serve both body and outline)
            int joints = w.Accessor(JointBytes(input.weights, vc), UShort, vc, "VEC4", ArrayBuffer);
            int weights = w.Accessor(Floats(WeightData(input.weights, vc)), Float, vc, "VEC4", ArrayBuffer);
            var bodyPrim = Primitive(w, mesh, joints, weights, withUv: mesh.uvs != null && mesh.uvs.Length == vc, material: 0);
            if (input.colors != null && input.colors.Length == vc)
            {
                var col = new byte[vc * 4];
                for (int i = 0; i < vc; i++) { var c = input.colors[i]; col[i * 4] = c.r; col[i * 4 + 1] = c.g; col[i * 4 + 2] = c.b; col[i * 4 + 3] = c.a; }
                var acc = w.Accessor(col, UByte, vc, "VEC4", ArrayBuffer);
                ((Dictionary<string, object>)w.accessors[acc])["normalized"] = true;
                ((Dictionary<string, object>)bodyPrim["attributes"])["COLOR_0"] = acc;
            }
            var meshes = new List<object> { Obj("name", input.name, "primitives", new List<object> { bodyPrim }) };
            bool hasOutline = input.outline != null && input.outline.VertexCount == vc;
            if (hasOutline)
                meshes.Add(Obj("name", input.name + "_Outline", "primitives",
                    new List<object> { Primitive(w, input.outline, joints, weights, withUv: false, material: 1) }));

            // ---- materials and texture
            var bodyPbr = Obj("metallicFactor", 0.0, "roughnessFactor", 0.85);
            var materials = new List<object>();
            var images = new List<object>();
            var textures = new List<object>();
            if (input.png != null)
            {
                int view = w.View(input.png, null);
                images.Add(Obj("bufferView", view, "mimeType", "image/png"));
                textures.Add(Obj("sampler", 0, "source", 0));
                bodyPbr["baseColorTexture"] = Obj("index", 0);
            }
            materials.Add(Obj("name", input.name + "_Body", "pbrMetallicRoughness", bodyPbr));
            var ink = input.inkColor;
            materials.Add(Obj("name", input.name + "_Ink",
                "pbrMetallicRoughness", Obj("baseColorFactor", new List<object> { (double)ink.r, (double)ink.g, (double)ink.b, 1.0 }, "metallicFactor", 0.0, "roughnessFactor", 1.0),
                "extensions", Obj("KHR_materials_unlit", Obj())));

            // ---- skeleton: one node per rig bone, children listed under their parents
            var nodes = new List<Dictionary<string, object>>();
            int nb = rig.bones.Count;
            for (int i = 0; i < nb; i++)
            {
                rig.GetLocalRest(i, out var lp, out var lr);
                nodes.Add(Obj("name", rig.bones[i].name, "translation", Vec(Pos(lp)), "rotation", Quat(ToGltf(lr))));
            }
            var rootJoints = new List<object>();
            for (int i = 0; i < nb; i++)
            {
                int p = rig.bones[i].parent;
                if (p < 0) { rootJoints.Add(i); continue; }
                if (!nodes[p].TryGetValue("children", out var kids)) nodes[p]["children"] = kids = new List<object>();
                ((List<object>)kids).Add(i);
            }
            var ibm = new float[nb * 16];
            for (int i = 0; i < nb; i++)
                InverseRigid(Pos(rig.bones[i].restPosition), ToGltf(rig.bones[i].restRotation), ibm, i * 16);
            int ibmAcc = w.Accessor(Floats(ibm), Float, nb, "MAT4", null);
            var jointList = new List<object>();
            for (int i = 0; i < nb; i++) jointList.Add(i);
            var skin = Obj("name", "Armature", "joints", jointList, "inverseBindMatrices", ibmAcc);
            if (rootJoints.Count == 1) skin["skeleton"] = rootJoints[0];

            // Skinned meshes sit at the scene root (glTF ignores their parents' transforms); the bones hang
            // under an "Armature" node that also carries the blink settings for game-side scripts.
            var blink = input.model.blink;
            var sceneNodes = new List<object>();
            nodes.Add(Obj("name", "Armature", "children", rootJoints,
                "extras", Obj("critterCrafter", Obj(
                    "blinkEnabled", blink.enabled, "blinkMinInterval", (double)blink.minInterval, "blinkMaxInterval", (double)blink.maxInterval,
                    "blinkDuration", (double)blink.duration, "blinkSynchronized", blink.synchronized))));
            sceneNodes.Add(nodes.Count - 1);
            nodes.Add(Obj("name", "Body", "mesh", 0, "skin", 0));
            sceneNodes.Add(nodes.Count - 1);
            if (hasOutline)
            {
                nodes.Add(Obj("name", "Outline", "mesh", 1, "skin", 0));
                sceneNodes.Add(nodes.Count - 1);
            }

            // ---- animations
            var animations = new List<object>();
            foreach (var clip in input.model.clips)
                if (clip.keys.Count > 0) animations.Add(ClipAnimation(w, clip, rig, Math.Max(1, input.fps)));
            var blinkAnim = BlinkAnimation(w, input.model, rig);
            if (blinkAnim != null) animations.Add(blinkAnim);

            // ---- document
            var doc = Obj(
                "asset", Obj("version", "2.0", "generator", "Critter Crafter"),
                "extensionsUsed", new List<object> { "KHR_materials_unlit" },
                "scene", 0,
                "scenes", new List<object> { Obj("name", input.name, "nodes", sceneNodes) },
                "nodes", nodes.ConvertAll(n => (object)n),
                "meshes", meshes,
                "skins", new List<object> { skin },
                "materials", materials);
            if (images.Count > 0)
            {
                doc["images"] = images;
                doc["textures"] = textures;
                doc["samplers"] = new List<object> { Obj("magFilter", 9729, "minFilter", 9987, "wrapS", 33071, "wrapT", 33071) };
            }
            if (animations.Count > 0) doc["animations"] = animations;
            doc["accessors"] = w.accessors;
            doc["bufferViews"] = w.views;
            doc["buffers"] = new List<object> { Obj("byteLength", (int)w.bin.Length) };
            return Glb(Json(doc), w.bin.ToArray());
        }

        // ------------------------------------------------------------------ geometry

        static Dictionary<string, object> Primitive(Builder w, MeshData m, int joints, int weights, bool withUv, int material)
        {
            int vc = m.VertexCount;
            var pos = new float[vc * 3];
            var nrm = new float[vc * 3];
            Vector3 mn = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue), mx = -mn;
            for (int i = 0; i < vc; i++)
            {
                var p = Pos(m.vertices[i]);
                pos[i * 3] = p.x; pos[i * 3 + 1] = p.y; pos[i * 3 + 2] = p.z;
                mn = new Vector3(Math.Min(mn.x, p.x), Math.Min(mn.y, p.y), Math.Min(mn.z, p.z));
                mx = new Vector3(Math.Max(mx.x, p.x), Math.Max(mx.y, p.y), Math.Max(mx.z, p.z));
                var n = m.normals.Count > i ? CritterMath.Normalize(ToGltf(m.normals[i])) : Vector3.zero;
                if (n == Vector3.zero) n = Vector3.up;
                nrm[i * 3] = n.x; nrm[i * 3 + 1] = n.y; nrm[i * 3 + 2] = n.z;
            }
            var attrs = Obj(
                "POSITION", w.Accessor(Floats(pos), Float, vc, "VEC3", ArrayBuffer, Vec(mn), Vec(mx)),
                "NORMAL", w.Accessor(Floats(nrm), Float, vc, "VEC3", ArrayBuffer),
                "JOINTS_0", joints,
                "WEIGHTS_0", weights);
            if (withUv)
            {
                var uv = new float[vc * 2];
                for (int i = 0; i < vc; i++) { uv[i * 2] = m.uvs[i].x; uv[i * 2 + 1] = 1f - m.uvs[i].y; } // glTF's v runs downwards
                attrs["TEXCOORD_0"] = w.Accessor(Floats(uv), Float, vc, "VEC2", ArrayBuffer);
            }
            // reversed winding because of the X mirror
            int tc = m.triangles.Count;
            bool wide = vc > 65535;
            var idx = new byte[tc * (wide ? 4 : 2)];
            for (int i = 0; i < tc; i += 3)
            {
                int a = m.triangles[i], b = m.triangles[i + 2], c = m.triangles[i + 1];
                if (wide) { PutU32(idx, i * 4, a); PutU32(idx, (i + 1) * 4, b); PutU32(idx, (i + 2) * 4, c); }
                else { PutU16(idx, i * 2, a); PutU16(idx, (i + 1) * 2, b); PutU16(idx, (i + 2) * 2, c); }
            }
            int indices = w.Accessor(idx, wide ? UInt : UShort, tc, "SCALAR", ElementBuffer);
            return Obj("attributes", attrs, "indices", indices, "material", material);
        }

        static byte[] JointBytes(VertexWeights[] vw, int vc)
        {
            var b = new byte[vc * 8];
            for (int i = 0; i < vc; i++)
            {
                var v = vw != null && i < vw.Length ? vw[i] : new VertexWeights { w0 = 1f };
                // joints with no weight are written as 0, as validators expect
                PutU16(b, i * 8, v.w0 > 0 ? v.b0 : 0); PutU16(b, i * 8 + 2, v.w1 > 0 ? v.b1 : 0);
                PutU16(b, i * 8 + 4, v.w2 > 0 ? v.b2 : 0); PutU16(b, i * 8 + 6, v.w3 > 0 ? v.b3 : 0);
            }
            return b;
        }

        static float[] WeightData(VertexWeights[] vw, int vc)
        {
            var f = new float[vc * 4];
            for (int i = 0; i < vc; i++)
            {
                var v = vw != null && i < vw.Length ? vw[i] : new VertexWeights { w0 = 1f };
                float s = v.w0 + v.w1 + v.w2 + v.w3;
                if (s <= 1e-6f) { f[i * 4] = 1f; continue; }
                f[i * 4] = v.w0 / s; f[i * 4 + 1] = v.w1 / s; f[i * 4 + 2] = v.w2 / s; f[i * 4 + 3] = v.w3 / s;
            }
            return f;
        }

        // ------------------------------------------------------------------ animation

        static Dictionary<string, object> ClipAnimation(Builder w, CritterClip clip, Rig rig, int fps)
        {
            float length = Math.Max(clip.length, 1f / fps);
            // sample times must rise strictly: every 1/fps, then the clip's exact end
            var tl = new List<float>();
            for (int i = 0; i / (float)fps < length - 1e-4f; i++) tl.Add(i / (float)fps);
            tl.Add(length);
            var times = tl.ToArray();
            int n = times.Length;
            int input = w.Accessor(Floats(times), Float, n, "SCALAR", null, new List<object> { (double)times[0] }, new List<object> { (double)times[n - 1] });

            var samplers = new List<object>();
            var channels = new List<object>();
            for (int bi = 0; bi < rig.bones.Count; bi++)
            {
                var rb = rig.bones[bi];
                if (rb.sourceBoneId < 0) continue;
                rig.GetLocalRest(bi, out var lp, out var lr);
                var rot = new float[n * 4]; var tr = new float[n * 3]; var sc = new float[n * 3];
                bool moves = false, scales = false;
                Quaternion prev = default;
                for (int i = 0; i < n; i++)
                {
                    var p = AnimSampler.Sample(clip, rb.sourceBoneId, times[i]);
                    var q = ToGltf(CritterMath.Mul(lr, CritterMath.Euler(p.rotation)));
                    // keep consecutive quaternions in the same hemisphere so linear blending takes the short way
                    if (i > 0 && q.x * prev.x + q.y * prev.y + q.z * prev.z + q.w * prev.w < 0) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
                    prev = q;
                    rot[i * 4] = q.x; rot[i * 4 + 1] = q.y; rot[i * 4 + 2] = q.z; rot[i * 4 + 3] = q.w;
                    var t = Pos(lp + p.offset);
                    tr[i * 3] = t.x; tr[i * 3 + 1] = t.y; tr[i * 3 + 2] = t.z;
                    sc[i * 3] = p.scale.x; sc[i * 3 + 1] = p.scale.y; sc[i * 3 + 2] = p.scale.z;
                    if (p.offset.sqrMagnitude > 1e-10f) moves = true;
                    if ((p.scale - Vector3.one).sqrMagnitude > 1e-10f) scales = true;
                }
                Channel(w, samplers, channels, input, bi, "rotation", Floats(rot), n, "VEC4");
                if (moves) Channel(w, samplers, channels, input, bi, "translation", Floats(tr), n, "VEC3");
                if (scales) Channel(w, samplers, channels, input, bi, "scale", Floats(sc), n, "VEC3");
            }
            return Obj("name", clip.name, "samplers", samplers, "channels", channels);
        }

        /// <summary>One blink of every eye: lids swing shut and open, lidless eyes squash flat.</summary>
        static Dictionary<string, object> BlinkAnimation(Builder w, CritterModel model, Rig rig)
        {
            if (rig.eyeToIndex.Count == 0) return null;
            float dur = Math.Max(0.04f, model.blink.duration);
            const int n = 9;
            var times = new float[n];
            for (int i = 0; i < n; i++) times[i] = dur * i / (n - 1);
            int input = w.Accessor(Floats(times), Float, n, "SCALAR", null, new List<object> { 0.0 }, new List<object> { (double)dur });
            var samplers = new List<object>();
            var channels = new List<object>();
            foreach (var kv in rig.eyeToIndex)
            {
                if (rig.lidToIndex.TryGetValue(kv.Key, out int li))
                {
                    var lb = rig.bones[li];
                    rig.GetLocalRest(li, out _, out var lr);
                    var rot = new float[n * 4];
                    for (int i = 0; i < n; i++)
                    {
                        float amount = (float)Math.Sin(Math.PI * i / (n - 1));
                        var q = ToGltf(CritterMath.Mul(lr, CritterMath.AxisAngle(lb.blinkAxis, lb.blinkAngle * amount)));
                        rot[i * 4] = q.x; rot[i * 4 + 1] = q.y; rot[i * 4 + 2] = q.z; rot[i * 4 + 3] = q.w;
                    }
                    Channel(w, samplers, channels, input, li, "rotation", Floats(rot), n, "VEC4");
                }
                else
                {
                    var sc = new float[n * 3];
                    for (int i = 0; i < n; i++)
                    {
                        float amount = (float)Math.Sin(Math.PI * i / (n - 1));
                        sc[i * 3] = 1f; sc[i * 3 + 1] = 1f + (0.08f - 1f) * amount; sc[i * 3 + 2] = 1f;
                    }
                    Channel(w, samplers, channels, input, kv.Value, "scale", Floats(sc), n, "VEC3");
                }
            }
            return Obj("name", "Blink", "samplers", samplers, "channels", channels);
        }

        static void Channel(Builder w, List<object> samplers, List<object> channels, int input, int node, string path, byte[] data, int n, string type)
        {
            int output = w.Accessor(data, Float, n, type, null);
            samplers.Add(Obj("input", input, "output", output, "interpolation", "LINEAR"));
            channels.Add(Obj("sampler", samplers.Count - 1, "target", Obj("node", node, "path", path)));
        }

        // ------------------------------------------------------------------ space conversion

        public static Vector3 ToGltf(Vector3 v) => new Vector3(-v.x, v.y, v.z);
        public static Quaternion ToGltf(Quaternion q)
        {
            float m = (float)Math.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w);
            if (m < 1e-9f) return new Quaternion(0, 0, 0, 1);
            return new Quaternion(q.x / m, -q.y / m, -q.z / m, q.w / m);
        }

        /// <summary>Column-major inverse of a rotation + translation.</summary>
        static void InverseRigid(Vector3 t, Quaternion q, float[] o, int at)
        {
            float x = q.x, y = q.y, z = q.z, w = q.w;
            // rotation matrix R (row r, column c)
            float r00 = 1 - 2 * (y * y + z * z), r01 = 2 * (x * y - z * w), r02 = 2 * (x * z + y * w);
            float r10 = 2 * (x * y + z * w), r11 = 1 - 2 * (x * x + z * z), r12 = 2 * (y * z - x * w);
            float r20 = 2 * (x * z - y * w), r21 = 2 * (y * z + x * w), r22 = 1 - 2 * (x * x + y * y);
            // inverse = [R^T | -R^T t]; column-major: element (row, col) at col*4 + row
            o[at + 0] = r00; o[at + 1] = r01; o[at + 2] = r02; o[at + 3] = 0;
            o[at + 4] = r10; o[at + 5] = r11; o[at + 6] = r12; o[at + 7] = 0;
            o[at + 8] = r20; o[at + 9] = r21; o[at + 10] = r22; o[at + 11] = 0;
            o[at + 12] = -(r00 * t.x + r10 * t.y + r20 * t.z);
            o[at + 13] = -(r01 * t.x + r11 * t.y + r21 * t.z);
            o[at + 14] = -(r02 * t.x + r12 * t.y + r22 * t.z);
            o[at + 15] = 1;
        }

        // ------------------------------------------------------------------ binary helpers

        sealed class Builder
        {
            public readonly MemoryStream bin = new MemoryStream();
            public readonly List<object> views = new List<object>();
            public readonly List<object> accessors = new List<object>();

            public int View(byte[] data, int? target)
            {
                while (bin.Length % 4 != 0) bin.WriteByte(0);
                var v = Obj("buffer", 0, "byteOffset", (int)bin.Length, "byteLength", data.Length);
                if (target.HasValue) v["target"] = target.Value;
                bin.Write(data, 0, data.Length);
                views.Add(v);
                return views.Count - 1;
            }

            public int Accessor(byte[] data, int componentType, int count, string type, int? target, List<object> min = null, List<object> max = null)
            {
                int view = View(data, target);
                var a = Obj("bufferView", view, "componentType", componentType, "count", count, "type", type);
                if (min != null) a["min"] = min;
                if (max != null) a["max"] = max;
                accessors.Add(a);
                return accessors.Count - 1;
            }
        }

        static byte[] Floats(float[] f)
        {
            var b = new byte[f.Length * 4];
            Buffer.BlockCopy(f, 0, b, 0, b.Length);
            if (!BitConverter.IsLittleEndian)
                for (int i = 0; i < b.Length; i += 4) Array.Reverse(b, i, 4);
            return b;
        }

        static void PutU16(byte[] b, int o, int v) { b[o] = (byte)v; b[o + 1] = (byte)(v >> 8); }
        static void PutU32(byte[] b, int o, int v) { b[o] = (byte)v; b[o + 1] = (byte)(v >> 8); b[o + 2] = (byte)(v >> 16); b[o + 3] = (byte)(v >> 24); }

        static List<object> Vec(Vector3 v) => new List<object> { (double)v.x, (double)v.y, (double)v.z };
        static List<object> Quat(Quaternion q) => new List<object> { (double)q.x, (double)q.y, (double)q.z, (double)q.w };

        static Dictionary<string, object> Obj(params object[] kv)
        {
            var d = new Dictionary<string, object>();
            for (int i = 0; i + 1 < kv.Length; i += 2) d[(string)kv[i]] = kv[i + 1];
            return d;
        }

        static byte[] Glb(string json, byte[] bin)
        {
            var js = Encoding.UTF8.GetBytes(json);
            int jsLen = (js.Length + 3) & ~3, binLen = (bin.Length + 3) & ~3;
            using var ms = new MemoryStream();
            void U32(uint v) { ms.WriteByte((byte)v); ms.WriteByte((byte)(v >> 8)); ms.WriteByte((byte)(v >> 16)); ms.WriteByte((byte)(v >> 24)); }
            U32(0x46546C67); U32(2); U32((uint)(12 + 8 + jsLen + 8 + binLen));
            U32((uint)jsLen); U32(0x4E4F534A);
            ms.Write(js, 0, js.Length);
            for (int i = js.Length; i < jsLen; i++) ms.WriteByte(0x20);
            U32((uint)binLen); U32(0x004E4942);
            ms.Write(bin, 0, bin.Length);
            for (int i = bin.Length; i < binLen; i++) ms.WriteByte(0);
            return ms.ToArray();
        }

        // ------------------------------------------------------------------ JSON

        static string Json(object o)
        {
            var sb = new StringBuilder();
            WriteJson(sb, o);
            return sb.ToString();
        }

        static void WriteJson(StringBuilder sb, object o)
        {
            switch (o)
            {
                case null: sb.Append("null"); break;
                case string s:
                    sb.Append('"');
                    foreach (var ch in s)
                    {
                        if (ch == '"' || ch == '\\') sb.Append('\\').Append(ch);
                        else if (ch < 0x20) sb.Append("\\u").Append(((int)ch).ToString("x4"));
                        else sb.Append(ch);
                    }
                    sb.Append('"');
                    break;
                case bool b: sb.Append(b ? "true" : "false"); break;
                case int i: sb.Append(i.ToString(CultureInfo.InvariantCulture)); break;
                case double d:
                    if (double.IsNaN(d) || double.IsInfinity(d)) d = 0;
                    sb.Append(((float)d).ToString("R", CultureInfo.InvariantCulture));
                    break;
                case Dictionary<string, object> dict:
                    sb.Append('{');
                    bool first = true;
                    foreach (var kv in dict)
                    {
                        if (!first) sb.Append(',');
                        first = false;
                        WriteJson(sb, kv.Key); sb.Append(':'); WriteJson(sb, kv.Value);
                    }
                    sb.Append('}');
                    break;
                case List<object> list:
                    sb.Append('[');
                    for (int k = 0; k < list.Count; k++) { if (k > 0) sb.Append(','); WriteJson(sb, list[k]); }
                    sb.Append(']');
                    break;
                default: throw new ArgumentException("Unsupported JSON value: " + o.GetType());
            }
        }
    }
}
