using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace CritterCrafter
{
    /// <summary>Reads the geometry of a Wavefront .obj file (positions and faces only) for mesh import.</summary>
    public static class ObjReader
    {
        /// <summary>Appends the file's triangles (polygons are fanned) and returns how many triangles were read.</summary>
        public static int Read(string text, List<Vector3> verts, List<int> tris)
        {
            int baseIndex = verts.Count, added = 0;
            var face = new List<int>();
            foreach (var raw in text.Split('\n'))
            {
                var line = raw.Trim();
                if (line.Length < 2) continue;
                var p = line.Split((char[])null, System.StringSplitOptions.RemoveEmptyEntries);
                if (p[0] == "v" && p.Length >= 4)
                {
                    verts.Add(new Vector3(F(p[1]), F(p[2]), F(p[3])));
                }
                else if (p[0] == "f" && p.Length >= 4)
                {
                    face.Clear();
                    for (int i = 1; i < p.Length; i++)
                    {
                        var s = p[i];
                        int slash = s.IndexOf('/');
                        if (slash >= 0) s = s.Substring(0, slash);
                        if (!int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int idx)) { face.Clear(); break; }
                        // 1-based; negative counts back from the latest vertex
                        idx = idx > 0 ? baseIndex + idx - 1 : verts.Count + idx;
                        if (idx < 0 || idx >= verts.Count) { face.Clear(); break; }
                        face.Add(idx);
                    }
                    for (int i = 2; i < face.Count; i++) { tris.Add(face[0]); tris.Add(face[i - 1]); tris.Add(face[i]); added++; }
                }
            }
            return added;
        }

        static float F(string s) => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : 0f;
    }
}
