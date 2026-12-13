using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace CritterCrafter.App
{
    public partial class CritterApp
    {
        int _clipIndex;
        float _time;
        bool _playing, _autoKey, _previewBlink = true, _posed, _poseDirty;
        Axis _stretchAxis = Axis.Y;
        Dictionary<int, BonePose> _anim;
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
            foreach (var b in M.bones) _anim[b.id] = clip != null ? AnimSampler.Sample(clip, b.id, _time) : new BonePose { boneId = b.id };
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
            if (_anim == null) SamplePose();
            _preview.ApplyPose(_anim, BlinkAmount);
            _posed = true;
        }

        float BlinkAmount(int eyeId) => _previewBlink ? _blinkClock.Amount(M.blink, eyeId, Time.realtimeSinceStartup) : 0f;

        void TogglePlay() { _playing = !_playing; if (!_playing) SamplePose(); }

        void AnimateTick()
        {
            EnsureAnimState();
            if (_playing && Clip != null)
            {
                _time += Time.unscaledDeltaTime;
                if (_time > Clip.length) { if (Clip.loop) _time %= Mathf.Max(Clip.length, 1e-3f); else { _time = Clip.length; _playing = false; } }
                SamplePose();
            }
            if (_previewBlink) _blinkClock.Tick(M.blink, Time.realtimeSinceStartup);
            ApplyCurrentPose();
        }

        // ------------------------------------------------------------------ panel

        void DrawAnimate()
        {
            EnsureAnimState();
            if (M.bones.Count <= 1) Ui.Attention("Add some bones in the skeleton step first; there is only the root so far.");
            Ui.Section("clips");
            for (int i = 0; i < M.clips.Count; i++)
            {
                var c = M.clips[i];
                var r = Ui.RowRect(i == _clipIndex);
                GUI.Label(new Rect(r.x + 8, r.y, r.width - 100, r.height), c.name, Ui.RowLabel);
                GUI.Label(new Rect(r.xMax - 100, r.y, 94, r.height), $"{c.length:0.##}s{(c.loop ? ", loops" : "")}, {c.keys.Count} keys", Ui.Tag);
                if (Ui.Clicked(r)) { _clipIndex = i; _time = 0; SamplePose(); }
            }
            GUILayout.BeginHorizontal();
            if (Ui.Btn("new clip")) { Record("new clip"); M.clips.Add(new CritterClip { name = "Clip " + (M.clips.Count + 1), length = 1f, loop = true }); _clipIndex = M.clips.Count - 1; _time = 0; SamplePose(); _dirty = true; }
            if (Ui.Btn("duplicate"))
            {
                Record("duplicate clip");
                var src = Clip;
                var copy = new CritterClip { name = src.name + " copy", length = src.length, loop = src.loop };
                foreach (var k in src.keys) copy.keys.Add(new AnimKeyframe { time = k.time, poses = k.poses.Select(p => p.Clone()).ToList() });
                M.clips.Add(copy); _clipIndex = M.clips.Count - 1;
            }
            GUI.enabled = M.clips.Count > 1;
            if (Ui.Btn("delete")) { Record("delete clip"); M.clips.RemoveAt(_clipIndex); _clipIndex = 0; SamplePose(); }
            GUI.enabled = true;
            GUILayout.EndHorizontal();

            var clip = Clip;
            GUI.changed = false;
            string cname = Ui.Text("name", clip.name);
            float len = Ui.Slider("length (s)", clip.length, 0.1f, 10f);
            bool loop = Ui.Toggle("loops", clip.loop);
            if (GUI.changed) { Record("edit clip"); clip.name = cname; clip.length = Mathf.Max(0.05f, len); clip.loop = loop; _time = Mathf.Min(_time, clip.length); SamplePose(); }

            Ui.Section("timeline");
            DrawTimeline(clip);
            GUILayout.BeginHorizontal();
            if (Ui.Touch)
            {
                if (Ui.IconBtn(UiIcon.ToStart, "back to the start")) { _time = 0; SamplePose(); }
                if (Ui.IconBtn(UiIcon.PrevKey, "previous keyframe")) JumpKey(-1);
                if (Ui.IconBtn(_playing ? UiIcon.Pause : UiIcon.Play, _playing ? "pause" : "play", true)) TogglePlay();
                if (Ui.IconBtn(UiIcon.NextKey, "next keyframe")) JumpKey(1);
            }
            else
            {
                if (Ui.Btn("start")) { _time = 0; SamplePose(); }
                if (Ui.Btn("prev key")) JumpKey(-1);
                if (GUILayout.Button(_playing ? "pause" : "play", _playing ? Ui.Button : Ui.Primary)) TogglePlay();
                if (Ui.Btn("next key")) JumpKey(1);
            }
            GUILayout.FlexibleSpace();
            float t = Ui.FloatField(_time, GUILayout.Width(Ui.NumberW));
            if (!Mathf.Approximately(t, _time)) { _time = Mathf.Clamp(t, 0, clip.length); SamplePose(); }
            GUILayout.EndHorizontal();

            var existing = KeyAt(clip, _time);
            GUILayout.BeginHorizontal();
            if (Ui.PrimaryBtn(existing != null ? "update keyframe" : "set keyframe")) SetKey(clip);
            GUI.enabled = existing != null;
            if (Ui.Btn("delete keyframe")) { Record("delete key"); clip.keys.Remove(existing); SamplePose(); }
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (Ui.Btn("copy key")) CopyKey(clip);
            GUI.enabled = _keyClipboard != null;
            if (Ui.Btn("paste key here")) PasteKey(clip);
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            if (existing != null)
            {
                float kt = Ui.Slider("key time", existing.time, 0f, clip.length);
                if (!Mathf.Approximately(kt, existing.time)) { Record("move key"); existing.time = kt; _time = kt; SamplePose(); }
            }
            Ui.Note("Drag a key on the timeline to move it. Copy a key and paste it at another time to repeat a pose.");
            _autoKey = Ui.Toggle("auto-key (every pose change is recorded)", _autoKey);
            if (_poseDirty && !_autoKey) Ui.Attention("This pose has changes that are not keyed yet.");

            var bone = SelectedBone;
            Ui.Section(bone != null ? "pose: " + bone.name : Ui.Touch ? "pose (tap a bone dot in the view)" : "pose (click a bone dot in the view)");
            if (bone != null) DrawBonePose(bone);
            GUILayout.BeginHorizontal();
            if (Ui.Btn("copy pose")) _clipboard = _anim.Values.Select(p => p.Clone()).ToList();
            GUI.enabled = _clipboard != null;
            if (Ui.Btn("paste pose")) { foreach (var p in _clipboard) _anim[p.boneId] = p.Clone(); PoseEdited(); }
            GUI.enabled = true;
            if (Ui.Btn("reset pose")) { foreach (var b in M.bones) _anim[b.id] = new BonePose { boneId = b.id }; PoseEdited(); }
            GUILayout.EndHorizontal();

            if (M.mouths.Count > 0) DrawMouthPose();

            Ui.Section("eye blinking");
            Ui.Note("Blinking runs on its own timer, on top of any clip. It is exported as its own animation as well.");
            var bl = M.blink;
            GUI.changed = false;
            bool en = Ui.Toggle("blink", bl.enabled);
            float mn = bl.minInterval, mx = bl.maxInterval;
            Ui.Range("every (s)", ref mn, ref mx, 0.2f, 20f);
            float dur = Ui.Slider("blink takes (s)", bl.duration, 0.05f, 1f);
            bool sync = Ui.Toggle("all eyes blink together", bl.synchronized);
            if (GUI.changed)
            {
                Record("blink settings");
                bl.enabled = en; bl.minInterval = Mathf.Max(0.05f, mn); bl.maxInterval = Mathf.Max(bl.minInterval, mx); bl.duration = dur; bl.synchronized = sync;
            }
            _previewBlink = Ui.Toggle("show blinking here", _previewBlink);
        }

        int _mouthIndex;
        static readonly string[] MouthPresetNames = MouthMesher.Presets.Select(p => p.name).ToArray();

        /// <summary>Speech and scream shapes for the mouth(s): presets plus open / wide / smile / round sliders.</summary>
        void DrawMouthPose()
        {
            Ui.Section("mouth");
            if (M.mouths.Count > 1)
                _mouthIndex = Ui.ChoiceRows(Mathf.Clamp(_mouthIndex, 0, M.mouths.Count - 1), M.mouths.Select(x => x.name).ToArray(), 3);
            var mo = M.mouths[Mathf.Clamp(_mouthIndex, 0, M.mouths.Count - 1)];
            Ui.Note("Pick a sound or a face, or shape the mouth with the sliders. Key it like any pose; between keys the mouth morphs smoothly.");
            int preset = Ui.ChoiceRows(-1, MouthPresetNames, 4);
            var cur = CritterOps.GetMouthShape(mo, PoseOf);
            GUI.changed = false;
            var sh = cur;
            sh.open = Ui.Slider("open", cur.open, 0f, 1f);
            sh.wide = Ui.Slider("wide", cur.wide, -1f, 1f);
            sh.smile = Ui.Slider("smile", cur.smile, -1f, 1f);
            sh.round = Ui.Slider("round (oo)", cur.round, 0f, 1f);
            bool rest = Ui.Btn("rest mouth");
            if (preset >= 0) sh = MouthMesher.Presets[preset].shape;
            if (rest) sh = MouthMesher.Shape.Rest(mo);
            if (GUI.changed || preset >= 0 || rest)
            {
                Record("pose mouth");
                CritterOps.SetMouthShape(mo, sh, PoseOf);
                PoseEdited();
            }
        }

        void DrawTimeline(CritterClip clip)
        {
            var r = GUILayoutUtility.GetRect(10, Ui.Touch ? 52 : 36, GUILayout.ExpandWidth(true));
            Ui.Rect(r, Ui.Tile);
            int ticks = Mathf.Clamp(Mathf.RoundToInt(clip.length * 10), 1, 200);
            for (int i = 0; i <= ticks; i++)
            {
                float x = r.x + r.width * i / ticks;
                bool major = i % 10 == 0;
                Ui.Rect(new Rect(x, r.y + (major ? 0 : r.height * 0.6f), 1, major ? r.height : r.height * 0.4f), major ? Ui.Muted : Ui.Rule);
            }
            foreach (var k in clip.keys)
            {
                float x = r.x + r.width * (k.time / Mathf.Max(clip.length, 1e-3f));
                var c = new Vector2(x, r.center.y);
                if (Ui.Touch) Ui.Dot(c, 7f, Ui.Clay); else Ui.Line(c + new Vector2(-5, 0), c + new Vector2(5, 0), 7, Ui.Clay);
            }
            float cx = r.x + r.width * (_time / Mathf.Max(clip.length, 1e-3f));
            Ui.Rect(new Rect(cx - 1, r.y, 2, r.height), Ui.Ink);
            var e = Event.current;
            int id = GUIUtility.GetControlID(FocusType.Passive);
            float KeyX(AnimKeyframe k) => r.x + r.width * (k.time / Mathf.Max(clip.length, 1e-3f));
            if (e.type == EventType.MouseDown && e.button == 0 && r.Contains(e.mousePosition))
            {
                // pressing on a key picks it up: dragging moves it, a plain click jumps to it
                _dragKey = clip.keys.Where(k => Mathf.Abs(KeyX(k) - e.mousePosition.x) < (Ui.Touch ? 18 : 6)).OrderBy(k => Mathf.Abs(KeyX(k) - e.mousePosition.x)).FirstOrDefault();
                _dragKeyMoved = false; _dragKeyStartX = e.mousePosition.x;
                GUIUtility.hotControl = id;
            }
            if (GUIUtility.hotControl == id && _dragKey != null && e.type == EventType.MouseDrag)
            {
                if (!_dragKeyMoved && Mathf.Abs(e.mousePosition.x - _dragKeyStartX) > 3) { _dragKeyMoved = true; Record("move key"); }
                if (_dragKeyMoved)
                {
                    float t = Mathf.Clamp((e.mousePosition.x - r.x) / r.width * clip.length, 0, clip.length);
                    _dragKey.time = Mathf.Round(t * 60f) / 60f;   // whole frames at 60 fps
                    _time = _dragKey.time;
                    _playing = false;
                    SamplePose();
                    e.Use();
                    return;
                }
            }
            if (e.rawType == EventType.MouseUp && GUIUtility.hotControl == id) _dragKey = null;
            if (GUIUtility.hotControl == id && (e.type == EventType.MouseDown || e.type == EventType.MouseDrag))
            {
                float t = (e.mousePosition.x - r.x) / r.width * clip.length;
                foreach (var k in clip.keys) if (Mathf.Abs((k.time - t) / clip.length * r.width) < (Ui.Touch ? 14 : 6)) t = k.time;
                _time = Mathf.Clamp(t, 0, clip.length);
                _playing = false;
                SamplePose();
                e.Use();
            }
            if (GUIUtility.hotControl == id && e.rawType == EventType.MouseUp) { GUIUtility.hotControl = 0; e.Use(); }
        }

        AnimKeyframe _keyClipboard, _dragKey;
        bool _dragKeyMoved;
        float _dragKeyStartX;

        void CopyKey(CritterClip clip)
        {
            var k = KeyAt(clip, _time);
            _keyClipboard = new AnimKeyframe { time = _time, poses = (k != null ? k.poses : M.bones.Select(b => PoseOf(b.id))).Select(p => p.Clone()).ToList() };
        }

        void PasteKey(CritterClip clip)
        {
            if (_keyClipboard == null) return;
            Record("paste key");
            var k = KeyAt(clip, _time);
            if (k == null) { k = new AnimKeyframe { time = _time }; clip.keys.Add(k); }
            k.poses = _keyClipboard.poses.Select(p => p.Clone()).ToList();
            SamplePose();
        }

        static AnimKeyframe KeyAt(CritterClip clip, float t) => clip.keys.FirstOrDefault(k => Mathf.Abs(k.time - t) < 1f / 120f);

        void JumpKey(int dir)
        {
            var times = Clip.keys.Select(k => k.time).OrderBy(x => x).ToList();
            float? target = dir > 0 ? times.Where(x => x > _time + 1e-4f).Cast<float?>().FirstOrDefault()
                                    : times.Where(x => x < _time - 1e-4f).Cast<float?>().LastOrDefault();
            if (target.HasValue) { _time = target.Value; SamplePose(); }
        }

        void SetKey(CritterClip clip)
        {
            Record("set keyframe");
            var k = KeyAt(clip, _time);
            if (k == null) { k = new AnimKeyframe { time = _time }; clip.keys.Add(k); }
            k.poses = M.bones.Select(b => PoseOf(b.id).Clone()).ToList();
            _poseDirty = false;
        }

        void PoseEdited()
        {
            _poseDirty = true;
            if (_autoKey) SetKey(Clip);
        }

        void DrawBonePose(BoneNode bone)
        {
            var p = PoseOf(bone.id);
            GUI.changed = false;
            var rot = CritterMath.Wrap180(p.rotation);
            if (bone.joint == JointType.Hinge)
            {
                int a = (int)bone.hingeAxis;
                rot[a] = Ui.Slider($"angle ({bone.hingeAxis.ToString().ToLowerInvariant()})", rot[a], bone.minAngles[a], bone.maxAngles[a]);
            }
            else
            {
                rot.x = Ui.Slider("pitch (x)", rot.x, bone.minAngles.x, bone.maxAngles.x);
                rot.y = Ui.Slider("yaw (y)", rot.y, bone.minAngles.y, bone.maxAngles.y);
                rot.z = Ui.Slider("roll (z)", rot.z, bone.minAngles.z, bone.maxAngles.z);
            }
            _stretchAxis = (Axis)Ui.LabeledChoice("stretch along", (int)_stretchAxis, "x", "y", "z");
            int ax = (int)_stretchAxis;
            float stretch = Ui.Slider("squash/stretch", p.scale[ax], 0.3f, 2.5f);
            var scale = p.scale;
            if (!Mathf.Approximately(stretch, p.scale[ax]))
            {
                float side = 1f / Mathf.Sqrt(Mathf.Max(stretch, 1e-3f));
                scale = new Vector3(side, side, side); scale[ax] = stretch;
            }
            var offset = p.offset;
            if (bone.parentId < 0) offset = Ui.Vec3("root offset", p.offset);
            if (GUI.changed)
            {
                Record("pose");
                p.rotation = bone.ClampEuler(rot); p.scale = scale; p.offset = offset;
                PoseEdited();
            }
        }

        // ------------------------------------------------------------------ view

        void AnimateView()
        {
            var build = _preview.Current;
            var bones = _preview.Bones;
            if (build == null || bones == null || bones.Length != build.rig.bones.Count) return;
            Transform T(BoneNode b) => build.rig.boneIdToIndex.TryGetValue(b.id, out int i) ? bones[i] : null;

            var bone = SelectedBone;
            var tr = bone != null ? T(bone) : null;
            if (tr != null)
            {
                var p = PoseOf(bone.id);
                var pos = tr.position; var rot = tr.rotation; var sc = p.scale;
                var mode = bone.parentId < 0 && (_gizmoMode == Gizmo.Mode.Move || _gizmoMode == Gizmo.Mode.All) ? _gizmoMode
                         : _gizmoMode == Gizmo.Mode.Scale ? Gizmo.Mode.Scale : Gizmo.Mode.Rotate;
                if (_gizmo.Do(_vp, mode, ref pos, ref rot, ref sc))
                {
                    Record("pose");
                    var act = _gizmo.ActiveMode;
                    if (act == Gizmo.Mode.Move)
                    {
                        var parentPos = tr.parent != null ? tr.parent.InverseTransformPoint(pos) : pos;
                        build.rig.GetLocalRest(build.rig.boneIdToIndex[bone.id], out var lp, out _);
                        p.offset = parentPos - lp;
                    }
                    else if (act == Gizmo.Mode.Scale) p.scale = CritterMath.Max(sc, 0.05f);
                    else
                    {
                        var parentRot = tr.parent != null ? tr.parent.rotation : Quaternion.identity;
                        build.rig.GetLocalRest(build.rig.boneIdToIndex[bone.id], out _, out var lr);
                        var local = Quaternion.Inverse(lr) * Quaternion.Inverse(parentRot) * rot;
                        p.rotation = bone.ClampEuler(CritterMath.Wrap180(local.eulerAngles));
                    }
                    PoseEdited();
                    ApplyCurrentPose();
                }
            }
            var e = Event.current;
            if (_gizmo.Dragging || e.type == EventType.Used) { if (e.type == EventType.Repaint) DrawBones(b => T(b) != null ? T(b).position : b.position); return; }
            int hit = DrawBones(b => T(b) != null ? T(b).position : b.position);
            if (hit >= 0) selBone = hit;
            if (bone != null && !Ui.Touch)   // on a touch screen these are the tool buttons over the view
                _gizmoMode = bone.parentId < 0
                    ? (Gizmo.Mode)Ui.ChoiceAt(new Rect(_vp.Area.x + 10, _vp.Area.y + 10, 290, 26), (int)_gizmoMode, "move", "rotate", "scale", "all")
                    : (Gizmo.Mode)Ui.ChoiceAt(new Rect(_vp.Area.x + 10, _vp.Area.y + 10, 220, 26), (int)_gizmoMode, "-", "rotate", "scale");
        }
    }
}
