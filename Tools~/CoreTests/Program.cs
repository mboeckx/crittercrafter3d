using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using CritterCrafter;
using UnityEngine;

static class Program
{
    static int _fail;

    static void Check(bool cond, string what)
    {
        Console.WriteLine((cond ? "  ok   " : "  FAIL ") + what);
        if (!cond) _fail++;
    }

    static int Main(string[] args)
    {
        string outDir = args.Length > 0 ? args[0] : "out";
        Directory.CreateDirectory(outDir);
        if (args.Length > 1 && args[1] == "icons") { WriteIconSheet(Path.Combine(outDir, "icons.ppm")); return 0; }

        Console.WriteLine("Math");
        var e = new Vector3(30, 40, 50);
        var back = CritterMath.ToEuler(CritterMath.Euler(e));
        Check((back - e).magnitude < 0.01f, $"Euler round trip {back}");
        var q = CritterMath.Euler(new Vector3(0, 90, 0));
        var r = CritterMath.Rotate(q, Vector3.forward);
        Check((r - Vector3.right).magnitude < 1e-4f, $"Y90 rotates forward to right ({r})");
        q = CritterMath.Euler(new Vector3(90, 0, 0));
        r = CritterMath.Rotate(q, Vector3.forward);
        Check((r - Vector3.down).magnitude < 1e-4f, $"X90 rotates forward to down ({r})");
        Check(Math.Abs(CritterMath.SMin(0, 5, 1) - 0) < 1e-6, "smin exact far apart");
        Check(CritterMath.SMin(0, 0, 1) < -0.2f, "smin blends when close");

        Console.WriteLine("SDF primitives (inside at origin, outside at 1)");
        foreach (ShapeType t in Enum.GetValues(typeof(ShapeType)))
        {
            if (t == ShapeType.Spline || t == ShapeType.ImportedMesh || t == ShapeType.Crescent || t == ShapeType.Torus || t == ShapeType.Link || t == ShapeType.Tube || t == ShapeType.Arc || t == ShapeType.Bean) continue;
            var m = new CritterModel();
            var s = ShapeLibrary.NewShape(m, t, t.ToString()); s.scale = Vector3.one; m.shapes.Add(s);
            var sc = new SdfScene(m);
            Check(sc.Evaluate(Vector3.zero) < 0 && sc.Evaluate(new Vector3(1, 1, 1)) > 0, t.ToString());
        }

        Console.WriteLine("Targeted cut only affects its target");
        {
            var m = new CritterModel();
            var cube = ShapeLibrary.NewShape(m, ShapeType.Cube, "cube"); cube.scale = Vector3.one; cube.blend = BlendMode.HardUnion; m.shapes.Add(cube);
            var ball = ShapeLibrary.NewShape(m, ShapeType.Sphere, "ball"); ball.scale = Vector3.one * 0.3f; ball.position = new Vector3(2, 0, 0); m.shapes.Add(ball);
            var cut = ShapeLibrary.NewShape(m, ShapeType.Sphere, "cut"); cut.scale = Vector3.one * 0.6f; cut.blend = BlendMode.Subtract; cut.blendRadius = 0; cut.cutTargets.Add(cube.id); m.shapes.Add(cut);
            var cut2 = ShapeLibrary.NewShape(m, ShapeType.Sphere, "cut2"); cut2.scale = Vector3.one * 0.6f; cut2.position = new Vector3(2, 0, 0); cut2.blend = BlendMode.Subtract; cut2.cutTargets.Add(cube.id); m.shapes.Add(cut2);
            var sc = new SdfScene(m);
            Check(sc.Evaluate(Vector3.zero) > 0, "hole carved in cube");
            Check(sc.Evaluate(new Vector3(0.4f, 0.4f, 0.4f)) < 0, "cube corner still solid");
            Check(sc.Evaluate(new Vector3(2, 0, 0)) < 0, "ball untouched by cutter that targets cube only");
        }

        Console.WriteLine("Imported mesh volume");
        {
            // unit cube mesh 2x1x1, 12 triangles
            var vs = new[] { new Vector3(-1,-.5f,-.5f), new Vector3(1,-.5f,-.5f), new Vector3(1,.5f,-.5f), new Vector3(-1,.5f,-.5f),
                             new Vector3(-1,-.5f,.5f), new Vector3(1,-.5f,.5f), new Vector3(1,.5f,.5f), new Vector3(-1,.5f,.5f) };
            var ts = new[] { 0,2,1, 0,3,2, 4,5,6, 4,6,7, 0,1,5, 0,5,4, 3,7,6, 3,6,2, 0,4,7, 0,7,3, 1,2,6, 1,6,5 };
            var vol = MeshVolume.Build("box", vs, ts, 32);
            var m = new CritterModel(); vol.id = m.NewId(); m.volumes.Add(vol);
            var s = ShapeLibrary.NewShape(m, ShapeType.ImportedMesh, "box"); s.volumeId = vol.id; s.scale = Vector3.one; m.shapes.Add(s);
            var sc = new SdfScene(m);
            Check(sc.Evaluate(Vector3.zero) < 0, "imported box: centre inside");
            Check(sc.Evaluate(new Vector3(0.45f, 0, 0)) < 0 && sc.Evaluate(new Vector3(0, 0.3f, 0)) > 0, "imported box: aspect kept (2:1)");
            var mesh = DualContouring.Build(sc, 40);
            Check(mesh.TriangleCount > 100, $"imported box meshes ({mesh.TriangleCount} tris)");
        }

        Console.WriteLine("Animation sampler");
        {
            var clip = new CritterClip { length = 2f, loop = true };
            clip.keys.Add(new AnimKeyframe { time = 0f, poses = { new BonePose { boneId = 1, rotation = new Vector3(0, 170, 0) } } });
            clip.keys.Add(new AnimKeyframe { time = 1f, poses = { new BonePose { boneId = 1, rotation = new Vector3(0, -170, 0) } } });
            var ch = AnimSampler.BuildChannel(clip, 1, 1);
            float mid = AnimSampler.Evaluate(ch, 0.5f, 1);
            Check(Math.Abs(CritterMath.Wrap180(mid)) > 170 || Math.Abs(mid - 180) < 10, $"rotation takes short way ({mid})");
            Check(Math.Abs(AnimSampler.Evaluate(ch, 2f, 1) - 170f) < 1e-3f, "loop returns to first key");
            var bone = new BoneNode { joint = JointType.Hinge, hingeAxis = Axis.X, minAngles = new Vector3(0, 0, 0), maxAngles = new Vector3(120, 0, 0) };
            var cl = bone.ClampEuler(new Vector3(-30, 40, 10));
            Check(cl == new Vector3(0, 0, 0), $"hinge clamps ({cl})");
        }

        Console.WriteLine("Full pipeline on sample creature");
        var model = SampleCritters.Blobby();
        var sw = Stopwatch.StartNew();
        var scene = new SdfScene(model);
        var body = DualContouring.Build(scene, (int)MeshQuality.Normal, model.hardEdgeAngle);
        long tMesh = sw.ElapsedMilliseconds;
        foreach (var eye in model.eyes) body.Append(EyeMesher.Build(eye));
        Check(body.VertexCount > 1000, $"mesh built: {body.VertexCount} verts, {body.TriangleCount} tris in {tMesh} ms");
        Check(body.partIds.All(id => id >= 0), "every vertex owned by a part");
        sw.Restart();
        var hi = DualContouring.Build(scene, (int)MeshQuality.High, model.hardEdgeAngle);
        Console.WriteLine($"  info High quality: {hi.TriangleCount} tris in {sw.ElapsedMilliseconds} ms");

        // Watertightness check: each edge used exactly twice (by position)
        {
            var edgeCount = new System.Collections.Generic.Dictionary<(Vector3, Vector3), int>();
            var dc = DualContouring.Build(scene, (int)MeshQuality.Normal, 180f); // no splits
            for (int i = 0; i < dc.triangles.Count; i += 3)
                for (int k = 0; k < 3; k++)
                {
                    var a = dc.vertices[dc.triangles[i + k]]; var b = dc.vertices[dc.triangles[i + (k + 1) % 3]];
                    var key = a.x < b.x || (a.x == b.x && (a.y < b.y || (a.y == b.y && a.z < b.z))) ? (a, b) : (b, a);
                    edgeCount[key] = edgeCount.TryGetValue(key, out int c) ? c + 1 : 1;
                }
            int bad = edgeCount.Values.Count(c => c != 2);
            Check(bad < edgeCount.Count * 0.01, $"body nearly watertight ({bad} of {edgeCount.Count} edges not shared by exactly 2 tris)");
        }

        sw.Restart();
        var uvMesh = UvUnwrapper.Unwrap(body, model.paint.textureSize);
        Check(uvMesh.uvs.All(u => u.x >= 0 && u.y >= 0 && u.x <= 1 && u.y <= 1), $"uvs in 0..1 ({uvMesh.VertexCount} verts after seams, {sw.ElapsedMilliseconds} ms)");
        sw.Restart();
        var canvas = PaintCanvas.Build(scene, uvMesh, model.paint.textureSize);
        canvas.BakeAll(model);
        Console.WriteLine($"  info texture bake {sw.ElapsedMilliseconds} ms");
        int covered = Enumerable.Range(0, canvas.size * canvas.size).Count(canvas.IsCovered);
        Check(covered > canvas.size * canvas.size * 0.2, $"texture coverage {(100.0 * covered / (canvas.size * canvas.size)):F0}%");

        // Paint a dab incrementally
        var headShape = model.shapes.First(s => s.name == "Head");
        var dab = new PaintDab { anchorPartId = headShape.id, filterPartId = -1, localPos = new Vector3(0, 0.2f, 0), radius = 0.06f, hardness = 0.5f, color = new Color(1, 0.9f, 0, 1) };
        model.paint.dabs.Add(dab);
        Check(canvas.ApplyDab(model, dab, out var dirty), $"incremental dab changed texels {dirty}");

        // Fill the head yellow: every head texel must take the fill colour, other parts must not.
        {
            var fillModel = model.Clone();
            fillModel.paint.dabs.Add(PaintDab.Fill(headShape.id, new Color(1, 1, 0, 1)));
            var c2 = PaintCanvas.Build(scene, uvMesh, 256);
            c2.BakeAll(fillModel);
            int headTexels = 0, headYellow = 0, otherYellow = 0;
            for (int t = 0; t < 256 * 256; t++)
            {
                if (!c2.IsCovered(t)) continue;
                bool yellow = c2.pixels[t].r > 0.99f && c2.pixels[t].g > 0.99f && c2.pixels[t].b < 0.01f;
                if (c2.PartAt(t) == headShape.id) { headTexels++; if (yellow) headYellow++; }
                else if (yellow) otherYellow++;
            }
            Check(headTexels > 0 && headYellow == headTexels && otherYellow == 0, $"fill covers exactly the head ({headYellow}/{headTexels}, leaks {otherYellow})");
            Check(model.paint.dabs.Count + 1 == fillModel.paint.dabs.Count, "model clone is independent");
        }

        sw.Restart();
        var rig = Rig.Build(model);
        var weights = Skinning.Compute(model, scene, uvMesh, rig);
        Check(weights.All(w => Math.Abs(w.w0 + w.w1 + w.w2 + w.w3 - 1f) < 1e-3f), $"weights normalised ({rig.bones.Count} bones, {sw.ElapsedMilliseconds} ms)");

        File.WriteAllText(Path.Combine(outDir, "critter.obj"), ObjWriter.Write(uvMesh, "critter.mtl"));
        File.WriteAllText(Path.Combine(outDir, "critter.mtl"), ObjWriter.WriteMtl("critter.ppm"));
        WritePpm(Path.Combine(outDir, "critter.ppm"), canvas);

        // Posed version (CPU skinning) to visually check the rig: head turned, tail swung.
        var posed = PoseMesh(model, rig, uvMesh, weights, b => b.name == "Head" ? new Vector3(0, 40, 0) : b.name == "Tail" ? new Vector3(0, 45, 0) : Vector3.zero);
        File.WriteAllText(Path.Combine(outDir, "critter_posed.obj"), ObjWriter.Write(posed, "critter.mtl"));

        Console.WriteLine(_fail == 0 ? "ALL PASSED" : $"{_fail} FAILED");
        return _fail == 0 ? 0 : 1;
    }

