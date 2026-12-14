using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using CritterCrafter;

/// <summary>
/// Reads and writes .critter files without Unity. Unity's JsonUtility needs the engine, so this mirrors what
/// it does: public fields only (no properties), enums as numbers, byte arrays as number arrays, and the same
/// envelope ({"format":"critter-crafter","version":1,"model":{...}}) that CritterFile.FromJson expects.
/// </summary>
static class CritterJson
{
    const string Format = "critter-crafter";

    static readonly JsonSerializerOptions Options = MakeOptions();

    static JsonSerializerOptions MakeOptions()
    {
        var resolver = new DefaultJsonTypeInfoResolver();
        resolver.Modifiers.Add(ti =>
        {
            if (ti.Kind != JsonTypeInfoKind.Object) return;
            // JsonUtility serialises fields only: drop every property (Vector3.normalized, ShapeNode.IsAdditive, ...)
            for (int i = ti.Properties.Count - 1; i >= 0; i--)
                if (ti.Properties[i].AttributeProvider is PropertyInfo) ti.Properties.RemoveAt(i);
        });
        var o = new JsonSerializerOptions
        {
            IncludeFields = true,
            WriteIndented = true,
            TypeInfoResolver = resolver,
            NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
        };
        o.Converters.Add(new ByteArrayAsNumbers());
        return o;
    }

    public static string ToJson(CritterModel m)
    {
        var env = new JsonObject
        {
            ["format"] = Format,
            ["version"] = 1,
            ["model"] = JsonSerializer.SerializeToNode(m, Options),
        };
        return env.ToJsonString(Options);
    }

    public static CritterModel FromJson(string json)
    {
        var env = JsonNode.Parse(json) as JsonObject;
        if (env == null || (string)env["format"] != Format || env["model"] == null) throw new FormatException("Not a Critter Crafter file.");
        var m = env["model"].Deserialize<CritterModel>(Options);
        if (m.style == null) m.style = new StyleSettings();
        if (m.blink == null) m.blink = new BlinkSettings();
        if (m.paint == null) m.paint = new PaintSettings();
        if (m.n64 == null) m.n64 = new N64Settings();
        if (m.mouths == null) m.mouths = new List<MouthNode>();
        m.EnsureRootBone();
        return m;
    }

    public static bool LooksLikeCritterFile(string json)
    {
        try { return JsonNode.Parse(json) is JsonObject o && (string)o["format"] == Format; }
        catch (JsonException) { return false; }
    }

    sealed class ByteArrayAsNumbers : JsonConverter<byte[]>
    {
        public override byte[] Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o)
        {
            if (r.TokenType == JsonTokenType.String) return r.GetBytesFromBase64();
            var l = new List<byte>();
            while (r.Read() && r.TokenType != JsonTokenType.EndArray) l.Add(r.GetByte());
            return l.ToArray();
        }

        public override void Write(Utf8JsonWriter w, byte[] v, JsonSerializerOptions o)
        {
            w.WriteStartArray();
            foreach (var b in v) w.WriteNumberValue(b);
            w.WriteEndArray();
        }
    }
}
