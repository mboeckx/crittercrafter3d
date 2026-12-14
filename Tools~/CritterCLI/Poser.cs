using System;
using CritterCrafter;
using UnityEngine;

/// <summary>
/// Poses the built mesh for one moment of an animation clip on the CPU (linear blend skinning with the exported
/// skin weights), so a clip can be previewed as a GIF without Unity. Bone poses are rotation, squash and stretch
/// and a position offset, relative to the rest pose, as the app keys them.
/// </summary>
static class Poser
{
    /// <summary>An affine transform: x -> m * x + t (m may hold non-uniform scale).</summary>
    struct Affine
    {
        public Vector3 c0, c1, c2, t; // columns of m
        public Vector3 Point(Vector3 p) => c0 * p.x + c1 * p.y + c2 * p.z + t;
        public Vector3 Dir(Vector3 d) => c0 * d.x + c1 * d.y + c2 * d.z;
        public static Affine TRS(Vector3 pos, Quaternion rot, Vector3 s) => new Affine
        {
            c0 = CritterMath.Rotate(rot, Vector3.right) * s.x, c1 = CritterMath.Rotate(rot, Vector3.up) * s.y,
            c2 = CritterMath.Rotate(rot, Vector3.forward) * s.z, t = pos,
        };
        public static Affine operator *(Affine a, Affine b) => new Affine { c0 = a.Dir(b.c0), c1 = a.Dir(b.c1), c2 = a.Dir(b.c2), t = a.Point(b.t) };
    }

    public static MeshData Pose(MeshData mesh, Rig rig, VertexWeights[] w, CritterClip clip, float time)
    {
        int n = rig.bones.Count;
        var skin = new Affine[n];
        var world = new Affine[n];
        var done = new bool[n];
        // parents first, whatever order the rig lists its bones in
        var order = new System.Collections.Generic.List<int>(n);
        void Visit(int i) { if (done[i]) return; done[i] = true; int pa = rig.bones[i].parent; if (pa >= 0 && pa < n) Visit(pa); order.Add(i); }
        for (int i = 0; i < n; i++) Visit(i);
        foreach (int i in order)
        {
            var bone = rig.bones[i];
            rig.GetLocalRest(i, out var lp, out var lr);
            var rot = Vector3.zero; var scale = Vector3.one; var offset = Vector3.zero;
            if (bone.sourceBoneId >= 0)
            {
                var p = AnimSampler.Sample(clip, bone.sourceBoneId, time);
                rot = p.rotation; scale = p.scale; offset = p.offset;
            }
            var local = Affine.TRS(lp + offset, CritterMath.Mul(lr, CritterMath.Euler(rot)), scale);
            world[i] = bone.parent < 0 ? local : world[bone.parent] * local;
            // from creature space at rest into the bone, then out again where the bone is now
            var inv = CritterMath.Conjugate(bone.restRotation);
            var toBone = Affine.TRS(Vector3.zero, inv, Vector3.one);
            toBone.t = -CritterMath.Rotate(inv, bone.restPosition);
            skin[i] = world[i] * toBone;
        }
        var o = new MeshData();
        for (int v = 0; v < mesh.VertexCount; v++)
        {
            var p = mesh.vertices[v]; var nr = mesh.normals[v];
            Vector3 acc = Vector3.zero, accN = Vector3.zero; float sum = 0f;
            void Add(int b, float ww)
            {
                if (ww <= 0f || b < 0 || b >= n) return;
                acc += skin[b].Point(p) * ww; accN += skin[b].Dir(nr) * ww; sum += ww;
            }
            var vw = w[v];
            Add(vw.b0, vw.w0); Add(vw.b1, vw.w1); Add(vw.b2, vw.w2); Add(vw.b3, vw.w3);
            if (sum <= 1e-6f) { acc = p; accN = nr; } else { acc /= sum; }
            o.vertices.Add(acc); o.normals.Add(accN.sqrMagnitude > 1e-12f ? accN.normalized : nr); o.partIds.Add(mesh.partIds[v]);
        }
        o.triangles.AddRange(mesh.triangles);
        o.uvs = mesh.uvs;
        return o;
    }
}
