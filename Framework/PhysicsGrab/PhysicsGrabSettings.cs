using System;
using UnityEngine;

namespace UnscriptedEngine.PhysicsGrab
{
    /// <summary>Tuning for <see cref="PhysicsGrabHold"/>. Values are mass-independent velocity targets.</summary>
    [Serializable]
    public struct PhysicsGrabSettings
    {
        [SerializeField]
        [Min(.1f)]
        [Tooltip("How quickly the grab point closes its distance to the hold point, per second. Higher feels stiffer.")]
        private float followStrength;

        [SerializeField]
        [Min(.1f)]
        [Tooltip("How quickly the body turns towards its held rotation, per second.")]
        private float rotationStrength;

        [SerializeField]
        [Min(.1f)]
        [Tooltip("Maximum linear speed the hold applies, in metres per second. Also caps the release (throw) speed.")]
        private float maxSpeed;

        [SerializeField]
        [Min(.1f)]
        [Tooltip("Maximum angular speed the hold applies, in radians per second.")]
        private float maxAngularSpeed;

        [SerializeField]
        [Min(.1f)]
        [Tooltip("Closest the hold point can be pulled towards the viewer, in metres.")]
        private float minDistance;

        [SerializeField]
        [Min(.01f)]
        [Tooltip("Distance change for one scroll notch, in metres.")]
        private float scrollStep;

        public float FollowStrength => followStrength;
        public float RotationStrength => rotationStrength;
        public float MaxSpeed => maxSpeed;
        public float MaxAngularSpeed => maxAngularSpeed;
        public float MinDistance => minDistance;
        public float ScrollStep => scrollStep;

        public static PhysicsGrabSettings Default => new PhysicsGrabSettings(12f, 10f, 25f, 15f, 1f, .75f);

        public PhysicsGrabSettings(float followStrength, float rotationStrength, float maxSpeed,
            float maxAngularSpeed, float minDistance, float scrollStep)
        {
            this.followStrength = followStrength;
            this.rotationStrength = rotationStrength;
            this.maxSpeed = maxSpeed;
            this.maxAngularSpeed = maxAngularSpeed;
            this.minDistance = minDistance;
            this.scrollStep = scrollStep;
        }
    }
}
