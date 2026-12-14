using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using CritterCrafter;
using UnityEngine;

/// <summary>
/// The recipe: a short, hand-writable JSON description of a creature (parts, eyes, mouths, paint, look, rig),
/// turned into a full <see cref="CritterModel"/>. Field reference: .claude/skills/critter-model/reference.md.
/// Eyes, mouths and paint dabs can be snapped onto the surface, so their positions only need to be roughly right.
/// </summary>
sealed class Recipe
{
    public readonly List<string> warnings = new List<string>();
    /// <summary>Where snapped eyes and mouths ended up, for the build report.</summary>
    public readonly List<string> placements = new List<string>();
    public string name = "Critter";

    readonly Dictionary<string, List<ShapeNode>> _byName = new Dictionary<string, List<ShapeNode>>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, List<EyeNode>> _eyesByName = new Dictionary<string, List<EyeNode>>(StringComparer.OrdinalIgnoreCase);
    MeshData _surface;
    CritterModel _m;

    public static CritterModel Build(string json, out Recipe recipe)
    {
        recipe = new Recipe();
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        return recipe.Build(doc.RootElement);
    }

    CritterModel Build(JsonElement root)
    {
        var m = _m = new CritterModel();
        m.EnsureRootBone();
        Known(root, "root", "name", "quality", "textureSize", "hardEdgeAngle", "simplify", "parts", "sculpt", "eyes", "mouths", "paint", "style", "rig", "n64", "blink");
        name = Str(root, "name", "Critter");
        m.quality = Enum<MeshQuality>(root, "quality", MeshQuality.Normal);
        m.paint.textureSize = Int(root, "textureSize", 1024);
        m.hardEdgeAngle = Float(root, "hardEdgeAngle", 50f);
        m.simplify = Float(root, "simplify", 0f);

        // ---- parts
        var cutsToResolve = new List<(ShapeNode cut, JsonElement names)>();
        if (root.TryGetProperty("parts", out var parts))
            foreach (var p in parts.EnumerateArray()) cutsToResolve.AddRange(AddPart(p));
        foreach (var (cut, names) in cutsToResolve) ResolveCuts(cut, names);
        if (m.shapes.Count == 0) throw new FormatException("The recipe has no parts.");
        if (root.TryGetProperty("sculpt", out var sculpt)) foreach (var st in sculpt.EnumerateArray()) AddSculpt(st);

        // a quick mesh of the shapes alone, to snap eyes, mouths and paint onto
        _surface = DualContouring.Build(new SdfScene(m), (int)MeshQuality.Draft, 180f);

        if (root.TryGetProperty("eyes", out var eyes)) foreach (var e in eyes.EnumerateArray()) AddEye(e);
        if (root.TryGetProperty("mouths", out var mouths)) foreach (var mo in mouths.EnumerateArray()) AddMouth(mo);
        if (root.TryGetProperty("paint", out var paint)) foreach (var d in paint.EnumerateArray()) AddPaint(d);
        if (root.TryGetProperty("style", out var style)) ReadStyle(style);
        if (root.TryGetProperty("blink", out var blink))
        {
            Known(blink, "blink", "enabled", "minInterval", "maxInterval", "duration", "synchronized");
            m.blink.enabled = Bool(blink, "enabled", true);
            m.blink.minInterval = Float(blink, "minInterval", 2f);
            m.blink.maxInterval = Float(blink, "maxInterval", 6f);
            m.blink.duration = Float(blink, "duration", 0.15f);
            m.blink.synchronized = Bool(blink, "synchronized", true);
        }
        if (root.TryGetProperty("n64", out var n64))
        {
            Known(n64, "n64", "enabled", "triangleBudget", "textureSize", "vertexColors", "height");
            m.n64.enabled = Bool(n64, "enabled", true);
            m.n64.triangleBudget = Int(n64, "triangleBudget", 1200);
            m.n64.textureSize = Int(n64, "textureSize", 64);
            m.n64.vertexColors = Bool(n64, "vertexColors", true);
            m.n64.height = Float(n64, "height", 100f);
        }

        // ---- skeleton: the auto rig from part tags (guessed from names where a part has none)
        string rig = root.TryGetProperty("rig", out var rigEl) ? (rigEl.ValueKind == JsonValueKind.False ? "none" : rigEl.GetString()) : "auto";
        if (rig == "auto")
        {
            int guessed = AutoRig.GuessRoles(m);
            var res = AutoRig.Build(m);
            foreach (var n in res.notes) warnings.Add("auto rig: " + n);
            if (guessed > 0) Console.WriteLine($"  auto rig guessed {guessed} part tag(s) from names and layout");
        }
        else if (rig != "none") warnings.Add($"rig: \"{rig}\" is not \"auto\" or \"none\"; no skeleton built");
        CritterOps.SyncAllMouths(m);
        return m;
    }

