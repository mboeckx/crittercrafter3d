using System;
using System.Collections.Generic;
using UnityEngine;

namespace CritterCrafter
{
    /// <summary>Catalogue of the built-in shapes: the basic primitives and the advanced (spline based) presets.</summary>
    public static class ShapeLibrary
    {
        public sealed class Entry
        {
            public string name;
            public string category; // "Basic" or "Advanced"
            public Func<CritterModel, ShapeNode> create;
            public bool usesRoundness, usesThickness, usesTaper, usesAngle, usesCount;
        }

        static List<Entry> _entries;
        public static IReadOnlyList<Entry> Entries => _entries ?? (_entries = BuildEntries());

        static Entry Basic(ShapeType t, string name, bool round = false, bool thick = false, bool taper = false, bool angle = false, bool count = false,
            Action<ShapeNode> setup = null)
        {
            return new Entry
            {
                name = name, category = "Basic", usesRoundness = round, usesThickness = thick, usesTaper = taper, usesAngle = angle, usesCount = count,
                create = m => { var s = NewShape(m, t, name); setup?.Invoke(s); return s; }
            };
        }

        static Entry Advanced(string name, Action<ShapeNode> setup)
        {
            return new Entry
            {
                name = name, category = "Advanced",
                create = m => { var s = NewShape(m, ShapeType.Spline, name); s.splinePoints.Clear(); setup(s); return s; }
            };
        }

        public static ShapeNode NewShape(CritterModel m, ShapeType t, string name)
        {
            return new ShapeNode { id = m.NewId(), name = name, type = t, scale = Vector3.one * 0.5f };
        }

