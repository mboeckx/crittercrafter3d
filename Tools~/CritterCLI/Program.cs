using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using CritterCrafter;
using UnityEngine;

/// <summary>
/// critter: builds a creature from a recipe (or a .critter file) with the same core as the editor tool and the app,
/// and writes what the app and game engines open, plus a preview sheet to look at.
/// </summary>
static class Program
{
    const string Usage = @"usage: CritterCLI <recipe.json | creature.critter> [options]

  --out DIR          output folder (default: next to the input)
  --draft            quick build for iterating: coarse mesh, 512 texture
  --quality Q        Draft, Normal (default: the recipe's), High or Ultra
  --preview-only     write the preview only (no .critter / .glb / .obj)
  --preview KIND     png (default: the six-view sheet, or one view with --view), gif (an animated preview
                     instead), or both
  --view YAW PITCH   one large, unlabelled view from this angle instead of the sheet
                     (yaw 0 = face, 90 = the +X side, 180 = back; pitch 90 = from above)
  --size N           pixels per view (default 400; 800 with --view)
  --unlit            show the paint colours without shading
  --gif-clip NAME    the GIF plays this animation clip (from a .critter made in the app) instead of turning
                     the creature around; seen from --view (default 35 15)
  --gif-seconds S    turntable: seconds for one full turn (default 4)
  --gif-fps N        frames per second (default 15)
  --sample           ignore the input and build the built-in sample creature (as a .critter to start from)

Writes <name>.critter (open in the app or the Unity tool), <name>.glb (rigged, for Blender / Godot / Unity /
three.js), <name>.obj + .mtl + <name>.png, and <name>_preview.png and/or <name>_preview.gif.";

    static int Main(string[] args)
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;
        string input = null, outDir = null, quality = null;
        bool draft = false, previewOnly = false, unlit = false, sample = false;
        float? yaw = null, pitch = null; int size = 0;
        string previewKind = "png", gifClip = null; float gifSeconds = 4f; int gifFps = 15;
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--out": outDir = args[++i]; break;
                case "--draft": draft = true; break;
                case "--quality": quality = args[++i]; break;
                case "--preview-only": previewOnly = true; break;
                case "--view": yaw = float.Parse(args[++i]); pitch = float.Parse(args[++i]); break;
                case "--size": size = int.Parse(args[++i]); break;
                case "--preview": previewKind = args[++i].ToLowerInvariant(); break;
                case "--gif": previewKind = "gif"; break;
                case "--gif-clip": gifClip = args[++i]; if (previewKind == "png") previewKind = "gif"; break;
                case "--gif-seconds": gifSeconds = float.Parse(args[++i]); break;
                case "--gif-fps": gifFps = int.Parse(args[++i]); break;
                case "--unlit": unlit = true; break;
                case "--sample": sample = true; break;
                case "-h": case "--help": Console.WriteLine(Usage); return 0;
                default:
                    if (args[i].StartsWith("--")) { Console.Error.WriteLine("unknown option " + args[i] + "\n\n" + Usage); return 2; }
                    input = args[i]; break;
            }
        }
        if (input == null && !sample) { Console.Error.WriteLine(Usage); return 2; }
        if (previewKind != "png" && previewKind != "gif" && previewKind != "both") { Console.Error.WriteLine("--preview is png, gif or both"); return 2; }
        gifFps = Math.Clamp(gifFps, 2, 50);

        CritterModel model; string name; var warnings = new List<string>();
        try
        {
            if (sample) { model = SampleCritters.Blobby(); name = "Sample"; }
            else
            {
                string json = File.ReadAllText(input);
                if (CritterJson.LooksLikeCritterFile(json)) { model = CritterJson.FromJson(json); name = Path.GetFileNameWithoutExtension(input); }
                else
                {
                    model = Recipe.Build(json, out var recipe); name = recipe.name; warnings.AddRange(recipe.warnings);
                    foreach (var p in recipe.placements) Console.WriteLine("placed   " + p);
                }
            }
        }
        catch (Exception e) when (e is FormatException || e is System.Text.Json.JsonException || e is InvalidOperationException || e is KeyNotFoundException)
        {
            Console.Error.WriteLine("error: " + e.Message);
            return 1;
        }
        outDir ??= sample ? "." : Path.GetDirectoryName(Path.GetFullPath(input));
        Directory.CreateDirectory(outDir);
        string slug = Slug(name);

        var q = model.quality;
        if (quality != null) q = (MeshQuality)Enum.Parse(typeof(MeshQuality), quality, true);
        if (draft) q = MeshQuality.Draft;
        int texSize = draft ? Math.Min(512, model.paint.textureSize) : model.paint.textureSize;

        var sw = Stopwatch.StartNew();
        var built = CritterPipeline.Run(model, (int)q, texSize, CancellationToken.None);
        long buildMs = sw.ElapsedMilliseconds;

        Report(model, built, q, buildMs, warnings);

        // preview
        if (previewKind != "gif")
        {
            sw.Restart();
            var views = yaw.HasValue ? new[] { new Renderer.View(null, yaw.Value, pitch.Value) } : Renderer.Sheet;
            int cell = size > 0 ? size : yaw.HasValue ? 800 : 400;
            var sheet = Renderer.RenderSheet(built.mesh, built.canvas?.pixels, built.textureSize, views, cell, 3, unlit);
            string previewPath = Path.Combine(outDir, slug + "_preview.png");
            File.WriteAllBytes(previewPath, Renderer.ToPng(sheet));
            Console.WriteLine($"preview  {previewPath}  ({sw.ElapsedMilliseconds} ms)");
        }
        if (previewKind != "png")
        {
            sw.Restart();
            string gifPath = Path.Combine(outDir, slug + "_preview.gif");
            if (!WriteGif(gifPath, model, built, gifClip, yaw, pitch, size > 0 ? size : 400, gifSeconds, gifFps, unlit, out string what)) return 1;
            Console.WriteLine($"preview  {gifPath}  ({what}, {new FileInfo(gifPath).Length / 1024} KB, {sw.ElapsedMilliseconds} ms)");
        }

        if (!previewOnly)
        {
            string critterPath = Path.Combine(outDir, slug + ".critter");
            File.WriteAllText(critterPath, CritterJson.ToJson(model));
            string glbPath = Path.Combine(outDir, slug + ".glb");
            File.WriteAllBytes(glbPath, built.ToGlb(name));
            File.WriteAllText(Path.Combine(outDir, slug + ".obj"), ObjWriter.Write(built.mesh, slug + ".mtl"));
            File.WriteAllText(Path.Combine(outDir, slug + ".mtl"), ObjWriter.WriteMtl(slug + ".png"));
            if (built.canvas != null) File.WriteAllBytes(Path.Combine(outDir, slug + ".png"), PngWriter.Encode(built.canvas.ToColor32(), built.canvas.size, built.canvas.size));
            Console.WriteLine($"critter  {critterPath}");
            Console.WriteLine($"glb      {glbPath}");
            Console.WriteLine($"obj      {Path.Combine(outDir, slug + ".obj")} (+ .mtl, .png)");
        }
        return 0;
    }

    /// <summary>
    /// An animated preview: the creature turning once around (yaw), or one pass of an animation clip seen from a
    /// fixed angle. The camera framing stays the same in every frame.
    /// </summary>
    static bool WriteGif(string path, CritterModel m, BuiltCritter b, string clipName, float? yaw, float? pitch, int size, float seconds, int fps, bool unlit, out string what)
    {
        var frames = new List<Color32[]>();
        var tex = b.canvas?.pixels;
        Renderer.Framing(b.mesh, out var center, out float radius);
        if (clipName == null)
        {
            int n = Math.Max(8, (int)Math.Round(seconds * fps));
            float startYaw = yaw ?? 0f, p = pitch ?? 15f;
            for (int i = 0; i < n; i++)
                frames.Add(Renderer.RenderFrame(b.mesh, tex, b.textureSize, new Renderer.View(null, startYaw + 360f * i / n, p), size, center, radius, unlit, true).px);
            what = $"turntable, {n} frames";
        }
        else
        {
            var clip = m.clips.FirstOrDefault(c => string.Equals(c.name, clipName, StringComparison.OrdinalIgnoreCase));
            if (clip == null)
            {
                Console.Error.WriteLine($"error: no clip named \"{clipName}\"" + (m.clips.Count > 0 ? $"; clips: {string.Join(", ", m.clips.Select(c => c.name))}" : "; this creature has no animation clips (recipes make none: animate in the app)"));
                what = null; return false;
            }
            // poses can reach outside the rest pose: leave some room
            radius *= 1.15f;
            int n = Math.Max(2, (int)Math.Round(Math.Max(0.1f, clip.length) * fps));
            var view = new Renderer.View(null, yaw ?? 35f, pitch ?? 15f);
            for (int i = 0; i < n; i++)
            {
                float t = clip.loop ? clip.length * i / n : clip.length * i / (n - 1);
                var posed = Poser.Pose(b.mesh, b.rig, b.weights, clip, t);
                frames.Add(Renderer.RenderFrame(posed, tex, b.textureSize, view, size, center, radius, unlit, true).px);
            }
            what = $"clip {clip.name}, {n} frames";
        }
        File.WriteAllBytes(path, GifWriter.Encode(frames, size, size, Math.Max(2, (int)Math.Round(100f / fps))));
        return true;
    }

    static void Report(CritterModel m, BuiltCritter b, MeshQuality q, long ms, List<string> warnings)
    {
        var mesh = b.mesh;
        var bounds = mesh.ComputeBounds();
        Console.WriteLine($"built    {mesh.TriangleCount} triangles, {mesh.VertexCount} vertices, {b.textureSize}px texture, quality {q} ({ms} ms)");
        Console.WriteLine($"size     width {bounds.size.x:0.00} (x)  height {bounds.size.y:0.00} (y)  length {bounds.size.z:0.00} (z);  " +
                          $"y {bounds.min.y:0.00}..{bounds.max.y:0.00}, z {bounds.min.z:0.00}..{bounds.max.z:0.00}");
        Console.WriteLine($"parts    {m.shapes.Count} shapes, {m.eyes.Count} eyes, {m.mouths?.Count ?? 0} mouths, {m.bones.Count} bones, {m.paint.dabs.Count} paint ops");

        // pieces of the body that don't touch: usually a part placed too far from the rest
        var pieces = Pieces(mesh);
        if (pieces.Count > 1)
        {
            Console.WriteLine($"pieces   the body is in {pieces.Count} separate pieces (biggest first):");
            foreach (var p in pieces.Take(8))
            {
                var names = p.parts.OrderByDescending(kv => kv.Value).Select(kv => m.FindShape(kv.Key)?.name ?? "?").Take(6);
                Console.WriteLine($"           {p.tris,6} tris  {string.Join(", ", names)}");
            }
            warnings.Add("some parts float free of the body (see pieces above); move them closer or raise blendRadius, unless that is intended");
        }

        // shapes that produced no surface at all (fully hidden inside others, cut away, or too thin)
        var seen = new HashSet<int>(mesh.partIds);
        foreach (var s in m.shapes)
            if (s.visible && s.IsAdditive && !seen.Contains(s.id))
                warnings.Add($"part \"{s.name}\" is not visible on the surface (inside another part, cut away, or too thin)");

        foreach (var w in warnings) Console.WriteLine("warning  " + w);
    }

    sealed class Piece { public int tris; public Dictionary<int, int> parts = new Dictionary<int, int>(); }

    /// <summary>Connected pieces of the body mesh (eyes and mouths left out), welding vertices that share a position.</summary>
    static List<Piece> Pieces(MeshData mesh)
    {
        int n = mesh.VertexCount;
        var parent = new int[n];
        for (int i = 0; i < n; i++) parent[i] = i;
        int Find(int x) { while (parent[x] != x) x = parent[x] = parent[parent[x]]; return x; }
        void Union(int a, int c) { a = Find(a); c = Find(c); if (a != c) parent[a] = c; }
        var byPos = new Dictionary<(int, int, int), int>();
        for (int i = 0; i < n; i++)
        {
            var v = mesh.vertices[i];
            var key = ((int)Math.Round(v.x * 1e4), (int)Math.Round(v.y * 1e4), (int)Math.Round(v.z * 1e4));
            if (byPos.TryGetValue(key, out int j)) Union(i, j); else byPos[key] = i;
        }
        var t = mesh.triangles;
        for (int i = 0; i < t.Count; i += 3) { Union(t[i], t[i + 1]); Union(t[i], t[i + 2]); }
        var pieces = new Dictionary<int, Piece>();
        for (int i = 0; i < t.Count; i += 3)
        {
            int part = mesh.partIds[t[i]];
            if (part >= CritterModel.EyePartOffset) continue;
            int r = Find(t[i]);
            if (!pieces.TryGetValue(r, out var p)) pieces[r] = p = new Piece();
            p.tris++;
            p.parts[part] = p.parts.TryGetValue(part, out int c) ? c + 1 : 1;
        }
        // tiny specks from the mesher are not worth reporting
        int total = pieces.Values.Sum(p => p.tris);
        return pieces.Values.Where(p => p.tris > Math.Max(8, total / 2000)).OrderByDescending(p => p.tris).ToList();
    }

    static string Slug(string s)
    {
        var sb = new StringBuilder();
        foreach (char c in s.Trim()) sb.Append(char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '_');
        return sb.Length > 0 ? sb.ToString() : "critter";
    }
}
