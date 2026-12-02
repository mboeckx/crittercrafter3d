using System;
using System.Collections.Generic;
using UnityEngine;

namespace CritterCrafter
{
    /// <summary>
    /// Makes a Critter Crafter creature blink at random intervals. Added automatically to exported prefabs.
    /// Lidded eyes rotate their lid bone shut; lidless eyes squash vertically.
    /// Runs in LateUpdate on top of any Animator so it combines with your animations.
    /// </summary>
    [DisallowMultipleComponent]
    public class CritterEyeBlink : MonoBehaviour
    {
        [Serializable]
        public class Eye
        {
            public Transform eyeBone;
            [Tooltip("Optional lid bone. If empty the eye squashes instead.")] public Transform lidBone;
            [Tooltip("Local axis the lid rotates around")] public Vector3 lidAxis = Vector3.right;
            [Tooltip("Degrees to rotate the lid from open to closed")] public float lidCloseAngle = 145f;
            [NonSerialized] public float nextBlink, blinkStart = -1f;
            [NonSerialized] public Quaternion lidRest;
            [NonSerialized] public Vector3 eyeRestScale;
        }

        public List<Eye> eyes = new List<Eye>();
        [Min(0.05f)] public float minInterval = 2f;
        [Min(0.05f)] public float maxInterval = 6f;
        [Min(0.02f)] public float duration = 0.15f;
        [Tooltip("All eyes blink together; otherwise each eye has its own random timer")]
        public bool synchronized = true;
        [Tooltip("0 = open, 1 = closed. Animate this from your own clips (e.g. sleeping) if you like.")]
        [Range(0f, 1f)] public float extraClose;

        float _sharedNext, _sharedStart = -1f;

        void Start()
        {
            foreach (var e in eyes)
            {
                if (e.lidBone) e.lidRest = e.lidBone.localRotation;
                if (e.eyeBone) e.eyeRestScale = e.eyeBone.localScale;
                e.nextBlink = Time.time + UnityEngine.Random.Range(minInterval, maxInterval);
            }
            _sharedNext = Time.time + UnityEngine.Random.Range(minInterval, maxInterval);
        }

        /// <summary>Trigger a blink right now.</summary>
        public void Blink()
        {
            _sharedStart = Time.time;
            foreach (var e in eyes) e.blinkStart = Time.time;
        }

        void LateUpdate()
        {
            float now = Time.time;
            if (synchronized && now >= _sharedNext)
            {
                _sharedStart = now;
                _sharedNext = now + duration + UnityEngine.Random.Range(minInterval, Mathf.Max(minInterval, maxInterval));
            }
            foreach (var e in eyes)
            {
                float start = synchronized ? _sharedStart : e.blinkStart;
                if (!synchronized && now >= e.nextBlink)
                {
                    e.blinkStart = start = now;
                    e.nextBlink = now + duration + UnityEngine.Random.Range(minInterval, Mathf.Max(minInterval, maxInterval));
                }
                float t = start >= 0f ? (now - start) / Mathf.Max(duration, 1e-3f) : 2f;
                float close = t >= 0f && t <= 1f ? Mathf.Sin(t * Mathf.PI) : 0f;
                close = Mathf.Max(close, extraClose);
                Apply(e, close);
            }
        }

        public static void Apply(Eye e, float close)
        {
            if (e.lidBone)
                e.lidBone.localRotation = e.lidRest * Quaternion.AngleAxis(e.lidCloseAngle * close, e.lidAxis);
            else if (e.eyeBone)
                e.eyeBone.localScale = new Vector3(e.eyeRestScale.x, e.eyeRestScale.y * Mathf.Lerp(1f, 0.08f, close), e.eyeRestScale.z);
        }
    }
}
