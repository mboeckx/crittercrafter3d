using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;

namespace CritterCrafter
{
    /// <summary>Everything produced from a model in one build (mesh, texture, rig, weights).</summary>
    public sealed class CritterBuild
    {
        public CritterModel snapshot;
        public SdfScene scene;
        public MeshData mesh;          // unwrapped mesh with uvs
        public PaintCanvas canvas;
        public Rig rig;
        public VertexWeights[] weights;
        public int resolution;
        public int textureSize;

        public static CritterBuild Run(CritterModel snapshot, int resolution, int textureSize, CancellationToken ct)
        {
            var b = new CritterBuild { snapshot = snapshot, resolution = resolution, textureSize = textureSize };
            b.scene = new SdfScene(snapshot);
            // drafts (while dragging) stay at the fast resolution; final builds add detail for thin parts
            if (resolution > (int)MeshQuality.Draft) b.resolution = resolution = DualContouring.DetailResolution(b.scene, resolution);
            var body = DualContouring.Build(b.scene, resolution, snapshot.hardEdgeAngle, ct);
            foreach (var e in snapshot.eyes) if (e.visible) body.Append(EyeMesher.Build(e));
            if (snapshot.mouths != null) foreach (var mo in snapshot.mouths) if (mo.visible) body.Append(MouthMesher.Build(mo));
            ct.ThrowIfCancellationRequested();
            b.mesh = body.VertexCount > 0 ? UvUnwrapper.Unwrap(body, textureSize) : body;
            ct.ThrowIfCancellationRequested();
            if (b.mesh.VertexCount > 0)
            {
                b.canvas = PaintCanvas.Build(b.scene, b.mesh, textureSize);
                b.canvas.BakeAll(snapshot);
            }
            ct.ThrowIfCancellationRequested();
            b.rig = Rig.Build(snapshot);
            b.weights = b.mesh.VertexCount > 0 ? Skinning.Compute(snapshot, b.scene, b.mesh, b.rig) : new VertexWeights[0];
            return b;
        }

        public Mesh CreateUnityMesh(string name) => CreateUnityMesh(mesh, name);

        /// <summary>
        /// The ink outline as a skinned mesh (an inverted hull of the body that shares its skin weights),
        /// or null when the outline is off.
        /// </summary>
        public Mesh CreateOutlineMesh(string name)
        {
            var st = snapshot.style;
            if (st == null || !st.outline || mesh.VertexCount == 0) return null;
            float creatureSize = CritterMath.MaxComp(mesh.ComputeBounds().size);
            return CreateUnityMesh(OutlineMesher.Build(mesh, st.OutlineWorldWidth(creatureSize)), name);
        }

        /// <summary>
        /// The creature as a binary glTF 2.0 file (.glb): skinned mesh, texture, ink outline, the animation
        /// clips and a blink clip. Opens in Blender, Godot, three.js, Unreal and most other tools.
        /// </summary>
        public byte[] ToGlb(string name)
        {
            var st = snapshot.style;
            MeshData outline = null;
            if (st != null && st.outline && mesh.VertexCount > 0)
                outline = OutlineMesher.Build(mesh, st.OutlineWorldWidth(CritterMath.MaxComp(mesh.ComputeBounds().size)));
            return GltfWriter.Write(new GltfWriter.Input
            {
                name = name, model = snapshot, mesh = mesh, weights = weights, rig = rig, outline = outline,
                inkColor = st != null ? st.inkColor : Color.black,
                png = canvas != null ? PngWriter.Encode(canvas.ToColor32(), canvas.size, canvas.size) : null,
            });
        }

        /// <summary>The baked texture as PNG bytes (null if there is no mesh).</summary>
        public byte[] ToPng() => canvas != null ? PngWriter.Encode(canvas.ToColor32(), canvas.size, canvas.size) : null;

