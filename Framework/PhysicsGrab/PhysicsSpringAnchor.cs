using UnityEngine;

namespace UnscriptedEngine.PhysicsGrab
{
    /// <summary>
    /// Holds a dynamic Rigidbody at a target world position and rotation using a mass-independent
    /// spring-damper (PD) drive. External collisions and impulses can displace and rotate the body,
    /// and it smoothly returns to its anchor without going kinematic (keeping ragdolls live).
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody))]
    [AddComponentMenu("UnscriptedEngine/Physics Grab/PhysicsSpringAnchor")]
    public sealed class PhysicsSpringAnchor : MonoBehaviour
    {
        [Header("Linear Spring")]
        [SerializeField]
        [Min(1f)]
        [Tooltip("Spring stiffness pulling the body back toward its anchor position (1/s^2).")]
        private float positionSpring = 120f;

        [SerializeField]
        [Min(0f)]
        [Tooltip("Velocity damping resisting oscillation around the anchor position (1/s).")]
        private float positionDamping = 16f;

        [SerializeField]
        [Min(1f)]
        [Tooltip("Maximum linear acceleration applied by the spring (m/s^2).")]
        private float maxLinearAcceleration = 220f;

        [Header("Angular Spring")]
        [SerializeField]
        [Min(1f)]
        [Tooltip("Angular spring stiffness twisting the body back toward its anchor rotation (1/s^2).")]
        private float rotationSpring = 110f;

        [SerializeField]
        [Min(0f)]
        [Tooltip("Angular velocity damping resisting rotational oscillation (1/s).")]
        private float rotationDamping = 15f;

        [SerializeField]
        [Min(1f)]
        [Tooltip("Maximum angular acceleration applied by the spring (rad/s^2).")]
        private float maxAngularAcceleration = 220f;

        [Header("Debug")]
        [SerializeField]
        [Tooltip("Draw the anchor target position and spring tether when selected.")]
        private bool showGizmos = true;

        private Rigidbody targetBody;
        private Vector3 anchorPosition;
        private Quaternion anchorRotation = Quaternion.identity;
        private bool isAnchored;
        private bool wasHeldLastStep;

        public bool IsAnchored => isAnchored;
        public Vector3 AnchorPosition => anchorPosition;
        public Quaternion AnchorRotation => anchorRotation;

        private void Awake()
        {
            targetBody = GetComponent<Rigidbody>();
        }

        private void OnDisable()
        {
            wasHeldLastStep = false;
        }

        /// <summary>Captures the body's current position and rotation as the spring anchor.</summary>
        public void AnchorAtCurrentPose()
        {
            if (targetBody == null)
            {
                targetBody = GetComponent<Rigidbody>();
            }

            if (targetBody == null)
            {
                return;
            }

            anchorPosition = targetBody.position;
            anchorRotation = targetBody.rotation;
            isAnchored = true;
            enabled = true;
            wasHeldLastStep = PhysicsGrabHold.IsHeld(targetBody);
            targetBody.WakeUp();
        }

        /// <summary>Sets an explicit world-space anchor pose.</summary>
        public void SetAnchorPose(Vector3 worldPosition, Quaternion worldRotation)
        {
            if (targetBody == null)
            {
                targetBody = GetComponent<Rigidbody>();
            }

            anchorPosition = worldPosition;
            anchorRotation = worldRotation;
            isAnchored = true;
            enabled = true;
            if (targetBody != null)
            {
                wasHeldLastStep = PhysicsGrabHold.IsHeld(targetBody);
                targetBody.WakeUp();
            }
        }

        /// <summary>Stops spring-anchoring and leaves the body free.</summary>
        public void Release()
        {
            isAnchored = false;
            wasHeldLastStep = false;
            enabled = false;
            if (targetBody != null)
            {
                targetBody.WakeUp();
            }
        }

        private void FixedUpdate()
        {
            if (!isAnchored || targetBody == null || targetBody.isKinematic)
            {
                return;
            }

            // Pause while the Physics Wand is actively moving this body, then re-anchor at the new pose on release.
            bool isHeld = PhysicsGrabHold.IsHeld(targetBody);
            if (isHeld)
            {
                wasHeldLastStep = true;
                return;
            }

            if (wasHeldLastStep)
            {
                wasHeldLastStep = false;
                anchorPosition = targetBody.position;
                anchorRotation = targetBody.rotation;
            }

            ApplyLinearSpring();
            ApplyAngularSpring();
        }

        private void ApplyLinearSpring()
        {
            Vector3 posError = anchorPosition - targetBody.position;
            Vector3 accel = posError * positionSpring - targetBody.linearVelocity * positionDamping;
            accel = Vector3.ClampMagnitude(accel, maxLinearAcceleration);

            if (targetBody.useGravity)
            {
                accel -= Physics.gravity;
            }

            if (IsFinite(accel))
            {
                targetBody.AddForce(accel, ForceMode.Acceleration);
            }
        }

        private void ApplyAngularSpring()
        {
            Quaternion rotDelta = anchorRotation * Quaternion.Inverse(targetBody.rotation);
            if (rotDelta.w < 0f)
            {
                rotDelta = new Quaternion(-rotDelta.x, -rotDelta.y, -rotDelta.z, -rotDelta.w);
            }

            rotDelta.ToAngleAxis(out float angleDeg, out Vector3 axis);

            Vector3 angularAccel;
            if (angleDeg > 0.01f && IsFinite(axis) && axis.sqrMagnitude > 1e-6f)
            {
                angularAccel = axis.normalized * (angleDeg * Mathf.Deg2Rad * rotationSpring)
                    - targetBody.angularVelocity * rotationDamping;
            }
            else
            {
                angularAccel = -targetBody.angularVelocity * rotationDamping;
            }

            angularAccel = Vector3.ClampMagnitude(angularAccel, maxAngularAcceleration);
            if (IsFinite(angularAccel))
            {
                targetBody.AddTorque(angularAccel, ForceMode.Acceleration);
            }
        }

        private static bool IsFinite(Vector3 value)
        {
            return !float.IsNaN(value.x + value.y + value.z) && !float.IsInfinity(value.x + value.y + value.z);
        }

        private void OnDrawGizmosSelected()
        {
            if (!showGizmos || !isAnchored)
            {
                return;
            }

            Gizmos.color = new Color(0.25f, 0.92f, 0.68f, 0.85f);
            Gizmos.DrawWireSphere(anchorPosition, 0.06f);
            Gizmos.DrawLine(anchorPosition, transform.position);
        }
    }
}
