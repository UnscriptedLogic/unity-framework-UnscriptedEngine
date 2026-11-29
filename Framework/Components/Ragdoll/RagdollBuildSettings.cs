using System;
using UnityEngine;

namespace UnscriptedEngine
{
    /// <summary>Tuning used by <see cref="RagdollBuilder"/> when it generates bodies, colliders and joints.</summary>
    [Serializable]
    public sealed class RagdollBuildSettings
    {
        [SerializeField]
        [Min(0.1f)]
        [Tooltip("Mass of the whole ragdoll in kilograms. It is split across body parts using human proportions.")]
        private float totalMass = 70f;

        [SerializeField]
        [Range(0.25f, 3f)]
        [Tooltip("Multiplies collider radii, widths and depths. Lengths always follow the skeleton.")]
        private float thickness = 1f;

        [SerializeField]
        [Range(0f, 2f)]
        [Tooltip("Multiplies every joint angle limit. 1 uses the default human ranges.")]
        private float jointLimitScale = 1f;

        [SerializeField]
        [Tooltip("Interpolation applied to every generated Rigidbody. Interpolate smooths visuals at a small cost.")]
        private RigidbodyInterpolation interpolation = RigidbodyInterpolation.Interpolate;

        [SerializeField]
        [Tooltip("Collision detection applied to every generated Rigidbody. Continuous modes cost more but reduce tunnelling.")]
        private CollisionDetectionMode collisionDetection = CollisionDetectionMode.Discrete;

        [SerializeField]
        [Tooltip("Builds even when body bones are not parented in a chain, such as raw control-rig exports. " +
            "Skinned bones outside the ragdoll then follow the nearest body while ragdolling.")]
        private bool resolveDetachedBones = true;

        [SerializeField]
        [Tooltip("Assigns the layer below to every generated body bone.")]
        private bool overrideLayer;

        [SerializeField]
        [Tooltip("Layer used for body bones when Override Layer is enabled.")]
        private int layer;

        [SerializeField]
        [Tooltip("Adds or updates a RagdollComponent on the root so gameplay can toggle the ragdoll.")]
        private bool addRagdollComponent = true;

        [SerializeField]
        [Tooltip("Starts with physics simulated. Otherwise bodies stay kinematic and follow the Animator until activated.")]
        private bool startActive;

        [SerializeField]
        [Tooltip("Keeps ragdoll colliders enabled while animated so they can act as hitboxes.")]
        private bool keepCollidersWhenInactive;

        public float TotalMass { get => totalMass; set => totalMass = Mathf.Max(0.1f, value); }
        public float Thickness { get => thickness; set => thickness = Mathf.Max(0.01f, value); }
        public float JointLimitScale { get => jointLimitScale; set => jointLimitScale = Mathf.Max(0f, value); }
        public RigidbodyInterpolation Interpolation { get => interpolation; set => interpolation = value; }
        public CollisionDetectionMode CollisionDetection { get => collisionDetection; set => collisionDetection = value; }
        public bool ResolveDetachedBones { get => resolveDetachedBones; set => resolveDetachedBones = value; }
        public bool OverrideLayer { get => overrideLayer; set => overrideLayer = value; }
        public int Layer { get => layer; set => layer = Mathf.Clamp(value, 0, 31); }
        public bool AddRagdollComponent { get => addRagdollComponent; set => addRagdollComponent = value; }
        public bool StartActive { get => startActive; set => startActive = value; }
        public bool KeepCollidersWhenInactive { get => keepCollidersWhenInactive; set => keepCollidersWhenInactive = value; }
    }
}
