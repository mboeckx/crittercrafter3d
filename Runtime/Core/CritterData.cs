using System;
using System.Collections.Generic;
using UnityEngine;

namespace CritterCrafter
{
    public enum ShapeType
    {
        // ---- Basic primitives ----
        Sphere, Cube, Cylinder, Cone, Capsule, Torus, Egg, Pyramid, Octahedron, HexPrism,
        TriPrism, Wedge, Dome, Tube, Arc, Star, Link, RoundCone, Bean, Crescent, Teardrop, Leaf,
        /// <summary>Lightning bolt: a zigzag band (count = zigzags, angle = how far each zig leans, thickness = width, taper = sharp tip).</summary>
        Bolt,
        // ---- Advanced ----
        /// <summary>Chain of control points with individual radii (snake, tentacle, claw, horn, limb...).</summary>
        Spline = 100,
        /// <summary>An imported external mesh (voxelised into a distance grid, see <see cref="MeshVolume"/>).</summary>
        ImportedMesh = 101,
        /// <summary>A drawn 2D outline (in local XZ) pulled up along Y. Combine with top width/depth to narrow the top.</summary>
        Sketch = 102,
    }

    /// <summary>Body-part tag used by the auto rig. Append only: the values are saved.</summary>
    public enum PartRole
    {
        None, Body, Head, Neck, Arm, Hand, Leg, Foot, Tail, Ear, Wing, Fin, Tentacle, Antenna,
        Horn, Mouth, Jaw, Cheek, Nose, Brow, Eye, Hair, Accessory,
    }

    public enum BlendMode
    {
        /// <summary>Melts into what came before, like clay. Uses blendRadius.</summary>
        SmoothUnion,
        /// <summary>Keeps its own shape, makes hard corners where it meets the rest.</summary>
        HardUnion,
        /// <summary>Cuts itself out of the targets (or out of everything above it if no targets are set).</summary>
        Subtract,
        /// <summary>Keeps only the overlap with everything above it.</summary>
        Intersect,
    }

    [Serializable]
    public class SplinePoint
    {
        public Vector3 position;
        public float radius = 0.1f;
        public SplinePoint() { }
        public SplinePoint(Vector3 p, float r) { position = p; radius = r; }
    }

    [Serializable]
    public class ShapeNode
    {
        public int id;
        public string name = "Shape";
        public ShapeType type = ShapeType.Sphere;
        public bool visible = true;

        public Vector3 position;
        public Vector3 rotation;            // euler degrees
        public Vector3 scale = Vector3.one;

        [Tooltip("Edge rounding (cube, cylinder, prisms, ...)")] public float roundness = 0.05f;
        [Tooltip("Wall / tube / ring thickness")] public float thickness = 0.15f;
        [Tooltip("Taper amount (cone top radius, egg, teardrop tip, ...)")] public float taper = 0.3f;
        [Tooltip("Angle in degrees (arc opening, bean bend)")] public float angle = 180f;
        [Tooltip("Number of points (star)")] public int count = 5;

        // Deforms that work on every shape (added in 0.5; zero = off, so older files are unchanged).
        [Tooltip("Bends the shape along its height, in degrees (90 = a quarter circle)")] public float bend;
        [Tooltip("Which way it bends, in degrees around its own up axis (0 = towards its +X)")] public float bendDirection;
        [Tooltip("Narrows the top of the shape per axis: 0.5 = top half as wide (X) / deep (Z) as the bottom; negative flares it")]
        public Vector2 topTaper;
        public bool HasDeform => bend != 0f || topTaper != Vector2.zero;

        public BlendMode blend = BlendMode.SmoothUnion;
        [Tooltip("How far the clay-like blend reaches (world units). 0 = hard seam.")]
        public float blendRadius = 0.1f;
        [Tooltip("Subtract only: shapes to cut. Empty = cut everything above in the list.")]
        public List<int> cutTargets = new List<int>();

        [Tooltip("Base (fill) colour of this part")] public Color color = new Color(0.55f, 0.75f, 0.45f, 1f);

        [Tooltip("Bone this part is rigidly attached to. -1 = smooth automatic skinning")]
        public int boneId = -1;
        [Tooltip("Shape kept mirrored on the X axis with this one (-1 = none)")]
        public int mirrorPartnerId = -1;
        [Tooltip("Bones that may not move this part: turning one of them (or a bone further down its chain) leaves the part where it is")]
        public List<int> lockedBones = new List<int>();
        [Tooltip("Fewer triangles on this part: 0 = full detail, 0.9 = a tenth of them (added in 0.7)")]
        [Range(0f, 0.95f)] public float simplify;
        [Tooltip("What this part is (body, head, leg, ...). The auto rig builds bones from these tags.")]
        public PartRole role = PartRole.None;

