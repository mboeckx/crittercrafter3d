using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using CritterCrafter;
using CritterCrafter.App;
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
        foreach (var mo in model.mouths) body.Append(MouthMesher.Build(mo));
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

        Console.WriteLine("Style: watercolour and ink");
        {
            var styled = model.Clone();
            styled.style.watercolor = true; styled.style.inkLines = true; styled.style.outline = true;
            // a hard-edged belly patch so there is a colour border to ink
            var bodyShape = styled.shapes.First(x => x.name == "Body");
            styled.paint.dabs.Add(new PaintDab { anchorPartId = bodyShape.id, filterPartId = bodyShape.id, localPos = new Vector3(0, -0.1f, -0.35f), radius = 0.22f, hardness = 1f, color = new Color(0.98f, 0.9f, 0.6f, 1f) });
            sw.Restart();
            var sc = PaintCanvas.Build(scene, uvMesh, styled.paint.textureSize);
            sc.BakeAll(styled);
            long first = sw.ElapsedMilliseconds;
            sw.Restart();
            sc.BakeAll(styled);
            Console.WriteLine($"  info styled bake {first} ms first time (charts + concavity), {sw.ElapsedMilliseconds} ms after");
            var again = PaintCanvas.Build(scene, uvMesh, styled.paint.textureSize);
            again.BakeAll(styled);
            int diffCov = Enumerable.Range(0, sc.pixels.Length).Count(i => sc.IsCovered(i) && sc.pixels[i] != again.pixels[i]);
            int diffUnc = Enumerable.Range(0, sc.pixels.Length).Count(i => !sc.IsCovered(i) && sc.pixels[i] != again.pixels[i]);
            Check(diffCov == 0 && diffUnc == 0, $"style is deterministic (differs: {diffCov} covered, {diffUnc} padding)");
            int inked = 0, plainDark = 0;
            for (int t = 0; t < canvas.pixels.Length; t++)
            {
                if (!sc.IsCovered(t)) continue;
                var c = sc.pixels[t];
                if (c.r + c.g + c.b < 0.4f) inked++;
                var o = canvas.pixels[t];
                if (o.r + o.g + o.b < 0.4f) plainDark++;
            }
            Check(inked > plainDark + 500, $"ink lines drawn ({inked} dark texels, {plainDark} without style)");

            // incremental painting with the style on must give the same pixels as a full re-bake
            var dab2 = new PaintDab { anchorPartId = bodyShape.id, filterPartId = -1, localPos = new Vector3(0.2f, 0.15f, -0.25f), radius = 0.08f, hardness = 0.9f, color = new Color(0.3f, 0.2f, 0.7f, 1f) };
            styled.paint.dabs.Add(dab2);
            sw.Restart();
            bool appliedStyled = sc.ApplyDab(styled, dab2, out var sd);
            Check(appliedStyled, $"styled incremental dab {sd} in {sw.ElapsedMilliseconds} ms");
            var full = PaintCanvas.Build(scene, uvMesh, styled.paint.textureSize);
            full.BakeAll(styled);
            float worst = 0f;
            for (int t = 0; t < sc.pixels.Length; t++)
            {
                if (!sc.IsCovered(t)) continue;
                var a = sc.pixels[t]; var b = full.pixels[t];
                worst = Math.Max(worst, Math.Max(Math.Abs(a.r - b.r), Math.Max(Math.Abs(a.g - b.g), Math.Abs(a.b - b.b))));
            }
            Check(worst < 1e-4f, $"styled incremental dab matches a full re-bake (max diff {worst:G3})");

            styled.style.watercolor = styled.style.inkLines = false;
            var off = PaintCanvas.Build(scene, uvMesh, styled.paint.textureSize);
            off.BakeAll(styled);
            sc.BakeAll(styled);
            Check(Enumerable.Range(0, off.pixels.Length).All(i => off.pixels[i] == sc.pixels[i]), "turning the style off restores the plain paint");

            var size = CritterMath.MaxComp(uvMesh.ComputeBounds().size);
            var hull = OutlineMesher.Build(uvMesh, styled.style.OutlineWorldWidth(size));
            Check(hull.VertexCount == uvMesh.VertexCount && hull.triangles.Count == uvMesh.triangles.Count, "outline hull matches the mesh vertex for vertex (shares skin weights)");
            bool outward = true;
            for (int i = 0; i < hull.VertexCount; i += 97)
                if (Vector3.Dot(hull.vertices[i] - uvMesh.vertices[i], uvMesh.normals[i]) <= 0f) { outward = false; Console.WriteLine($"    v{i} part {uvMesh.partIds[i]} off {hull.vertices[i] - uvMesh.vertices[i]} n {uvMesh.normals[i]}"); break; }
            Check(outward, "outline hull is pushed outwards");

            // pictures: styled texture, and the hull for the renderer
            styled.style.watercolor = styled.style.inkLines = true;
            styled.paint.dabs.Remove(dab2);
            sc.BakeAll(styled);
            File.WriteAllText(Path.Combine(outDir, "critter_style.mtl"), ObjWriter.WriteMtl("critter_style.ppm"));
            File.WriteAllText(Path.Combine(outDir, "critter_style.obj"), ObjWriter.Write(uvMesh, "critter_style.mtl"));
            WritePpm(Path.Combine(outDir, "critter_style.ppm"), sc);
            File.WriteAllText(Path.Combine(outDir, "critter_outline.obj"), ObjWriter.Write(hull));
        }

        Console.WriteLine("editing operations");
        {
            // FromTo / LookRotation against their definitions
            var qa = CritterMath.FromTo(new Vector3(0, 1, 0), new Vector3(1, 1, 0));
            var ra = CritterMath.Rotate(qa, Vector3.up);
            Check((ra - CritterMath.Normalize(new Vector3(1, 1, 0))).magnitude < 1e-4f, "FromTo maps a onto b");
            var q2 = CritterMath.FromTo(Vector3.up, Vector3.down);
            Check((CritterMath.Rotate(q2, Vector3.up) - Vector3.down).magnitude < 1e-4f, "FromTo handles opposite directions");
            var look = CritterMath.LookRotation(new Vector3(1, 0, 1), Vector3.up);
            Check((CritterMath.Rotate(look, Vector3.forward) - CritterMath.Normalize(new Vector3(1, 0, 1))).magnitude < 1e-4f
                && Vector3.Dot(CritterMath.Rotate(look, Vector3.up), Vector3.up) > 0.999f, "LookRotation forward and up");
            var backq = CritterMath.Euler(CritterMath.ToEuler(look));
            Check((CritterMath.Rotate(backq, Vector3.forward) - CritterMath.Rotate(look, Vector3.forward)).magnitude < 1e-4f, "ToEuler round-trips LookRotation");

            var om = SampleCritters.Blobby();
            int shapes0 = om.shapes.Count, eyes0 = om.eyes.Count, bones0 = om.bones.Count;
            var entry = ShapeLibrary.Entries.First(e => e.name == "Ball");
            var hit = new MeshHit { point = new Vector3(0.2f, 0.6f, 0.1f), normal = Vector3.right, partId = om.shapes[0].id };
            var placed = CritterOps.PlaceShape(om, entry, hit, Vector3.zero, true);
            Check(om.shapes.Count == shapes0 + 2 && placed.mirrorPartnerId >= 0 && om.FindShape(placed.mirrorPartnerId).position.x < 0,
                "placing off-centre with symmetry adds a mirrored pair");
            Check(placed.name.EndsWith(".L") && om.FindShape(placed.mirrorPartnerId).name.EndsWith(".R"), "mirror pair is named .L/.R");
            Check(Vector3.Dot(CritterMath.Rotate(CritterMath.Euler(placed.rotation), Vector3.up), Vector3.right) > 0.999f, "placed shape's up follows the surface normal");
            placed.position += new Vector3(0.1f, 0, 0); placed.scale = new Vector3(2, 1, 1);
            CritterOps.SyncMirror(om, placed);
            var partner = om.FindShape(placed.mirrorPartnerId);
            Check(Mathf.Abs(partner.position.x + placed.position.x) < 1e-6f && partner.scale == placed.scale && partner.name.EndsWith(".R"), "sync mirror copies the move but keeps the name");
            var eye = CritterOps.PlaceEye(om, EyeStyle.Round, new MeshHit { point = new Vector3(0.1f, 0.8f, 0.5f), normal = Vector3.forward, partId = om.shapes[0].id }, Vector3.zero, true);
            Check(om.eyes.Count == eyes0 + 2, "placing an eye with symmetry adds two");
            var dups = CritterOps.DuplicateShapes(om, new[] { placed.id });
            Check(dups.Count == 1 && om.FindShape(dups[0]).mirrorPartnerId == -1, "duplicate is not mirror-linked");
            var exS = new List<ShapeNode>(); var exE = new List<EyeNode>(); var exV = new List<MeshVolume>();
            CritterOps.ExtractParts(om, new[] { placed.id, partner.id }, null, exS, exE, exV);
            var ins = CritterOps.InsertParts(om, exS, exE, exV, new Vector3(0, 2, 0), -1);
            Check(ins.Count == 2 && om.FindShape(ins[0]).mirrorPartnerId == ins[1], "inserted parts keep their mirror link with new ids");
            int before = om.shapes.Count;
            CritterOps.DeleteShapes(om, new[] { placed.id });
            Check(om.shapes.Count == before - 1 && partner.mirrorPartnerId == -1, "delete unlinks the partner");
            var leg = om.bones.First(b => b.parentId >= 0 && !b.name.EndsWith(".L") && !b.name.EndsWith(".R") && b.mirrorPartnerId < 0);
            var tip = CritterOps.AddBoneChain(om, leg, 3, 0.3f, new Vector3(1, 0, 0));
            Check(om.bones.Count == bones0 + 3 && CritterOps.Descendants(om, leg.id).Contains(tip.id), "bone chain hangs under its parent");
            var chainStart = om.FindBone(om.bones[bones0].id);
            CritterOps.MirrorBoneBranch(om, chainStart);
            Check(om.bones.Count == bones0 + 6 && om.FindBone(chainStart.mirrorPartnerId).position.x == -chainStart.position.x, "mirror bone branch");
            int depthOk = 0;
            foreach (var (b, d) in CritterOps.BoneTree(om)) if (b.parentId < 0 ? d == 0 : d > 0) depthOk++;
            Check(depthOk == om.bones.Count, "bone tree lists every bone once");
            var tail = om.shapes.FirstOrDefault(s => s.type == ShapeType.Spline);
            if (tail != null)
            {
                int n = om.bones.Count;
                CritterOps.FitChainToSpline(om, null, tail);
                Check(om.bones.Count == n + tail.splinePoints.Count, "fit chain to spline adds a bone per point");
            }
            CritterOps.DeleteBone(om, chainStart);
            Check(om.FindBone(chainStart.id) == null && om.bones.All(b => b.parentId != chainStart.id), "delete bone reparents its children");
            var objV = new List<Vector3>(); var objT = new List<int>();
            int objTris = ObjReader.Read("# cube\nv 0 0 0\nv 1 0 0\nv 1 1 0\nv 0 1 0\nvt 0 0\nf 1/1/1 2/1/1 3/1/1 4/1/1\nf -4 -2 -1\nf 1 2 99\n", objV, objT);
            Check(objTris == 3 && objV.Count == 4 && objT.Max() == 3, "obj reader fans quads, takes negative indices, skips bad faces");
            var objVol = MeshVolume.Build("quad", objV, objT, 16);
            Check(objVol != null && objVol.nx > 0, "obj geometry voxelises");
            var clock = new BlinkClock();
            om.blink.synchronized = true; om.blink.duration = 0.2f;
            clock.Tick(om.blink, 100.0);
            Check(clock.Amount(om.blink, 1, 100.1) > 0.9f && clock.Amount(om.blink, 1, 100.5) == 0f, "blink clock closes then opens");
            var rebuilt = new SdfScene(om);
            Check(DualContouring.Build(rebuilt, 48, om.hardEdgeAngle, default).VertexCount > 0, "edited creature still meshes");
        }

        NewFeatureTests(outDir);
        TouchIconTests(outDir);
        MirroredNameTests();

        Console.WriteLine("glTF export");
        {
            var gm = model.Clone();
            gm.style.outline = true;
            var gCanvas = PaintCanvas.Build(scene, uvMesh, 512);
            gCanvas.BakeAll(gm);
            sw.Restart();
            var png = PngWriter.Encode(gCanvas.ToColor32(), gCanvas.size, gCanvas.size);
            Check(png.Length > 1000 && png[1] == 'P', $"png encoded ({png.Length / 1024} KB, {sw.ElapsedMilliseconds} ms)");
            File.WriteAllBytes(Path.Combine(outDir, "critter.png"), png);
            float csize = CritterMath.MaxComp(uvMesh.ComputeBounds().size);
            sw.Restart();
            var glb = GltfWriter.Write(new GltfWriter.Input
            {
                name = "Blobby", model = gm, mesh = uvMesh, weights = weights, rig = rig, png = png,
                outline = OutlineMesher.Build(uvMesh, gm.style.OutlineWorldWidth(csize)), inkColor = gm.style.inkColor,
            });
            Check(glb.Length > 100000 && BitConverter.ToUInt32(glb, 0) == 0x46546C67 && BitConverter.ToUInt32(glb, 8) == glb.Length,
                $"glb written ({glb.Length / 1024} KB, {gm.clips.Count} clips + blink, {sw.ElapsedMilliseconds} ms)");
            File.WriteAllBytes(Path.Combine(outDir, "critter.glb"), glb);
        }

        Console.WriteLine(_fail == 0 ? "ALL PASSED" : $"{_fail} FAILED");
        return _fail == 0 ? 0 : 1;
    }

    static void MirroredNameTests()
    {
        Console.WriteLine("Mirrored names");
        var cases = new (string name, string partner, string want)[]
        {
            ("Wing.L", "Arm.R", "Wing.R"), ("Wing.R", "Arm.L", "Wing.L"), ("leg_L", "x", "leg_R"),
            ("Left ear", "Ear.R", "Right ear"), ("big RIGHT horn", "", "big LEFT horn"),
            ("Wing", "Arm.R", "Wing.R"), ("Tail", "Tail copy", "Tail"), ("  ", "Arm.R", "Arm.R"),
            ("Leftover", "Ear.L", "Leftover.L"),
        };
        foreach (var (name, partner, want) in cases)
        {
            string got = CritterOps.MirroredName(name, partner);
            Check(got == want, $"\"{name}\" (partner \"{partner}\") mirrors to \"{got}\"" + (got == want ? "" : $", expected \"{want}\""));
        }
    }

    /// <summary>Every touch icon draws something inside its square; a contact sheet goes to ui-icons.png.</summary>
    static void TouchIconTests(string outDir)
    {
        Console.WriteLine("Touch interface icons");
        var icons = (UiIcon[])Enum.GetValues(typeof(UiIcon));
        const int size = 48, cell = 64, cols = 12;
        int rows = (icons.Length + cols - 1) / cols, w = cols * cell, h = rows * cell * 2;
        var img = new Color32[w * h];
        int empty = 0, clipped = 0;
        for (int half = 0; half < 2; half++)
        {
            var bg = half == 0 ? new Color32(244, 240, 233, 255) : new Color32(46, 43, 39, 255);
            var ink = half == 0 ? new Color32(43, 38, 34, 255) : new Color32(226, 218, 206, 255);
            for (int y = 0; y < rows * cell; y++) for (int x = 0; x < w; x++) img[x + (h - 1 - (y + half * rows * cell)) * w] = bg;
            for (int i = 0; i < icons.Length; i++)
            {
                var a = UiIconArt.Render(icons[i], size);
                if (half == 0)
                {
                    if (a.Sum() < size) empty++;
                    for (int k = 0; k < size; k++)
                        if (a[k] > 0.5f || a[k * size] > 0.5f || a[size * size - 1 - k] > 0.5f || a[k * size + size - 1] > 0.5f) { clipped++; Console.WriteLine("       touches the edge: " + icons[i]); break; }
                }
                int ox = (i % cols) * cell + (cell - size) / 2, oy = (i / cols) * cell + (cell - size) / 2 + half * rows * cell;
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        float c = a[x + y * size];
                        int gy = h - 1 - (oy + y);   // PngWriter takes the bottom row first
                        var o = img[ox + x + gy * w];
                        img[ox + x + gy * w] = new Color32((byte)(o.r + (ink.r - o.r) * c), (byte)(o.g + (ink.g - o.g) * c), (byte)(o.b + (ink.b - o.b) * c), 255);
                    }
            }
        }
        File.WriteAllBytes(Path.Combine(outDir, "ui-icons.png"), PngWriter.Encode(img, w, h));
        Check(empty == 0, $"{icons.Length} icons all draw something ({empty} empty)");
        Check(clipped == 0, $"icons stay inside their square ({clipped} touch the edge)");
    }

    class Built { public SdfScene scene; public MeshData mesh; public PaintCanvas canvas; public Rig rig; public VertexWeights[] weights; }
    static Built BuildAll(CritterModel m, int res, int tex)
    {
        var scene = new SdfScene(m);
        var body = DualContouring.Build(scene, res, m.hardEdgeAngle, default, m.KeepFraction());
        foreach (var e in m.eyes) body.Append(EyeMesher.Build(e));
        foreach (var mo in m.mouths) body.Append(MouthMesher.Build(mo));
        var uv = UvUnwrapper.Unwrap(body, tex);
        var canvas = PaintCanvas.Build(scene, uv, tex);
        canvas.BakeAll(m);
        var rig = Rig.Build(m);
        return new Built { scene = scene, mesh = uv, canvas = canvas, rig = rig, weights = Skinning.Compute(m, scene, uv, rig) };
    }

    static bool Near(Color a, Color b, float tol) => Math.Abs(a.r - b.r) < tol && Math.Abs(a.g - b.g) < tol && Math.Abs(a.b - b.b) < tol;

    static void NewFeatureTests(string outDir)
    {
        Console.WriteLine("Shapes: bolt, sketch, bend and taper");
        {
            foreach (var name in new[] { "Lightning Bolt", "Sketch", "Cone", "Capsule" })
            {
                var entry = ShapeLibrary.Entries.FirstOrDefault(e => e.name == name);
                if (entry == null) { Check(false, $"library has {name}"); continue; }
                var m = new CritterModel();
                var s = entry.create(m); s.position = Vector3.zero;
                if (name == "Cone" || name == "Capsule") { s.bend = 120f; s.bendDirection = 30f; s.topTaper = new Vector2(0.5f, 0f); }
                m.shapes.Add(s);
                var sc = new SdfScene(m);
                var mesh = DualContouring.Build(sc, 64, m.hardEdgeAngle, default);
                Check(mesh.VertexCount > 100, $"{name}{(s.HasDeform ? " (bent + tapered)" : "")} meshes ({mesh.TriangleCount} tris)");
                // every vertex sits on the surface: the field is close to zero there
                float worst = 0f;
                for (int v = 0; v < mesh.VertexCount; v += 7) worst = Math.Max(worst, Math.Abs(sc.Evaluate(mesh.vertices[v])));
                Check(worst < 0.05f, $"{name} vertices lie on the surface (worst {worst:0.0000})");
            }
            var bent = new ShapeNode { type = ShapeType.Capsule, scale = new Vector3(0.2f, 1f, 0.2f), bend = 90f };
            Check(bent.HasDeform && !new ShapeNode().HasDeform, "bend marks a shape as deformed, a plain one is not");
        }

        Console.WriteLine("Painting: brush shapes, eraser, colour-limited eraser, gradient");
        {
            var m = new CritterModel();
            var s = ShapeLibrary.NewShape(m, ShapeType.Sphere, "Ball"); s.position = Vector3.zero; s.scale = Vector3.one; s.color = new Color(0.5f, 0.7f, 0.4f); m.shapes.Add(s);
            var b = BuildAll(m, 48, 256);
            var front = new Vector3(0, 0, 0.5f); var top = new Vector3(0, 0.5f, 0); var bottom = new Vector3(0, -0.5f, 0);
            b.canvas.TrySample(front, s.id, out var baseCol);
            Check(Near(baseCol, s.color, 0.05f), "unpainted texel shows the part colour");
            var red = new Color(0.9f, 0.1f, 0.1f, 1f); var blue = new Color(0.1f, 0.2f, 0.9f, 1f);
            PaintDab Dab(Vector3 at, Color c, BrushShape shape = BrushShape.Round) =>
                new PaintDab { anchorPartId = s.id, filterPartId = -1, localPos = at, radius = 0.15f, hardness = 1f, color = c, shape = shape,
                               localNormal = at.normalized, localAxis = Vector3.up, seed = 3 };
            foreach (BrushShape shape in Enum.GetValues(typeof(BrushShape)))
            {
                m.paint.dabs.Clear(); m.paint.dabs.Add(Dab(front, red, shape));
                b.canvas.BakeAll(m);
                b.canvas.TrySample(front, s.id, out var c);
                // spray is speckled: its centre only has to lean red
                Check(shape == BrushShape.Spray ? c.r > baseCol.r : Near(c, red, 0.08f), $"{shape.ToString().ToLowerInvariant()} brush paints its centre");
            }
            m.paint.dabs.Clear();
            m.paint.dabs.Add(Dab(front, red)); m.paint.dabs.Add(Dab(top, blue));
            var erase = Dab(front, Color.white); erase.kind = PaintKind.Erase; erase.radius = 0.2f;
            m.paint.dabs.Add(erase);
            b.canvas.BakeAll(m);
            b.canvas.TrySample(front, s.id, out var afterErase);
            Check(Near(afterErase, baseCol, 0.05f), "eraser brings back the colour underneath");
            m.paint.dabs.RemoveAt(m.paint.dabs.Count - 1);
            var only = Dab(Vector3.zero, Color.white); only.kind = PaintKind.Erase; only.radius = 2f; only.matchColor = blue; only.matchTolerance = 0.2f;
            m.paint.dabs.Add(only);
            b.canvas.BakeAll(m);
            b.canvas.TrySample(front, s.id, out var keptRed); b.canvas.TrySample(top, s.id, out var goneBlue);
            Check(Near(keptRed, red, 0.08f) && Near(goneBlue, baseCol, 0.08f), "colour-limited eraser only removes the chosen colour");
            m.paint.dabs.Clear();
            m.paint.dabs.Add(PaintDab.Gradient(s.id, -1, bottom, top, Color.black, Color.white, GradientForm.Linear));
            b.canvas.BakeAll(m);
            b.canvas.TrySample(bottom + new Vector3(0, 0.02f, 0), s.id, out var lo); b.canvas.TrySample(top - new Vector3(0, 0.02f, 0), s.id, out var hi);
            b.canvas.TrySample(front, s.id, out var mid);
            Check(lo.r < 0.15f && hi.r > 0.85f && mid.r > 0.3f && mid.r < 0.7f, $"gradient runs from start to end colour ({lo.r:0.00} / {mid.r:0.00} / {hi.r:0.00})");
            // painting dab by dab gives the same texture as baking everything at once
            m.paint.dabs.Clear();
            b.canvas.BakeAll(m);
            var dabs = new[] { Dab(front, red), Dab(top, blue, BrushShape.Star), Dab(front + new Vector3(0.1f, 0, 0), Color.white) };
            dabs[2].kind = PaintKind.Erase;
            foreach (var d in dabs) { m.paint.dabs.Add(d); b.canvas.ApplyDab(m, d, out _); }
            var incremental = b.canvas.ToColor32();
            b.canvas.BakeAll(m);
            var full = b.canvas.ToColor32();
            int diff = 0; for (int i = 0; i < full.Length; i++) if (Math.Abs(full[i].r - incremental[i].r) > 1 || Math.Abs(full[i].g - incremental[i].g) > 1 || Math.Abs(full[i].b - incremental[i].b) > 1) diff++;
            Check(diff == 0, $"incremental painting matches a full bake ({diff} texels differ)");
        }

        Console.WriteLine("Eyes: every style meshes and has an icon");
        foreach (EyeStyle st in Enum.GetValues(typeof(EyeStyle)))
        {
            var e = new EyeNode { style = st }; CritterOps.ApplyEyeStyleDefaults(e);
            var mesh = EyeMesher.Build(e);
            var icon = IconRaster.Eye(st, Color.black, 32);
            Check(mesh.VertexCount > 0 && icon.Any(c => c.a > 0), $"{st.ToString().ToLowerInvariant()} eye");
        }

        Console.WriteLine("Drawing: strokes to tubes, outlines and bones");
        {
            var m = new CritterModel();
            var stroke = Enumerable.Range(0, 40).Select(i => new Vector3(i * 0.02f, Mathf.Sin(i * 0.15f) * 0.1f, 0)).ToList();
            var tube = CritterOps.SplineFromStroke(m, stroke, 0.05f, 1f);
            Check(tube != null && tube.splinePoints.Count >= 2 && tube.splinePoints[0].radius < tube.splinePoints[tube.splinePoints.Count / 2].radius,
                "a stroke becomes a spline that is thinner at the ends");
            var circle = Enumerable.Range(0, 50).Select(i => new Vector2(Mathf.Cos(i * 0.1257f) * 30f + 100f, Mathf.Sin(i * 0.1257f) * 20f)).ToList();
            var outline = CritterOps.OutlineFromDrawing(circle, out var size);
            Check(outline != null && outline.All(p => Math.Abs(p.x) <= 0.5001f && Math.Abs(p.y) <= 0.5001f) && Math.Abs(size.x / size.y - 1.5f) < 0.1f,
                "a drawn outline is fitted into the unit square and keeps its proportions");
            var sketch = CritterOps.SketchFromDrawing(m, circle, 0.01f, 0.2f);
            m.shapes.Add(sketch);
            Check(sketch != null && Math.Abs(sketch.scale.x - 0.6f) < 0.06f && DualContouring.Build(new SdfScene(m), 48, 50f, default).VertexCount > 0,
                "a drawn outline becomes a sketch shape of the drawn size");
            int before = m.bones.Count;
            var chain = CritterOps.BonesFromStroke(m, null, stroke, 5);
            Check(chain.Count >= 5 && chain.Skip(1).Select((bn, i) => bn.parentId == chain[i].id).All(x => x), "a stroke becomes a parented chain of bones");
        }

        Console.WriteLine("Auto rig from part tags");
        {
            var m = SampleCritters.Blobby();
            int tagged = AutoRig.GuessRoles(m);
            Check(tagged > 0 && m.shapes.Count(x => x.role == PartRole.Leg) == 4 && m.shapes.Any(x => x.role == PartRole.Head), $"tags guessed from names and eyes ({tagged})");
            var r = AutoRig.Build(m);
            var names = m.bones.Select(x => x.name).ToList();
            Check(r.bonesAdded > 10 && names.Contains("Hips") && names.Contains("Head") && names.Count(n => n.Contains("Knee")) == 4, $"skeleton built ({r.bonesAdded} bones)");
            var kneeL = m.bones.First(x => x.name.Contains("Knee") && x.name.EndsWith(".L"));
            Check(kneeL.joint == JointType.Hinge && kneeL.mirrorPartnerId >= 0, "knees are hinges paired left and right");
            Check(m.eyes.All(e => m.FindBone(e.boneId)?.name == "Head"), "eyes ride on the head");
            var b = BuildAll(m, 48, 128);
            Check(b.weights.Length == b.mesh.VertexCount && b.rig.bones.Count > r.bonesAdded, "the auto-rigged creature skins");
        }

        Console.WriteLine("Joint swing preview");
        {
            var ball = new BoneNode { id = 1, joint = JointType.Ball, minAngles = new Vector3(-30, -10, 0), maxAngles = new Vector3(45, 70, 0) };
            var hinge = new BoneNode { id = 2, joint = JointType.Hinge, hingeAxis = Axis.X, minAngles = new Vector3(20, -60, -60), maxAngles = new Vector3(120, 60, 60) };
            foreach (var b in new[] { ball, hinge })
            {
                Vector3 lo = Vector3.one * 999, hi = -lo, prev = JointSwing.At(b, 0); bool inside = true, smooth = true, hingeOnly = true;
                for (float t = 0; t < JointSwing.AxisPeriod * 4; t += 1f / 120f)
                {
                    var e = JointSwing.At(b, t);
                    inside &= (b.ClampEuler(e) - e).magnitude < 1e-3f;
                    smooth &= (e - prev).magnitude < 8f; prev = e;
                    lo = Vector3.Min(lo, e); hi = Vector3.Max(hi, e);
                    if (b.joint == JointType.Hinge) hingeOnly &= e.y == 0 && e.z == 0;
                }
                var axes = JointSwing.FreeAxes(b);
                bool reaches = axes.All(a => Math.Abs(lo[a] - b.minAngles[a]) < 1f && Math.Abs(hi[a] - b.maxAngles[a]) < 1f);
                Check(inside && smooth && reaches && hingeOnly, $"{b.joint.ToString().ToLowerInvariant()} swings smoothly through its whole range and no further (axes {string.Join(",", axes)})");
            }
            Check(JointSwing.At(hinge, 0).x == 20f, "a range that excludes 0 starts from the nearest allowed angle");
            var clock = new SwingClock();
            clock.Euler(ball, 0f);
            clock.Edited(1, 70f, 1f);
            var held = clock.Euler(ball, 1.2f);
            var after = clock.Euler(ball, 1f + SwingClock.HoldSeconds + 0.01f);
            Check(held.y == 70f && Math.Abs(after.y) < 2f && after.x == 0f, "an edited limit is shown for a moment, then the swing resumes on that axis");
            var m = new CritterModel();
            var l = new BoneNode { id = 5, minAngles = new Vector3(-10, -20, -30), maxAngles = new Vector3(10, 40, 50), mirrorPartnerId = 6 };
            var r = new BoneNode { id = 6, minAngles = new Vector3(-10, -40, -50), maxAngles = new Vector3(10, 20, 30), mirrorPartnerId = 5 };
            m.bones.Add(l); m.bones.Add(r);
            var pose = JointSwing.Pose(m, l, new Vector3(5, 30, 40));
            Check(pose.Count == 2 && pose[6].rotation == new Vector3(5, -30, -40), "the mirror partner swings as a mirror image");
        }

        Console.WriteLine("Posed bone dots, part locks, box selection");
        {
            var m = new CritterModel();
            m.EnsureRootBone();
            var root = m.bones[0];
            var a = new BoneNode { id = m.NewId(), name = "A", parentId = root.id, position = new Vector3(0, 1, 0) }; m.bones.Add(a);
            var b = new BoneNode { id = m.NewId(), name = "B", parentId = a.id, position = new Vector3(0, 2, 0) }; m.bones.Add(b);
            var posed = CritterOps.PosedBonePositions(m, new Dictionary<int, BonePose> { [a.id] = new BonePose { boneId = a.id, rotation = new Vector3(0, 0, 90) } });
            Check((posed[a.id] - a.position).magnitude < 1e-4f && (posed[b.id] - new Vector3(-1, 1, 0)).magnitude < 1e-4f, $"bone dots follow a turned parent ({posed[b.id]})");

            var bm = SampleCritters.Blobby();
            AutoRig.GuessRoles(bm); AutoRig.Build(bm);
            var body = bm.shapes.OrderByDescending(x => AutoRig.PartBounds(x).size.sqrMagnitude).First(x => x.role == PartRole.Body);
            var tailRoot = bm.bones.FirstOrDefault(x => x.name.StartsWith("Tail")) ?? bm.bones.First(x => x.name.Contains("Hip") && x.name.EndsWith(".L"));
            var leg = bm.shapes.First(x => x.role == PartRole.Leg && x.mirrorPartnerId >= 0);
            var hip = bm.bones.Where(x => x.parentId >= 0 && x.name.Contains("Hip")).OrderBy(x => (x.position - AutoRig.PartBounds(leg).center).sqrMagnitude).First();
            leg.boneId = bm.bones.First(x => x.parentId == hip.id).id; // stuck rigidly to the knee
            CritterOps.SetLocked(bm, body, tailRoot, true, false);
            CritterOps.SetLocked(bm, leg, hip, true, true);
            var partnerLeg = bm.FindShape(leg.mirrorPartnerId);
            Check(leg.boneId == -1 && partnerLeg.lockedBones.Contains(hip.mirrorPartnerId), "locking unsticks a part from a locked bone, and locks the mirror part from the mirror bone");
            Check(CritterOps.IsLockedFrom(bm, leg, bm.bones.First(x => x.parentId == hip.id).id) && !CritterOps.IsLockedFrom(bm, leg, hip.parentId), "a lock covers the bones below the locked one, not the ones above");
            var built = BuildAll(bm, 48, 128);
            bool Uses(VertexWeights w, Func<int, bool> f) => (w.w0 > 0 && f(w.b0)) || (w.w1 > 0 && f(w.b1)) || (w.w2 > 0 && f(w.b2)) || (w.w3 > 0 && f(w.b3));
            bool Below(int rigIndex, int boneId) { var src = built.rig.bones[rigIndex].sourceBoneId; return src >= 0 && (src == boneId || CritterOps.Descendants(bm, boneId).Contains(src)); }
            int bodyBad = 0, bodyN = 0, legBad = 0, legN = 0, otherLegUses = 0;
            for (int v = 0; v < built.mesh.VertexCount; v++)
            {
                int part = built.mesh.partIds[v]; var w = built.weights[v];
                if (part == body.id) { bodyN++; if (Uses(w, i => Below(i, tailRoot.id))) bodyBad++; }
                if (part == leg.id) { legN++; if (Uses(w, i => Below(i, hip.id))) legBad++; }
                if (part == partnerLeg.id && Uses(w, i => Below(i, hip.id))) otherLegUses++;
            }
            Check(bodyN > 0 && legN > 0 && bodyBad == 0 && legBad == 0, $"locked parts get no weight from the locked bones ({bodyBad}/{bodyN}, {legBad}/{legN})");
            Check(built.weights.All(w => Math.Abs(w.w0 + w.w1 + w.w2 + w.w3 - 1f) < 1e-3f), "weights stay normalised with locks");
            var clone = body.Clone(); clone.lockedBones.Add(999);
            CritterOps.DeleteBone(bm, tailRoot);
            Check(!body.lockedBones.Contains(tailRoot.id) && !body.lockedBones.Contains(999), "deleting a bone drops it from part locks; clones keep their own list");

            var sm = new CritterModel();
            var s1 = ShapeLibrary.NewShape(sm, ShapeType.Sphere, "near"); s1.position = new Vector3(0, 0, 0); sm.shapes.Add(s1);
            var s2 = ShapeLibrary.NewShape(sm, ShapeType.Sphere, "far"); s2.position = new Vector3(2, 0, 0); sm.shapes.Add(s2);
            var s3 = ShapeLibrary.NewShape(sm, ShapeType.Sphere, "hidden"); s3.position = new Vector3(0.1f, 0, 0); s3.visible = false; sm.shapes.Add(s3);
            var s4 = ShapeLibrary.NewShape(sm, ShapeType.Sphere, "behind"); s4.position = new Vector3(0, 0.1f, -5); sm.shapes.Add(s4);
            Vector3 Cam(Vector3 p) => new Vector3(p.x * 100f + 400f, 300f - p.y * 100f, p.z + 3f); // depth: in front while z > -3
            var picked = CritterOps.ShapesInRect(sm, Cam, Rect.MinMaxRect(350, 250, 450, 350));
            Check(picked.Count == 1 && picked[0] == s1.id, "box selection picks visible parts whose middle is inside, in front of the camera");
        }

        Console.WriteLine("Animated GIF");
        {
            int w = 97, h = 61;
            var frames = new List<Color32[]>();
            for (int f = 0; f < 6; f++)
            {
                var px = new Color32[w * h];
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        // smooth gradient (more than 256 colours) plus a moving red block
                        bool block = x >= f * 10 && x < f * 10 + 12 && y >= 20 && y < 32;
                        px[y * w + x] = block ? new Color32(230, 30, 30, 255) : new Color32((byte)(x * 255 / w), (byte)(y * 255 / h), (byte)(128 + f * 20), 255);
                    }
                frames.Add(px);
            }
            var gif = GifWriter.Encode(frames, w, h, 5);
            File.WriteAllBytes(Path.Combine(outDir, "test.gif"), gif);
            // raw frames for the independent decoder check in check_gif.py
            using (var fs = File.Create(Path.Combine(outDir, "test.rgb")))
                foreach (var fr in frames) foreach (var c in fr) { fs.WriteByte(c.r); fs.WriteByte(c.g); fs.WriteByte(c.b); }
            Check(gif.Length > 100 && gif[0] == 'G' && gif[gif.Length - 1] == 0x3B, $"gif written ({gif.Length / 1024} KB for 6 frames)");
            var flat = new List<Color32[]> { Enumerable.Repeat(new Color32(10, 200, 90, 255), 300 * 200).ToArray() };
            Check(GifWriter.Encode(flat, 300, 200, 4).Length < 3000, "a flat frame compresses well (long LZW runs, table resets)");
        }

        Console.WriteLine("App icon");
        {
            var sw2 = Stopwatch.StartNew();
            var icon = AppIcon.Render(256);
            File.WriteAllBytes(Path.Combine(outDir, "icon.png"), PngWriter.Encode(icon, 256, 256));
            int opaque = icon.Count(c => c.a == 255), clear = icon.Count(c => c.a == 0);
            Check(opaque > 256 * 256 * 0.8 && clear > 0 && icon[0].a == 0 && icon[128 + 128 * 256].a == 255, $"icon drawn: rounded tile, transparent corners ({sw2.ElapsedMilliseconds} ms)");
        }

        Console.WriteLine("Auto updater");
        {
            const string json = @"{ ""url"": ""x"", ""html_url"": ""https://github.com/o/r/releases/tag/v0.6.0"", ""tag_name"": ""v0.6.0"",
                ""name"": ""Critter Crafter 0.6.0"", ""draft"": false, ""prerelease"": false, ""body"": ""line 1\nline \u00e9 \""q\"""",
                ""author"": { ""login"": ""someone"", ""id"": 12 }, ""reactions"": null,
                ""assets"": [ { ""name"": ""CritterCrafter-0.6.0-Windows.zip"", ""size"": 52428800, ""browser_download_url"": ""https://example.invalid/w.zip"" },
                              { ""name"": ""CritterCrafter-0.6.0-Linux.zip"", ""size"": 1.5e7, ""browser_download_url"": ""https://example.invalid/l.zip"" } ] }";
            var rel = Updater.ParseRelease(json);
            Check(rel.Version == "0.6.0" && rel.assets.Count == 2 && rel.assets[0].size == 52428800 && rel.notes == "line 1\nline \u00e9 \"q\"", "a GitHub release is read (tag, assets, escaped notes)");
            Check(Updater.PickAsset(rel, Updater.Platform.Windows)?.url == "https://example.invalid/w.zip" && Updater.PickAsset(rel, Updater.Platform.MacOS) == null,
                "the download for this system is picked, and none when there is none");
            bool order = Updater.CompareVersions("0.10.0", "0.9.9") > 0 && Updater.CompareVersions("v1.0", "1.0.0") == 0 && Updater.CompareVersions("1.0.0-beta", "1.0.0") < 0
                && Updater.CompareVersions("1.0.0-beta.2", "1.0.0-beta.1") > 0 && Updater.CompareVersions("0.5.0", "0.5.1") < 0;
            Check(order, "versions compare by number, not as text, and pre-releases come first");
            rel.prerelease = true;
            Check(Updater.IsUpdate(new Updater.Release { tag = "v0.6.0" }, "0.5.0") && !Updater.IsUpdate(rel, "0.5.0") && !Updater.IsUpdate(new Updater.Release { tag = "v0.5.0" }, "0.5.0"),
                "only newer, published, non-test releases count as updates");

            var win = Updater.InstallScript(Updater.Platform.Windows, 4242, @"C:\t\new", "Critter Crafter.exe", @"C:\Games\100% Critter", "Critter Crafter.exe", @"C:\t");
            Check(win.Contains("PID eq 4242") && win.Contains(@"set ""DST=C:\Games\100%% Critter""") && win.Contains("robocopy") && win.Contains("if errorlevel 8 goto failed")
                && win.Contains(@"start """" ""%DST%\Critter Crafter.exe"" --updated") && win.Contains("\r\n"), "the Windows install script waits, copies, restarts, and escapes % in paths");

            if (Environment.OSVersion.Platform == PlatformID.Unix && File.Exists("/bin/sh"))
            {
                // real run of the Linux script: old install, new download in a wrapping folder, odd folder names
                string root = Path.Combine(Path.GetTempPath(), "critter-update-test-" + Guid.NewGuid().ToString("N"));
                string install = Path.Combine(root, "it's here"), cleanup = Path.Combine(root, "update"), marker = Path.Combine(root, "launched.txt");
                Directory.CreateDirectory(Path.Combine(install, "Critter Crafter_Data"));
                File.WriteAllText(Path.Combine(install, "Critter Crafter.x86_64"), "#!/bin/sh\necho old > '" + marker + "'\n");
                File.WriteAllText(Path.Combine(install, "Critter Crafter_Data", "level0"), "old");
                File.WriteAllText(Path.Combine(install, "Critter Crafter_Data", "stale.txt"), "kept");
                var stage = Path.Combine(root, "stage", "wrap");
                Directory.CreateDirectory(Path.Combine(stage, "Critter Crafter_Data"));
                File.WriteAllText(Path.Combine(stage, "Critter Crafter.x86_64"), "#!/bin/sh\necho \"new $1\" > '" + marker + "'\n");
                File.WriteAllText(Path.Combine(stage, "Critter Crafter_Data", "level0"), "new");
                Directory.CreateDirectory(cleanup);
                string zip = Path.Combine(cleanup, "CritterCrafter-0.6.0-Linux.zip");
                System.IO.Compression.ZipFile.CreateFromDirectory(Path.Combine(root, "stage"), zip);
                System.IO.Compression.ZipFile.ExtractToDirectory(zip, Path.Combine(cleanup, "new"));
                bool found = Updater.FindApp(Path.Combine(cleanup, "new"), Updater.Platform.Linux, out var srcFolder, out var app);
                Check(found && app == "Critter Crafter.x86_64" && srcFolder.EndsWith("wrap"), "the app is found inside the download's wrapping folder");
                var waitFor = Process.Start(new ProcessStartInfo("/bin/sleep", "1") { UseShellExecute = false });
                var sw3 = Stopwatch.StartNew();
                string script = Path.Combine(root, Updater.ScriptName(Updater.Platform.Linux));
                File.WriteAllText(script, Updater.InstallScript(Updater.Platform.Linux, waitFor.Id, srcFolder, app, install, "Critter Crafter.x86_64", cleanup));
                using (var sh = Process.Start(new ProcessStartInfo("/bin/sh", "\"" + script + "\"") { UseShellExecute = false })) sh.WaitForExit(20000);
                long waited = sw3.ElapsedMilliseconds;
                for (int i = 0; i < 50 && !File.Exists(marker); i++) System.Threading.Thread.Sleep(100);
                System.Threading.Thread.Sleep(100);
                string launched = File.Exists(marker) ? File.ReadAllText(marker).Trim() : "(not started)";
                Check(waited >= 800, $"the script waits for the app to close ({waited} ms)");
                Check(File.ReadAllText(Path.Combine(install, "Critter Crafter_Data", "level0")) == "new" && File.Exists(Path.Combine(install, "Critter Crafter_Data", "stale.txt")),
                    "the new files replace the old ones in place");
                Check(launched == "new --updated", $"the new version is started with --updated ({launched})");
                Check(!Directory.Exists(cleanup), "the download is removed afterwards");
                try { Directory.Delete(root, true); } catch { }
            }
        }

        Console.WriteLine("Fewer triangles: whole creature and single parts");
        {
            var m = SampleCritters.Blobby();
            Check(m.KeepFraction() == null, "nothing is reduced by default");
            var scene = new SdfScene(m);
            var full = DualContouring.Build(scene, 96, m.hardEdgeAngle);
            Dictionary<int, int> PerPart(MeshData md)
            {
                var d = new Dictionary<int, int>();
                for (int t = 0; t < md.triangles.Count; t += 3) { int pp = md.partIds[md.triangles[t]]; d.TryGetValue(pp, out int c); d[pp] = c + 1; }
                return d;
            }
            (int bad, int edges) Open(MeshData md)
            {
                // weld split (hard edge) vertices by position, then count edges not shared by exactly two triangles
                var weld = new Dictionary<Vector3, int>(); var id = new int[md.VertexCount];
                for (int v = 0; v < md.VertexCount; v++) { if (!weld.TryGetValue(md.vertices[v], out int w)) weld[md.vertices[v]] = w = weld.Count; id[v] = w; }
                var ec = new Dictionary<long, int>();
                for (int t = 0; t < md.triangles.Count; t += 3)
                    for (int k = 0; k < 3; k++)
                    {
                        int a = id[md.triangles[t + k]], c = id[md.triangles[t + (k + 1) % 3]];
                        long key = a < c ? ((long)a << 32) | (uint)c : ((long)c << 32) | (uint)a;
                        ec.TryGetValue(key, out int n); ec[key] = n + 1;
                    }
                return (ec.Values.Count(n => n != 2), ec.Count);
            }
            float size = CritterMath.MaxComp(full.ComputeBounds().size);
            var sw = Stopwatch.StartNew();
            m.simplify = 0.75f;
            var reduced = DualContouring.Build(scene, 96, m.hardEdgeAngle, default, m.KeepFraction());
            long ms = sw.ElapsedMilliseconds;
            float ratio = reduced.TriangleCount / (float)full.TriangleCount;
            Check(ratio > 0.2f && ratio < 0.32f, $"a quarter of the triangles kept ({full.TriangleCount} -> {reduced.TriangleCount}, {ms} ms)");
            var (openFull, _) = Open(full);
            var (openRed, edgesRed) = Open(reduced);
            Check(openRed <= openFull + edgesRed / 500, $"the reduced creature stays closed ({openRed} open edges of {edgesRed}, {openFull} before)");
            float worst = reduced.vertices.Max(v => Math.Abs(scene.Evaluate(v)));
            Check(worst < size * 0.01f, $"reduced vertices stay on the surface (worst {worst / size * 100:0.00}% of the size)");
            Check(reduced.partIds.All(id => id >= 0) && reduced.normals.All(nn => Math.Abs(nn.magnitude - 1f) < 1e-3f), "parts and normals are set after reducing");
            int Flipped(MeshData md)
            {
                int bad = 0;
                for (int t = 0; t < md.triangles.Count; t += 3)
                {
                    Vector3 a = md.vertices[md.triangles[t]], b = md.vertices[md.triangles[t + 1]], c = md.vertices[md.triangles[t + 2]];
                    var fn = Vector3.Cross(b - a, c - a);
                    if (fn.sqrMagnitude > 1e-20f && Vector3.Dot(fn, scene.Gradient((a + b + c) / 3f, size * 0.002f)) < 0) bad++;
                }
                return bad;
            }
            int flipFull = Flipped(full), flipRed = Flipped(reduced);
            Check(flipRed <= reduced.TriangleCount / 200, $"reduced triangles still face outwards ({flipRed} of {reduced.TriangleCount} against the field, {flipFull} of {full.TriangleCount} before)");

            m.simplify = 0f;
            var head = m.shapes.First(x => x.name.StartsWith("Head"));
            head.simplify = 0.8f;
            var partial = DualContouring.Build(scene, 96, m.hardEdgeAngle, default, m.KeepFraction());
            var before = PerPart(full); var after = PerPart(partial);
            float headRatio = after.GetValueOrDefault(head.id) / (float)before[head.id];
            int restBefore = before.Where(kv => kv.Key != head.id).Sum(kv => kv.Value), restAfter = after.Where(kv => kv.Key != head.id).Sum(kv => kv.Value);
            Check(headRatio < 0.3f && restAfter > restBefore * 0.97f, $"a part set to less detail loses its triangles and only those (head {headRatio:P0}, rest {restAfter}/{restBefore})");

            m.simplify = 0.6f;
            var lb = BuildAll(m, 96, 512);
            var glb = GltfWriter.Write(new GltfWriter.Input { name = "Low", model = m, mesh = lb.mesh, weights = lb.weights, rig = lb.rig,
                png = PngWriter.Encode(lb.canvas.ToColor32(), lb.canvas.size, lb.canvas.size) });
            File.WriteAllBytes(Path.Combine(outDir, "lowpoly.glb"), glb);
            File.WriteAllBytes(Path.Combine(outDir, "lowpoly.png"), PngWriter.Encode(lb.canvas.ToColor32(), lb.canvas.size, lb.canvas.size));
            File.WriteAllText(Path.Combine(outDir, "lowpoly.obj"), ObjWriter.Write(lb.mesh, "lowpoly.mtl", "Low"));
            Check(lb.weights.Length == lb.mesh.VertexCount && glb.Length > 1000, $"a reduced creature rigs, paints and exports ({lb.mesh.TriangleCount} tris)");
        }

        Console.WriteLine("Placing: last size, copies of parts");
        {
            var m = new CritterModel();
            m.EnsureRootBone();
            var body = ShapeLibrary.NewShape(m, ShapeType.Sphere, "Body"); body.scale = Vector3.one; m.shapes.Add(body);
            var cube = ShapeLibrary.Entries.First(e => e.name == "Cube");
            var first = CritterOps.PlaceShape(m, cube, null, new Vector3(0, 1, 0), false);
            first.scale = new Vector3(0.3f, 0.6f, 0.2f); first.roundness = 0.12f; first.bend = 40f; first.color = Color.red;
            var second = CritterOps.PlaceShape(m, cube, null, new Vector3(0, 2, 0), false, first);
            Check(second.scale == first.scale && second.roundness == 0.12f && second.bend == 40f && second.color != Color.red && second.position.y == 2f,
                "a new shape takes the last one's size and shape settings, not its colour or place");
            var ball = CritterOps.PlaceShape(m, ShapeLibrary.Entries.First(e => e.name == "Ball"), null, Vector3.zero, false, first);
            Check(ball.scale != first.scale, "a different kind of shape keeps its own size");

            // a two-part leg: a thigh at the side, pointing out (+x), and a foot below it
            var thigh = ShapeLibrary.NewShape(m, ShapeType.Capsule, "Thigh"); thigh.position = new Vector3(0.5f, 0, 0);
            thigh.rotation = CritterMath.ToEuler(CritterMath.FromTo(Vector3.up, Vector3.right)); m.shapes.Add(thigh);
            var foot = ShapeLibrary.NewShape(m, ShapeType.Sphere, "Foot"); foot.position = new Vector3(0.8f, -0.1f, 0); m.shapes.Add(foot);
            var hit = new MeshHit { point = new Vector3(0, 0.2f, 0.9f), normal = Vector3.forward, partId = body.id };
            int n0 = m.shapes.Count;
            var copies = CritterOps.PlaceCopies(m, new[] { thigh.id, foot.id }, hit, Vector3.zero, false);
            var ct = m.FindShape(copies[0]); var cf = m.FindShape(copies[1]);
            var ctUp = CritterMath.Rotate(CritterMath.Euler(ct.rotation), Vector3.up);
            Check(copies.Count == 2 && m.shapes.Count == n0 + 2 && (ct.position - hit.point).magnitude < 1e-5f, "the copy's first part lands where the creature was clicked");
            Check(Vector3.Dot(ctUp, Vector3.forward) > 0.999f, "the copy grows out of the surface it was put on");
            Check(Math.Abs((cf.position - ct.position).magnitude - (foot.position - thigh.position).magnitude) < 1e-5f && cf.position.z > ct.position.z + 0.25f,
                "the other parts keep their place around the first, turned with it");
            Check(ct.name == "Thigh copy" && ct.mirrorPartnerId == -1 && ct.boneId == body.boneId, "copies are named, unlinked and follow the part they sit on");

            var side = new MeshHit { point = new Vector3(0.6f, 0.4f, 0.6f), normal = CritterMath.Normalize(new Vector3(1, 0, 1)), partId = body.id };
            n0 = m.shapes.Count;
            var sym = CritterOps.PlaceCopies(m, new[] { foot.id }, side, Vector3.zero, true);
            var sf = m.FindShape(sym[0]);
            Check(m.shapes.Count == n0 + 2 && sf.mirrorPartnerId >= 0 && m.FindShape(sf.mirrorPartnerId).position.x < 0, "with symmetry a copy gets its mirror partner");
            n0 = m.shapes.Count;
            var pairCopy = CritterOps.PlaceCopies(m, new[] { sf.id, sf.mirrorPartnerId }, side, Vector3.zero, true);
            Check(pairCopy.Count == 1 && m.shapes.Count == n0 + 2, "copying a mirror pair with symmetry copies one side and mirrors it");
            n0 = m.shapes.Count;
            var air = CritterOps.PlaceCopies(m, new[] { thigh.id }, null, new Vector3(0, 3, 0), false);
            Check(m.FindShape(air[0]).position == new Vector3(0, 3, 0) && m.FindShape(air[0]).rotation == thigh.rotation, "a copy dropped on empty space keeps its turn");

            var eye = CritterOps.PlaceEye(m, EyeStyle.Anime, new MeshHit { point = new Vector3(0.3f, 0.3f, 0.9f), normal = Vector3.forward, partId = body.id }, Vector3.zero, false);
            int e0 = m.eyes.Count;
            var eyeCopy = CritterOps.PlaceEyeCopy(m, eye, side, Vector3.zero, true);
            var look = CritterMath.Rotate(CritterMath.Euler(eyeCopy.rotation), Vector3.forward);
            Check(m.eyes.Count == e0 + 2 && Vector3.Dot(look, side.normal) > 0.999f && eyeCopy.style == EyeStyle.Anime && eyeCopy.name == "Eye.L",
                "a copied eye looks out of the new spot and gets its mirror");
        }

        Console.WriteLine("Crash recovery files");
        {
            string dir = Path.Combine(Path.GetTempPath(), "critter-recovery-" + Guid.NewGuid().ToString("N"));
            var now = new DateTime(2026, 12, 7, 10, 0, 0, DateTimeKind.Utc);
            var m = SampleCritters.Blobby();
            string json = "{\"name\":\"Blöbby ✓\",\"n\":" + m.shapes.Count + "}";
            Recovery.Write(dir, 111, json, "Blobby\nthe second", null, now);
            Recovery.Write(dir, 222, "{}", "Other window", "/x/other.critter", now.AddMinutes(1));
            Recovery.Write(dir, 444, "{\"old\":1}", "Older crash", "C:\\Users\\me\\My Critters\\old.critter", now.AddMinutes(-30));
            Recovery.Write(dir, 111, json, "Blobby\nthe second", null, now.AddMinutes(2));   // replaces the earlier copy
            File.WriteAllText(Path.Combine(dir, "autosave-555.critter"), "half written");
            var left = Recovery.FindLeftOver(dir, 333, pid => pid == 222);
            Check(left.Count == 2 && left[0].pid == 111 && left[1].pid == 444, "files of closed windows are found, newest first; a running window's file is left alone");
            Check(left[0].modelJson == json && left[0].name == "Blobby the second" && left[0].originalPath == null && left[0].savedUtc == now.AddMinutes(2),
                "the creature, its name and the time come back exactly");
            Check(left[1].originalPath == "C:\\Users\\me\\My Critters\\old.critter", "the file it came from is remembered");
            Check(!File.Exists(Path.Combine(dir, "autosave-555.critter")) && !Directory.GetFiles(dir, "*.tmp").Any(), "unreadable leftovers are cleaned up");
            Recovery.Discard(left[1]);
            Recovery.Clear(dir, 111);
            Check(Recovery.FindLeftOver(dir, 333, pid => false).Select(x => x.pid).SequenceEqual(new[] { 222 }), "discarded and cleared files are gone");
            try { Directory.Delete(dir, true); } catch { }
        }

        Console.WriteLine("Pyrite64 / N64 mode");
        {
            var m = SampleCritters.Blobby();
            m.n64.enabled = true; m.n64.triangleBudget = 1200; m.n64.textureSize = 64; m.n64.height = 100f;
            var sw = Stopwatch.StartNew();
            var b = CritterPipeline.Run(m, (int)MeshQuality.Normal, 1024, default);
            long ms = sw.ElapsedMilliseconds;
            var report = b.N64Report();
            foreach (var c in report) Console.WriteLine("  info " + (c.ok ? "ok   " : "over ") + c.text);
            Check(b.mesh.TriangleCount <= 1200 && b.mesh.TriangleCount > 900, $"the creature fits the triangle budget, eyes included ({b.mesh.TriangleCount} of 1200, {ms} ms)");
            Check(N64Spec.IsRigid(b.weights) && b.weights.All(w => w.b0 >= 0 && w.b0 < b.rig.bones.Count), "every vertex follows one bone");
            Check(b.textureSize == 64 && b.canvas.size == 64, "the texture is 64 x 64");
            Check(report.All(c => c.ok), "every Pyrite64 check passes");
            var draft = CritterPipeline.Run(m, (int)MeshQuality.Draft, 1024, default, draft: true);
            Check(draft.mesh.TriangleCount <= 1200, $"drafts keep the budget too ({draft.mesh.TriangleCount})");
            var glb = b.ToGlb("Blobby64");
            File.WriteAllBytes(Path.Combine(outDir, "pyrite64.glb"), glb);
            File.WriteAllBytes(Path.Combine(outDir, "pyrite64.png"), PngWriter.Encode(b.canvas.ToColor32(), 64, 64));
            File.WriteAllText(Path.Combine(outDir, "pyrite64.obj"), ObjWriter.Write(b.mesh, "pyrite64.mtl", "Blobby64"));
            string json = System.Text.Encoding.UTF8.GetString(glb, 20, (int)BitConverter.ToUInt32(glb, 12));
            Check(json.Contains("\"COLOR_0\"") && !json.Contains("_Outline"), "the export has vertex colours and no outline");
            var mx = System.Text.RegularExpressions.Regex.Match(json, "\"POSITION\":(\\d+)");
            Check(mx.Success, "positions are written");
            var acc = (System.Text.RegularExpressions.Regex.Matches(json, "\"max\":\\[([-0-9.eE,]+)\\]"));
            float top = acc.Count > 0 ? acc.Cast<System.Text.RegularExpressions.Match>().Select(x => x.Groups[1].Value.Split(',')).Where(v => v.Length == 3).Select(v => float.Parse(v[1], System.Globalization.CultureInfo.InvariantCulture)).Max() : 0;
            Check(top > 80f && top < 120f, $"the creature is about 100 units tall in the export (top at {top:0.#})");
            var cols = N64Spec.VertexColors(b.mesh, b.canvas.ToColor32(), 64);
            Check(cols.Select(c => c.r / 16 * 256 + c.g / 16 * 16 + c.b / 16).Distinct().Count() > 4, "vertex colours carry the paint");

            m.n64.enabled = false;
            var normal = CritterPipeline.Run(m, (int)MeshQuality.Normal, 1024, default);
            Check(normal.mesh.TriangleCount > b.mesh.TriangleCount * 10 && !N64Spec.IsRigid(normal.weights), "turning the mode off brings the detail back");
        }

        Console.WriteLine("Mouths: styles, bones, poses");
        {
            foreach (MouthStyle st in Enum.GetValues(typeof(MouthStyle)))
            {
                var mo = new MouthNode { id = 1, style = st }; MouthMesher.ApplyStyleDefaults(mo);
                var mesh = MouthMesher.Build(mo);
                bool roles = mesh.eyeRole.Contains(MouthMesher.Lip) && mesh.eyeRole.Contains(MouthMesher.Inside);
                Check(mesh.VertexCount > 100 && roles && IconRaster.Mouth(st, Color.black, 32).Any(c => c.a > 0), $"{st.ToString().ToLowerInvariant()} mouth");
            }
            var m = new CritterModel();
            var head = ShapeLibrary.NewShape(m, ShapeType.Sphere, "Head"); head.position = new Vector3(0, 1, 0); head.scale = Vector3.one * 0.8f; m.shapes.Add(head);
            var hit = new MeshHit { point = new Vector3(0, 0.95f, 0.4f), normal = Vector3.forward, partId = head.id };
            var mouth = CritterOps.PlaceMouth(m, MouthStyle.Toothy, hit, Vector3.zero);
            Check(new[] { mouth.upperBoneId, mouth.lowerBoneId, mouth.cornerLBoneId, mouth.cornerRBoneId }.All(id => m.FindBone(id) != null), "a placed mouth gets its four bones");
            mouth.position += new Vector3(0, 0.05f, 0);
            CritterOps.SyncAllMouths(m);
            Check(Math.Abs(m.FindBone(mouth.upperBoneId).position.y - MouthMesher.BonePositions(mouth)[0].y) < 1e-5f && m.bones.Count == 5, "moving the mouth moves its bones (no duplicates)");
            bool round = true;
            foreach (var (pname, shape) in MouthMesher.Presets)
            {
                var off = MouthMesher.PoseFor(mouth, shape);
                var back = MouthMesher.ShapeOf(mouth, off[0], off[1], off[2], off[3]);
                round &= Math.Abs(back.open - shape.open) < 1e-3f && Math.Abs(back.wide - shape.wide) < 1e-3f && Math.Abs(back.smile - shape.smile) < 1e-3f && Math.Abs(back.round - shape.round) < 1e-3f;
            }
            Check(round, "every speech preset survives a trip through bone poses");
            var b = BuildAll(m, 48, 128);
            int lowerIdx = b.rig.boneIdToIndex[mouth.lowerBoneId];
            bool bodyClean = true, mouthUses = false;
            for (int v = 0; v < b.mesh.VertexCount; v++)
            {
                var w = b.weights[v];
                bool usesLower = (w.b0 == lowerIdx && w.w0 > 0) || (w.b1 == lowerIdx && w.w1 > 0) || (w.b2 == lowerIdx && w.w2 > 0) || (w.b3 == lowerIdx && w.w3 > 0);
                if (CritterModel.IsMouthPart(b.mesh.partIds[v])) mouthUses |= usesLower; else bodyClean &= !usesLower;
            }
            Check(mouthUses && bodyClean, "mouth bones move the mouth and never the body around it");
            var pose = new Dictionary<int, BonePose>();
            BonePose P(int id) { if (!pose.TryGetValue(id, out var bp)) pose[id] = bp = new BonePose { boneId = id }; return bp; }
            CritterOps.SetMouthShape(mouth, MouthMesher.Presets.First(x => x.name == "scream").shape, P);
            Check(P(mouth.lowerBoneId).offset.y < -0.01f && Math.Abs(CritterOps.GetMouthShape(mouth, P).open - 1f) < 1e-3f, "a scream drops the lower lip and reads back as wide open");
            var clip = new CritterClip { name = "Talk", length = 1f };
            clip.keys.Add(new AnimKeyframe { time = 0f, poses = m.bones.Select(x => new BonePose { boneId = x.id }).ToList() });
            clip.keys.Add(new AnimKeyframe { time = 1f, poses = m.bones.Select(x => P(x.id).Clone()).ToList() });
            m.clips.Add(clip);
            var half = AnimSampler.Sample(clip, mouth.lowerBoneId, 0.5f);
            Check(half.offset.y < 0 && half.offset.y > P(mouth.lowerBoneId).offset.y, "mouth poses blend between keys");
            var png = PngWriter.Encode(b.canvas.ToColor32(), b.canvas.size, b.canvas.size);
            var glb = GltfWriter.Write(new GltfWriter.Input { name = "Mouth", model = m, mesh = b.mesh, weights = b.weights, rig = b.rig, png = png });
            File.WriteAllBytes(Path.Combine(outDir, "mouth.glb"), glb);
            File.WriteAllBytes(Path.Combine(outDir, "mouth.png"), png);
            Check(glb.Length > 1000, "a talking creature exports");
            CritterOps.DeleteMouth(m, mouth);
            Check(m.bones.Count == 1 && m.clips[0].keys.All(k => k.poses.All(p => m.FindBone(p.boneId) != null)), "deleting a mouth removes its bones and their keys");
        }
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
                    px = IconRaster.Shape(new SdfScene(m), entries[i].category == "Advanced", ink, size);
                }
                else px = IconRaster.Eye((EyeStyle)(i - entries.Count), ink, size);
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
