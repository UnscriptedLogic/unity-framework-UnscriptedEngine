using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

namespace UnscriptedEngine
{
    [DisallowMultipleComponent]
    public sealed class ObjectTimeScale : MonoBehaviour
    {
        private NetworkObject networkOwner;
        private bool hasNetworkTransform;
        private Animator animator;
        private float animatorBaseSpeed;
        public float Scale { get; private set; } = 1f;
        public bool DrivesMotion => !hasNetworkTransform || IsAuthoritative;
        private bool IsAuthoritative => networkOwner == null || !networkOwner.IsSpawned || networkOwner.NetworkManager.IsServer;

        private void Awake()
        {
            networkOwner = GetComponentInParent<NetworkObject>();
            hasNetworkTransform = TryGetComponent(out NetworkTransform _);
        }

        public bool TrySetScale(float scale)
        {
            return IsAuthoritative && ApplyScale(scale);
        }

        public void ApplyReplicatedScale(float scale)
        {
            if (!IsAuthoritative) ApplyScale(scale);
        }

        public void BindAnimator(Animator target)
        {
            if (target == null || animator == target) return;
            if (animator != null) animator.speed = animatorBaseSpeed;
            animator = target;
            animatorBaseSpeed = animator.speed;
            ApplyAnimatorSpeed();
        }

        private void OnEnable() => ApplyAnimatorSpeed();

        private void OnDisable()
        {
            if (animator != null) animator.speed = animatorBaseSpeed;
        }

        private bool ApplyScale(float scale)
        {
            if (!float.IsFinite(scale) || scale < 0f) return false;
            Scale = scale;
            ApplyAnimatorSpeed();
            return true;
        }

        private void ApplyAnimatorSpeed()
        {
            float speed = animatorBaseSpeed * Scale;
            if (animator != null && isActiveAndEnabled && float.IsFinite(speed)) animator.speed = speed;
        }

        internal float ScaleDelta(float seconds) => DrivesMotion ? seconds * Scale : 0f;
    }
}