    // ------------------------------------------------------------------ parts

    IEnumerable<(ShapeNode, JsonElement)> AddPart(JsonElement p)
    {
        Known(p, "part", "name", "shape", "preset", "spline", "sketch", "pos", "rot", "scale", "color", "blend", "blendRadius", "k", "cut",
            "roundness", "thickness", "taper", "angle", "count", "bend", "bendDirection", "topTaper", "simplify", "subdivisions", "role", "mirror", "visible");
        var m = _m;
        string pname = Str(p, "name", null) ?? $"Part {m.shapes.Count + 1}";
        ShapeNode s;
        if (p.TryGetProperty("preset", out var pre))
        {
            var entry = ShapeLibrary.Entries.FirstOrDefault(e => string.Equals(e.name, pre.GetString(), StringComparison.OrdinalIgnoreCase));
            if (entry == null) throw new FormatException($"part \"{pname}\": unknown preset \"{pre.GetString()}\". Presets: {string.Join(", ", ShapeLibrary.Entries.Select(e => e.name))}");
            s = entry.create(m);
        }
        else if (p.TryGetProperty("spline", out var spl))
        {
            s = ShapeLibrary.NewShape(m, ShapeType.Spline, pname);
            s.scale = Vector3.one;
            foreach (var pt in spl.EnumerateArray())
            {
                var a = pt.EnumerateArray().Select(x => x.GetSingle()).ToArray();
                if (a.Length != 4) throw new FormatException($"part \"{pname}\": spline points are [x, y, z, radius]");
                s.splinePoints.Add(new SplinePoint(new Vector3(a[0], a[1], a[2]), a[3]));
            }
            if (s.splinePoints.Count < 2) throw new FormatException($"part \"{pname}\": a spline needs at least 2 points");
        }
        else if (p.TryGetProperty("sketch", out var sk))
        {
            s = ShapeLibrary.NewShape(m, ShapeType.Sketch, pname);
            s.roundness = 0.03f;
            foreach (var pt in sk.EnumerateArray())
            {
                var a = pt.EnumerateArray().Select(x => x.GetSingle()).ToArray();
                s.outline.Add(new Vector2(a[0], a[1]));
            }
            if (s.outline.Count < 3) throw new FormatException($"part \"{pname}\": a sketch outline needs at least 3 [x, z] points");
        }
        else
        {
            string st = Str(p, "shape", "Sphere");
            var type = ShapeAlias(st);
            var entry = ShapeLibrary.Entries.FirstOrDefault(e => e.category == "Basic" && e.create(new CritterModel()).type == type);
            s = entry != null ? entry.create(m) : ShapeLibrary.NewShape(m, type, pname);
        }
        s.name = pname;
        s.position = Vec(p, "pos", s.position);
        s.rotation = Vec(p, "rot", s.rotation);
        if (p.TryGetProperty("scale", out var sc))
            s.scale = sc.ValueKind == JsonValueKind.Number ? Vector3.one * sc.GetSingle() : Vec(p, "scale", s.scale);
        s.color = Col(p, "color", s.color);
        if (p.TryGetProperty("blend", out var bl)) s.blend = BlendAlias(bl.GetString(), pname);
        s.blendRadius = Float(p, "blendRadius", Float(p, "k", s.blend == BlendMode.SmoothUnion ? 0.08f : s.blend == BlendMode.Subtract ? 0.02f : 0f));
        s.roundness = Float(p, "roundness", s.roundness);
        s.thickness = Float(p, "thickness", s.thickness);
        s.taper = Float(p, "taper", s.taper);
        s.angle = Float(p, "angle", s.angle);
        s.count = Int(p, "count", s.count);
        s.bend = Float(p, "bend", s.bend);
        s.bendDirection = Float(p, "bendDirection", s.bendDirection);
        if (p.TryGetProperty("topTaper", out var tt)) { var a = tt.EnumerateArray().Select(x => x.GetSingle()).ToArray(); s.topTaper = new Vector2(a[0], a.Length > 1 ? a[1] : a[0]); }
        s.simplify = Float(p, "simplify", s.simplify);
        s.splineSubdivisions = Int(p, "subdivisions", s.splineSubdivisions);
        s.role = Enum<PartRole>(p, "role", PartRole.None);
        s.visible = Bool(p, "visible", true);

        bool mirror = Bool(p, "mirror", false);
        if (mirror && Math.Abs(s.position.x) <= 0.02f)
        {
            warnings.Add($"part \"{pname}\": mirror needs the part off the middle (|x| > 0.02); not mirrored");
            mirror = false;
        }
        CritterOps.AddShape(m, s, mirror);
        Register(pname, s);
        if (mirror)
        {
            var partner = m.FindShape(s.mirrorPartnerId);
            Register(pname, partner);
            Register(partner.name, partner);
        }
        Register(s.name, s);

        if (p.TryGetProperty("cut", out var cut))
        {
            if (s.blend != BlendMode.Subtract) warnings.Add($"part \"{pname}\": \"cut\" only works with \"blend\": \"subtract\"");
            yield return (s, cut);
        }
    }