        // Spline-only data (local space of the shape)
        public List<SplinePoint> splinePoints = new List<SplinePoint>();
        [Tooltip("Spline subdivisions per segment (smoother bends)")] public int splineSubdivisions = 4;

        // Imported mesh only
        public int volumeId = -1;

        // Sketch only: closed outline in local XZ (x, z), inside the -0.5..0.5 square
        public List<Vector2> outline = new List<Vector2>();

        public ShapeNode Clone()
        {
            var c = (ShapeNode)MemberwiseClone();
            c.cutTargets = new List<int>(cutTargets);
            c.lockedBones = lockedBones != null ? new List<int>(lockedBones) : new List<int>();
            c.splinePoints = new List<SplinePoint>();
            foreach (var sp in splinePoints) c.splinePoints.Add(new SplinePoint(sp.position, sp.radius));
            c.outline = outline != null ? new List<Vector2>(outline) : new List<Vector2>();
            return c;
        }

        public Xform GetXform() => new Xform(position, rotation, scale);
        public bool IsAdditive => blend == BlendMode.SmoothUnion || blend == BlendMode.HardUnion;
    }

    public enum SculptMode { Grab, Inflate, Deflate }

    /// <summary>One liquify / sculpt operation, stored so the creature stays editable afterwards.</summary>
    [Serializable]
    public class SculptStroke
    {
        public SculptMode mode = SculptMode.Grab;
        public Vector3 center;
        public float radius = 0.2f;
        /// <summary>Grab: displacement. Inflate/Deflate: x = strength.</summary>
        public Vector3 offset;
        public float strength = 0.05f;
        public SculptStroke Clone() => (SculptStroke)MemberwiseClone();
    }

    public enum EyeStyle { Round, Slit, Goat, Cartoon, Bug, Almond, Serious, Angry, Anime, AnimeStar }

    [Serializable]
    public class EyeNode
    {
        public int id;
        public string name = "Eye";
        public bool visible = true;
        public Vector3 position;
        public Vector3 rotation;     // the eye looks along local +Z
        public float size = 0.12f;
        public EyeStyle style = EyeStyle.Round;
        public Color scleraColor = new Color(0.97f, 0.97f, 0.93f);
        public Color irisColor = new Color(0.25f, 0.55f, 0.2f);
        public Color pupilColor = new Color(0.04f, 0.04f, 0.05f);
        [Range(0.05f, 0.95f)] public float irisSize = 0.55f;
        [Range(0.05f, 0.95f)] public float pupilSize = 0.45f;
        public bool hasLid = true;
        public Color lidColor = new Color(0.45f, 0.65f, 0.38f);
        [Range(0f, 90f)] public float lidOpenAngle = 55f;
        [Tooltip("Slants the lid: positive lowers the corner nearest the middle of the creature (angry), negative raises it (sad)")]
        [Range(-45f, 45f)] public float lidTilt;
        public int boneId = -1;
        public int mirrorPartnerId = -1;
        public EyeNode Clone() => (EyeNode)MemberwiseClone();
    }

    public enum JointType { Ball, Hinge }
    public enum Axis { X, Y, Z }

    [Serializable]
    public class BoneNode
    {
        public int id;
        public string name = "Bone";
        public int parentId = -1;
        /// <summary>Rest position in creature space. Rest rotation is identity.</summary>
        public Vector3 position;
        public JointType joint = JointType.Ball;
        public Axis hingeAxis = Axis.X;
        public Vector3 minAngles = new Vector3(-60, -60, -60);
        public Vector3 maxAngles = new Vector3(60, 60, 60);
        public int mirrorPartnerId = -1;
        public BoneNode Clone() => (BoneNode)MemberwiseClone();

        public Vector3 ClampEuler(Vector3 euler)
        {
            euler = CritterMath.Wrap180(euler);
            var r = new Vector3(
                Mathf.Clamp(euler.x, minAngles.x, maxAngles.x),
                Mathf.Clamp(euler.y, minAngles.y, maxAngles.y),
                Mathf.Clamp(euler.z, minAngles.z, maxAngles.z));
            if (joint == JointType.Hinge)
            {
                if (hingeAxis != Axis.X) r.x = 0;
                if (hingeAxis != Axis.Y) r.y = 0;
                if (hingeAxis != Axis.Z) r.z = 0;
            }
            return r;
        }
    }

