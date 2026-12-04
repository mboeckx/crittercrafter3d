using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace CritterCrafter.EditorTools
{
    public partial class CritterCrafterWindow
    {
        [SerializeField] int _clipIndex;
        [SerializeField] float _time;
        [SerializeField] bool _autoKey;
        [SerializeField] bool _previewBlink = true;
        [SerializeField] Axis _stretchAxis = Axis.Y;
        bool _playing;
        double _lastTick;
        Dictionary<int, BonePose> _anim;   // working pose: bone id -> pose
        bool _poseDirty;
        bool _previewPosed;
        List<BonePose> _clipboard;
        readonly BlinkClock _blinkClock = new BlinkClock();

        CritterClip Clip => M.clips.Count > 0 ? M.clips[Mathf.Clamp(_clipIndex, 0, M.clips.Count - 1)] : null;

        void EnsureAnimState()
        {
            if (M.clips.Count == 0) M.clips.Add(new CritterClip { name = "Idle", length = 1f, loop = true });
            _clipIndex = Mathf.Clamp(_clipIndex, 0, M.clips.Count - 1);
            if (_anim == null) SamplePose();
        }

        void SamplePose()
        {
            _anim = new Dictionary<int, BonePose>();
            var clip = Clip;
            foreach (var b in M.bones)
                _anim[b.id] = clip != null ? AnimSampler.Sample(clip, b.id, _time) : new BonePose { boneId = b.id };
            _poseDirty = false;
        }

        BonePose PoseOf(int boneId)
        {
            if (_anim == null) SamplePose();
            if (!_anim.TryGetValue(boneId, out var p)) _anim[boneId] = p = new BonePose { boneId = boneId };
            return p;
        }

        void ApplyCurrentPose()
        {
            if (_preview == null || asset == null) return;
            if (_anim == null) SamplePose();
            _preview.ApplyPose(_anim, BlinkAmount);
            _previewPosed = true;
            SceneView.RepaintAll();
        }

        float BlinkAmount(int eyeId) =>
            _previewBlink ? _blinkClock.Amount(M.blink, eyeId, EditorApplication.timeSinceStartup) : 0f;

        void AnimateTick()
        {
            if (asset == null) return;
            double now = EditorApplication.timeSinceStartup;
            float dt = (float)(now - _lastTick);
            _lastTick = now;
            bool repaint = false;
            if (_playing && Clip != null)
            {
                _time += dt;
                if (_time > Clip.length) { if (Clip.loop) _time %= Mathf.Max(Clip.length, 1e-3f); else { _time = Clip.length; _playing = false; } }
                SamplePose();
                repaint = true;
                Repaint();
            }
            if (_previewBlink && M.blink.enabled)
            {
                _blinkClock.Tick(M.blink, now);
                repaint = true;
            }
            if (repaint) ApplyCurrentPose();
        }

        void DrawAnimateTab()
        {
            EnsureAnimState();
            if (M.bones.Count <= 1)
                CritterStyles.Attention("Only the root bone exists yet. Add a spine or limbs in step 3 to animate more than the whole body.");

            // ---- clips
            Header("Clip");
            using (new EditorGUILayout.HorizontalScope())
            {
                int ci = EditorGUILayout.Popup(_clipIndex, M.clips.Select(c => c.name).ToArray());
                if (ci != _clipIndex) { _clipIndex = ci; _time = 0; SamplePose(); ApplyCurrentPose(); }
                if (GUILayout.Button("new", GUILayout.Width(45))) { RecordUndo("New clip"); M.clips.Add(new CritterClip { name = "Clip " + (M.clips.Count + 1) }); _clipIndex = M.clips.Count - 1; _time = 0; SamplePose(); DataChanged(); }
                if (GUILayout.Button("copy", GUILayout.Width(45)))
                {
                    RecordUndo("Duplicate clip");
                    var src = Clip;
                    var clone = M.Clone().clips[_clipIndex]; clone.name = src.name + " copy";
                    M.clips.Add(clone); _clipIndex = M.clips.Count - 1; DataChanged();
                }
                using (new EditorGUI.DisabledScope(M.clips.Count <= 1))
                    if (GUILayout.Button("delete", GUILayout.Width(55)) && EditorUtility.DisplayDialog("Critter Crafter", $"Delete clip '{Clip.name}'?", "Delete", "Cancel"))
                    { RecordUndo("Delete clip"); M.clips.RemoveAt(_clipIndex); _clipIndex = 0; SamplePose(); DataChanged(); }
            }
            var clip = Clip;
            EditorGUI.BeginChangeCheck();
            string cname = EditorGUILayout.TextField("Name", clip.name);
            float len = EditorGUILayout.FloatField("Length (s)", clip.length);
            bool loop = EditorGUILayout.Toggle("Loop", clip.loop);
            if (EditorGUI.EndChangeCheck()) { RecordUndo("Edit clip"); clip.name = cname; clip.length = Mathf.Max(0.05f, len); clip.loop = loop; EditorUtility.SetDirty(asset); SamplePose(); ApplyCurrentPose(); }

            // ---- timeline
            Header("Timeline");
            DrawTimeline(clip);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("start", GUILayout.Width(44))) { _time = 0; SamplePose(); ApplyCurrentPose(); }
                if (GUILayout.Button("prev key", GUILayout.Width(62))) JumpKey(-1);
                if (GUILayout.Button(_playing ? "pause" : "play", _playing ? CritterStyles.Button : CritterStyles.Primary, GUILayout.Width(56))) { _playing = !_playing; _lastTick = EditorApplication.timeSinceStartup; if (!_playing) SamplePose(); }
                if (GUILayout.Button("next key", GUILayout.Width(62))) JumpKey(1);
                GUILayout.FlexibleSpace();
                float t = EditorGUILayout.FloatField(_time, GUILayout.Width(50));
                if (!Mathf.Approximately(t, _time)) { _time = Mathf.Clamp(t, 0, clip.length); SamplePose(); ApplyCurrentPose(); }
            }

            var existing = KeyAt(clip, _time);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent(existing != null ? "update keyframe" : "set keyframe", "Stores the current pose of all bones at this time"),
                        CritterStyles.Primary, GUILayout.Height(26))) SetKey(clip);
                using (new EditorGUI.DisabledScope(existing == null))
                    if (GUILayout.Button("delete keyframe", GUILayout.Height(26))) { RecordUndo("Delete key"); clip.keys.Remove(existing); DataChanged(); SamplePose(); ApplyCurrentPose(); }
            }
            _autoKey = EditorGUILayout.ToggleLeft("Auto-key (every pose change is recorded immediately)", _autoKey);
            if (_poseDirty && !_autoKey) CritterStyles.Attention("This pose has changes that are not keyed yet.");

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("copy key", "Copies the keyframe here (or the current pose)"))) CopyKey(clip);
                using (new EditorGUI.DisabledScope(_keyClipboard == null))
                    if (GUILayout.Button(new GUIContent("paste key here", "Puts the copied keyframe at the current time"))) PasteKey(clip);
            }
            CritterStyles.Note("Drag a key on the timeline to move it.");

            if (clip.keys.Count > 0)
            {
                Header("Keyframes");
                foreach (var k in clip.keys.OrderBy(k => k.time).ToList())
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        if (GUILayout.Button("go", GUILayout.Width(32))) { _time = k.time; SamplePose(); ApplyCurrentPose(); }
                        float nt = EditorGUILayout.DelayedFloatField("time", k.time);
                        if (!Mathf.Approximately(nt, k.time)) { RecordUndo("Move key"); k.time = Mathf.Clamp(nt, 0, clip.length); DataChanged(); SamplePose(); ApplyCurrentPose(); }
                    }
                }
            }

            // ---- pose of selected bone
            var bone = SelectedBone;
            Header(bone != null ? "Pose: " + bone.name : "Pose (select a bone in the Scene view)");
            if (bone != null) DrawBonePoseInspector(bone);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("copy pose")) _clipboard = _anim.Values.Select(p => p.Clone()).ToList();
                using (new EditorGUI.DisabledScope(_clipboard == null))
                    if (GUILayout.Button("paste pose")) { foreach (var p in _clipboard) _anim[p.boneId] = p.Clone(); PoseEdited(); }
                if (GUILayout.Button("reset pose")) { foreach (var b in M.bones) _anim[b.id] = new BonePose { boneId = b.id }; PoseEdited(); }
            }

            if (M.mouths.Count > 0) DrawMouthPose();

            // ---- blink
            Header("Eye blinking (independent of keyframes)");
            EditorGUI.BeginChangeCheck();
            var bl = M.blink;
            bool en = EditorGUILayout.Toggle("Blink", bl.enabled);
            float mn = bl.minInterval, mx = bl.maxInterval;
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel("Interval (s)");
                mn = EditorGUILayout.FloatField(mn, GUILayout.Width(40));
                EditorGUILayout.MinMaxSlider(ref mn, ref mx, 0.2f, 20f);
                mx = EditorGUILayout.FloatField(mx, GUILayout.Width(40));
            }
            float dur = EditorGUILayout.Slider("Blink duration (s)", bl.duration, 0.05f, 1f);
            bool sync = EditorGUILayout.Toggle(new GUIContent("All eyes in sync", "Off: every eye blinks on its own random timer"), bl.synchronized);
            if (EditorGUI.EndChangeCheck())
            {
                RecordUndo("Blink settings");
                bl.enabled = en; bl.minInterval = Mathf.Max(0.05f, mn); bl.maxInterval = Mathf.Max(bl.minInterval, mx); bl.duration = dur; bl.synchronized = sync;
                EditorUtility.SetDirty(asset);
            }
            _previewBlink = EditorGUILayout.ToggleLeft("Preview blinking in the Scene view", _previewBlink);
            if (!_previewBlink) ApplyCurrentPose();
        }

        [SerializeField] int _mouthIndex;
        static readonly string[] MouthPresetNames = MouthMesher.Presets.Select(p => p.name).ToArray();

        void DrawMouthPose()
        {
            Header("Mouth");
            if (M.mouths.Count > 1)
                _mouthIndex = EditorGUILayout.Popup("Mouth", Mathf.Clamp(_mouthIndex, 0, M.mouths.Count - 1), M.mouths.Select(x => x.name).ToArray());
            var mo = M.mouths[Mathf.Clamp(_mouthIndex, 0, M.mouths.Count - 1)];
            CritterStyles.Note("Pick a sound or a face, or shape the mouth with the sliders, then key it like any pose.");
            int preset = GUILayout.SelectionGrid(-1, MouthPresetNames, 4);
            var cur = CritterOps.GetMouthShape(mo, PoseOf);
            EditorGUI.BeginChangeCheck();
            var sh = cur;
            sh.open = EditorGUILayout.Slider("Open", cur.open, 0f, 1f);
            sh.wide = EditorGUILayout.Slider("Wide", cur.wide, -1f, 1f);
            sh.smile = EditorGUILayout.Slider("Smile", cur.smile, -1f, 1f);
            sh.round = EditorGUILayout.Slider("Round (oo)", cur.round, 0f, 1f);
            bool changed = EditorGUI.EndChangeCheck();
            bool rest = GUILayout.Button("rest mouth");
            if (preset >= 0) sh = MouthMesher.Presets[preset].shape;
            if (rest) sh = MouthMesher.Shape.Rest(mo);
            if (changed || preset >= 0 || rest)
            {
                RecordUndo("Pose mouth");
                CritterOps.SetMouthShape(mo, sh, PoseOf);
                PoseEdited();
            }
        }

        // ---- keyframe clipboard and dragging

        [System.NonSerialized] AnimKeyframe _keyClipboard;
        [System.NonSerialized] AnimKeyframe _dragKey;
        [System.NonSerialized] bool _dragKeyMoved;
        float _dragKeyStartX;

        void CopyKey(CritterClip clip)
        {
            var k = KeyAt(clip, _time);
            _keyClipboard = new AnimKeyframe { time = _time, poses = (k != null ? k.poses : M.bones.Select(b => PoseOf(b.id))).Select(p => p.Clone()).ToList() };
        }

        void PasteKey(CritterClip clip)
        {
            if (_keyClipboard == null) return;
            RecordUndo("Paste key");
            var k = KeyAt(clip, _time);
            if (k == null) { k = new AnimKeyframe { time = _time }; clip.keys.Add(k); }
            k.poses = _keyClipboard.poses.Select(p => p.Clone()).ToList();
            DataChanged(); SamplePose(); ApplyCurrentPose();
        }

        void DrawTimeline(CritterClip clip)
        {
            var r = GUILayoutUtility.GetRect(10, 34, GUILayout.ExpandWidth(true));
            if (Event.current.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(r, CritterStyles.Tile);
                int ticks = Mathf.Clamp(Mathf.RoundToInt(clip.length * 10), 1, 200);
                for (int i = 0; i <= ticks; i++)
                {
                    float x = r.x + r.width * i / ticks;
                    bool major = i % 10 == 0;
                    EditorGUI.DrawRect(new Rect(x, r.y + (major ? 0 : r.height * 0.6f), 1, major ? r.height : r.height * 0.4f), major ? CritterStyles.Muted : CritterStyles.Rule);
                }
                foreach (var k in clip.keys)
                {
                    float x = r.x + r.width * (k.time / Mathf.Max(clip.length, 1e-3f));
                    var kr = new Rect(x - 5, r.y + r.height * 0.5f - 5, 10, 10);
                    GUIUtility.RotateAroundPivot(45, kr.center);
                    EditorGUI.DrawRect(kr, CritterStyles.Clay);
                    GUI.matrix = Matrix4x4.identity;
                }
                float cx = r.x + r.width * (_time / Mathf.Max(clip.length, 1e-3f));
                EditorGUI.DrawRect(new Rect(cx - 1, r.y, 2, r.height), CritterStyles.Ink);
            }
            var e = Event.current;
            // drag a key to move it (a click on a key just jumps to it)
            if (e.type == EventType.MouseDown && e.button == 0 && r.Contains(e.mousePosition))
            {
                _dragKey = clip.keys.OrderBy(k => Mathf.Abs(r.x + r.width * k.time / Mathf.Max(clip.length, 1e-3f) - e.mousePosition.x))
                                    .FirstOrDefault(k => Mathf.Abs(r.x + r.width * k.time / Mathf.Max(clip.length, 1e-3f) - e.mousePosition.x) < 6);
                _dragKeyMoved = false; _dragKeyStartX = e.mousePosition.x;
            }
            if (_dragKey != null && e.type == EventType.MouseDrag)
            {
                if (!_dragKeyMoved && Mathf.Abs(e.mousePosition.x - _dragKeyStartX) > 3) { _dragKeyMoved = true; RecordUndo("Move key"); }
                if (_dragKeyMoved)
                {
                    float t = Mathf.Clamp((e.mousePosition.x - r.x) / r.width * clip.length, 0, clip.length);
                    _dragKey.time = Mathf.Round(t * 60f) / 60f;   // whole frames at 60 fps
                    _time = _dragKey.time;
                    SamplePose(); ApplyCurrentPose(); Repaint();
                    e.Use();
                    return;
                }
            }
            if (e.rawType == EventType.MouseUp && _dragKey != null)
            {
                if (_dragKeyMoved) DataChanged();
                _dragKey = null;
            }
            if ((e.type == EventType.MouseDown || e.type == EventType.MouseDrag) && r.Contains(e.mousePosition))
            {
                float t = (e.mousePosition.x - r.x) / r.width * clip.length;
                // snap to keys within 6px
                foreach (var k in clip.keys)
                    if (Mathf.Abs((k.time - t) / clip.length * r.width) < 6) t = k.time;
                _time = Mathf.Clamp(t, 0, clip.length);
                _playing = false;
                SamplePose(); ApplyCurrentPose();
                e.Use();
            }
        }

        static AnimKeyframe KeyAt(CritterClip clip, float t) => clip.keys.FirstOrDefault(k => Mathf.Abs(k.time - t) < 1f / 120f);

        void JumpKey(int dir)
        {
            var clip = Clip;
            var times = clip.keys.Select(k => k.time).OrderBy(x => x).ToList();
            float? target = dir > 0 ? times.Where(x => x > _time + 1e-4f).Cast<float?>().FirstOrDefault()
                                    : times.Where(x => x < _time - 1e-4f).Cast<float?>().LastOrDefault();
            if (target.HasValue) { _time = target.Value; SamplePose(); ApplyCurrentPose(); }
        }

        void SetKey(CritterClip clip)
        {
            RecordUndo("Set keyframe");
            var k = KeyAt(clip, _time);
            if (k == null) { k = new AnimKeyframe { time = _time }; clip.keys.Add(k); }
            k.poses = M.bones.Select(b => PoseOf(b.id).Clone()).ToList();
            _poseDirty = false;
            EditorUtility.SetDirty(asset);
            Repaint();
        }

        void PoseEdited()
        {
            _poseDirty = true;
            if (_autoKey) SetKey(Clip);
            ApplyCurrentPose();
            Repaint();
        }

        void DrawBonePoseInspector(BoneNode bone)
        {
            var p = PoseOf(bone.id);
            EditorGUI.BeginChangeCheck();
            var rot = p.rotation;
            if (bone.joint == JointType.Hinge)
            {
                int a = (int)bone.hingeAxis;
                rot[a] = EditorGUILayout.Slider($"Angle ({bone.hingeAxis})", CritterMath.Wrap180(rot[a]), bone.minAngles[a], bone.maxAngles[a]);
            }
            else
            {
                rot.x = EditorGUILayout.Slider("Pitch (X)", CritterMath.Wrap180(rot.x), bone.minAngles.x, bone.maxAngles.x);
                rot.y = EditorGUILayout.Slider("Yaw (Y)", CritterMath.Wrap180(rot.y), bone.minAngles.y, bone.maxAngles.y);
                rot.z = EditorGUILayout.Slider("Roll (Z)", CritterMath.Wrap180(rot.z), bone.minAngles.z, bone.maxAngles.z);
            }
            _stretchAxis = (Axis)EditorGUILayout.EnumPopup(new GUIContent("Squash/stretch axis", "Usually the direction the bone points"), _stretchAxis);
            int ax = (int)_stretchAxis;
            float stretch = EditorGUILayout.Slider(new GUIContent("Squash / stretch", "Volume preserving: below 1 squashes, above 1 stretches"), p.scale[ax], 0.3f, 2.5f);
            var scale = EditorGUILayout.Vector3Field("Scale (free)", p.scale);
            if (!Mathf.Approximately(stretch, p.scale[ax]))
            {
                float side = 1f / Mathf.Sqrt(Mathf.Max(stretch, 1e-3f));
                scale = new Vector3(side, side, side); scale[ax] = stretch;
            }
            var offset = p.offset;
            if (bone.parentId < 0) offset = EditorGUILayout.Vector3Field("Root offset", p.offset);
            if (EditorGUI.EndChangeCheck())
            {
                p.rotation = bone.ClampEuler(rot); p.scale = scale; p.offset = offset;
                PoseEdited();
            }
        }

        // ------------------------------------------------------------------ scene

        void AnimateSceneGUI(SceneView sv)
        {
            var build = _preview?.Current;
            var bones = _preview?.Bones;
            if (build == null || bones == null || bones.Length != build.rig.bones.Count) return;
            Transform T(BoneNode b) => build.rig.boneIdToIndex.TryGetValue(b.id, out int i) ? bones[i] : null;
            Handles.zTest = UnityEngine.Rendering.CompareFunction.Always;
            DrawBones(b => T(b) != null ? T(b).position : b.position, true);

            var bone = SelectedBone;
            var tr = bone != null ? T(bone) : null;
            if (tr == null) return;
            var p = PoseOf(bone.id);
            EditorGUI.BeginChangeCheck();
            if (Tools.current == Tool.Move && bone.parentId < 0)
            {
                var np = Handles.PositionHandle(tr.position, Quaternion.identity);
                if (EditorGUI.EndChangeCheck())
                {
                    var parentPos = tr.parent != null ? tr.parent.InverseTransformPoint(np) : np;
                    build.rig.GetLocalRest(build.rig.boneIdToIndex[bone.id], out var lp, out _);
                    p.offset = parentPos - lp;
                    PoseEdited();
                }
            }
            else if (Tools.current == Tool.Scale)
            {
                var ns = Handles.ScaleHandle(p.scale, tr.position, tr.rotation, HandleUtility.GetHandleSize(tr.position));
                if (EditorGUI.EndChangeCheck()) { p.scale = ns; PoseEdited(); }
            }
            else
            {
                var nr = Handles.RotationHandle(tr.rotation, tr.position);
                if (EditorGUI.EndChangeCheck())
                {
                    var parentRot = tr.parent != null ? tr.parent.rotation : Quaternion.identity;
                    var local = Quaternion.Inverse(parentRot) * nr;
                    p.rotation = bone.ClampEuler(CritterMath.Wrap180(local.eulerAngles));
                    PoseEdited();
                }
            }
        }
    }
}