    void Register(string key, ShapeNode s)
    {
        if (!_byName.TryGetValue(key, out var l)) _byName[key] = l = new List<ShapeNode>();
        if (!l.Contains(s)) l.Add(s);
    }

    List<ShapeNode> Find(string key, string context)
    {
        if (_byName.TryGetValue(key, out var l)) return l;
        warnings.Add($"{context}: no part named \"{key}\"");
        return new List<ShapeNode>();
    }

    void ResolveCuts(ShapeNode cut, JsonElement names)
    {
        var targets = new List<ShapeNode>();
        foreach (var n in names.ValueKind == JsonValueKind.Array ? names.EnumerateArray().Select(x => x.GetString()) : new[] { names.GetString() })
            targets.AddRange(Find(n, $"part \"{cut.name}\" cut"));
        var partner = _m.FindShape(cut.mirrorPartnerId);
        foreach (var t in targets.Distinct())
        {
            // a mirrored cutter cuts the mirrored part on its own side
            var tp = _m.FindShape(t.mirrorPartnerId);
            bool sameSide = tp == null || Math.Sign(t.position.x) == Math.Sign(cut.position.x) || Math.Abs(t.position.x) < 0.02f;
            if (sameSide && !cut.cutTargets.Contains(t.id)) cut.cutTargets.Add(t.id);
            if (partner != null)
            {
                var forPartner = tp != null && sameSide ? tp : t;
                if (tp == null || sameSide) if (!partner.cutTargets.Contains(forPartner.id)) partner.cutTargets.Add(forPartner.id);
            }
        }
    }

    void AddSculpt(JsonElement e)
    {
        Known(e, "sculpt", "mode", "at", "radius", "offset", "strength", "mirror");
        var mode = Enum<SculptMode>(e, "mode", SculptMode.Inflate);
        var st = new SculptStroke
        {
            mode = mode, center = Vec(e, "at", Vector3.zero), radius = Float(e, "radius", 0.1f),
            offset = Vec(e, "offset", Vector3.zero), strength = Float(e, "strength", 0.03f),
        };
        if (mode == SculptMode.Grab && st.offset == Vector3.zero) warnings.Add("sculpt: a grab stroke needs an \"offset\"");
        _m.sculpt.Add(st);
        if (Bool(e, "mirror", false) && Math.Abs(st.center.x) > 0.01f)
        {
            var c = st.Clone(); c.center = CritterOps.MirrorX(st.center); c.offset = CritterOps.MirrorX(st.offset);
            _m.sculpt.Add(c);
        }
    }

    // ------------------------------------------------------------------ eyes and mouths

