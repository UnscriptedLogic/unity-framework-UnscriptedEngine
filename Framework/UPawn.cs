using System;
using Unity.Netcode;

namespace UnscriptedEngine
{
    public abstract class UPawn : UObject
    {
        private readonly NetworkVariable<NetworkObjectReference> controllerReference =
            new NetworkVariable<NetworkObjectReference>(
                new NetworkObjectReference((NetworkObject)null),
                NetworkVariableReadPermission.Everyone,
                NetworkVariableWritePermission.Server);

        public event Action<UController> Possessed;
        public event Action<UController> UnPossessed;

        public UController Controller { get; private set; }

        public bool IsPossessed => Controller != null;

        protected override void OnSpawned()
        {
            base.OnSpawned();
            controllerReference.OnValueChanged += HandleControllerReferenceChanged;
            ApplyControllerReference(controllerReference.Value);
        }

        protected override void OnDespawned()
        {
            controllerReference.OnValueChanged -= HandleControllerReferenceChanged;
            base.OnDespawned();
        }

        public virtual void DetachFromController()
        {
            if (IsServer)
            {
                Controller?.UnPossess();
            }
        }

        protected override void OnDestroyed()
        {
            DetachFromController();
            base.OnDestroyed();
        }

        protected virtual void OnPossessed(UController newController)
        {
        }

        protected virtual void OnUnPossessed(UController oldController)
        {
        }

        internal void SetControllerFromPossession(UController controller)
        {
            if (Controller == controller)
            {
                return;
            }

            UController previousController = Controller;
            Controller = controller;

            if (previousController != null)
            {
                OnUnPossessed(previousController);
                UnPossessed?.Invoke(previousController);
            }

            if (Controller != null)
            {
                OnPossessed(Controller);
                Possessed?.Invoke(Controller);
            }
        }

        internal void SetControllerReferenceFromPossession(UController controller)
        {
            if (!IsServer)
            {
                return;
            }

            controllerReference.Value = controller != null
                ? controller.NetworkObject
                : new NetworkObjectReference((NetworkObject)null);
        }

        private void HandleControllerReferenceChanged(NetworkObjectReference previousReference, NetworkObjectReference newReference)
        {
            ApplyControllerReference(newReference);
        }

        private void ApplyControllerReference(NetworkObjectReference reference)
        {
            if (reference.TryGet(out NetworkObject controllerObject, NetworkManager) && controllerObject.TryGetComponent(out UController controller))
            {
                SetControllerFromPossession(controller);
                return;
            }

            SetControllerFromPossession(null);
        }
    }
}