        Mesh CreateUnityMesh(MeshData src, string name)
        {
            var m = new Mesh { name = name };
            m.indexFormat = src.VertexCount > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            m.SetVertices(src.vertices);
            m.SetNormals(src.normals);
            if (src.uvs != null) m.uv = src.uvs;
            m.SetTriangles(src.triangles, 0);
            var bw = new BoneWeight[weights.Length];
            for (int i = 0; i < bw.Length; i++)
            {
                var w = weights[i];
                bw[i] = new BoneWeight { boneIndex0 = w.b0, weight0 = w.w0, boneIndex1 = w.b1, weight1 = w.w1, boneIndex2 = w.b2, weight2 = w.w2, boneIndex3 = w.b3, weight3 = w.w3 };
            }
            m.boneWeights = bw;
            var bind = new Matrix4x4[rig.bones.Count];
            for (int i = 0; i < bind.Length; i++)
                bind[i] = Matrix4x4.TRS(rig.bones[i].restPosition, rig.bones[i].restRotation, Vector3.one).inverse;
            m.bindposes = bind;
            m.RecalculateBounds();
            m.RecalculateTangents();
            return m;
        }

        public Texture2D CreateTexture(string name)
        {
            var tex = new Texture2D(textureSize, textureSize, TextureFormat.RGBA32, true) { name = name, wrapMode = TextureWrapMode.Clamp };
            if (canvas != null) tex.SetPixels32(canvas.ToColor32());
            tex.Apply(true);
            return tex;
        }
    }

    /// <summary>Owns the hidden preview object in the open scene and rebuilds it asynchronously.</summary>
    public sealed class CritterPreview : IDisposable
    {
        public CritterBuild Current { get; private set; }
        public bool Busy => _task != null;
        public string Status { get; private set; } = "";
        public event Action Rebuilt;

        /// <summary>
        /// Optional materials to copy for the body and the outline. A player build strips shaders nothing
        /// references, so the standalone app passes in materials it ships; the editor leaves these null.
        /// </summary>
        public static Material BodyMaterialTemplate, InkMaterialTemplate;
        /// <summary>Called once the preview objects exist (the editor uses it to make them unpickable).</summary>
        public static Action<GameObject> ObjectsCreated;
        /// <summary>Hide flags for everything the preview creates (the editor keeps it out of saved scenes).</summary>
        public HideFlags Flags = HideFlags.DontSave;

        GameObject _root;
        SkinnedMeshRenderer _smr, _outline;
        Mesh _outlineMesh;
        Material _outlineMat;
        Transform[] _bones = new Transform[0];
        Mesh _mesh;
        Texture2D _tex;
        Material _mat;

        Task<CritterBuild> _task;
        CancellationTokenSource _cts;
        CritterModel _pending;
        bool _pendingDraft;
        DateTime _started;

        public Transform[] Bones => _bones;
        public GameObject Root => _root;

        public void Request(CritterModel model, bool draft)
        {
            _pending = model.Clone();
            _pendingDraft = draft;
            if (_task != null && !draft) _cts?.Cancel(); // a final build supersedes a running draft
        }

        public void Tick()
        {
            if (_task != null)
            {
                if (!_task.IsCompleted) return;
                if (_task.Status == TaskStatus.RanToCompletion) Apply(_task.Result);
                else if (_task.IsFaulted) { Debug.LogException(_task.Exception?.GetBaseException()); Status = "Build failed (see console)"; }
                _task = null;
            }
            if (_pending != null)
            {
                var snap = _pending; bool draft = _pendingDraft; _pending = null;
                int res = draft ? Math.Min((int)MeshQuality.Draft, (int)snap.quality) : (int)snap.quality;
                int tex = draft ? Math.Min(512, snap.paint.textureSize) : snap.paint.textureSize;
                _cts = new CancellationTokenSource();
                var ct = _cts.Token;
                _started = DateTime.Now;
                Status = draft ? "Building (draft)..." : "Building...";
                _task = Task.Run(() => CritterBuild.Run(snap, res, tex, ct), ct);
            }
        }

        /// <summary>Blocks until the pending build is finished (used before exporting / painting).</summary>
        public void Flush()
        {
            for (int i = 0; i < 2 && (_task != null || _pending != null); i++)
            {
                Tick();
                if (_task != null) try { _task.Wait(); } catch { /* reported in Tick */ }
                Tick();
            }
        }