    /// <summary>Finds the surface along the facing direction: from outside the creature back towards pos.</summary>
    bool Snap(Vector3 pos, Vector3 facing, out MeshHit hit)
    {
        facing = CritterMath.Normalize(facing);
        var b = _surface.ComputeBounds();
        float far = b.size.magnitude + 1f;
        // first try from outside, straight back along the facing direction through the point
        if (MeshRaycaster.Raycast(_surface, new Ray(pos + facing * far, -facing), out hit))
        {
            // take the hit nearest the requested point (the ray can hit a nose or a limb first)
            var first = hit;
            if (Vector3.Distance(first.point, pos) > 0.25f && MeshRaycaster.Raycast(_surface, new Ray(pos, facing), out var fromInside) && Vector3.Distance(fromInside.point, pos) < Vector3.Distance(first.point, pos))
                hit = fromInside;
            return true;
        }
        return MeshRaycaster.Raycast(_surface, new Ray(pos, facing), out hit);
    }

    void AddEye(JsonElement e)
    {
        Known(e, "eye", "name", "pos", "facing", "rot", "snap", "sink", "size", "style", "sclera", "iris", "pupil", "irisSize", "pupilSize",
            "lid", "lidColor", "lidOpen", "lidTilt", "mirror", "visible");
        var m = _m;
        var style = Enum<EyeStyle>(e, "style", EyeStyle.Round);
        var eye = new EyeNode { id = m.NewId(), name = Str(e, "name", "Eye"), style = style, size = Float(e, "size", 0.12f) };
        if (style == EyeStyle.Bug) { eye.irisColor = new Color(0.4f, 0.1f, 0.1f); eye.pupilColor = new Color(0.05f, 0.02f, 0.02f); eye.hasLid = false; }
        if (style == EyeStyle.Cartoon) eye.hasLid = false;
        if (style == EyeStyle.Goat || style == EyeStyle.Slit) eye.irisColor = new Color(0.85f, 0.65f, 0.1f);
        CritterOps.ApplyEyeStyleDefaults(eye);
        var pos = Vec(e, "pos", new Vector3(0.1f, 0.5f, 0.3f));
        var facing = Vec(e, "facing", new Vector3(0, 0, 1));
        eye.position = pos;
        eye.rotation = CritterMath.ToEuler(CritterMath.LookRotation(CritterMath.Normalize(facing), Vector3.up));
        if (Bool(e, "snap", true))
        {
            if (Snap(pos, facing, out var hit))
            {
                float sink = Float(e, "sink", 0.2f);
                eye.position = hit.point - hit.normal * eye.size * sink;
                if (!e.TryGetProperty("rot", out _)) eye.rotation = CritterMath.ToEuler(CritterMath.LookRotation(hit.normal, Vector3.up));
                var parent = m.FindShape(hit.partId);
                if (parent != null) eye.lidColor = parent.color;
                placements.Add($"eye {eye.name} on {parent?.name ?? "?"} at {F(eye.position)} facing {F(hit.normal)}");
            }
            else warnings.Add($"eye \"{eye.name}\": found no surface to snap to; placed at pos");
        }
        eye.rotation = Vec(e, "rot", eye.rotation);
        eye.scleraColor = Col(e, "sclera", eye.scleraColor);
        eye.irisColor = Col(e, "iris", eye.irisColor);
        eye.pupilColor = Col(e, "pupil", eye.pupilColor);
        eye.irisSize = Float(e, "irisSize", eye.irisSize);
        eye.pupilSize = Float(e, "pupilSize", eye.pupilSize);
        eye.hasLid = Bool(e, "lid", eye.hasLid);
        eye.lidColor = Col(e, "lidColor", eye.lidColor);
        eye.lidOpenAngle = Float(e, "lidOpen", eye.lidOpenAngle);
        eye.lidTilt = Float(e, "lidTilt", eye.lidTilt);
        eye.visible = Bool(e, "visible", true);
        bool mirror = Bool(e, "mirror", false);
        if (mirror && Math.Abs(eye.position.x) <= 0.01f) { warnings.Add($"eye \"{eye.name}\": mirror needs the eye off the middle; not mirrored"); mirror = false; }
        int before = m.eyes.Count;
        CritterOps.AddEye(m, eye, mirror);
        for (int i = before; i < m.eyes.Count; i++)
        {
            if (!_eyesByName.TryGetValue(m.eyes[i].name, out var l)) _eyesByName[m.eyes[i].name] = l = new List<EyeNode>();
            l.Add(m.eyes[i]);
        }
    }