        static List<Entry> BuildEntries()
        {
            var l = new List<Entry>
            {
                Basic(ShapeType.Sphere, "Ball"),
                Basic(ShapeType.Cube, "Cube", round: true),
                Basic(ShapeType.Cylinder, "Cylinder", round: true),
                Basic(ShapeType.Cone, "Cone", round: true, taper: true, setup: s => s.taper = 0f),
                Basic(ShapeType.Capsule, "Capsule"),
                Basic(ShapeType.Torus, "Torus", thick: true),
                Basic(ShapeType.Egg, "Egg", taper: true),
                Basic(ShapeType.Pyramid, "Pyramid", round: true),
                Basic(ShapeType.Octahedron, "Diamond"),
                Basic(ShapeType.HexPrism, "Hex Prism"),
                Basic(ShapeType.TriPrism, "Triangle Prism", round: true),
                Basic(ShapeType.Wedge, "Wedge", round: true),
                Basic(ShapeType.Dome, "Dome"),
                Basic(ShapeType.Tube, "Tube", round: true, thick: true, setup: s => s.thickness = 0.12f),
                Basic(ShapeType.Arc, "Arc", thick: true, angle: true, setup: s => { s.thickness = 0.08f; s.angle = 200f; }),
                Basic(ShapeType.Star, "Star", round: true, taper: true, count: true, setup: s => { s.scale = new Vector3(0.5f, 0.15f, 0.5f); s.taper = 0.3f; }),
                Basic(ShapeType.Link, "Chain Link", thick: true, setup: s => s.thickness = 0.07f),
                Basic(ShapeType.RoundCone, "Tapered Capsule", taper: true, setup: s => s.taper = 0.5f),
                Basic(ShapeType.Bean, "Bean", thick: true, angle: true, setup: s => { s.thickness = 0.18f; s.angle = 120f; }),
                Basic(ShapeType.Crescent, "Crescent", thick: true, setup: s => s.thickness = 0.3f),
                Basic(ShapeType.Teardrop, "Teardrop", taper: true, setup: s => s.taper = 0.1f),
                Basic(ShapeType.Leaf, "Leaf / Fin", round: true, thick: true, setup: s => { s.thickness = 0.08f; s.roundness = 0.03f; }),
                Basic(ShapeType.Bolt, "Lightning Bolt", round: true, thick: true, taper: true, angle: true, count: true,
                      setup: s => { s.scale = new Vector3(0.4f, 0.8f, 0.12f); s.count = 3; s.angle = 50f; s.thickness = 0.24f; s.taper = 0.9f; s.roundness = 0.06f; }),

                new Entry
                {
                    name = "Sketch", category = "Advanced", usesRoundness = true,
                    create = m =>
                    {
                        var s = NewShape(m, ShapeType.Sketch, "Sketch");
                        s.scale = new Vector3(0.6f, 0.25f, 0.6f); s.roundness = 0.03f;
                        s.outline = DefaultSketch();
                        return s;
                    }
                },
                Advanced("Snake Body", s =>
                {
                    s.scale = Vector3.one;
                    for (int i = 0; i < 7; i++)
                        s.splinePoints.Add(new SplinePoint(new Vector3((i % 2 == 0 ? 0.08f : -0.08f), 0f, i * 0.18f - 0.54f), 0.1f + 0.02f * Mathf.Sin(i * 0.8f)));
                    s.splinePoints[6].radius = 0.04f;
                }),
                Advanced("Tentacle", s =>
                {
                    s.scale = Vector3.one;
                    s.splinePoints.Add(new SplinePoint(new Vector3(0, 0, 0), 0.09f));
                    s.splinePoints.Add(new SplinePoint(new Vector3(0, -0.2f, 0.05f), 0.07f));
                    s.splinePoints.Add(new SplinePoint(new Vector3(0.05f, -0.4f, 0.15f), 0.05f));
                    s.splinePoints.Add(new SplinePoint(new Vector3(0.0f, -0.52f, 0.3f), 0.03f));
                    s.splinePoints.Add(new SplinePoint(new Vector3(-0.05f, -0.5f, 0.42f), 0.012f));
                }),
                Advanced("Claw", s =>
                {
                    s.scale = Vector3.one;
                    s.splinePoints.Add(new SplinePoint(new Vector3(0, 0, 0), 0.045f));
                    s.splinePoints.Add(new SplinePoint(new Vector3(0, 0.03f, 0.08f), 0.035f));
                    s.splinePoints.Add(new SplinePoint(new Vector3(0, -0.01f, 0.15f), 0.02f));
                    s.splinePoints.Add(new SplinePoint(new Vector3(0, -0.07f, 0.19f), 0.003f));
                    s.blend = BlendMode.HardUnion;
                    s.color = new Color(0.92f, 0.88f, 0.78f);
                }),
                Advanced("Horn", s =>
                {
                    s.scale = Vector3.one;
                    s.splinePoints.Add(new SplinePoint(new Vector3(0, 0, 0), 0.08f));
                    s.splinePoints.Add(new SplinePoint(new Vector3(0, 0.12f, -0.03f), 0.06f));
                    s.splinePoints.Add(new SplinePoint(new Vector3(0, 0.22f, -0.12f), 0.035f));
                    s.splinePoints.Add(new SplinePoint(new Vector3(0, 0.25f, -0.24f), 0.004f));
                    s.color = new Color(0.85f, 0.8f, 0.68f);
                }),
                Advanced("Spike", s =>
                {
                    s.scale = Vector3.one;
                    s.splinePoints.Add(new SplinePoint(new Vector3(0, 0, 0), 0.06f));
                    s.splinePoints.Add(new SplinePoint(new Vector3(0, 0.2f, 0), 0.003f));
                    s.blend = BlendMode.HardUnion;
                }),
                Advanced("Leg", s =>
                {
                    s.scale = Vector3.one;
                    s.splinePoints.Add(new SplinePoint(new Vector3(0, 0, 0), 0.09f));
                    s.splinePoints.Add(new SplinePoint(new Vector3(0, -0.2f, 0.06f), 0.07f));
                    s.splinePoints.Add(new SplinePoint(new Vector3(0, -0.38f, -0.03f), 0.05f));
                    s.splinePoints.Add(new SplinePoint(new Vector3(0, -0.46f, 0.05f), 0.06f));
                    s.splineSubdivisions = 5;
                }),
                Advanced("Arm", s =>
                {
                    s.scale = Vector3.one;
                    s.splinePoints.Add(new SplinePoint(new Vector3(0, 0, 0), 0.07f));
                    s.splinePoints.Add(new SplinePoint(new Vector3(0.2f, -0.05f, 0), 0.05f));
                    s.splinePoints.Add(new SplinePoint(new Vector3(0.36f, -0.02f, 0.08f), 0.045f));
                    s.splinePoints.Add(new SplinePoint(new Vector3(0.42f, -0.02f, 0.12f), 0.055f));
                }),
                Advanced("Tail", s =>
                {
                    s.scale = Vector3.one;
                    s.splinePoints.Add(new SplinePoint(new Vector3(0, 0, 0), 0.12f));
                    s.splinePoints.Add(new SplinePoint(new Vector3(0, 0.05f, -0.2f), 0.08f));
                    s.splinePoints.Add(new SplinePoint(new Vector3(0, 0.15f, -0.38f), 0.05f));
                    s.splinePoints.Add(new SplinePoint(new Vector3(0, 0.3f, -0.45f), 0.02f));
                }),
                Advanced("Ear", s =>
                {
                    s.scale = new Vector3(1f, 1f, 0.35f);
                    s.splinePoints.Add(new SplinePoint(new Vector3(0, 0, 0), 0.07f));
                    s.splinePoints.Add(new SplinePoint(new Vector3(0, 0.1f, 0), 0.09f));
                    s.splinePoints.Add(new SplinePoint(new Vector3(0, 0.22f, 0), 0.05f));
                    s.splinePoints.Add(new SplinePoint(new Vector3(0, 0.3f, 0), 0.01f));
                }),
                Advanced("Beak", s =>
                {
                    s.scale = new Vector3(1f, 0.7f, 1f);
                    s.splinePoints.Add(new SplinePoint(new Vector3(0, 0, 0), 0.1f));
                    s.splinePoints.Add(new SplinePoint(new Vector3(0, -0.02f, 0.12f), 0.06f));
                    s.splinePoints.Add(new SplinePoint(new Vector3(0, -0.07f, 0.22f), 0.008f));
                    s.blend = BlendMode.HardUnion;
                    s.color = new Color(0.95f, 0.7f, 0.2f);
                }),
                Advanced("Mouth Cutter", s =>
                {
                    s.scale = Vector3.one;
                    s.splinePoints.Add(new SplinePoint(new Vector3(-0.12f, 0.03f, 0), 0.015f));
                    s.splinePoints.Add(new SplinePoint(new Vector3(0, -0.01f, 0), 0.03f));
                    s.splinePoints.Add(new SplinePoint(new Vector3(0.12f, 0.03f, 0), 0.015f));
                    s.blend = BlendMode.Subtract;
                    s.blendRadius = 0.02f;
                }),
            };
            return l;
        }

