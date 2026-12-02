using UnityEngine;

namespace CritterCrafter
{
    /// <summary>Starter creatures so a new user immediately has something to poke at.</summary>
    public static class SampleCritters
    {
        static ShapeNode Add(CritterModel m, ShapeType t, string name, Vector3 pos, Vector3 rot, Vector3 scale, Color col,
            BlendMode blend = BlendMode.SmoothUnion, float k = 0.12f)
        {
            var s = ShapeLibrary.NewShape(m, t, name);
            s.position = pos; s.rotation = rot; s.scale = scale; s.color = col; s.blend = blend; s.blendRadius = k;
            m.shapes.Add(s);
            return s;
        }

        static ShapeNode AddPreset(CritterModel m, string preset, Vector3 pos, Vector3 rot, Color? col = null)
        {
            foreach (var e in ShapeLibrary.Entries)
            {
                if (e.name != preset) continue;
                var s = e.create(m);
                s.position = pos; s.rotation = rot;
                if (col.HasValue) s.color = col.Value;
                m.shapes.Add(s);
                return s;
            }
            return null;
        }

        public static ShapeNode MirrorCopy(CritterModel m, ShapeNode s)
        {
            var c = s.Clone();
            c.id = m.NewId();
            c.name = s.name.Contains(".L") ? s.name.Replace(".L", ".R") : s.name + " (mirror)";
            c.position = new Vector3(-s.position.x, s.position.y, s.position.z);
            c.rotation = new Vector3(s.rotation.x, -s.rotation.y, -s.rotation.z);
            foreach (var p in c.splinePoints) p.position = new Vector3(-p.position.x, p.position.y, p.position.z);
            // splines are mirrored through their own points; keep scale
            c.mirrorPartnerId = s.id; s.mirrorPartnerId = c.id;
            m.shapes.Add(c);
            return c;
        }