    void AddMouth(JsonElement e)
    {
        Known(e, "mouth", "pos", "facing", "rot", "snap", "sink", "style", "size", "open", "wide", "smile", "round", "lipThickness", "teeth", "tongue",
            "lipColor", "insideColor", "teethColor", "tongueColor");
        var m = _m;
        var style = Enum<MouthStyle>(e, "style", MouthStyle.Smile);
        var pos = Vec(e, "pos", new Vector3(0, 0.5f, 0.4f));
        var facing = Vec(e, "facing", new Vector3(0, 0, 1));
        MeshHit? hit = null;
        if (Bool(e, "snap", true))
        {
            if (Snap(pos, facing, out var h)) hit = h;
            else warnings.Add("mouth: found no surface to snap to; placed at pos");
        }
        var mo = CritterOps.PlaceMouth(m, style, hit, pos);
        if (!hit.HasValue) mo.rotation = CritterMath.ToEuler(CritterMath.LookRotation(CritterMath.Normalize(facing), Vector3.up));
        mo.rotation = Vec(e, "rot", mo.rotation);
        mo.size = Float(e, "size", mo.size);
        // sink > 0 pushes the mouth into the surface (a wide mouth on a round face can stand out at its corners)
        if (hit.HasValue)
        {
            mo.position = hit.Value.point - hit.Value.normal * mo.size * Float(e, "sink", 0f);
            var n = hit.Value.normal;
            placements.Add($"mouth {mo.name} on {m.FindShape(hit.Value.partId)?.name ?? "?"} at {F(mo.position)} facing {F(n)}" +
                           (n.y < -0.85f ? "  <- faces straight down (under an overhang?)" : n.y > 0.85f ? "  <- faces straight up" : ""));
        }
        mo.open = Float(e, "open", mo.open);
        mo.wide = Float(e, "wide", mo.wide);
        mo.smile = Float(e, "smile", mo.smile);
        mo.round = Float(e, "round", mo.round);
        mo.lipThickness = Float(e, "lipThickness", mo.lipThickness);
        mo.teeth = Bool(e, "teeth", mo.teeth);
        mo.tongue = Bool(e, "tongue", mo.tongue);
        mo.lipColor = Col(e, "lipColor", mo.lipColor);
        mo.insideColor = Col(e, "insideColor", mo.insideColor);
        mo.teethColor = Col(e, "teethColor", mo.teethColor);
        mo.tongueColor = Col(e, "tongueColor", mo.tongueColor);
    }

    // ------------------------------------------------------------------ paint and look

    void AddPaint(JsonElement d)
    {
        Known(d, "paint", "fill", "dab", "gradient", "on", "only", "at", "to", "facing", "snap", "radius", "hardness", "opacity", "color", "color2", "form", "brush", "seed", "mirror");
        var m = _m;
        var color = Col(d, "color", Color.white);
        color.a = Float(d, "opacity", 1f);
        if (d.TryGetProperty("fill", out var fill))
        {
            foreach (var s in Find(fill.GetString(), "paint fill")) m.paint.dabs.Add(PaintDab.Fill(s.id, color));
            return;
        }
        if (d.TryGetProperty("gradient", out var grad))
        {
            var form = Enum<GradientForm>(d, "form", GradientForm.Linear);
            var c2 = Col(d, "color2", Color.white); c2.a = color.a;
            var from = Vec(d, "at", Vector3.zero); var to = Vec(d, "to", Vector3.up);
            foreach (var s in Find(grad.GetString(), "paint gradient"))
            {
                var xf = new Xform(s.position, s.rotation, Vector3.one);
                bool mirrored = s.mirrorPartnerId >= 0 && Math.Sign(s.position.x) != Math.Sign(from.x) && Math.Abs(from.x) > 0.02f;
                var a = mirrored ? CritterOps.MirrorX(from) : from; var b = mirrored ? CritterOps.MirrorX(to) : to;
                m.paint.dabs.Add(PaintDab.Gradient(s.id, s.id, xf.InverseTransformPoint(a), xf.InverseTransformPoint(b), color, c2, form));
            }
            return;
        }
        // a brush dab at a point (snapped onto the surface), mirrored to the other side if asked
        var at0 = Vec(d, "at", Vector3.zero);
        var facing0 = Vec(d, "facing", Vector3.zero);
        AddDab(d, color, at0, facing0);
        if (Bool(d, "mirror", false) && Math.Abs(at0.x) > 0.01f) AddDab(d, color, CritterOps.MirrorX(at0), CritterOps.MirrorX(facing0));
    }