    public enum MouthStyle { Smile, Toothy, Monster, Fangs, Anime, Cat, Beak }

    /// <summary>
    /// A mouth stuck on the surface: lips, a dark inside, teeth and a tongue. It owns four bones (upper lip,
    /// lower lip, left and right corner) so speech and screams are plain bone poses that export like any other.
    /// open / wide / smile / round are its resting shape; poses move the bones away from it.
    /// </summary>
    [Serializable]
    public class MouthNode
    {
        public int id;
        public string name = "Mouth";
        public bool visible = true;
        public MouthStyle style = MouthStyle.Smile;
        public Vector3 position;
        public Vector3 rotation;            // the mouth faces local +Z, its width runs along local X
        [Tooltip("Width of the mouth")] public float size = 0.22f;
        [Range(0f, 1f)] public float open = 0.25f;
        [Range(-1f, 1f)] public float wide;
        [Range(-1f, 1f)] public float smile = 0.3f;
        [Range(0f, 1f)] public float round;
        [Tooltip("Lip thickness (relative to the width)")] public float lipThickness = 0.1f;
        public bool teeth = true;
        public bool tongue = true;
        public Color lipColor = new Color(0.62f, 0.32f, 0.3f);
        public Color insideColor = new Color(0.22f, 0.06f, 0.07f);
        public Color teethColor = new Color(0.97f, 0.96f, 0.9f);
        public Color tongueColor = new Color(0.86f, 0.42f, 0.45f);
        [Tooltip("Bone the mouth rides on (-1 = nearest)")] public int boneId = -1;
        // generated bones (kept in CritterModel.bones)
        public int upperBoneId = -1, lowerBoneId = -1, cornerLBoneId = -1, cornerRBoneId = -1;
        public MouthNode Clone() => (MouthNode)MemberwiseClone();
    }

    [Serializable]
    public class BonePose
    {
        public int boneId;
        public Vector3 rotation;           // local euler (degrees), relative to rest
        public Vector3 scale = Vector3.one; // squash & stretch
        public Vector3 offset;             // positional offset (mainly for the root)
        public BonePose Clone() => (BonePose)MemberwiseClone();
    }

    [Serializable]
    public class AnimKeyframe
    {
        public float time;
        public List<BonePose> poses = new List<BonePose>();

        public BonePose Find(int boneId)
        {
            foreach (var p in poses) if (p.boneId == boneId) return p;
            return null;
        }
    }

    [Serializable]
    public class CritterClip
    {
        public string name = "Idle";
        public float length = 1f;
        public bool loop = true;
        public List<AnimKeyframe> keys = new List<AnimKeyframe>();
    }

    [Serializable]
    public class BlinkSettings
    {
        public bool enabled = true;
        public float minInterval = 2f;
        public float maxInterval = 6f;
        public float duration = 0.15f;
        [Tooltip("All eyes blink together; otherwise each eye blinks on its own timer")]
        public bool synchronized = true;
        public BlinkSettings Clone() => (BlinkSettings)MemberwiseClone();
    }

    /// <summary>A paint dab, stored in the local space of the part it was painted on so paint follows the part.</summary>
    [Serializable]
    public struct PaintDab
    {
        public int anchorPartId;     // part whose local space localPos is in (shape id, or eye id + EyePartOffset)
        public int filterPartId;     // only paints texels of this part; -1 = paints every part
        public Vector3 localPos;
        public float radius;         // world units; negative = fill (covers the whole filtered part)
        public float hardness;       // 0..1
        public Color color;          // alpha = opacity
        // Added in 0.5. Every default below means the old behaviour, so older files load unchanged.
        public PaintKind kind;       // paint, erase (back to the colour under the brush strokes) or gradient fill
        public BrushShape shape;
        public Vector3 localNormal;  // surface normal at the dab (anchor space); orients shaped brushes
        public Vector3 localAxis;    // brush "up" on the surface (anchor space)
        public Color matchColor;     // when matchTolerance > 0, only texels close to this colour are changed
        public float matchTolerance;
        public Vector3 localEnd;     // gradient: end point (anchor space); localPos is the start
        public Color color2;         // gradient: colour at the end
        public GradientForm gradientForm;
        public int seed;             // spray pattern
        public bool IsFill => radius < 0f;
        /// <summary>Furthest a brush dab reaches from its centre (square corners stick out of the circle).</summary>
        public float Reach => shape == BrushShape.Square ? radius * 1.4143f : radius;

        public static PaintDab Fill(int partFilter, Color c) =>
            new PaintDab { anchorPartId = -1, filterPartId = partFilter, radius = -1f, hardness = 1f, color = c };