    // Contact sheet of every library icon on the dark-skin tile colour (top) and light-skin tile colour (bottom).
    static void WriteIconSheet(string path)
    {
        const int size = 96, pad = 8, cols = 12;
        var entries = ShapeLibrary.Entries.ToList();
        int n = entries.Count + 6, rows = (n + cols - 1) / cols;
        int w = cols * (size + pad) + pad, h = 2 * (rows * (size + pad) + pad);
        var img = new Color[w * h];
        for (int half = 0; half < 2; half++)
        {
            var bg = half == 0 ? new Color(42 / 255f, 39 / 255f, 36 / 255f) : new Color(238 / 255f, 233 / 255f, 225 / 255f);
            var tile = half == 0 ? new Color(52 / 255f, 48 / 255f, 44 / 255f) : new Color(228 / 255f, 221 / 255f, 210 / 255f);
            var ink = half == 0 ? new Color(24 / 255f, 21 / 255f, 19 / 255f) : new Color(58 / 255f, 42 / 255f, 32 / 255f);
            int oy = half * h / 2;
            for (int y = 0; y < h / 2; y++) for (int x = 0; x < w; x++) img[x + (y + oy) * w] = bg;
            for (int i = 0; i < n; i++)
            {
                Color[] px;
                if (i < entries.Count)
                {
                    var m = new CritterModel(); var s = entries[i].create(m); s.position = Vector3.zero; s.rotation = Vector3.zero;
                    if (s.blend != BlendMode.HardUnion) s.blend = BlendMode.SmoothUnion;
                    m.shapes.Add(s);
                    px = CritterCrafter.EditorTools.IconRaster.Shape(new SdfScene(m), entries[i].category == "Advanced", ink, size);
                }
                else px = CritterCrafter.EditorTools.IconRaster.Eye((EyeStyle)(i - entries.Count), ink, size);
                int cx = pad + (i % cols) * (size + pad), cy = oy + pad + (i / cols) * (size + pad);
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        var c = px[x + (size - 1 - y) * size];
                        img[cx + x + (cy + y) * w] = Color.Lerp(tile, c, c.a);
                    }
            }
        }
        using var f = File.Create(path);
        f.Write(System.Text.Encoding.ASCII.GetBytes($"P6\n{w} {h}\n255\n"));
        var buf = new byte[w * h * 3];
        for (int i = 0; i < img.Length; i++) { buf[i * 3] = (byte)(img[i].r * 255); buf[i * 3 + 1] = (byte)(img[i].g * 255); buf[i * 3 + 2] = (byte)(img[i].b * 255); }
        f.Write(buf);
    }

    static void WritePpm(string path, PaintCanvas c)
    {
        using var f = File.Create(path);
        var header = System.Text.Encoding.ASCII.GetBytes($"P6\n{c.size} {c.size}\n255\n");
        f.Write(header);
        var px = c.ToColor32();
        var buf = new byte[c.size * c.size * 3];
        // PPM rows go top to bottom, texture rows bottom to top
        for (int y = 0; y < c.size; y++)
            for (int x = 0; x < c.size; x++)
            {
                var p = px[x + (c.size - 1 - y) * c.size];
                int o = (x + y * c.size) * 3; buf[o] = p.r; buf[o + 1] = p.g; buf[o + 2] = p.b;
            }
        f.Write(buf);
    }

    // Minimal CPU skinning for testing.
    static MeshData PoseMesh(CritterModel model, Rig rig, MeshData mesh, VertexWeights[] w, Func<RigBone, Vector3> euler)
    {
        int n = rig.bones.Count;
        var wr = new Quaternion[n]; var wp = new Vector3[n];
        for (int i = 0; i < n; i++)
        {
            rig.GetLocalRest(i, out var lp, out var lr);
            var lrPosed = CritterMath.Mul(lr, CritterMath.Euler(euler(rig.bones[i])));
            if (rig.bones[i].parent < 0) { wr[i] = lrPosed; wp[i] = lp; }
            else { int p = rig.bones[i].parent; wr[i] = CritterMath.Mul(wr[p], lrPosed); wp[i] = wp[p] + CritterMath.Rotate(wr[p], lp); }
        }
        var outM = new MeshData();
        for (int v = 0; v < mesh.VertexCount; v++)
        {
            var p = mesh.vertices[v];
            Vector3 acc = Vector3.zero;
            void Add(int b, float ww)
            {
                if (ww <= 0) return;
                var restLocal = CritterMath.Rotate(CritterMath.Conjugate(rig.bones[b].restRotation), p - rig.bones[b].restPosition);
                acc += ww * (wp[b] + CritterMath.Rotate(wr[b], restLocal));
            }
            Add(w[v].b0, w[v].w0); Add(w[v].b1, w[v].w1); Add(w[v].b2, w[v].w2); Add(w[v].b3, w[v].w3);
            outM.vertices.Add(acc); outM.normals.Add(mesh.normals[v]); outM.partIds.Add(mesh.partIds[v]);
        }
        outM.triangles.AddRange(mesh.triangles);
        outM.uvs = mesh.uvs;
        return outM;
    }
}