    void AddDab(JsonElement d, Color color, Vector3 at, Vector3 facing)
    {
        var m = _m;
        string on = Str(d, "on", null) ?? Str(d, "dab", null);
        if (Bool(d, "snap", true))
        {
            if (facing == Vector3.zero)
            {
                // default: outwards from the anchor part's centre
                var anchorGuess = on != null ? Find(on, "paint dab").FirstOrDefault(s => Math.Sign(s.position.x) == Math.Sign(at.x) || Math.Abs(at.x) < 0.02f) : null;
                facing = anchorGuess != null ? at - anchorGuess.position : at - _surface.ComputeBounds().center;
                if (facing.sqrMagnitude < 1e-8f) facing = Vector3.forward;
            }
            if (Snap(at, facing, out var hit)) at = hit.point;
            else warnings.Add($"paint dab at {at}: found no surface to snap to");
        }
        ShapeNode anchor = null;
        if (on != null)
        {
            var cands = Find(on, "paint dab");
            anchor = cands.OrderBy(s => (s.position - at).sqrMagnitude).FirstOrDefault();
        }
        if (anchor == null && MeshRaycaster.Raycast(_surface, new Ray(at + Vector3.forward * 0.001f, Vector3.back), out var any)) anchor = m.FindShape(any.partId);
        if (anchor == null) anchor = m.shapes.OrderBy(s => (s.position - at).sqrMagnitude).First();
        var axf = new Xform(anchor.position, anchor.rotation, Vector3.one);
        bool only = Bool(d, "only", on != null);
        var dab = new PaintDab
        {
            anchorPartId = anchor.id, filterPartId = only ? anchor.id : -1, localPos = axf.InverseTransformPoint(at),
            radius = Float(d, "radius", 0.06f), hardness = Float(d, "hardness", 0.7f), color = color,
            shape = Enum<BrushShape>(d, "brush", BrushShape.Round), seed = Int(d, "seed", 0),
        };
        m.paint.dabs.Add(dab);
    }

    void ReadStyle(JsonElement st)
    {
        Known(st, "style", "preset", "watercolor", "wash", "edgeDarkening", "bleed", "granulation", "unevenness", "paintedShading", "paperColor", "seed",
            "inkLines", "inkColorEdges", "inkPartEdges", "inkCreases", "inkWidth", "inkWobble", "outline", "outlineWidth", "inkColor");
        var s = _m.style;
        if (Str(st, "preset", null) == "storybook") { s.watercolor = true; s.inkLines = true; s.outline = true; }
        s.watercolor = Bool(st, "watercolor", s.watercolor);
        s.wash = Float(st, "wash", s.wash); s.edgeDarkening = Float(st, "edgeDarkening", s.edgeDarkening); s.bleed = Float(st, "bleed", s.bleed);
        s.granulation = Float(st, "granulation", s.granulation); s.unevenness = Float(st, "unevenness", s.unevenness);
        s.paintedShading = Float(st, "paintedShading", s.paintedShading); s.paperColor = Col(st, "paperColor", s.paperColor); s.seed = Int(st, "seed", s.seed);
        s.inkLines = Bool(st, "inkLines", s.inkLines); s.inkColorEdges = Bool(st, "inkColorEdges", s.inkColorEdges);
        s.inkPartEdges = Bool(st, "inkPartEdges", s.inkPartEdges); s.inkCreases = Bool(st, "inkCreases", s.inkCreases);
        s.inkWidth = Float(st, "inkWidth", s.inkWidth); s.inkWobble = Float(st, "inkWobble", s.inkWobble);
        s.outline = Bool(st, "outline", s.outline); s.outlineWidth = Float(st, "outlineWidth", s.outlineWidth); s.inkColor = Col(st, "inkColor", s.inkColor);
    }

    // ------------------------------------------------------------------ value helpers

