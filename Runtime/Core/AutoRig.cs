using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace CritterCrafter
{
    /// <summary>
    /// Builds a skeleton from body-part tags (ShapeNode.role): a spine through the body, a neck and head, a jaw
    /// for the mouth, and a chain of bones through every leg, arm, tail, ear, wing, fin, tentacle and antenna.
    /// Hard bits (head, cheeks, nose, horns, hands, feet, mouth...) are bound rigidly to the right bone; the rest
    /// bends smoothly with the bones near it.
    /// </summary>
    public static class AutoRig
    {
        public sealed class Result
        {
            public int bonesAdded;
            public readonly List<string> notes = new List<string>();
        }

        public static string RoleLabel(PartRole r) => r == PartRole.None ? "-" : r.ToString().ToLowerInvariant();

        /// <summary>Roles that get a chain of bones of their own.</summary>
        public static bool IsLimb(PartRole r) =>
            r == PartRole.Arm || r == PartRole.Hand || r == PartRole.Leg || r == PartRole.Foot || r == PartRole.Tail ||
            r == PartRole.Ear || r == PartRole.Wing || r == PartRole.Fin || r == PartRole.Tentacle || r == PartRole.Antenna;

        /// <summary>Roles that ride on the head rigidly.</summary>
        public static bool IsFace(PartRole r) =>
            r == PartRole.Head || r == PartRole.Cheek || r == PartRole.Nose || r == PartRole.Brow || r == PartRole.Eye ||
            r == PartRole.Horn || r == PartRole.Hair;

        // ------------------------------------------------------------------ geometry of a part

        /// <summary>World points along a part: the spline's points, or the two ends of its longest axis and its middle.</summary>
        public static List<Vector3> PartPoints(ShapeNode s)
        {
            var xf = s.GetXform();
            var l = new List<Vector3>();
            if (s.type == ShapeType.Spline && s.splinePoints.Count > 0)
            {
                foreach (var p in s.splinePoints) l.Add(xf.TransformPoint(p.position));
                return l;
            }
            var sc = new Vector3(Math.Abs(s.scale.x), Math.Abs(s.scale.y), Math.Abs(s.scale.z));
            int axis = sc.x >= sc.y && sc.x >= sc.z ? 0 : sc.y >= sc.z ? 1 : 2;
            var local = Vector3.zero; local[axis] = 0.5f;
            var a = xf.TransformPoint(local);
            var b = xf.TransformPoint(-local);
            l.Add(a); l.Add(xf.position); l.Add(b);
            return l;
        }

        /// <summary>World bounds of a part (its box, or its spline points with their radii).</summary>
        public static Bounds PartBounds(ShapeNode s)
        {
            var xf = s.GetXform();
            var b = new Bounds(xf.position, Vector3.zero);
            if (s.type == ShapeType.Spline && s.splinePoints.Count > 0)
            {
                float k = Math.Max(Math.Abs(s.scale.x), Math.Max(Math.Abs(s.scale.y), Math.Abs(s.scale.z)));
                foreach (var p in s.splinePoints)
                    b.Encapsulate(new Bounds(xf.TransformPoint(p.position), Vector3.one * (p.radius * 2f * k)));
                return b;
            }
            for (int i = 0; i < 8; i++)
                b.Encapsulate(xf.TransformPoint(new Vector3((i & 1) == 0 ? -0.5f : 0.5f, (i & 2) == 0 ? -0.5f : 0.5f, (i & 4) == 0 ? -0.5f : 0.5f)));
            return b;
        }

        static float Volume(Bounds b) => b.size.x * b.size.y * b.size.z;

        static bool Touch(Bounds a, Bounds b)
        {
            float m = 0.02f + 0.1f * Math.Min(a.size.magnitude, b.size.magnitude);
            a.Expand(m);
            return a.Intersects(b);
        }

        static float SegmentDistance(Vector3 p, Vector3 a, Vector3 b)
        {
            var ab = b - a;
            float t = Vector3.Dot(p - a, ab) / Math.Max(Vector3.Dot(ab, ab), 1e-9f);
            t = Mathf.Clamp01(t);
            return CritterMath.Length(p - (a + ab * t));
        }

        static float PolylineDistance(Vector3 p, IList<Vector3> line)
        {
            if (line.Count == 1) return CritterMath.Length(p - line[0]);
            float best = float.MaxValue;
            for (int i = 1; i < line.Count; i++) best = Math.Min(best, SegmentDistance(p, line[i - 1], line[i]));
            return best;
        }

        // ------------------------------------------------------------------ tag guessing

        static readonly (string word, PartRole role)[] Words =
        {
            ("body", PartRole.Body), ("torso", PartRole.Body), ("belly", PartRole.Body), ("chest", PartRole.Body), ("trunk", PartRole.Body), ("hips", PartRole.Body),
            ("head", PartRole.Head), ("face", PartRole.Head), ("skull", PartRole.Head),
            ("neck", PartRole.Neck),
            ("arm", PartRole.Arm), ("shoulder", PartRole.Arm), ("elbow", PartRole.Arm), ("forearm", PartRole.Arm),
            ("hand", PartRole.Hand), ("paw", PartRole.Hand), ("claw", PartRole.Hand), ("finger", PartRole.Hand), ("fist", PartRole.Hand),
            ("leg", PartRole.Leg), ("thigh", PartRole.Leg), ("shin", PartRole.Leg),
            ("foot", PartRole.Foot), ("feet", PartRole.Foot), ("hoof", PartRole.Foot), ("toe", PartRole.Foot),
            ("tail", PartRole.Tail),
            ("ear", PartRole.Ear),
            ("wing", PartRole.Wing),
            ("fin", PartRole.Fin), ("flipper", PartRole.Fin),
            ("tentacle", PartRole.Tentacle),
            ("antenna", PartRole.Antenna), ("feeler", PartRole.Antenna),
            ("horn", PartRole.Horn), ("antler", PartRole.Horn), ("spike", PartRole.Horn),
            ("mouth", PartRole.Mouth), ("lip", PartRole.Mouth), ("beak", PartRole.Mouth), ("teeth", PartRole.Mouth), ("tooth", PartRole.Mouth), ("tongue", PartRole.Mouth),
            ("jaw", PartRole.Jaw),
            ("cheek", PartRole.Cheek), ("blush", PartRole.Cheek),
            ("nose", PartRole.Nose), ("snout", PartRole.Nose), ("muzzle", PartRole.Nose),
            ("brow", PartRole.Brow), ("eyebrow", PartRole.Brow),
            ("eye", PartRole.Eye), ("pupil", PartRole.Eye),
            ("hair", PartRole.Hair), ("mane", PartRole.Hair), ("fur", PartRole.Hair), ("tuft", PartRole.Hair),
            ("hat", PartRole.Accessory), ("shell", PartRole.Accessory), ("bow", PartRole.Accessory),
        };

        /// <summary>Words in a part name: "legFL.L" gives leg, fl, l.</summary>
        static List<string> Tokens(string name)
        {
            var l = new List<string>();
            var cur = new System.Text.StringBuilder();
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                bool split = !char.IsLetter(c) || (char.IsUpper(c) && i > 0 && char.IsLower(name[i - 1]));
                if (split && cur.Length > 0) { l.Add(cur.ToString()); cur.Clear(); }
                if (char.IsLetter(c)) cur.Append(char.ToLowerInvariant(c));
            }
            if (cur.Length > 0) l.Add(cur.ToString());
            return l;
        }

        /// <summary>A tag guessed from a part name, or None.</summary>
        public static PartRole RoleFromName(string name)
        {
            foreach (var t in Tokens(name ?? ""))
            {
                string w = t.EndsWith("s") && t.Length > 3 && t != "hips" ? t.Substring(0, t.Length - 1) : t;
                foreach (var (word, role) in Words) if (w == word) return role;
            }
            return PartRole.None;
        }

        /// <summary>
        /// Fills in tags for untagged parts: from their names, then the part around the eyes becomes the head and
        /// the biggest remaining part the body. Returns how many parts got a tag.
        /// </summary>
        public static int GuessRoles(CritterModel m)
        {
            int n = 0;
            var parts = m.shapes.Where(s => s.IsAdditive && s.visible).ToList();
            foreach (var s in parts)
            {
                if (s.role != PartRole.None) continue;
                var r = RoleFromName(s.name);
                if (r != PartRole.None) { s.role = r; n++; }
            }
            if (!parts.Any(s => s.role == PartRole.Head) && m.eyes.Count > 0)
            {
                // the head is the part the eyes sit in (closest surface-ish, by bounds)
                var eyeMid = Vector3.zero;
                foreach (var e in m.eyes) eyeMid += e.position;
                eyeMid /= m.eyes.Count;
                ShapeNode best = null; float bestD = float.MaxValue;
                foreach (var s in parts.Where(s => s.role == PartRole.None || s.role == PartRole.Body))
                {
                    var b = PartBounds(s);
                    float d = CritterMath.Length(Vector3.Max(b.min, Vector3.Min(b.max, eyeMid)) - eyeMid) + 0.05f * b.size.magnitude;
                    if (d < bestD) { bestD = d; best = s; }
                }
                bool bodyAlso = best != null && best.role == PartRole.Body;
                // a lone blob creature: its body is its head too, keep it as the body
                if (best != null && !bodyAlso && bestD < 0.3f) { best.role = PartRole.Head; n++; }
            }
            if (!parts.Any(s => s.role == PartRole.Body))
            {
                var body = parts.Where(s => s.role == PartRole.None).OrderByDescending(s => Volume(PartBounds(s))).FirstOrDefault();
                if (body != null) { body.role = PartRole.Body; n++; }
            }
            // untagged parts hanging below the body are most likely legs
            var bodies = parts.Where(s => s.role == PartRole.Body).Select(PartBounds).ToList();
            if (bodies.Count > 0)
            {
                var bb = bodies[0]; foreach (var b in bodies) bb.Encapsulate(b);
                foreach (var s in parts.Where(s => s.role == PartRole.None))
                {
                    var b = PartBounds(s);
                    bool below = b.center.y < bb.min.y + bb.size.y * 0.25f && b.min.y < bb.min.y - 0.02f;
                    bool tall = b.size.y > Math.Max(b.size.x, b.size.z) * 1.2f;
                    if (below && tall && Touch(b, bb)) { s.role = PartRole.Leg; n++; }
                }
            }
            foreach (var s in parts)
            {
                var partner = m.FindShape(s.mirrorPartnerId);
                if (partner != null && partner.role == PartRole.None && s.role != PartRole.None) { partner.role = s.role; n++; }
            }
            return n;
        }

        // ------------------------------------------------------------------ building

        sealed class Group
        {
            public PartRole role;              // the main role (Arm for arm + hand, Leg for leg + foot)
            public readonly List<ShapeNode> parts = new List<ShapeNode>();
            public Bounds bounds;
            public bool HasEnd(PartRole r) => parts.Any(p => p.role == r);
        }

        static PartRole GroupRole(PartRole r) =>
            r == PartRole.Hand ? PartRole.Arm : r == PartRole.Foot ? PartRole.Leg : r == PartRole.Jaw ? PartRole.Mouth : r;

        /// <summary>Joins touching parts of the same kind (an upper and a lower leg and a foot make one leg).</summary>
        static List<Group> Cluster(IEnumerable<ShapeNode> parts)
        {
            var groups = new List<Group>();
            foreach (var s in parts)
            {
                var role = GroupRole(s.role);
                var b = PartBounds(s);
                var touching = groups.Where(g => g.role == role && Touch(g.bounds, b)).ToList();
                Group into;
                if (touching.Count == 0) { into = new Group { role = role, bounds = b }; groups.Add(into); }
                else
                {
                    into = touching[0];
                    for (int i = 1; i < touching.Count; i++)
                    {
                        into.parts.AddRange(touching[i].parts);
                        into.bounds.Encapsulate(touching[i].bounds);
                        groups.Remove(touching[i]);
                    }
                    into.bounds.Encapsulate(b);
                }
                into.parts.Add(s);
            }
            return groups;
        }

        static string Side(Vector3 p) => p.x > 0.02f ? ".L" : p.x < -0.02f ? ".R" : "";

        /// <summary>
        /// Builds the skeleton from the tags. With replace, every bone but the root is removed first (animation
        /// keys on removed bones stop doing anything). Untagged parts keep a rigid bone if theirs survives.
        /// </summary>
        public static Result Build(CritterModel m, bool replace = true)
        {
            var res = new Result();
            var root = m.EnsureRootBone();
            if (replace)
            {
                m.bones.RemoveAll(b => b.id != root.id && !CritterOps.IsMouthBone(m, b.id));   // mouth bones keep their keys
                foreach (var s in m.shapes) if (m.FindBone(s.boneId) == null || s.role != PartRole.None) s.boneId = -1;
                foreach (var e in m.eyes) if (m.FindBone(e.boneId) == null) e.boneId = -1;
            }
            var parts = m.shapes.Where(s => s.IsAdditive && s.visible).ToList();
            var tagged = parts.Where(s => s.role != PartRole.None).ToList();
            if (tagged.Count == 0)
            {
                res.notes.Add("No parts are tagged yet. Tag them (or use \"guess tags\") and try again.");
                return res;
            }

            var all = PartBounds(parts[0]);
            foreach (var s in parts) all.Encapsulate(PartBounds(s));

            // ---- body and spine
            var bodyParts = tagged.Where(s => s.role == PartRole.Body).ToList();
            if (bodyParts.Count == 0)
            {
                res.notes.Add("No part is tagged body: the biggest untagged part is used as the body.");
                var big = parts.Where(s => s.role == PartRole.None).OrderByDescending(s => Volume(PartBounds(s))).FirstOrDefault()
                          ?? parts.OrderByDescending(s => Volume(PartBounds(s))).First();
                bodyParts.Add(big);
            }
            var body = PartBounds(bodyParts[0]);
            foreach (var s in bodyParts) body.Encapsulate(PartBounds(s));

            var headParts = tagged.Where(s => s.role == PartRole.Head).ToList();
            Bounds? head = null;
            if (headParts.Count > 0) { var hb = PartBounds(headParts[0]); foreach (var s in headParts) hb.Encapsulate(PartBounds(s)); head = hb; }
            else if (m.eyes.Count > 0 || tagged.Any(s => IsFace(s.role) || GroupRole(s.role) == PartRole.Mouth))
            {
                // no head tagged but there is a face: the face sits on the body, so the body's front end is the head
                res.notes.Add("No part is tagged head: face parts ride on the chest.");
            }

            bool upright = body.size.y > body.size.z * 1.15f;
            Vector3 axis;
            if (upright) axis = Vector3.up;
            else
            {
                float forward = head.HasValue ? head.Value.center.z - body.center.z : 1f;
                axis = forward >= 0 ? Vector3.forward : Vector3.back;
            }
            float half = Math.Abs(Vector3.Dot(body.extents, axis));
            var c = body.center;
            Vector3 hipsP, chestP;
            if (upright) { hipsP = new Vector3(c.x, body.min.y + body.size.y * 0.3f, c.z); chestP = new Vector3(c.x, body.max.y - body.size.y * 0.2f, c.z); }
            else { hipsP = c - axis * half * 0.65f; chestP = c + axis * half * 0.6f; }
            hipsP.x = 0f; chestP.x = Math.Abs(c.x) < 0.05f ? 0f : c.x;

            root.position = new Vector3(0f, all.min.y, hipsP.z);
            var hips = AddBone(m, "Hips", root, hipsP, res);
            var spine = AddBone(m, "Spine", hips, (hipsP + chestP) * 0.5f, res);
            var chest = AddBone(m, "Chest", spine, chestP, res);
            var spineLine = new List<Vector3> { hipsP, spine.position, chestP };
            var core = new List<BoneNode> { hips, spine, chest };
            foreach (var s in bodyParts) if (s.role == PartRole.Body) s.boneId = -1;

            // ---- neck and head
            BoneNode headBone = null;
            var neckGroups = Cluster(tagged.Where(s => s.role == PartRole.Neck));
            BoneNode neckTop = chest;
            if (head.HasValue)
            {
                var hc = head.Value.center;
                float hr = Math.Min(head.Value.extents.x, Math.Min(head.Value.extents.y, head.Value.extents.z));
                var toBody = chestP - hc;
                var basePoint = hc + (CritterMath.Length(toBody) > 1e-4f ? CritterMath.Normalize(toBody) * hr * 0.6f : Vector3.down * hr * 0.6f);
                if (neckGroups.Count > 0)
                {
                    var pts = neckGroups.SelectMany(g => g.parts).SelectMany(PartPoints).OrderBy(p => CritterMath.Length(p - chestP)).ToList();
                    pts.Insert(0, chestP);
                    pts.Add(basePoint);
                    var neck = ChainAlong(m, chest, pts, 2, "Neck", "", res);
                    if (neck.Count > 0) { neckTop = neck[neck.Count - 1]; core.AddRange(neck); spineLine.AddRange(neck.Select(b => b.position)); }
                }
                headBone = AddBone(m, "Head", neckTop, basePoint, res);
                foreach (var s in headParts) s.boneId = headBone.id;
                core.Add(headBone);
            }
            else if (neckGroups.Count > 0)
            {
                var pts = neckGroups.SelectMany(g => g.parts).SelectMany(PartPoints).OrderBy(p => CritterMath.Length(p - chestP)).ToList();
                pts.Insert(0, chestP);
                var neck = ChainAlong(m, chest, pts, 2, "Neck", "", res);
                if (neck.Count > 0) { neckTop = neck[neck.Count - 1]; core.AddRange(neck); }
            }
            var faceBone = headBone ?? neckTop;
            var faceCenter = head?.center ?? neckTop.position;

            // ---- jaw
            foreach (var g in Cluster(tagged.Where(s => GroupRole(s.role) == PartRole.Mouth)))
            {
                var mc = g.bounds.center;
                // hinge at the back of the mouth, towards the middle of the head
                var back = faceCenter - mc; back.y = Math.Max(0f, back.y);
                var pivot = mc + back * 0.6f;
                var jaw = AddBone(m, "Jaw" + Side(mc), faceBone, pivot, res);
                jaw.joint = JointType.Hinge; jaw.hingeAxis = Axis.X;
                jaw.minAngles = new Vector3(-5, 0, 0); jaw.maxAngles = new Vector3(35, 0, 0);
                foreach (var s in g.parts) s.boneId = jaw.id;
            }

            // ---- face bits and eyes ride on the head
            foreach (var s in tagged.Where(s => IsFace(s.role) && s.role != PartRole.Head)) s.boneId = faceBone.id;
            foreach (var e in m.eyes) if (e.boneId < 0 || replace) e.boneId = headBone != null ? headBone.id : NearestBone(core, e.position).id;

            // ---- limbs
            var names = new Dictionary<string, int>();
            var limbs = Cluster(tagged.Where(s => IsLimb(s.role)));
            var perSide = limbs.GroupBy(g => g.role.ToString() + Side(g.bounds.center)).ToDictionary(x => x.Key, x => x.Count());
            foreach (var g in limbs.OrderByDescending(g => upright ? g.bounds.center.y : Vector3.Dot(g.bounds.center, axis)))
            {
                var pts = g.parts.SelectMany(PartPoints).ToList();
                bool onHead = g.role == PartRole.Ear || g.role == PartRole.Antenna;
                Func<Vector3, float> distToCore = onHead
                    ? (Func<Vector3, float>)(p => CritterMath.Length(p - faceCenter))
                    : p => PolylineDistance(p, spineLine);
                var attach = pts.OrderBy(distToCore).First();
                var tip = pts.OrderByDescending(p => CritterMath.Length(p - attach)).First();
                float len = CritterMath.Length(tip - attach);
                if (len < 1e-3f) continue;
                var path = pts.OrderBy(p => CritterMath.Length(p - attach)).ToList();

                BoneNode parent;
                if (onHead) parent = faceBone;
                else if (g.role == PartRole.Leg || g.role == PartRole.Tail) parent = NearestBone(new[] { hips, spine, chest }, attach, prefer: g.role == PartRole.Tail ? hips : null);
                else if (g.role == PartRole.Arm || g.role == PartRole.Wing) parent = NearestBone(new[] { spine, chest }.Concat(core.Where(b => b.name.StartsWith("Neck"))), attach);
                else parent = NearestBone(core, attach);

                // a hip / shoulder sits a little inside the body so the top of the limb bends with it
                if (!onHead && (g.role == PartRole.Leg || g.role == PartRole.Arm))
                {
                    var inward = parent.position - attach; inward.y = 0;
                    if (CritterMath.Length(inward) > 1e-4f) path.Insert(0, attach + CritterMath.Normalize(inward) * Math.Min(len * 0.12f, CritterMath.Length(inward) * 0.5f));
                }

                int segs;
                string[] jointNames;
                switch (g.role)
                {
                    case PartRole.Leg: segs = g.HasEnd(PartRole.Foot) ? 3 : 2; jointNames = new[] { "Hip", "Knee", "Ankle", "Toe" }; break;
                    case PartRole.Arm: segs = g.HasEnd(PartRole.Hand) ? 3 : 2; jointNames = new[] { "Shoulder", "Elbow", "Wrist", "Fingers" }; break;
                    case PartRole.Wing: segs = 3; jointNames = new[] { "Wing", "WingMid", "WingTip", "WingEnd" }; break;
                    case PartRole.Tail: segs = Mathf.Clamp(Mathf.RoundToInt(len / 0.12f), 3, 8); jointNames = null; break;
                    case PartRole.Tentacle: segs = Mathf.Clamp(Mathf.RoundToInt(len / 0.1f), 3, 8); jointNames = null; break;
                    default: segs = 2; jointNames = null; break;
                }
                string side = Side(attach);
                string baseName = g.role.ToString();
                string key = baseName + side;
                names[key] = names.TryGetValue(key, out int k) ? k + 1 : 1;
                int count = perSide.TryGetValue(g.role.ToString() + Side(g.bounds.center), out int pc) ? pc : 1;
                // two pairs of legs: front and back (top and bottom when standing up); more: numbered
                string extra = count <= 1 ? "" : count == 2 ? (names[key] == 1 ? (upright ? "Upper" : "Front") : (upright ? "Lower" : "Back")) : names[key].ToString();

                var chain = ChainAlong(m, parent, path, segs, baseName, side, res);
                for (int i = 0; i < chain.Count; i++)
                    chain[i].name = jointNames != null && i < jointNames.Length ? extra + jointNames[i] + side : $"{extra}{baseName}{i + 1}{side}";
                if (g.role == PartRole.Leg || g.role == PartRole.Arm)
                    for (int i = 1; i < Math.Min(chain.Count - 1, 2); i++)
                    {
                        // knees and elbows: hinges
                        chain[i].joint = JointType.Hinge; chain[i].hingeAxis = Axis.X;
                        chain[i].minAngles = new Vector3(-130, 0, 0); chain[i].maxAngles = new Vector3(130, 0, 0);
                    }
                // hands and feet ride rigidly on the wrist / ankle
                var end = chain.Count >= 2 ? chain[chain.Count - 2] : chain.LastOrDefault();
                foreach (var s in g.parts)
                    s.boneId = (s.role == PartRole.Hand || s.role == PartRole.Foot) && end != null ? end.id : -1;
            }

            // ---- loose rigid bits (accessories): on the nearest bone
            var allBones = m.bones.Where(b => b.id != root.id && !CritterOps.IsMouthBone(m, b.id)).ToList();
            foreach (var s in tagged.Where(s => s.role == PartRole.Accessory))
                s.boneId = NearestBone(allBones, PartBounds(s).center).id;

            // mouths ride on the head (or the jaw, if their mouth parts made one)
            if (m.mouths != null)
                foreach (var mo in m.mouths)
                {
                    mo.boneId = (headBone ?? NearestBone(core, mo.position)).id;
                    CritterOps.SyncMouthBones(m, mo);
                }
            PairMirrors(m);
            if (!head.HasValue && headParts.Count == 0 && m.eyes.Count == 0 && !tagged.Any(s => IsFace(s.role))) res.notes.Add("No head: the skeleton ends at the chest.");
            return res;
        }

        static BoneNode AddBone(CritterModel m, string name, BoneNode parent, Vector3 at, Result res)
        {
            var b = new BoneNode { id = m.NewId(), name = name, parentId = parent.id, position = at };
            m.bones.Add(b);
            res.bonesAdded++;
            return b;
        }

        /// <summary>segs+1 bones evenly along a path (the first at its start), each the child of the one before.</summary>
        static List<BoneNode> ChainAlong(CritterModel m, BoneNode parent, List<Vector3> path, int segs, string baseName, string side, Result res)
        {
            // drop points that double back so the path runs from start to end
            var clean = new List<Vector3> { path[0] };
            for (int i = 1; i < path.Count; i++)
                if (CritterMath.Length(path[i] - clean[clean.Count - 1]) > 1e-3f) clean.Add(path[i]);
            if (clean.Count < 2) return new List<BoneNode>();
            var pts = CritterOps.Resample(clean, segs + 1);
            var chain = new List<BoneNode>();
            var prev = parent;
            for (int i = 0; i < pts.Count; i++)
            {
                prev = AddBone(m, $"{baseName}{i + 1}{side}", prev, pts[i], res);
                chain.Add(prev);
            }
            return chain;
        }

        static BoneNode NearestBone(IEnumerable<BoneNode> bones, Vector3 p, BoneNode prefer = null)
        {
            if (prefer != null) return prefer;
            BoneNode best = null; float bd = float.MaxValue;
            foreach (var b in bones)
            {
                float d = CritterMath.Length(b.position - p);
                if (d < bd) { bd = d; best = b; }
            }
            return best;
        }

        /// <summary>Links .L and .R bones that mirror each other so posing one with symmetry poses both.</summary>
        public static void PairMirrors(CritterModel m)
        {
            foreach (var l in m.bones.Where(b => b.name.EndsWith(".L")))
            {
                string other = l.name.Substring(0, l.name.Length - 2) + ".R";
                var r = m.bones.FirstOrDefault(b => b.name == other);
                if (r == null) continue;
                l.mirrorPartnerId = r.id; r.mirrorPartnerId = l.id;
            }
        }
    }
}
