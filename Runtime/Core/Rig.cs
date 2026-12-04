using System;
using System.Collections.Generic;
using UnityEngine;

namespace CritterCrafter
{
    public sealed class RigBone
    {
        public string name;
        public int parent = -1;              // index into Rig.bones
        public Vector3 restPosition;         // creature space
        public Quaternion restRotation = Quaternion.identity; // creature space
        public int sourceBoneId = -1;        // BoneNode id, or -1
        public int eyeId = -1;               // eye bones/lids
        public bool mouthBone;               // drives only its mouth's vertices, never the body around it
        public bool isLid;
        public Vector3 blinkAxis = Vector3.right; // in the bone's local space
        public float blinkAngle;              // lid: degrees to rotate to close
    }

    /// <summary>The exported bone hierarchy: user bones (identity rest rotation) plus generated eye and lid bones.</summary>
    public sealed class Rig
    {
        public readonly List<RigBone> bones = new List<RigBone>();
        public readonly Dictionary<int, int> boneIdToIndex = new Dictionary<int, int>();
        public readonly Dictionary<int, int> eyeToIndex = new Dictionary<int, int>();
        public readonly Dictionary<int, int> lidToIndex = new Dictionary<int, int>();

        public static Rig Build(CritterModel model)
        {
            var rig = new Rig();
            model.EnsureRootBone();
            // Topological order: parents before children.
            var added = new HashSet<int>();
            int guard = 0;
            while (added.Count < model.bones.Count && guard++ < 1000)
            {
                foreach (var b in model.bones)
                {
                    if (added.Contains(b.id)) continue;
                    bool parentOk = b.parentId < 0 || added.Contains(b.parentId) || model.FindBone(b.parentId) == null;
                    if (!parentOk) continue;
                    var rb = new RigBone { name = Unique(rig, b.name), restPosition = b.position, sourceBoneId = b.id, mouthBone = CritterOps.IsMouthBone(model, b.id) };
                    if (b.parentId >= 0 && rig.boneIdToIndex.TryGetValue(b.parentId, out int pi)) rb.parent = pi;
                    else if (rig.bones.Count > 0) rb.parent = 0;
                    rig.boneIdToIndex[b.id] = rig.bones.Count;
                    rig.bones.Add(rb);
                    added.Add(b.id);
                }
            }

            foreach (var e in model.eyes)
            {
                if (!e.visible) continue;
                int parent = e.boneId >= 0 && rig.boneIdToIndex.TryGetValue(e.boneId, out int bi) ? bi : rig.NearestUserBone(model, e.position);
                var eyeRot = CritterMath.Euler(e.rotation);
                var eb = new RigBone { name = Unique(rig, e.name), parent = parent, restPosition = e.position, restRotation = eyeRot, eyeId = e.id };
                rig.eyeToIndex[e.id] = rig.bones.Count;
                rig.bones.Add(eb);
                if (e.hasLid)
                {
                    var lid = new RigBone
                    {
                        name = Unique(rig, e.name + "_Lid"), parent = rig.bones.Count - 1, restPosition = e.position,
                        restRotation = eyeRot, eyeId = e.id, isLid = true,
                        blinkAxis = EyeMesher.BlinkAxis(e), blinkAngle = -EyeMesher.LidOpenRotation(e),
                    };
                    rig.lidToIndex[e.id] = rig.bones.Count;
                    rig.bones.Add(lid);
                }
            }
            return rig;
        }

        static string Unique(Rig rig, string name)
        {
            if (string.IsNullOrEmpty(name)) name = "Bone";
            string n = name; int i = 1;
            while (rig.bones.Exists(b => b.name == n)) n = name + "_" + (i++);
            return n;
        }

        public int NearestUserBone(CritterModel model, Vector3 p)
        {
            int best = 0; float bestD = float.MaxValue;
            for (int i = 0; i < bones.Count; i++)
            {
                if (bones[i].sourceBoneId < 0 || bones[i].mouthBone) continue;
                float d = DistanceToBone(i, p);
                if (d < bestD) { bestD = d; best = i; }
            }
            return best;
        }