        /// <summary>A small four-legged critter that exercises blending, hard unions, cuts, splines, eyes and bones.</summary>
        public static CritterModel Blobby()
        {
            var m = new CritterModel();
            var skin = new Color(0.45f, 0.7f, 0.85f);
            var belly = new Color(0.93f, 0.88f, 0.7f);
            var root = m.EnsureRootBone();
            root.position = new Vector3(0, 0.45f, 0);

            var body = Add(m, ShapeType.Egg, "Body", new Vector3(0, 0.5f, 0), new Vector3(90, 0, 0), new Vector3(0.6f, 0.75f, 0.5f), skin);
            body.taper = 0.25f;
            var bellyS = Add(m, ShapeType.Sphere, "Belly", new Vector3(0, 0.4f, 0.05f), Vector3.zero, new Vector3(0.48f, 0.38f, 0.6f), belly, k: 0.05f);
            var head = Add(m, ShapeType.Sphere, "Head", new Vector3(0, 0.78f, 0.38f), Vector3.zero, new Vector3(0.48f, 0.42f, 0.45f), skin, k: 0.15f);
            var snout = Add(m, ShapeType.Cube, "Snout", new Vector3(0, 0.72f, 0.6f), new Vector3(10, 0, 0), new Vector3(0.24f, 0.16f, 0.16f), skin, k: 0.06f);
            snout.roundness = 0.12f;
            var mouth = AddPreset(m, "Mouth Cutter", new Vector3(0, 0.66f, 0.68f), Vector3.zero);
            mouth.cutTargets.Add(snout.id);
            mouth.cutTargets.Add(head.id);

            // Hard-union back plates (keep their corners)
            for (int i = 0; i < 3; i++)
            {
                var plate = Add(m, ShapeType.Pyramid, "Plate " + (i + 1), new Vector3(0, 0.78f - i * 0.02f, 0.05f - i * 0.18f), new Vector3(-15, 0, 0),
                    new Vector3(0.12f, 0.16f, 0.06f), new Color(0.95f, 0.55f, 0.3f), BlendMode.HardUnion, 0f);
                plate.roundness = 0f;
            }

            var tail = AddPreset(m, "Tail", new Vector3(0, 0.5f, -0.3f), Vector3.zero, skin);

            // Legs (left, then mirrored)
            var legFL = AddPreset(m, "Leg", new Vector3(0.17f, 0.42f, 0.2f), Vector3.zero, skin); legFL.name = "Leg Front.L";
            var legBL = AddPreset(m, "Leg", new Vector3(0.17f, 0.42f, -0.18f), Vector3.zero, skin); legBL.name = "Leg Back.L";
            MirrorCopy(m, legFL); MirrorCopy(m, legBL);

            // A cube with a ball cut out of it (hat), cut only applies to the hat
            var hat = Add(m, ShapeType.Cube, "Hat", new Vector3(0, 1.02f, 0.38f), new Vector3(0, 20, 0), new Vector3(0.18f, 0.12f, 0.18f),
                new Color(0.85f, 0.25f, 0.3f), BlendMode.HardUnion, 0f);
            hat.roundness = 0.01f;
            var hole = Add(m, ShapeType.Sphere, "Hat Hole", new Vector3(0.0f, 1.09f, 0.38f), Vector3.zero, Vector3.one * 0.15f, Color.white, BlendMode.Subtract, 0.0f);
            hole.cutTargets.Add(hat.id);

            // Eyes
            var eye = new EyeNode { id = m.NewId(), name = "Eye.L", position = new Vector3(0.12f, 0.88f, 0.55f), rotation = new Vector3(-10, 20, 0), size = 0.12f, lidColor = skin };
            m.eyes.Add(eye);
            var eyeR = eye.Clone(); eyeR.id = m.NewId(); eyeR.name = "Eye.R"; eyeR.position = new Vector3(-0.12f, 0.88f, 0.55f); eyeR.rotation = new Vector3(-10, -20, 0);
            eyeR.mirrorPartnerId = eye.id; eye.mirrorPartnerId = eyeR.id;
            m.eyes.Add(eyeR);

            // Skeleton: spine + neck/head + tail
            var spine = new BoneNode { id = m.NewId(), name = "Spine", parentId = root.id, position = new Vector3(0, 0.52f, 0.12f) };
            var neck = new BoneNode { id = m.NewId(), name = "Head", parentId = spine.id, position = new Vector3(0, 0.7f, 0.32f), joint = JointType.Ball,
                minAngles = new Vector3(-30, -45, -20), maxAngles = new Vector3(30, 45, 20) };
            var tailB = new BoneNode { id = m.NewId(), name = "Tail", parentId = root.id, position = new Vector3(0, 0.5f, -0.3f) };
            var tailTip = new BoneNode { id = m.NewId(), name = "TailTip", parentId = tailB.id, position = new Vector3(0, 0.65f, -0.7f) };
            m.bones.Add(spine); m.bones.Add(neck); m.bones.Add(tailB); m.bones.Add(tailTip);
            head.boneId = neck.id; snout.boneId = neck.id; hat.boneId = neck.id;

            // Animation: tail wag + head bob
            var idle = new CritterClip { name = "Idle", length = 1.2f, loop = true };
            idle.keys.Add(new AnimKeyframe { time = 0f, poses = { new BonePose { boneId = tailB.id, rotation = new Vector3(0, -25, 0) }, new BonePose { boneId = neck.id } } });
            idle.keys.Add(new AnimKeyframe { time = 0.6f, poses = { new BonePose { boneId = tailB.id, rotation = new Vector3(0, 25, 0) }, new BonePose { boneId = neck.id, rotation = new Vector3(10, 0, 0), scale = new Vector3(1.05f, 0.95f, 1.05f) } } });
            m.clips.Add(idle);

            // A little paint: spots on the flanks
            var bodyXf = new Xform(body.position, body.rotation, Vector3.one);
            var spot = new Color(0.2f, 0.35f, 0.6f, 1f);
            foreach (var w in new[] { new Vector3(0.28f, 0.55f, 0.02f), new Vector3(0.26f, 0.6f, -0.16f), new Vector3(-0.28f, 0.58f, -0.05f) })
                m.paint.dabs.Add(new PaintDab { anchorPartId = body.id, filterPartId = body.id, localPos = bodyXf.InverseTransformPoint(w), radius = 0.07f, hardness = 0.7f, color = spot });
            m.paint.textureSize = 1024;
            return m;
        }
    }
}
