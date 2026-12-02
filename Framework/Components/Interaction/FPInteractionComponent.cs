using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace UnscriptedEngine
{
    public class FPInteractionComponent : UObjectComponent, IInteractionTargetProvider
    {
        private Camera interactionCamera;
        [SerializeField, Min(0f)] private float interactionRange = 2f;
        [SerializeField] private LayerMask interactionLayers = ~0;
        [SerializeField] private QueryTriggerInteraction queryTriggerInteraction = QueryTriggerInteraction.UseGlobal;

        private UInteractableComponent[] _buttonComponents = Array.Empty<UInteractableComponent>();
        private RaycastHit _hitInfo;
        private UInteractableComponent target;
        private bool hasTarget;
        private readonly List<UInteractableComponent> actorInteractables = new();

        // Legacy arrays materialize on demand and remain snapshots of this tick.
        public UInteractableComponent[] ButtonComponents => _buttonComponents ??= new[] { target };
        public bool HasAnyButtons => hasTarget;
        public UInteractableComponent FirstButton => _buttonComponents != null
            ? (_buttonComponents.Length > 0 ? _buttonComponents[0] : null) : target;
        public UInteractableComponent FocusedInteractable => FirstButton;
        public RaycastHit HitInfo => _hitInfo;

        protected override void Tick(float deltaTime)
        {
            base.Tick(deltaTime);

            Camera sourceCamera = ResolveCamera();
            if (sourceCamera == null)
            {
                ClearHit();
                return;
            }

            Ray ray = sourceCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            if (!Physics.Raycast(ray, out _hitInfo, interactionRange, interactionLayers, queryTriggerInteraction))
            {
                ClearHit();
                return;
            }

            UInteractableComponent button = ResolveInteractable(_hitInfo.collider);
            hasTarget = button != null && button.CanOfferInteraction(gameObject);
            target = hasTarget ? button : null;
            _buttonComponents = hasTarget ? null : Array.Empty<UInteractableComponent>();
        }

        private UInteractableComponent ResolveInteractable(Collider hit)
        {
            NetworkObject actor = hit.GetComponentInParent<NetworkObject>();
            UInteractableComponent direct = hit.GetComponentInParent<UInteractableComponent>();
            if (actor == null || (direct != null && direct.GetComponentInParent<NetworkObject>() == actor))
                return direct;

            // A body collider can be a sibling of an interaction component.
            // With multiple targets, require a hit on the specific interaction branch.
            actor.GetComponentsInChildren(false, actorInteractables);
            UInteractableComponent result = null;
            foreach (UInteractableComponent candidate in actorInteractables)
            {
                if (candidate == null || !candidate.isActiveAndEnabled
                    || candidate.GetComponentInParent<NetworkObject>() != actor) continue;
                if (result != null)
                {
                    result = null;
                    break;
                }
                result = candidate;
            }
            actorInteractables.Clear();
            return result;
        }

        private Camera ResolveCamera()
        {
            if (interactionCamera == null)
            {
                interactionCamera = Camera.main;
                return interactionCamera;
            }

            return Camera.main;
        }

        private void ClearHit()
        {
            _hitInfo = default;
            target = null;
            hasTarget = false;
            _buttonComponents = Array.Empty<UInteractableComponent>();
        }

        private void OnDrawGizmosSelected()
        {
            Camera sourceCamera = ResolveCamera();
            if (sourceCamera == null)
            {
                return;
            }

            Gizmos.color = Color.green;
            Ray ray = sourceCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            Gizmos.DrawRay(ray.origin, ray.direction * interactionRange);
        }
    }

}