        /// <summary>Distance from p to the bone's segment(s): head to each child head (or just the head for leaves).</summary>
        public float DistanceToBone(int index, Vector3 p)
        {
            var head = bones[index].restPosition;
            float best = CritterMath.Length(p - head);
            for (int c = 0; c < bones.Count; c++)
            {
                if (bones[c].parent != index || bones[c].sourceBoneId < 0 || bones[c].mouthBone) continue;
                best = Math.Min(best, SegmentDistance(p, head, bones[c].restPosition));
            }
            return best;
        }

        static float SegmentDistance(Vector3 p, Vector3 a, Vector3 b)
        {
            var ab = b - a;
            float t = CritterMath.Clamp01(Vector3.Dot(p - a, ab) / Math.Max(Vector3.Dot(ab, ab), 1e-10f));
            return CritterMath.Length(p - (a + ab * t));
        }

        /// <summary>Local rest transform (relative to parent) for building the Transform hierarchy.</summary>
        public void GetLocalRest(int index, out Vector3 localPos, out Quaternion localRot)
        {
            var b = bones[index];
            if (b.parent < 0) { localPos = b.restPosition; localRot = b.restRotation; return; }
            var p = bones[b.parent];
            var inv = CritterMath.Conjugate(p.restRotation);
            localPos = CritterMath.Rotate(inv, b.restPosition - p.restPosition);
            localRot = CritterMath.Mul(inv, b.restRotation);
        }
    }

    public struct VertexWeights
    {
        public int b0, b1, b2, b3;
        public float w0, w1, w2, w3;
    }

    public static class Skinning
    {
        /// <summary>Computes up to 4 bone influences per vertex.</summary>
        public static VertexWeights[] Compute(CritterModel model, SdfScene scene, MeshData mesh, Rig rig)
        {
            int vc = mesh.VertexCount;
            var result = new VertexWeights[vc];
            int shapeCount = scene.ShapeCount;
            var shapeBone = new int[shapeCount];
            // per locked part: which rig bones may not move it (the locked bones and everything below them)
            var blockedByPart = new Dictionary<int, bool[]>();
            foreach (var s in model.shapes)
            {
                if (s.lockedBones == null || s.lockedBones.Count == 0) continue;
                var blocked = new bool[rig.bones.Count];
                bool any = false;
                for (int i = 0; i < rig.bones.Count; i++)
                {
                    int src = rig.bones[i].sourceBoneId;
                    blocked[i] = src >= 0 ? CritterOps.IsLockedFrom(model, s, src) : rig.bones[i].parent >= 0 && blocked[rig.bones[i].parent];
                    any |= blocked[i];
                }
                if (any) blockedByPart[s.id] = blocked;
            }
            for (int i = 0; i < shapeCount; i++)
            {
                var s = model.FindShape(scene.ShapeIdAt(i));
                shapeBone[i] = s != null && s.boneId >= 0 && rig.boneIdToIndex.TryGetValue(s.boneId, out int bi) ? bi : -1;
            }

            System.Threading.Tasks.Parallel.For(0, vc, () => (new float[Math.Max(shapeCount, 1)], new float[rig.bones.Count]), (v, state, local) =>
            {
                var (dist, acc) = local;
                Array.Clear(acc, 0, acc.Length);
                int part = mesh.partIds[v];
                byte role = v < mesh.eyeRole.Count ? mesh.eyeRole[v] : (byte)0;
                if (part >= CritterModel.MouthPartOffset)
                {
                    result[v] = MouthWeights(model, rig, part - CritterModel.MouthPartOffset, mesh.vertices[v], role);
                    return local;
                }
                if (part >= CritterModel.EyePartOffset)
                {
                    int eyeId = part - CritterModel.EyePartOffset;
                    int bi = role == 2 && rig.lidToIndex.TryGetValue(eyeId, out int li) ? li :
                             rig.eyeToIndex.TryGetValue(eyeId, out int ei) ? ei : 0;
                    result[v] = new VertexWeights { b0 = bi, w0 = 1f };
                    return local;
                }

                var p = mesh.vertices[v];
                if (shapeCount > 0) scene.EvaluatePerShape(p, dist);
                float dmin = float.MaxValue;
                for (int i = 0; i < shapeCount; i++) dmin = Math.Min(dmin, dist[i]);
                float total = 0f;
                for (int i = 0; i < shapeCount; i++)
                {
                    if (float.IsInfinity(dist[i])) continue;
                    float range = Math.Max(scene.BlendRadiusAt(i), 0.02f) * 1.5f;
                    float x = (dist[i] - dmin) / range;
                    if (x >= 1f) continue;
                    float w = (1f - x) * (1f - x);
                    total += w;
                    if (shapeBone[i] >= 0) acc[shapeBone[i]] += w;
                    else AddAutoWeights(rig, p, w, acc);
                }
                if (total <= 0f) AddAutoWeights(rig, p, 1f, acc);
                result[v] = TopFour(acc);
                return local;
            }, _ => { });
            SmoothWeights(mesh, result, rig.bones.Count, 3);
            if (blockedByPart.Count > 0)
                for (int v = 0; v < vc; v++)
                    if (blockedByPart.TryGetValue(mesh.partIds[v], out var blocked)) result[v] = Unblock(result[v], blocked, rig);
            return result;
        }

