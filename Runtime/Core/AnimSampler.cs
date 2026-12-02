using System;
using System.Collections.Generic;
using UnityEngine;

namespace CritterCrafter
{
    /// <summary>A key on one float channel with Hermite slopes (identical to Unity's AnimationCurve keys).</summary>
    public struct ChannelKey
    {
        public float time, value, inSlope, outSlope;
    }

    /// <summary>
    /// Turns sparse pose keyframes into smooth per-channel curves (Catmull-Rom style tangents, eased ends).
    /// The same keys are written to AnimationClips on export, so the preview matches the game exactly.
    /// </summary>
    public static class AnimSampler
    {
        public const int ChannelCount = 9; // rot xyz, scale xyz, offset xyz

        public static float Get(BonePose p, int ch)
        {
            switch (ch)
            {
                case 0: return p.rotation.x; case 1: return p.rotation.y; case 2: return p.rotation.z;
                case 3: return p.scale.x; case 4: return p.scale.y; case 5: return p.scale.z;
                case 6: return p.offset.x; case 7: return p.offset.y; default: return p.offset.z;
            }
        }

        static float Default(int ch) => ch >= 3 && ch <= 5 ? 1f : 0f;

        /// <summary>Builds the keys for one bone channel. Returns an empty array if no keyframe touches the bone.</summary>
        public static ChannelKey[] BuildChannel(CritterClip clip, int boneId, int ch)
        {
            var src = new List<KeyValuePair<float, float>>();
            var sorted = new List<AnimKeyframe>(clip.keys);
            sorted.Sort((a, b) => a.time.CompareTo(b.time));
            foreach (var k in sorted)
            {
                var p = k.Find(boneId);
                if (p == null) continue;
                src.Add(new KeyValuePair<float, float>(Math.Max(0f, Math.Min(k.time, clip.length)), Get(p, ch)));
            }
            if (src.Count == 0) return Array.Empty<ChannelKey>();

            // Unwrap rotation channels so interpolation takes the short way round.
            if (ch < 3)
                for (int i = 1; i < src.Count; i++)
                {
                    float prev = src[i - 1].Value, v = src[i].Value;
                    while (v - prev > 180f) v -= 360f;
                    while (v - prev < -180f) v += 360f;
                    src[i] = new KeyValuePair<float, float>(src[i].Key, v);
                }

            float len = Math.Max(clip.length, 1e-3f);
            if (clip.loop)
            {
                // Close the loop: the clip ends (and starts) on the first key's value.
                if (len - src[src.Count - 1].Key > 1e-4f)
                {
                    float first = src[0].Value;
                    if (ch < 3) { float last = src[src.Count - 1].Value; while (first - last > 180f) first -= 360f; while (first - last < -180f) first += 360f; }
                    src.Add(new KeyValuePair<float, float>(len, first));
                }
                if (src[0].Key > 1e-4f) src.Insert(0, new KeyValuePair<float, float>(0f, src[src.Count - 1].Value));
            }

            int n = src.Count;
            var keys = new ChannelKey[n];
            for (int i = 0; i < n; i++)
            {
                keys[i].time = src[i].Key; keys[i].value = src[i].Value;
                float slope;
                if (n == 1) slope = 0f;
                else if (i == 0 || i == n - 1)
                {
                    if (clip.loop && n > 2)
                    {
                        // tangent across the loop seam: neighbour before the end and after the start
                        float tPrev = src[n - 2].Key - len, vPrev = src[n - 2].Value + (src[0].Value - src[n - 1].Value);
                        float tNext = src[1].Key, vNext = src[1].Value;
                        slope = (vNext - vPrev) / Math.Max(tNext - tPrev, 1e-5f);
                    }
                    else slope = 0f; // ease in/out at the ends
                }
                else
                {
                    float dt = src[i + 1].Key - src[i - 1].Key;
                    slope = dt > 1e-6f ? (src[i + 1].Value - src[i - 1].Value) / dt : 0f;
                    // avoid overshoot when the key is a local extremum
                    if ((src[i].Value - src[i - 1].Value) * (src[i + 1].Value - src[i].Value) <= 0f) slope = 0f;
                }
                keys[i].inSlope = keys[i].outSlope = slope;
            }
            return keys;
        }

        /// <summary>Evaluates a cubic Hermite channel exactly like UnityEngine.AnimationCurve does.</summary>
        public static float Evaluate(ChannelKey[] keys, float t, int ch)
        {
            if (keys.Length == 0) return Default(ch);
            if (t <= keys[0].time) return keys[0].value;
            if (t >= keys[keys.Length - 1].time) return keys[keys.Length - 1].value;
            int i = 0;
            while (i < keys.Length - 2 && t > keys[i + 1].time) i++;
            var a = keys[i]; var b = keys[i + 1];
            float dt = b.time - a.time;
            if (dt <= 1e-6f) return b.value;
            float s = (t - a.time) / dt, s2 = s * s, s3 = s2 * s;
            float h00 = 2 * s3 - 3 * s2 + 1, h10 = s3 - 2 * s2 + s, h01 = -2 * s3 + 3 * s2, h11 = s3 - s2;
            return h00 * a.value + h10 * dt * a.outSlope + h01 * b.value + h11 * dt * b.inSlope;
        }

        /// <summary>Samples the full pose of one bone at time t.</summary>
        public static BonePose Sample(CritterClip clip, int boneId, float t)
        {
            var pose = new BonePose { boneId = boneId };
            var rot = Vector3.zero; var sc = Vector3.one; var off = Vector3.zero;
            for (int ch = 0; ch < ChannelCount; ch++)
            {
                float v = Evaluate(BuildChannel(clip, boneId, ch), t, ch);
                if (ch < 3) rot[ch] = v; else if (ch < 6) sc[ch - 3] = v; else off[ch - 6] = v;
            }
            pose.rotation = rot; pose.scale = sc; pose.offset = off;
            return pose;
        }
    }
}