        void EnsureObjects()
        {
            if (_root != null) return;
            _root = GameObject.Find("Critter Crafter Preview");
            if (_root != null) UnityEngine.Object.DestroyImmediate(_root);
            _root = new GameObject("Critter Crafter Preview") { hideFlags = Flags };
            var body = new GameObject("Body") { hideFlags = Flags };
            body.transform.SetParent(_root.transform, false);
            _smr = body.AddComponent<SkinnedMeshRenderer>();
            _smr.updateWhenOffscreen = true;
            _mat = CreateMaterial();
            _smr.sharedMaterial = _mat;
            var outline = new GameObject("Outline") { hideFlags = Flags };
            outline.transform.SetParent(_root.transform, false);
            _outline = outline.AddComponent<SkinnedMeshRenderer>();
            _outline.updateWhenOffscreen = true;
            _outlineMat = CreateInkMaterial(Color.black);
            _outline.sharedMaterial = _outlineMat;
            ObjectsCreated?.Invoke(_root);
        }

        public static Material CreateMaterial()
        {
            if (BodyMaterialTemplate != null) return new Material(BodyMaterialTemplate) { hideFlags = HideFlags.DontSave };
            var m = new Material(LitShader());
            m.color = Color.white;
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.25f);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.25f);
            m.hideFlags = HideFlags.DontSave;
            return m;
        }

        /// <summary>The standard lit shader of whichever render pipeline the project uses (Built-in, URP or HDRP).</summary>
        public static Shader LitShader()
        {
            var rp = GraphicsSettings.currentRenderPipeline;
            string rpName = rp != null ? rp.GetType().Name : "";
            Shader sh = null;
            if (rpName.Contains("Universal")) sh = Shader.Find("Universal Render Pipeline/Lit");
            else if (rpName.Contains("HDRenderPipeline") || rpName.Contains("HighDefinition")) sh = Shader.Find("HDRP/Lit");
            if (sh == null) sh = Shader.Find("Standard");
            if (sh == null) sh = Shader.Find("Diffuse");
            return sh;
        }

        /// <summary>
        /// A flat, unlit colour material for the outline in whichever render pipeline the project uses
        /// (Built-in, URP or HDRP). No custom shader: the hull's flipped triangles do the work.
        /// </summary>
        public static Material CreateInkMaterial(Color color)
        {
            var rp = GraphicsSettings.currentRenderPipeline;
            string rpName = rp != null ? rp.GetType().Name : "";
            if (InkMaterialTemplate != null)
            {
                var t = new Material(InkMaterialTemplate) { hideFlags = HideFlags.DontSave };
                SetInkColor(t, color);
                return t;
            }
            Shader sh = null;
            if (rpName.Contains("Universal")) sh = Shader.Find("Universal Render Pipeline/Unlit");
            else if (rpName.Contains("HDRenderPipeline") || rpName.Contains("HighDefinition")) sh = Shader.Find("HDRP/Unlit");
            if (sh == null) sh = Shader.Find("Unlit/Color");
            var m = new Material(sh) { hideFlags = HideFlags.DontSave };
            SetInkColor(m, color);
            return m;
        }

        public static void SetInkColor(Material m, Color c)
        {
            c.a = 1f;
            foreach (var prop in new[] { "_BaseColor", "_UnlitColor", "_Color" })
                if (m.HasProperty(prop)) m.SetColor(prop, c);
        }

        void Apply(CritterBuild b)
        {
            Current = b;
            Status = $"{b.mesh.TriangleCount:N0} triangles, built in {(DateTime.Now - _started).TotalSeconds:F1}s";
            EnsureObjects();
            if (_mesh != null) UnityEngine.Object.DestroyImmediate(_mesh);
            if (_tex != null) UnityEngine.Object.DestroyImmediate(_tex);
            _mesh = b.CreateUnityMesh("Critter Preview");
            _mesh.hideFlags = Flags;
            _tex = b.CreateTexture("Critter Preview Texture");
            _tex.hideFlags = Flags;
            _mat.mainTexture = _tex;
            RebuildBones(b.rig);
            _smr.bones = _bones;
            _smr.rootBone = _bones.Length > 0 ? _bones[0] : _root.transform;
            _smr.sharedMesh = _mesh;
            if (_outlineMesh != null) UnityEngine.Object.DestroyImmediate(_outlineMesh);
            _outlineMesh = b.CreateOutlineMesh("Critter Preview Outline");
            if (_outlineMesh != null) _outlineMesh.hideFlags = Flags;
            _outline.sharedMesh = _outlineMesh;
            _outline.bones = _bones;
            _outline.rootBone = _smr.rootBone;
            _outline.enabled = _outlineMesh != null;
            SetInkColor(_outlineMat, b.snapshot.style.inkColor);
            Rebuilt?.Invoke();
        }

        void RebuildBones(Rig rig)
        {
            foreach (var t in _bones) if (t != null && t.parent == _root.transform) UnityEngine.Object.DestroyImmediate(t.gameObject);
            _bones = new Transform[rig.bones.Count];
            for (int i = 0; i < rig.bones.Count; i++)
            {
                var go = new GameObject(rig.bones[i].name) { hideFlags = Flags };
                _bones[i] = go.transform;
                var parent = rig.bones[i].parent >= 0 ? _bones[rig.bones[i].parent] : _root.transform;
                go.transform.SetParent(parent, false);
                rig.GetLocalRest(i, out var lp, out var lr);
                go.transform.localPosition = lp; go.transform.localRotation = lr; go.transform.localScale = Vector3.one;
            }
        }

        /// <summary>Applies a pose (bone id → pose) plus eye blink amounts to the preview bones.</summary>
        public void ApplyPose(Dictionary<int, BonePose> pose, Func<int, float> blinkForEye)
        {
            var b = Current;
            if (b == null || _bones.Length != b.rig.bones.Count) return;
            for (int i = 0; i < _bones.Length; i++)
            {
                var rb = b.rig.bones[i];
                if (_bones[i] == null) continue;
                b.rig.GetLocalRest(i, out var lp, out var lr);
                if (rb.sourceBoneId >= 0 && pose != null && pose.TryGetValue(rb.sourceBoneId, out var p))
                {
                    _bones[i].localPosition = lp + p.offset;
                    _bones[i].localRotation = lr * Quaternion.Euler(p.rotation);
                    _bones[i].localScale = p.scale;
                }
                else if (rb.isLid)
                {
                    float blink = blinkForEye != null ? blinkForEye(rb.eyeId) : 0f;
                    _bones[i].localPosition = lp;
                    _bones[i].localRotation = lr * Quaternion.AngleAxis(rb.blinkAngle * blink, rb.blinkAxis);
                    _bones[i].localScale = Vector3.one;
                }
                else if (rb.eyeId >= 0)
                {
                    bool hasLid = b.rig.lidToIndex.ContainsKey(rb.eyeId);
                    float blink = blinkForEye != null ? blinkForEye(rb.eyeId) : 0f;
                    _bones[i].localPosition = lp; _bones[i].localRotation = lr;
                    _bones[i].localScale = hasLid ? Vector3.one : new Vector3(1f, Mathf.Lerp(1f, 0.08f, blink), 1f);
                }
                else
                {
                    _bones[i].localPosition = lp; _bones[i].localRotation = lr; _bones[i].localScale = Vector3.one;
                }
            }
        }

        /// <summary>Updates part of the preview texture after an incremental paint dab.</summary>
        public void UploadTextureRect(RectInt r)
        {
            var b = Current;
            if (b?.canvas == null || _tex == null || _tex.width != b.canvas.size) return;
            var px = b.canvas.pixels;
            var block = new Color[r.width * r.height];
            for (int y = 0; y < r.height; y++)
                Array.Copy(px, r.x + (r.y + y) * b.canvas.size, block, y * r.width, r.width);
            _tex.SetPixels(r.x, r.y, r.width, r.height, block);
            _tex.Apply(true);
        }

        public void SetVisible(bool v) { if (_root != null) _root.SetActive(v); }

        public void Dispose()
        {
            _cts?.Cancel();
            if (_root != null) UnityEngine.Object.DestroyImmediate(_root);
            if (_mesh != null) UnityEngine.Object.DestroyImmediate(_mesh);
            if (_tex != null) UnityEngine.Object.DestroyImmediate(_tex);
            if (_mat != null) UnityEngine.Object.DestroyImmediate(_mat);
            if (_outlineMesh != null) UnityEngine.Object.DestroyImmediate(_outlineMesh);
            if (_outlineMat != null) UnityEngine.Object.DestroyImmediate(_outlineMat);
            _root = null;
        }
    }
}