    void Known(JsonElement o, string what, params string[] keys)
    {
        if (o.ValueKind != JsonValueKind.Object) throw new FormatException($"{what}: expected an object");
        foreach (var p in o.EnumerateObject())
            if (!keys.Contains(p.Name) && !p.Name.StartsWith("_") && !p.Name.StartsWith("//"))
                warnings.Add($"{what} \"{Str(o, "name", "")}\": unknown field \"{p.Name}\" (ignored)");
    }

    static string F(Vector3 v) => $"[{v.x:0.00}, {v.y:0.00}, {v.z:0.00}]";

    static ShapeType ShapeAlias(string s)
    {
        switch (s.ToLowerInvariant().Replace(" ", "").Replace("_", ""))
        {
            case "ball": return ShapeType.Sphere;
            case "box": return ShapeType.Cube;
            case "diamond": return ShapeType.Octahedron;
            case "taperedcapsule": return ShapeType.RoundCone;
            case "fin": return ShapeType.Leaf;
            case "chainlink": return ShapeType.Link;
            case "lightningbolt": return ShapeType.Bolt;
            case "triangleprism": return ShapeType.TriPrism;
        }
        if (System.Enum.TryParse<ShapeType>(s.Replace(" ", ""), true, out var t) && t != ShapeType.ImportedMesh && t != ShapeType.Spline && t != ShapeType.Sketch) return t;
        if (t == ShapeType.Spline || t == ShapeType.Sketch) throw new FormatException($"\"shape\": \"{s}\" needs points: use \"{s.ToLowerInvariant()}\": [...] instead");
        throw new FormatException($"unknown shape \"{s}\". Shapes: {string.Join(", ", System.Enum.GetNames(typeof(ShapeType)).Where(n => n != "ImportedMesh" && n != "Spline" && n != "Sketch"))}");
    }

    static BlendMode BlendAlias(string s, string part)
    {
        switch (s.ToLowerInvariant())
        {
            case "smooth": case "clay": case "smoothunion": return BlendMode.SmoothUnion;
            case "hard": case "hardunion": return BlendMode.HardUnion;
            case "subtract": case "cut": return BlendMode.Subtract;
            case "intersect": case "keep": return BlendMode.Intersect;
        }
        throw new FormatException($"part \"{part}\": blend must be smooth, hard, subtract or intersect");
    }

    static string Str(JsonElement o, string k, string def) => o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : def;
    static float Float(JsonElement o, string k, float def) => o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetSingle() : def;
    static int Int(JsonElement o, string k, int def) => o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? (int)Math.Round(v.GetDouble()) : def;
    static bool Bool(JsonElement o, string k, bool def) => o.TryGetProperty(k, out var v) && (v.ValueKind == JsonValueKind.True || v.ValueKind == JsonValueKind.False) ? v.GetBoolean() : def;

    static T Enum<T>(JsonElement o, string k, T def) where T : struct
    {
        if (!o.TryGetProperty(k, out var v)) return def;
        if (v.ValueKind == JsonValueKind.Number) return (T)(object)v.GetInt32();
        if (System.Enum.TryParse<T>(v.GetString().Replace(" ", ""), true, out var r)) return r;
        throw new FormatException($"\"{k}\": \"{v.GetString()}\" is not one of {string.Join(", ", System.Enum.GetNames(typeof(T)))}");
    }

    static Vector3 Vec(JsonElement o, string k, Vector3 def)
    {
        if (!o.TryGetProperty(k, out var v)) return def;
        var a = v.EnumerateArray().Select(x => x.GetSingle()).ToArray();
        if (a.Length != 3) throw new FormatException($"\"{k}\" must be [x, y, z]");
        return new Vector3(a[0], a[1], a[2]);
    }

    static Color Col(JsonElement o, string k, Color def)
    {
        if (!o.TryGetProperty(k, out var v)) return def;
        if (v.ValueKind == JsonValueKind.Array)
        {
            var a = v.EnumerateArray().Select(x => x.GetSingle()).ToArray();
            bool bytes = a.Any(x => x > 1f);
            float f(int i) => bytes ? a[i] / 255f : a[i];
            return new Color(f(0), f(1), f(2), a.Length > 3 ? f(3) : 1f);
        }
        string s = v.GetString().TrimStart('#');
        if (s.Length == 6 && int.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int rgb))
            return new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, 1f);
        throw new FormatException($"\"{k}\": colours are \"#rrggbb\" or [r, g, b] (0-1 or 0-255)");
    }
}
