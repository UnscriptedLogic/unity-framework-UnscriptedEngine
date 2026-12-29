using UnityEngine;

namespace UnscriptedEngine.PhysicsGrab
{
    /// <summary>
    /// Optional contract for actors (such as living NPCs) that can transition into a physics-simulated
    /// state (e.g., ragdoll) when targeted by a physics tool or physics slot.
    /// </summary>
    public interface IPhysicsActivationTarget
    {
        /// <summary>True when this actor can currently transition into physics simulation.</summary>
        bool CanActivatePhysics { get; }

        /// <summary>Returns the Rigidbody that would be targeted near <paramref name="worldPoint"/> without activating yet.</summary>
        Rigidbody PreviewPhysicsBody(Vector3 worldPoint);

        /// <summary>Transitions the actor into physics simulation and returns the closest limb Rigidbody and Collider.</summary>
        bool TryActivatePhysics(Vector3 worldPoint, out Rigidbody activatedBody, out Collider activatedCollider);
    }
}