        /// <summary>
        /// Takes the bones a locked part may not follow out of a vertex's weights. What they held goes to the
        /// nearest bone above them that the part may follow, so the part stays where that bone takes it.
        /// </summary>
        static VertexWeights Unblock(VertexWeights w, bool[] blocked, Rig rig)
        {
            var acc = new float[rig.bones.Count];
            void Put(int b, float x)
            {
                if (x <= 0f) return;
                int guard = 0;
                while (b >= 0 && blocked[b] && guard++ < 1000) b = rig.bones[b].parent;
                acc[b < 0 ? 0 : b] += x;
            }
            Put(w.b0, w.w0); Put(w.b1, w.w1); Put(w.b2, w.w2); Put(w.b3, w.w3);
            return TopFour(acc);
        }

        /// <summary>Laplacian smoothing of body weights over the welded mesh surface, removes creases between parts.</summary>
        static void SmoothWeights(MeshData mesh, VertexWeights[] w, int boneCount, int iterations)
        {
            int vc = mesh.VertexCount;
            if (vc == 0 || boneCount <= 1 || iterations <= 0) return;
            // weld by position
            var rep = new int[vc];
            var map = new Dictionary<Vector3, int>();
            var reps = new List<int>();
            for (int v = 0; v < vc; v++)
            {
                if (!map.TryGetValue(mesh.vertices[v], out int r)) { r = reps.Count; map[mesh.vertices[v]] = r; reps.Add(v); }
                rep[v] = r;
            }
            int rc = reps.Count;
            var nbr = new HashSet<int>[rc];
            for (int t = 0; t < mesh.triangles.Count; t += 3)
                for (int k = 0; k < 3; k++)
                {
                    int a = rep[mesh.triangles[t + k]], b = rep[mesh.triangles[t + (k + 1) % 3]];
                    if (a == b) continue;
                    (nbr[a] ?? (nbr[a] = new HashSet<int>())).Add(b);
                    (nbr[b] ?? (nbr[b] = new HashSet<int>())).Add(a);
                }
            var cur = new float[rc * boneCount];
            var fixedRep = new bool[rc];
            for (int r = 0; r < rc; r++)
            {
                int v = reps[r];
                var x = w[v];
                cur[r * boneCount + x.b0] += x.w0; cur[r * boneCount + x.b1] += x.w1;
                cur[r * boneCount + x.b2] += x.w2; cur[r * boneCount + x.b3] += x.w3;
                fixedRep[r] = mesh.partIds[v] >= CritterModel.EyePartOffset;
            }
            var next = new float[cur.Length];
            for (int it = 0; it < iterations; it++)
            {
                System.Threading.Tasks.Parallel.For(0, rc, r =>
                {
                    int o = r * boneCount;
                    if (fixedRep[r] || nbr[r] == null) { Array.Copy(cur, o, next, o, boneCount); return; }
                    float inv = 0.5f / nbr[r].Count;
                    for (int b = 0; b < boneCount; b++) next[o + b] = cur[o + b] * 0.5f;
                    foreach (var n in nbr[r])
                    {
                        int on = n * boneCount;
                        for (int b = 0; b < boneCount; b++) next[o + b] += cur[on + b] * inv;
                    }
                });
                var tmp = cur; cur = next; next = tmp;
            }
            var acc = new float[boneCount];
            for (int v = 0; v < vc; v++)
            {
                if (mesh.partIds[v] >= CritterModel.EyePartOffset) continue;
                Array.Copy(cur, rep[v] * boneCount, acc, 0, boneCount);
                w[v] = TopFour(acc);
            }
        }