        /// <summary>A five-lobed flower outline, so a new sketch shape shows what it is before you draw your own.</summary>
        public static List<Vector2> DefaultSketch()
        {
            var l = new List<Vector2>();
            for (int i = 0; i < 64; i++)
            {
                float a = i * Mathf.PI * 2f / 64;
                float r = 0.36f + 0.12f * Mathf.Cos(5f * a);
                l.Add(new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r));
            }
            return l;
        }

        public static bool UsesRoundness(ShapeType t) => t == ShapeType.Bolt || t == ShapeType.Sketch || t == ShapeType.Cube || t == ShapeType.Cylinder || t == ShapeType.Cone || t == ShapeType.Pyramid ||
                                                         t == ShapeType.TriPrism || t == ShapeType.Wedge || t == ShapeType.Tube || t == ShapeType.Star || t == ShapeType.Leaf;
        public static bool UsesThickness(ShapeType t) => t == ShapeType.Bolt || t == ShapeType.Torus || t == ShapeType.Tube || t == ShapeType.Arc || t == ShapeType.Link ||
                                                         t == ShapeType.Bean || t == ShapeType.Crescent || t == ShapeType.Leaf;
        public static bool UsesTaper(ShapeType t) => t == ShapeType.Bolt || t == ShapeType.Cone || t == ShapeType.Egg || t == ShapeType.Star || t == ShapeType.RoundCone || t == ShapeType.Teardrop;
        public static bool UsesAngle(ShapeType t) => t == ShapeType.Arc || t == ShapeType.Bean || t == ShapeType.Bolt;
        public static bool UsesCount(ShapeType t) => t == ShapeType.Star || t == ShapeType.Bolt;

        /// <summary>What the shared settings are called on a shape (a bolt's "points" are its zigzags, and so on).</summary>
        public static string CountLabel(ShapeType t) => t == ShapeType.Bolt ? "zigzags" : "points";
        public static string AngleLabel(ShapeType t) => t == ShapeType.Bolt ? "zig lean" : "angle";
        public static string ThicknessLabel(ShapeType t) => t == ShapeType.Bolt ? "width" : "thickness";
        public static float MaxAngle(ShapeType t) => t == ShapeType.Bean ? 180f : t == ShapeType.Bolt ? 80f : 360f;
    }
}
