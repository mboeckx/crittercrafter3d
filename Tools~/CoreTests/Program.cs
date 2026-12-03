using System;
using System.Collections.Generic;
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