        /// <summary>Mouth vertices: the four mouth bones, by where the vertex sits around the lips.</summary>
        static VertexWeights MouthWeights(CritterModel model, Rig rig, int mouthId, Vector3 p, byte role)
        {
            var m = model.FindMouth(mouthId);
            if (m == null) return new VertexWeights { b0 = 0, w0 = 1f };
            var local = new Xform(m.position, m.rotation, Vector3.one * m.size).InverseTransformPoint(p);
            var w = MouthMesher.Weights(m, local, role);
            int fallback = m.boneId >= 0 && rig.boneIdToIndex.TryGetValue(m.boneId, out int pb) ? pb : rig.NearestUserBone(model, m.position);
            int Ix(int boneId) => boneId >= 0 && rig.boneIdToIndex.TryGetValue(boneId, out int i) ? i : fallback;
            var acc = new Dictionary<int, float>();
            void Put(int i, float x) { if (x <= 1e-4f) return; acc[i] = (acc.TryGetValue(i, out float o) ? o : 0f) + x; }
            Put(Ix(m.upperBoneId), w.x); Put(Ix(m.lowerBoneId), w.y); Put(Ix(m.cornerLBoneId), w.z); Put(Ix(m.cornerRBoneId), w.w);
            var vw = new VertexWeights { b0 = fallback, w0 = 1f };
            var list = new List<KeyValuePair<int, float>>(acc);
            list.Sort((a, b) => b.Value.CompareTo(a.Value));
            float total = 0f; foreach (var kv in list) total += kv.Value;
            if (list.Count == 0 || total <= 0f) return vw;
            vw.b0 = list[0].Key; vw.w0 = list[0].Value / total;
            if (list.Count > 1) { vw.b1 = list[1].Key; vw.w1 = list[1].Value / total; }
            if (list.Count > 2) { vw.b2 = list[2].Key; vw.w2 = list[2].Value / total; }
            if (list.Count > 3) { vw.b3 = list[3].Key; vw.w3 = list[3].Value / total; }
            return vw;
        }

        static void AddAutoWeights(Rig rig, Vector3 p, float scale, float[] acc)
        {
            // Inverse distance (power 4) to user bone segments.
            float sum = 0f;
            int n = rig.bones.Count;
            Span<float> w = n <= 256 ? stackalloc float[n] : new float[n];
            for (int i = 0; i < n; i++)
            {
                if (rig.bones[i].sourceBoneId < 0 || rig.bones[i].mouthBone) { w[i] = 0; continue; }
                float d = rig.DistanceToBone(i, p) + 1e-3f;
                float d2 = d * d;
                w[i] = 1f / (d2 * d2);
                sum += w[i];
            }
            if (sum <= 0f) { acc[0] += scale; return; }
            for (int i = 0; i < n; i++) if (w[i] > 0f) acc[i] += scale * w[i] / sum;
        }

        static VertexWeights TopFour(float[] acc)
        {
            int b0 = 0, b1 = 0, b2 = 0, b3 = 0; float w0 = 0, w1 = 0, w2 = 0, w3 = 0;
            for (int i = 0; i < acc.Length; i++)
            {
                float w = acc[i];
                if (w <= w3) continue;
                if (w > w0) { b3 = b2; w3 = w2; b2 = b1; w2 = w1; b1 = b0; w1 = w0; b0 = i; w0 = w; }
                else if (w > w1) { b3 = b2; w3 = w2; b2 = b1; w2 = w1; b1 = i; w1 = w; }
                else if (w > w2) { b3 = b2; w3 = w2; b2 = i; w2 = w; }
                else { b3 = i; w3 = w; }
            }
            // Drop negligible influences.
            float s = w0 + w1 + w2 + w3;
            if (s <= 0f) return new VertexWeights { b0 = 0, w0 = 1f };
            w0 /= s; w1 /= s; w2 /= s; w3 /= s;
            if (w3 < 0.01f) w3 = 0; if (w2 < 0.01f) w2 = 0; if (w1 < 0.01f) w1 = 0;
            s = w0 + w1 + w2 + w3;
            return new VertexWeights { b0 = b0, b1 = b1, b2 = b2, b3 = b3, w0 = w0 / s, w1 = w1 / s, w2 = w2 / s, w3 = w3 / s };
        }
    }
}
