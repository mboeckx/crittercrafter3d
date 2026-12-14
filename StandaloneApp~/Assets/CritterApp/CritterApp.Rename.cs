using System.Collections.Generic;
using UnityEngine;

namespace CritterCrafter.App
{
    /// <summary>
    /// Renaming parts (from the parts list: the pencil on a touch screen, a double click with a mouse), with
    /// the option to rename a mirrored partner at the same time. And the glow on the part whose tag is being
    /// picked in the skeleton step.
    /// </summary>
    public partial class CritterApp
    {
        enum RenameKind { Shape, Eye, Mouth }
        RenameKind _renameKind;
        int _renameId;
        string _renameText = "", _renamePartnerText = "";
        bool _renameBoth = true, _renamePartnerAuto = true;

        const string RenameKey = "rename-name", RenamePartnerKey = "rename-partner";

        void OpenRename(RenameKind kind, int id)
        {
            _renameKind = kind; _renameId = id;
            _renameText = RenameTargetName() ?? "";
            _renamePartnerAuto = true;
            _renamePartnerText = RenamePartnerName() ?? "";
            _dialog = DialogKind.Rename;
            GUIUtility.keyboardControl = 0;
            if (Ui.Touch) Ui.OpenKeyboard(RenameKey, _renameText, "name");
        }

        string RenameTargetName()
        {
            switch (_renameKind)
            {
                case RenameKind.Shape: return M.FindShape(_renameId)?.name;
                case RenameKind.Eye: return M.FindEye(_renameId)?.name;
                default: return M.FindMouth(_renameId)?.name;
            }
        }

        /// <summary>The current name of the mirrored partner, or null when there is none.</summary>
        string RenamePartnerName()
        {
            switch (_renameKind)
            {
                case RenameKind.Shape:
                {
                    var s = M.FindShape(_renameId);
                    return s != null && s.mirrorPartnerId >= 0 ? M.FindShape(s.mirrorPartnerId)?.name : null;
                }
                case RenameKind.Eye:
                {
                    var e = M.FindEye(_renameId);
                    return e != null && e.mirrorPartnerId >= 0 ? M.FindEye(e.mirrorPartnerId)?.name : null;
                }
                default: return null;
            }
        }

        void DrawRenameDialog()
        {
            var e = Event.current;
            if (RenameTargetName() == null) { CloseDialog(); return; }   // the part went (undo)
            GUILayout.Label("rename", Ui.Title);
            _renameText = Ui.Text("name", _renameText, RenameKey);

            string partnerOld = RenamePartnerName();
            if (partnerOld != null)
            {
                GUILayout.Space(4);
                _renameBoth = Ui.Toggle($"also rename the mirrored part ({partnerOld})", _renameBoth);
                if (_renameBoth)
                {
                    if (_renamePartnerAuto) _renamePartnerText = CritterOps.MirroredName(_renameText, partnerOld);
                    string typed = Ui.Text("mirrored", _renamePartnerText, RenamePartnerKey);
                    if (typed != _renamePartnerText) { _renamePartnerText = typed; _renamePartnerAuto = false; }
                }
            }
            GUILayout.FlexibleSpace();
            GUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            if (Ui.Btn("cancel")) { Ui.CloseKeyboard(); CloseDialog(); return; }
            bool go = Ui.PrimaryBtn("rename") || e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter);
            GUILayout.EndHorizontal();
            if (go) { Ui.CloseKeyboard(); ApplyRename(partnerOld != null && _renameBoth); CloseDialog(); }
        }