        public static PaintDab Gradient(int anchorPart, int partFilter, Vector3 localStart, Vector3 localEnd, Color a, Color b, GradientForm form) =>
            new PaintDab
            {
                anchorPartId = anchorPart, filterPartId = partFilter, radius = -1f, hardness = 1f, kind = PaintKind.Gradient,
                localPos = localStart, localEnd = localEnd, color = a, color2 = b, gradientForm = form,
            };
    }

    public enum PaintKind { Paint, Erase, Gradient }
    public enum BrushShape { Round, Square, Flat, Star, Spray }
    public enum GradientForm { Linear, Radial, Mirrored }

    [Serializable]
    public class PaintSettings
    {
        public int textureSize = 1024;
        public List<PaintDab> dabs = new List<PaintDab>();
    }

    /// <summary>
    /// Optional hand-made look applied on top of the paint when the texture is baked: a watercolour
    /// wash (soft, ragged colour borders, pigment pooling at the edges, grain, painted shading) and ink lines.
    /// Paint itself is never changed, so the style can be switched off again at any time.
    /// </summary>
    [Serializable]
    public class StyleSettings
    {
        public bool watercolor;
        [Tooltip("How far the colours thin out so the paper shows through")] [Range(0, 1)] public float wash = 0.45f;
        [Tooltip("Pigment collecting into darker rims where colours meet")] [Range(0, 1)] public float edgeDarkening = 0.6f;
        [Tooltip("Soft, ragged borders where colours run into each other")] [Range(0, 1)] public float bleed = 0.5f;
        [Tooltip("Pigment grain and paper texture")] [Range(0, 1)] public float granulation = 0.4f;
        [Tooltip("Blotchy, uneven washes")] [Range(0, 1)] public float unevenness = 0.5f;
        [Tooltip("Darker washes in folds and undersides, paper left white on top")] [Range(0, 1)] public float paintedShading = 0.5f;
        public Color paperColor = new Color(0.98f, 0.96f, 0.9f, 1f);
        public int seed = 1;

        public bool inkLines;
        [Tooltip("Lines where two colours meet (hard-edged paint and fills)")] public bool inkColorEdges = true;
        [Tooltip("Lines around eyes and hard-joined parts")] public bool inkPartEdges = true;
        [Tooltip("Lines in folds and creases")] public bool inkCreases = true;
        [Range(0, 1)] public float inkWidth = 0.4f;
        [Tooltip("Uneven line weight, like a brush pen")] [Range(0, 1)] public float inkWobble = 0.5f;

        [Tooltip("Outer contour: an inverted-hull mesh that draws the silhouette from every angle")] public bool outline;
        [Range(0, 1)] public float outlineWidth = 0.35f;
        public Color inkColor = new Color(0.07f, 0.06f, 0.06f, 1f);

        public bool AffectsTexture => watercolor || inkLines;
        public StyleSettings Clone() => (StyleSettings)MemberwiseClone();

        /// <summary>Silhouette line thickness in world units for a creature of the given size.</summary>
        public float OutlineWorldWidth(float creatureSize) => creatureSize * (0.003f + 0.022f * outlineWidth);
    }

    public enum MeshQuality { Draft = 48, Normal = 96, High = 144, Ultra = 200 }

    /// <summary>The complete, editable description of a creature.</summary>
    [Serializable]
    public class CritterModel
    {
        public const int EyePartOffset = 100000;
        /// <summary>Mouth part ids: mouth id + this. Above the eye range, so "not a shape" checks still hold.</summary>
        public const int MouthPartOffset = 200000;
        public static bool IsMouthPart(int partId) => partId >= MouthPartOffset;
        public static bool IsEyePart(int partId) => partId >= EyePartOffset && partId < MouthPartOffset;

        public List<ShapeNode> shapes = new List<ShapeNode>();
        public List<SculptStroke> sculpt = new List<SculptStroke>();
        public List<EyeNode> eyes = new List<EyeNode>();
        public List<MouthNode> mouths = new List<MouthNode>();
        public List<BoneNode> bones = new List<BoneNode>();
        public List<CritterClip> clips = new List<CritterClip>();
        public List<MeshVolume> volumes = new List<MeshVolume>();
        public BlinkSettings blink = new BlinkSettings();
        public PaintSettings paint = new PaintSettings();
        public StyleSettings style = new StyleSettings();
        public MeshQuality quality = MeshQuality.Normal;
        [Tooltip("Angle above which edges get split normals (hard edges)")] public float hardEdgeAngle = 50f;
        [Tooltip("Fewer triangles for the whole creature: 0 = all of them, 0.9 = a tenth (added in 0.7)")]
        [Range(0f, 0.95f)] public float simplify;
        [Tooltip("Pyrite64 / N64 mode: keeps the creature inside the engine's limits (added in 0.7)")]
        public N64Settings n64 = new N64Settings();
        public bool N64 => n64 != null && n64.enabled;
        public int nextId = 1;

