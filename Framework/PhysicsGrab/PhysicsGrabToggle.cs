using UnityEngine;

namespace UnscriptedEngine.PhysicsGrab
{
    /// <summary>Persistent body states a grab tool can switch. They stay on the body after release.</summary>
    public enum PhysicsGrabToggle : byte
    {
        Kinematic = 0,
        LockPosition = 1,
        LockRotation = 2
    }

    public static class PhysicsGrabToggles
    {
        /// <summary>Flip one state on the body and return whether it is now enabled.</summary>
        public static bool Apply(Rigidbody body, PhysicsGrabToggle toggle)
        {
            if (body == null) return false;
            switch (toggle)
            {
                case PhysicsGrabToggle.Kinematic:
                    if (body.isKinematic)
                    {
                        body.isKinematic = false;
                        body.WakeUp();
                        return false;
                    }
                    Vector3 position = body.position;
                    Quaternion rotation = body.rotation;
                    body.isKinematic = true;
                    body.position = position;
                    body.rotation = rotation;
                    return body.isKinematic;
                case PhysicsGrabToggle.LockPosition:
                    return FlipConstraint(body, RigidbodyConstraints.FreezePosition);
                case PhysicsGrabToggle.LockRotation:
                    return FlipConstraint(body, RigidbodyConstraints.FreezeRotation);
                default:
                    return false;
            }
        }

        public static bool IsEnabled(Rigidbody body, PhysicsGrabToggle toggle)
        {
            if (body == null) return false;
            switch (toggle)
            {
                case PhysicsGrabToggle.Kinematic: return body.isKinematic;
                case PhysicsGrabToggle.LockPosition: return HasAll(body.constraints, RigidbodyConstraints.FreezePosition);
                case PhysicsGrabToggle.LockRotation: return HasAll(body.constraints, RigidbodyConstraints.FreezeRotation);
                default: return false;
            }
        }

        public static bool IsValid(PhysicsGrabToggle toggle) => toggle <= PhysicsGrabToggle.LockRotation;

        internal static bool HasAll(RigidbodyConstraints constraints, RigidbodyConstraints flags) => (constraints & flags) == flags;

        // A partially frozen axis set counts as off, so one press always ends fully locked.
        private static bool FlipConstraint(Rigidbody body, RigidbodyConstraints flags)
        {
            bool enable = !HasAll(body.constraints, flags);
            body.constraints = enable ? body.constraints | flags : body.constraints & ~flags;
            body.WakeUp();
            return enable;
        }
    }
}
