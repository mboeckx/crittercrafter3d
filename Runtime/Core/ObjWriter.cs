using System.Globalization;
using System.Text;

namespace CritterCrafter
{
    /// <summary>Writes a static Wavefront OBJ (+ MTL referencing the baked texture). OBJ is right-handed, so X is mirrored.</summary>
    public static class ObjWriter
    {
        public static string Write(MeshData m, string mtlFileName = null, string materialName = "Critter")
        {
            var ci = CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            sb.AppendLine("# Exported by Critter Crafter");
            if (mtlFileName != null) sb.AppendLine("mtllib " + mtlFileName);
            foreach (var v in m.vertices) sb.Append("v ").Append((-v.x).ToString("R", ci)).Append(' ').Append(v.y.ToString("R", ci)).Append(' ').Append(v.z.ToString("R", ci)).Append('\n');
            foreach (var n in m.normals) sb.Append("vn ").Append((-n.x).ToString("R", ci)).Append(' ').Append(n.y.ToString("R", ci)).Append(' ').Append(n.z.ToString("R", ci)).Append('\n');
            bool hasUv = m.uvs != null && m.uvs.Length == m.vertices.Count;
            if (hasUv) foreach (var uv in m.uvs) sb.Append("vt ").Append(uv.x.ToString("R", ci)).Append(' ').Append(uv.y.ToString("R", ci)).Append('\n');
            if (mtlFileName != null) sb.AppendLine("usemtl " + materialName);
            for (int i = 0; i < m.triangles.Count; i += 3)
            {
                // reverse winding because of the X mirror
                int a = m.triangles[i] + 1, b = m.triangles[i + 2] + 1, c = m.triangles[i + 1] + 1;
                if (hasUv) sb.Append($"f {a}/{a}/{a} {b}/{b}/{b} {c}/{c}/{c}\n");
                else sb.Append($"f {a}//{a} {b}//{b} {c}//{c}\n");
            }
            return sb.ToString();
        }

        public static string WriteMtl(string textureFileName, string materialName = "Critter")
        {
            return $"newmtl {materialName}\nKa 1 1 1\nKd 1 1 1\nKs 0 0 0\nd 1\nillum 1\nmap_Kd {textureFileName}\n";
        }
    }
}