        public int NewId() => nextId++;

        /// <summary>Deep copy (imported volumes are shared; they are treated as immutable).</summary>
        public CritterModel Clone()
        {
            var c = (CritterModel)MemberwiseClone();
            c.shapes = new List<ShapeNode>(); foreach (var s in shapes) c.shapes.Add(s.Clone());
            c.sculpt = new List<SculptStroke>(); foreach (var s in sculpt) c.sculpt.Add(s.Clone());
            c.eyes = new List<EyeNode>(); foreach (var e in eyes) c.eyes.Add(e.Clone());
            c.mouths = new List<MouthNode>(); foreach (var mo in mouths ?? new List<MouthNode>()) c.mouths.Add(mo.Clone());
            c.bones = new List<BoneNode>(); foreach (var b in bones) c.bones.Add(b.Clone());
            c.clips = new List<CritterClip>();
            foreach (var clip in clips)
            {
                var cc = new CritterClip { name = clip.name, length = clip.length, loop = clip.loop };
                foreach (var k in clip.keys)
                {
                    var kk = new AnimKeyframe { time = k.time };
                    foreach (var p in k.poses) kk.poses.Add(p.Clone());
                    cc.keys.Add(kk);
                }
                c.clips.Add(cc);
            }
            c.volumes = new List<MeshVolume>(volumes);
            c.blink = blink.Clone();
            c.style = (style ?? new StyleSettings()).Clone();
            c.n64 = (n64 ?? new N64Settings()).Clone();
            c.paint = new PaintSettings { textureSize = paint.textureSize, dabs = new List<PaintDab>(paint.dabs) };
            return c;
        }

        /// <summary>
        /// The fraction of each part's triangles to keep, from <see cref="simplify"/> and each shape's own
        /// setting (parts that are not shapes follow the creature). Null when nothing is reduced.
        /// </summary>
        public Func<int, float> KeepFraction(float extra = 0f)
        {
            float all = (1f - Clamp01(simplify)) * (1f - Clamp01(extra));
            var perShape = new Dictionary<int, float>();
            bool any = all < 0.999f;
            foreach (var s in shapes)
                if (s.simplify > 0.001f) { perShape[s.id] = all * (1f - Clamp01(s.simplify)); any = true; }
            if (!any) return null;
            return part => perShape.TryGetValue(part, out float k) ? k : all;
        }

        static float Clamp01(float v) => v < 0f ? 0f : v > 0.95f ? 0.95f : v;

        public ShapeNode FindShape(int id) { foreach (var s in shapes) if (s.id == id) return s; return null; }
        public EyeNode FindEye(int id) { foreach (var e in eyes) if (e.id == id) return e; return null; }
        public MouthNode FindMouth(int id) { if (mouths != null) foreach (var mo in mouths) if (mo.id == id) return mo; return null; }
        public BoneNode FindBone(int id) { foreach (var b in bones) if (b.id == id) return b; return null; }
        public MeshVolume FindVolume(int id) { foreach (var v in volumes) if (v.id == id) return v; return null; }

        public BoneNode EnsureRootBone()
        {
            foreach (var b in bones) if (b.parentId < 0) return b;
            var root = new BoneNode { id = NewId(), name = "Root", parentId = -1, position = Vector3.zero };
            bones.Insert(0, root);
            return root;
        }

        /// <summary>Part transform used for paint and for rigid binding (shape or eye).</summary>
        public bool TryGetPartXform(int partId, out Xform xf)
        {
            if (partId >= MouthPartOffset)
            {
                var mo = FindMouth(partId - MouthPartOffset);
                if (mo != null) { xf = new Xform(mo.position, mo.rotation, Vector3.one * mo.size); return true; }
            }
            else if (partId >= EyePartOffset)
            {
                var e = FindEye(partId - EyePartOffset);
                if (e != null) { xf = new Xform(e.position, e.rotation, Vector3.one * e.size); return true; }
            }
            else
            {
                var s = FindShape(partId);
                if (s != null) { xf = new Xform(s.position, s.rotation, Vector3.one); return true; }
            }
            xf = default; return false;
        }
    }
}
