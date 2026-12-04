using System;
using System.Collections.Generic;
using UnityEngine;

namespace CritterCrafter
{
    /// <summary>
    /// Preview motion for the skeleton step: swings a bone back and forth through everything its joint
    /// limits allow, one axis after the other, so you can see the range while you set it.
    /// </summary>
    public static class JointSwing
    {
        /// <summary>Seconds for one axis to go out to its max, over to its min and back.</summary>
        public const float AxisPeriod = 2.4f;
        /// <summary>Axes whose range is smaller than this (degrees) are left still.</summary>
        const float MinRange = 0.5f;

        /// <summary>The axes this bone can turn around (one for a hinge).</summary>
        public static List<int> FreeAxes(BoneNode b)
        {
            var axes = new List<int>();
            for (int a = 0; a < 3; a++)
            {
                if (b.joint == JointType.Hinge && a != (int)b.hingeAxis) continue;
                if (b.maxAngles[a] - b.minAngles[a] >= MinRange) axes.Add(a);
            }
            return axes;
        }

        /// <summary>Where an axis rests: 0, or the nearest allowed angle if 0 is outside the range.</summary>
        public static float Neutral(BoneNode b, int axis) => Mathf.Clamp(0f, b.minAngles[axis], b.maxAngles[axis]);

        static Vector3 NeutralEuler(BoneNode b)
        {
            var e = Vector3.zero;
            for (int a = 0; a < 3; a++)
                if (b.joint != JointType.Hinge || a == (int)b.hingeAxis) e[a] = Neutral(b, a);
            return e;
        }

        /// <summary>
        /// Rotation (local euler, relative to rest) at time t. Each free axis in turn goes from its rest
        /// angle out to its max, over to its min and back, so the motion never jumps.
        /// </summary>
        public static Vector3 At(BoneNode b, float t)
        {
            var e = NeutralEuler(b);
            var axes = FreeAxes(b);
            if (axes.Count == 0) return e;
            float cycles = Math.Max(t, 0f) / AxisPeriod;
            int axis = axes[(int)cycles % axes.Count];
            float v = Mathf.Sin((cycles - Mathf.Floor(cycles)) * 2f * Mathf.PI);
            float n = Neutral(b, axis);
            e[axis] = v >= 0f ? n + v * (b.maxAngles[axis] - n) : n - v * (b.minAngles[axis] - n);
            return e;
        }

        /// <summary>The bone held at one angle on one axis (the limit being edited), the others at rest.</summary>
        public static Vector3 Hold(BoneNode b, int axis, float angle)
        {
            var e = NeutralEuler(b);
            e[axis] = Mathf.Clamp(angle, b.minAngles[axis], b.maxAngles[axis]);
            return e;
        }

        /// <summary>The same motion seen on the mirrored partner bone (X kept, Y and Z flipped).</summary>
        public static Vector3 Mirror(Vector3 euler) => new Vector3(euler.x, -euler.y, -euler.z);

        /// <summary>A pose for the preview: the bone (and its mirror partner) at the given rotation, the rest at rest.</summary>
        public static Dictionary<int, BonePose> Pose(CritterModel m, BoneNode b, Vector3 euler)
        {
            var pose = new Dictionary<int, BonePose> { [b.id] = new BonePose { boneId = b.id, rotation = euler } };
            var partner = m.FindBone(b.mirrorPartnerId);
            if (partner != null && partner != b) pose[partner.id] = new BonePose { boneId = partner.id, rotation = partner.ClampEuler(Mirror(euler)) };
            return pose;
        }

        /// <summary>Which limit changed between two settings: the axis and the new angle, or axis -1.</summary>
        public static (int axis, float angle) Edited(Vector3 oldMin, Vector3 oldMax, Vector3 newMin, Vector3 newMax)
        {
            for (int a = 0; a < 3; a++)
            {
                if (!Mathf.Approximately(oldMax[a], newMax[a])) return (a, newMax[a]);
                if (!Mathf.Approximately(oldMin[a], newMin[a])) return (a, newMin[a]);
            }
            return (-1, 0f);
        }
    }

    /// <summary>Keeps track of a swing preview: running time, and a short hold on a limit right after it is edited.</summary>
    public sealed class SwingClock
    {
        public const float HoldSeconds = 0.8f;
        int _boneId = -1, _holdAxis = -1;
        float _start, _holdAngle, _holdUntil;

        /// <summary>Call when a limit was edited, so the preview shows that limit for a moment.</summary>
        public void Edited(int axis, float angle, float now)
        {
            if (axis < 0) return;
            _holdAxis = axis; _holdAngle = angle; _holdUntil = now + HoldSeconds;
        }

        public Vector3 Euler(BoneNode b, float now)
        {
            if (b.id != _boneId) { _boneId = b.id; _start = now; _holdAxis = -1; }
            if (_holdAxis >= 0 && now < _holdUntil) { _start = now; return JointSwing.Hold(b, _holdAxis, _holdAngle); }
            if (_holdAxis >= 0)
            {
                // carry on from the edited axis, from rest, so the motion does not jump
                var axes = JointSwing.FreeAxes(b);
                int i = Math.Max(0, axes.IndexOf(_holdAxis));
                _start = now - i * JointSwing.AxisPeriod;
                _holdAxis = -1;
            }
            return JointSwing.At(b, now - _start);
        }
    }
}
