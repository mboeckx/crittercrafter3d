using System;
using System.Collections.Generic;
using UnityEngine;

namespace CritterCrafter
{
    /// <summary>
    /// The .critter file: a creature as plain JSON, so it can be saved by the standalone app, opened in the
    /// Unity tool and kept under version control. Part sets (.critterparts) hold reusable parts the same way.
    /// </summary>
    public static class CritterFile
    {
        public const string Extension = ".critter";
        public const string PartsExtension = ".critterparts";
        const string Format = "critter-crafter";

        [Serializable]
        class Envelope
        {
            public string format = Format;
            public int version = 1;
            public CritterModel model;
        }

        [Serializable]
        public class PartSet
        {
            public string format = Format + "-parts";
            public int version = 1;
            public string name = "Parts";
            public List<ShapeNode> shapes = new List<ShapeNode>();
            public List<EyeNode> eyes = new List<EyeNode>();
            public List<MeshVolume> volumes = new List<MeshVolume>();
        }

        public static string ToJson(CritterModel model) => JsonUtility.ToJson(new Envelope { model = model }, true);

        /// <summary>Reads a .critter file. Throws <see cref="FormatException"/> for anything else.</summary>
        public static CritterModel FromJson(string json)
        {
            Envelope env;
            try { env = JsonUtility.FromJson<Envelope>(json); }
            catch (Exception e) { throw new FormatException("Not a Critter Crafter file: " + e.Message); }
            if (env == null || env.format != Format || env.model == null) throw new FormatException("Not a Critter Crafter file.");
            if (env.version > 1) throw new FormatException("This file was made by a newer version of Critter Crafter.");
            var m = env.model;
            if (m.style == null) m.style = new StyleSettings();
            if (m.blink == null) m.blink = new BlinkSettings();
            if (m.paint == null) m.paint = new PaintSettings();
            m.EnsureRootBone();
            return m;
        }

        public static string PartsToJson(PartSet set) => JsonUtility.ToJson(set, true);

        public static PartSet PartsFromJson(string json)
        {
            PartSet set;
            try { set = JsonUtility.FromJson<PartSet>(json); }
            catch (Exception e) { throw new FormatException("Not a Critter Crafter part set: " + e.Message); }
            if (set == null || set.format != Format + "-parts") throw new FormatException("Not a Critter Crafter part set.");
            return set;
        }
    }
}