        void ApplyRename(bool partnerToo)
        {
            string name = _renameText.Trim(), partner = _renamePartnerText.Trim();
            if (name.Length == 0) return;
            Record("rename");
            switch (_renameKind)
            {
                case RenameKind.Shape:
                {
                    var s = M.FindShape(_renameId);
                    if (s == null) return;
                    s.name = name;
                    var p = s.mirrorPartnerId >= 0 ? M.FindShape(s.mirrorPartnerId) : null;
                    if (partnerToo && p != null && partner.Length > 0) p.name = partner;
                    break;
                }
                case RenameKind.Eye:
                {
                    var eye = M.FindEye(_renameId);
                    if (eye == null) return;
                    eye.name = name;
                    var p = eye.mirrorPartnerId >= 0 ? M.FindEye(eye.mirrorPartnerId) : null;
                    if (partnerToo && p != null && partner.Length > 0) p.name = partner;
                    break;
                }
                default:
                {
                    var mo = M.FindMouth(_renameId);
                    if (mo != null) mo.name = name;
                    break;
                }
            }
        }

        // ------------------------------------------------------------------ glow on the part being tagged

        Material _glowMat;
        Mesh _glowMesh;
        CritterBuild _glowBuild;
        int _glowPart = int.MinValue;

        /// <summary>The part to light up on the model: the one whose tag is being picked in the skeleton step.</summary>
        int GlowPart => _step == Step.Skeleton && _showTags && _tagPicking >= 0 && !_posed && M.FindShape(_tagPicking) != null ? _tagPicking : -1;

        /// <summary>Called every frame: draws a pulsing highlight over the part's surface.</summary>
        void GlowTick()
        {
            int part = GlowPart;
            var build = _preview.Current;
            if (part < 0 || build?.mesh == null || _preview.Root == null || _vp.Cam == null) return;
            if (_glowMat == null && !CreateGlowMaterial()) return;
            if (build != _glowBuild || part != _glowPart)
            {
                _glowBuild = build; _glowPart = part;
                if (_glowMesh != null) Destroy(_glowMesh);
                _glowMesh = PartMesh(build.mesh, part);
            }
            if (_glowMesh == null) return;
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 5f);
            var c = Ui.Clay; c.a = Mathf.Lerp(0.3f, 0.65f, pulse);
            _glowMat.color = c;
            Graphics.DrawMesh(_glowMesh, _preview.Root.transform.localToWorldMatrix, _glowMat, 0, _vp.Cam);
        }

        bool CreateGlowMaterial()
        {
            // the app's own highlight shader (rim glow, and a faint fill where the part is hidden),
            // or Unity's plain coloured one when that is missing
            var shader = Resources.Load<Shader>("CritterGlow");
            if (shader == null || !shader.isSupported) shader = Shader.Find("Hidden/Internal-Colored");
            if (shader == null) return false;
            _glowMat = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            // for the fallback: blended, drawn over the surface it lies on, both sides
            _glowMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            _glowMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            _glowMat.SetInt("_ZWrite", 0);
            _glowMat.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Back);
            _glowMat.SetFloat("_ZBias", -2f);
            return true;
        }

        /// <summary>The triangles of the mesh that belong to one part (two corners or more), as a mesh of their own.</summary>
        static Mesh PartMesh(MeshData m, int part)
        {
            var map = new Dictionary<int, int>();
            var verts = new List<Vector3>(); var norms = new List<Vector3>(); var tris = new List<int>();
            for (int t = 0; t + 2 < m.triangles.Count; t += 3)
            {
                int a = m.triangles[t], b = m.triangles[t + 1], c = m.triangles[t + 2];
                int n = (m.partIds[a] == part ? 1 : 0) + (m.partIds[b] == part ? 1 : 0) + (m.partIds[c] == part ? 1 : 0);
                if (n < 2) continue;
                foreach (int v in new[] { a, b, c })
                {
                    if (!map.TryGetValue(v, out int i))
                    {
                        i = verts.Count; map[v] = i;
                        verts.Add(m.vertices[v]);
                        norms.Add(v < m.normals.Count ? m.normals[v] : Vector3.up);
                    }
                    tris.Add(i);
                }
            }
            if (tris.Count == 0) return null;
            var mesh = new Mesh { name = "Critter Crafter Glow", hideFlags = HideFlags.HideAndDontSave };
            if (verts.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(verts); mesh.SetNormals(norms); mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
