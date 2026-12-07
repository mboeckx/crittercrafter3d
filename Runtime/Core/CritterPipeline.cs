using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;

namespace CritterCrafter
{
    /// <summary>The managed result of one build: everything except the Unity objects made from it.</summary>
    public sealed class BuiltCritter
    {
        public CritterModel snapshot;
        public SdfScene scene;
        public MeshData mesh;          // unwrapped mesh with uvs
        public PaintCanvas canvas;
        public Rig rig;
        public VertexWeights[] weights;
        public int resolution;
        public int textureSize;

        public List<N64Spec.Check> N64Report() =>
            N64Spec.Report(mesh, weights, rig, snapshot.n64 ?? new N64Settings(), textureSize, snapshot.style != null && snapshot.style.outline);

        /// <summary>
        /// The creature as a binary glTF 2.0 file (.glb): skinned mesh, texture, ink outline, the animation
        /// clips and a blink clip. In Pyrite64 mode: no outline, sized in engine units, with vertex colours.
        /// </summary>
        public byte[] ToGlb(string name)
        {
            var st = snapshot.style;
            bool n64 = snapshot.N64;
            MeshData outline = null;
            if (st != null && st.outline && mesh.VertexCount > 0 && !n64)
                outline = OutlineMesher.Build(mesh, st.OutlineWorldWidth(CritterMath.MaxComp(mesh.ComputeBounds().size)));
            var tex = canvas?.ToColor32();
            return GltfWriter.Write(new GltfWriter.Input
            {
                name = name, model = snapshot, mesh = mesh, weights = weights, rig = rig, outline = outline,
                inkColor = st != null ? st.inkColor : Color.black,
                png = tex != null ? PngWriter.Encode(tex, canvas.size, canvas.size) : null,
                scale = n64 ? N64Spec.UnitScale(mesh, snapshot.n64) : 1f,
                colors = n64 && snapshot.n64.vertexColors && tex != null ? N64Spec.VertexColors(mesh, tex, canvas.size) : null,
            });
        }
    }

    /// <summary>Model in, mesh + texture + rig + skin weights out (managed only: runs on a worker thread and in the tests).</summary>
    public static class CritterPipeline
    {
        /// <param name="draft">A quick build while dragging: skips the triangle reduction (except in Pyrite64 mode).</param>
        public static BuiltCritter Run(CritterModel snapshot, int resolution, int textureSize, CancellationToken ct, bool draft = false)
        {
            bool n64 = snapshot.N64;
            if (n64) textureSize = Math.Max(8, snapshot.n64.textureSize);
            var b = new BuiltCritter { snapshot = snapshot, resolution = resolution, textureSize = textureSize };
            b.scene = new SdfScene(snapshot);
            // drafts (while dragging) stay at the fast resolution; final builds add detail for thin parts
            if (resolution > (int)MeshQuality.Draft) b.resolution = resolution = DualContouring.DetailResolution(b.scene, resolution);
            // a few hundred triangles don't need a fine trace to start from, and the preview stays quick
            if (n64) b.resolution = resolution = Math.Min(resolution, 96);

            // eyes and mouths first, so in Pyrite64 mode the body gets the rest of the triangle budget
            var extras = new MeshData();
            foreach (var e in snapshot.eyes) if (e.visible) extras.Append(n64 ? EyeMesher.Build(e, N64Spec.EyeSegments) : EyeMesher.Build(e));
            if (snapshot.mouths != null)
                foreach (var mo in snapshot.mouths) if (mo.visible) extras.Append(n64 ? MouthMesher.Build(mo, N64Spec.MouthSegments) : MouthMesher.Build(mo));
            int bodyBudget = n64 ? Math.Max(snapshot.n64.triangleBudget / 4, snapshot.n64.triangleBudget - extras.TriangleCount) : int.MaxValue;
            var keep = draft && !n64 ? null : snapshot.KeepFraction();
            var body = DualContouring.Build(b.scene, resolution, snapshot.hardEdgeAngle, ct, keep, bodyBudget);
            body.Append(extras);
            body.RemoveDegenerateTriangles();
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
            if (n64) N64Spec.MakeRigid(b.weights);
            return b;
        }
    }
}
