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
        readonly Dictionary<int, (double next, double start)> _blinkTimers = new Dictionary<int, (double, double)>();
        double _sharedBlinkNext, _sharedBlinkStart = -10;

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

        float BlinkAmount(int eyeId)
        {
            if (!_previewBlink || !M.blink.enabled) return 0f;
            double now = EditorApplication.timeSinceStartup;
            double start = _sharedBlinkStart;
            if (!M.blink.synchronized)
            {
                if (!_blinkTimers.TryGetValue(eyeId, out var t))
                    _blinkTimers[eyeId] = t = (now + Random.Range(M.blink.minInterval, M.blink.maxInterval), -10);
                if (now >= t.next) _blinkTimers[eyeId] = t = (now + M.blink.duration + Random.Range(M.blink.minInterval, Mathf.Max(M.blink.minInterval, M.blink.maxInterval)), now);
                start = t.start;
            }
            double x = (now - start) / Mathf.Max(0.02f, M.blink.duration);
            return x >= 0 && x <= 1 ? Mathf.Sin((float)x * Mathf.PI) : 0f;
        }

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
                if (M.blink.synchronized && now >= _sharedBlinkNext)
                {
                    _sharedBlinkStart = now;
                    _sharedBlinkNext = now + M.blink.duration + Random.Range(M.blink.minInterval, Mathf.Max(M.blink.minInterval, M.blink.maxInterval));
                }
                repaint = true;
            }
            if (repaint) ApplyCurrentPose();
        }

        void DrawAnimateTab()
        {
            EnsureAnimState();
            if (M.bones.Count <= 1)
                EditorGUILayout.HelpBox("Only the root bone exists. Add a spine / limbs in the Skeleton tab to animate more than the whole body.", MessageType.Info);

            // ---- clips
            Header("Clip");
            using (new EditorGUILayout.HorizontalScope())
            {
                int ci = EditorGUILayout.Popup(_clipIndex, M.clips.Select(c => c.name).ToArray());
                if (ci != _clipIndex) { _clipIndex = ci; _time = 0; SamplePose(); ApplyCurrentPose(); }
                if (GUILayout.Button("New", GUILayout.Width(45))) { RecordUndo("New clip"); M.clips.Add(new CritterClip { name = "Clip " + (M.clips.Count + 1) }); _clipIndex = M.clips.Count - 1; _time = 0; SamplePose(); DataChanged(); }
                if (GUILayout.Button("Copy", GUILayout.Width(45)))
                {
                    RecordUndo("Duplicate clip");
                    var src = Clip;
                    var clone = M.Clone().clips[_clipIndex]; clone.name = src.name + " copy";
                    M.clips.Add(clone); _clipIndex = M.clips.Count - 1; DataChanged();
                }
                using (new EditorGUI.DisabledScope(M.clips.Count <= 1))
                    if (GUILayout.Button("Delete", GUILayout.Width(55)) && EditorUtility.DisplayDialog("Critter Crafter", $"Delete clip '{Clip.name}'?", "Delete", "Cancel"))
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
                if (GUILayout.Button("|◀", GUILayout.Width(32))) { _time = 0; SamplePose(); ApplyCurrentPose(); }
                if (GUILayout.Button("◀ key", GUILayout.Width(55))) JumpKey(-1);
                if (GUILayout.Button(_playing ? "❚❚ Pause" : "▶ Play", GUILayout.Width(70))) { _playing = !_playing; _lastTick = EditorApplication.timeSinceStartup; if (!_playing) SamplePose(); }
                if (GUILayout.Button("key ▶", GUILayout.Width(55))) JumpKey(1);
                GUILayout.FlexibleSpace();
                float t = EditorGUILayout.FloatField(_time, GUILayout.Width(50));
                if (!Mathf.Approximately(t, _time)) { _time = Mathf.Clamp(t, 0, clip.length); SamplePose(); ApplyCurrentPose(); }
            }

            var existing = KeyAt(clip, _time);
            using (new EditorGUILayout.HorizontalScope())
            {
                var c = GUI.backgroundColor;
                GUI.backgroundColor = _poseDirty ? new Color(1f, 0.45f, 0.45f) : c;
                if (GUILayout.Button(new GUIContent(existing != null ? "● Update keyframe" : "● Set keyframe", "Stores the current pose of all bones at this time"), GUILayout.Height(26))) SetKey(clip);
                GUI.backgroundColor = c;
                using (new EditorGUI.DisabledScope(existing == null))
                    if (GUILayout.Button("Delete keyframe", GUILayout.Height(26))) { RecordUndo("Delete key"); clip.keys.Remove(existing); DataChanged(); SamplePose(); ApplyCurrentPose(); }
            }
            _autoKey = EditorGUILayout.ToggleLeft("Auto-key (every pose change is recorded immediately)", _autoKey);
            if (_poseDirty && !_autoKey) EditorGUILayout.HelpBox("The pose has changes that are not keyed yet.", MessageType.Warning);

            if (clip.keys.Count > 0)
            {
                EditorGUILayout.LabelField("Keyframes", EditorStyles.miniBoldLabel);
                foreach (var k in clip.keys.OrderBy(k => k.time).ToList())
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        if (GUILayout.Button("Go", EditorStyles.miniButton, GUILayout.Width(30))) { _time = k.time; SamplePose(); ApplyCurrentPose(); }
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
                if (GUILayout.Button("Copy pose")) _clipboard = _anim.Values.Select(p => p.Clone()).ToList();
                using (new EditorGUI.DisabledScope(_clipboard == null))
                    if (GUILayout.Button("Paste pose")) { foreach (var p in _clipboard) _anim[p.boneId] = p.Clone(); PoseEdited(); }
                if (GUILayout.Button("Reset pose")) { foreach (var b in M.bones) _anim[b.id] = new BonePose { boneId = b.id }; PoseEdited(); }
            }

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

        void DrawTimeline(CritterClip clip)
        {
            var r = GUILayoutUtility.GetRect(10, 34, GUILayout.ExpandWidth(true));
            if (Event.current.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(r, new Color(0.17f, 0.17f, 0.17f));
                int ticks = Mathf.Clamp(Mathf.RoundToInt(clip.length * 10), 1, 200);
                for (int i = 0; i <= ticks; i++)
                {
                    float x = r.x + r.width * i / ticks;
                    bool major = i % 10 == 0;
                    EditorGUI.DrawRect(new Rect(x, r.y + (major ? 0 : r.height * 0.6f), 1, major ? r.height : r.height * 0.4f), new Color(1, 1, 1, major ? 0.35f : 0.15f));
                }
                foreach (var k in clip.keys)
                {
                    float x = r.x + r.width * (k.time / Mathf.Max(clip.length, 1e-3f));
                    var kr = new Rect(x - 5, r.y + r.height * 0.5f - 5, 10, 10);
                    GUIUtility.RotateAroundPivot(45, kr.center);
                    EditorGUI.DrawRect(kr, new Color(1f, 0.8f, 0.2f));
                    GUI.matrix = Matrix4x4.identity;
                }
                float cx = r.x + r.width * (_time / Mathf.Max(clip.length, 1e-3f));
                EditorGUI.DrawRect(new Rect(cx - 1, r.y, 2, r.height), new Color(1f, 0.3f, 0.3f));
            }
            var e = Event.current;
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
            float stretch = EditorGUILayout.Slider(new GUIContent("Squash ↔ Stretch", "Volume preserving"), p.scale[ax], 0.3f, 2.5f);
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
