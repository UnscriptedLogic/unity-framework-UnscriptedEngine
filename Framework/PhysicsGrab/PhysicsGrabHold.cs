using System.Collections.Generic;
using UnityEngine;

namespace UnscriptedEngine.PhysicsGrab
{
    /// <summary>
    /// Holds one Rigidbody in front of a viewer. Call <see cref="Step"/> from FixedUpdate on the peer that simulates the body.
    /// Dynamic bodies are driven by velocity so any mass stays stable; kinematic bodies are moved directly.
    /// The held object keeps its rotation relative to the viewer's yaw. Body constraints are respected.
    /// </summary>
    public sealed class PhysicsGrabHold
    {
        private static readonly Dictionary<Rigidbody, PhysicsGrabHold> heldBodies = new Dictionary<Rigidbody, PhysicsGrabHold>();

        private Rigidbody body;
        private Vector3 localGrabPoint;
        private Quaternion yawOffset;
        private Quaternion viewYaw = Quaternion.identity;
        private Vector3 viewOrigin;
        private Vector3 viewForward = Vector3.forward;
        private float distance;
        private bool restoreGravity;
        private bool wasKinematic;

        public Rigidbody Body => body;
        public bool IsHolding => body != null;
        /// <summary>Grab point in body space (unscaled, relative to Rigidbody position and rotation).</summary>
        public Vector3 LocalGrabPoint => localGrabPoint;
        public float Distance => distance;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetHeldBodies() => heldBodies.Clear();

        /// <summary>True when any hold currently owns the body.</summary>
        public static bool IsHeld(Rigidbody target)
        {
            return target != null && heldBodies.ContainsKey(target);
        }

        public static void Release(Rigidbody target)
        {
            if (target != null && heldBodies.TryGetValue(target, out PhysicsGrabHold hold)) hold.End();
        }

        public static Vector3 ToBodySpace(Rigidbody target, Vector3 worldPoint) =>
            Quaternion.Inverse(target.rotation) * (worldPoint - target.position);

        /// <summary>Uses the rendered transform, so it follows interpolation on non-simulating peers.</summary>
        public static Vector3 ToWorldSpace(Rigidbody target, Vector3 localPoint) =>
            target.transform.position + target.transform.rotation * localPoint;

        /// <summary>Start holding. Fails if this hold is busy or another hold owns the body.</summary>
        public bool Begin(Rigidbody target, Vector3 bodySpaceGrabPoint, float holdDistance, Vector3 origin, Vector3 forward)
        {
            if (body != null || target == null || IsHeld(target) || !IsFinite(bodySpaceGrabPoint) || !SetView(origin, forward)) return false;
            body = target;
            heldBodies.Add(body, this);
            localGrabPoint = bodySpaceGrabPoint;
            distance = holdDistance;
            yawOffset = Quaternion.Inverse(viewYaw) * body.rotation;
            wasKinematic = body.isKinematic;
            restoreGravity = body.useGravity;
            body.useGravity = false;
            body.WakeUp();
            return true;
        }

        /// <summary>Update the hold ray. Rejects non-finite or zero input and keeps the previous view.</summary>
        public bool SetView(Vector3 origin, Vector3 forward)
        {
            if (!IsFinite(origin) || !IsFinite(forward) || forward.sqrMagnitude < 1e-6f) return false;
            viewOrigin = origin;
            viewForward = forward.normalized;
            Vector3 flat = new Vector3(viewForward.x, 0f, viewForward.z);
            // Looking straight up or down keeps the last yaw instead of snapping.
            if (flat.sqrMagnitude > 1e-4f) viewYaw = Quaternion.LookRotation(flat, Vector3.up);
            return true;
        }

        public void SetDistance(float value, float min, float max)
        {
            if (float.IsNaN(value) || float.IsInfinity(value)) return;
            distance = Mathf.Clamp(value, min, Mathf.Max(min, max));
        }

        public Vector3 HoldPoint => viewOrigin + viewForward * distance;
        public Quaternion HoldRotation => viewYaw * yawOffset;

        public void Step(float deltaTime, PhysicsGrabSettings settings)
        {
            if (body == null || deltaTime <= 0f) return;
            // The kinematic drive applies rotation directly, so start from the body's actual pose.
            if (body.isKinematic && !wasKinematic) yawOffset = Quaternion.Inverse(viewYaw) * body.rotation;
            wasKinematic = body.isKinematic;
            bool lockPosition = PhysicsGrabToggles.HasAll(body.constraints, RigidbodyConstraints.FreezePosition);
            bool lockRotation = PhysicsGrabToggles.HasAll(body.constraints, RigidbodyConstraints.FreezeRotation);
            if (wasKinematic) MoveKinematic(lockPosition, lockRotation);
            else DriveDynamic(settings, lockRotation);
        }

        /// <summary>Release the body. Dynamic bodies keep their current velocity so they can be thrown.</summary>
        public void End()
        {
            if (body != null)
            {
                body.useGravity = restoreGravity;
                body.WakeUp();
                heldBodies.Remove(body);
            }
            if (!ReferenceEquals(body, null)) heldBodies.Remove(body);
            body = null;
        }

        // Constraints do not limit MovePosition/MoveRotation, so kinematic holds apply them here.
        private void MoveKinematic(bool lockPosition, bool lockRotation)
        {
            Quaternion rotation = lockRotation ? body.rotation : HoldRotation;
            if (!lockRotation) body.MoveRotation(rotation);
            if (!lockPosition) body.MovePosition(HoldPoint - rotation * localGrabPoint);
        }

        private void DriveDynamic(PhysicsGrabSettings settings, bool lockRotation)
        {
            Vector3 grabPoint = body.position + body.rotation * localGrabPoint;
            body.linearVelocity = Vector3.ClampMagnitude((HoldPoint - grabPoint) * settings.FollowStrength, settings.MaxSpeed);
            if (!lockRotation) body.angularVelocity = CalculateAngularVelocity(body.rotation, HoldRotation, settings);
        }

        public static Vector3 CalculateAngularVelocity(Quaternion current, Quaternion target, PhysicsGrabSettings settings)
        {
            Quaternion delta = target * Quaternion.Inverse(current);
            // Take the short way round.
            if (delta.w < 0f) delta = new Quaternion(-delta.x, -delta.y, -delta.z, -delta.w);
            delta.ToAngleAxis(out float angle, out Vector3 axis);
            if (angle < .01f || !IsFinite(axis)) return Vector3.zero;
            Vector3 velocity = axis.normalized * (angle * Mathf.Deg2Rad * settings.RotationStrength);
            return Vector3.ClampMagnitude(velocity, settings.MaxAngularSpeed);
        }

        private static bool IsFinite(Vector3 value) => !float.IsNaN(value.x) && !float.IsNaN(value.y) && !float.IsNaN(value.z)
            && !float.IsInfinity(value.x) && !float.IsInfinity(value.y) && !float.IsInfinity(value.z);
    }
}
