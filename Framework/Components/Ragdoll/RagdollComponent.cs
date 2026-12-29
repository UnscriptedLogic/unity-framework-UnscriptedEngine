using System;
using System.Collections.Generic;
using UnityEngine;
using UnscriptedEngine.PhysicsGrab;

namespace UnscriptedEngine
{
    /// <summary>
    /// Switches a rigged character between Animator-driven and physics-driven (ragdoll) bodies.
    /// Build the bodies with Tools > UnscriptedEngine > Physics > Ragdoll Auto Rig or RagdollBuilder.
    /// State is local to this instance; it is not replicated over the network.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RagdollComponent : MonoBehaviour
    {
        [Header("Ragdoll")]
        [SerializeField]
        [Tooltip("Animator disabled while the ragdoll is active so it stops overriding the simulated bones.")]
        private Animator animator;

        [SerializeField]
        [Tooltip("Rigidbodies of the ragdoll body parts. Kinematic while inactive.")]
        private Rigidbody[] bodies = Array.Empty<Rigidbody>();

        [SerializeField]
        [Tooltip("Colliders of the ragdoll body parts.")]
        private Collider[] bodyColliders = Array.Empty<Collider>();

        [SerializeField]
        [Tooltip("Skinned bones outside the ragdoll chain that copy a body while ragdolling. Generated for rigs whose bones are not parented in a chain.")]
        private RagdollFollower[] followers = Array.Empty<RagdollFollower>();

        [SerializeField]
        [Tooltip("Starts in ragdoll mode when the object awakes.")]
        private bool startActive;

        [SerializeField]
        [Tooltip("Keeps body colliders enabled while animated so they can act as hitboxes.")]
        private bool keepCollidersWhenInactive;

        [SerializeField]
        [Tooltip("If any ragdoll limb is turned kinematic while active (such as from a physics wand), the ragdoll cannot be disabled and stays active.")]
        private bool preventDisableWhileAnyLimbKinematic;

        [Header("Character")]
        [SerializeField]
        [Tooltip("Character colliders, such as a CharacterController or capsule, disabled while ragdolling. Body colliders never collide with them.")]
        private Collider[] characterColliders = Array.Empty<Collider>();

        [SerializeField]
        [Tooltip("Components disabled while ragdolling, such as movement, input or a NavMeshAgent.")]
        private Behaviour[] disableWhileActive = Array.Empty<Behaviour>();

        [Header("Debug")]
        [SerializeField]
        [Tooltip("Draws each body and its joint connection when selected.")]
        private bool showGizmos = true;

        private bool isActive;
        private Vector3[] followerOffsets = Array.Empty<Vector3>();
        private Quaternion[] followerRotations = Array.Empty<Quaternion>();

        public bool IsActive => isActive;
        public IReadOnlyList<Rigidbody> Bodies => bodies;
        public Animator Animator => animator;
        public bool PreventDisableWhileAnyLimbKinematic
        {
            get => preventDisableWhileAnyLimbKinematic;
            set => preventDisableWhileAnyLimbKinematic = value;
        }
        public bool IsDeactivationBlocked => isActive && preventDisableWhileAnyLimbKinematic && HasAnyKinematicLimb();
        internal IReadOnlyList<RagdollFollower> Followers => followers;

        /// <summary>Raised after the ragdoll is activated (true) or deactivated (false).</summary>
        public event Action<bool> ActiveChanged;

        private void Awake()
        {
            IgnoreCharacterCollisions();
            ApplyState(startActive);
        }

        private void OnDestroy()
        {
            ActiveChanged = null;
        }

        private void LateUpdate()
        {
            if (isActive && followers.Length > 0)
                UpdateFollowers();
        }

        public void ActivateRagdoll() => SetRagdollActive(true);

        public void DeactivateRagdoll() => SetRagdollActive(false);

        public void SetRagdollActive(bool active)
        {
            if (active == isActive)
                return;

            if (!active && IsDeactivationBlocked)
                return;

            ApplyState(active);
            ActiveChanged?.Invoke(active);
        }

        /// <summary>Returns true when any ragdoll body Rigidbody is currently kinematic or spring-anchored.</summary>
        public bool HasAnyKinematicLimb()
        {
            foreach (Rigidbody body in bodies)
            {
                if (body == null)
                    continue;

                if (body.isKinematic)
                    return true;

                if (body.TryGetComponent(out PhysicsSpringAnchor anchor) && anchor.IsAnchored)
                    return true;
            }

            return false;
        }

        /// <summary>Applies the same force to every body, for example an explosion push.</summary>
        public void AddForce(Vector3 force, ForceMode mode = ForceMode.VelocityChange)
        {
            foreach (Rigidbody body in bodies)
            {
                if (body != null && !body.isKinematic)
                    body.AddForce(force, mode);
            }
        }

        /// <summary>Applies a force to the body closest to a world position, for example a bullet hit.</summary>
        public void AddForceAtPosition(Vector3 force, Vector3 position, ForceMode mode = ForceMode.Impulse)
        {
            Rigidbody body = FindClosestBody(position);
            if (body != null && !body.isKinematic)
                body.AddForceAtPosition(force, position, mode);
        }

        /// <summary>Returns the body whose position is closest to the world point, or null when there are none.</summary>
        public Rigidbody FindClosestBody(Vector3 position)
        {
            Rigidbody closest = null;
            float closestDistance = float.MaxValue;
            foreach (Rigidbody body in bodies)
            {
                if (body == null)
                    continue;

                float distance = (body.worldCenterOfMass - position).sqrMagnitude;
                if (distance < closestDistance)
                {
                    closestDistance = distance;
                    closest = body;
                }
            }

            return closest;
        }

        /// <summary>Used by RagdollBuilder after it generates bodies. Applies the new state immediately.</summary>
        internal void ConfigureBodies(Animator targetAnimator, Rigidbody[] targetBodies, Collider[] targetColliders,
            RagdollFollower[] targetFollowers, bool activeOnStart, bool keepColliders)
        {
            animator = targetAnimator;
            bodies = targetBodies ?? Array.Empty<Rigidbody>();
            bodyColliders = targetColliders ?? Array.Empty<Collider>();
            followers = targetFollowers ?? Array.Empty<RagdollFollower>();
            startActive = activeOnStart;
            keepCollidersWhenInactive = keepColliders;
            isActive = !activeOnStart;
            ApplyState(activeOnStart);
        }

        /// <summary>Moves each follower so it keeps the pose it had relative to its body when the ragdoll activated.</summary>
        internal void UpdateFollowers()
        {
            for (int i = 0; i < followers.Length; i++)
            {
                Transform target = followers[i].Target;
                Transform source = followers[i].Source;
                if (target != null && source != null)
                    target.SetPositionAndRotation(source.TransformPoint(followerOffsets[i]), source.rotation * followerRotations[i]);
            }
        }

        private void CaptureFollowerOffsets()
        {
            if (followerOffsets.Length != followers.Length)
            {
                followerOffsets = new Vector3[followers.Length];
                followerRotations = new Quaternion[followers.Length];
            }

            for (int i = 0; i < followers.Length; i++)
            {
                Transform target = followers[i].Target;
                Transform source = followers[i].Source;
                if (target == null || source == null)
                    continue;

                followerOffsets[i] = source.InverseTransformPoint(target.position);
                followerRotations[i] = Quaternion.Inverse(source.rotation) * target.rotation;
            }
        }

        private void ApplyState(bool active)
        {
            isActive = active;
            if (active)
                CaptureFollowerOffsets();

            foreach (Rigidbody body in bodies)
            {
                if (body == null)
                    continue;

                body.isKinematic = !active;
                if (active)
                    body.WakeUp();
            }

            bool collidersEnabled = active || keepCollidersWhenInactive;
            foreach (Collider bodyCollider in bodyColliders)
            {
                if (bodyCollider != null)
                    bodyCollider.enabled = collidersEnabled;
            }

            foreach (Collider characterCollider in characterColliders)
            {
                if (characterCollider != null)
                    characterCollider.enabled = !active;
            }

            foreach (Behaviour behaviour in disableWhileActive)
            {
                if (behaviour != null)
                    behaviour.enabled = !active;
            }

            if (animator != null)
                animator.enabled = !active;
        }

        private void IgnoreCharacterCollisions()
        {
            foreach (Collider characterCollider in characterColliders)
            {
                if (characterCollider == null)
                    continue;

                foreach (Collider bodyCollider in bodyColliders)
                {
                    if (bodyCollider != null)
                        Physics.IgnoreCollision(characterCollider, bodyCollider, true);
                }
            }
        }

        private void OnDrawGizmosSelected()
        {
            if (!showGizmos)
                return;

            Gizmos.color = isActive ? new Color(1f, 0.45f, 0.2f) : new Color(0.3f, 0.85f, 1f);
            foreach (Rigidbody body in bodies)
            {
                if (body == null)
                    continue;

                Vector3 position = body.transform.position;
                Gizmos.DrawWireSphere(position, 0.03f);
                if (body.TryGetComponent(out Joint joint) && joint.connectedBody != null)
                    Gizmos.DrawLine(position, joint.connectedBody.transform.position);
            }
        }
    }
}
