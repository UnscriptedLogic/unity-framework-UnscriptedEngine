using UnityEngine;
using UnscriptedEngine;
using UnscriptedEngine.Item;
using Unity.Netcode;
using Unity.Collections;

public class ItemEquipComponent : UObjectComponent
{
    [SerializeField, Tooltip("Component implementing IInventory to observe. Can also be assigned through SetInventory.")]
    private Component inventoryComponent;
    [SerializeField, Min(0), Tooltip("Number of inventory slots available for selection. Limited by inventory size. The pawn controls which slot is selected.")]
    private int hotbarSize = 10;
    [SerializeField, Tooltip("Parent transform for held visuals. Uses this transform when unassigned.")]
    private Transform equipAnchor;

    [SerializeField] private bool startEmpty;
    [SerializeField, Tooltip("Mirror the item pose across the anchor's local YZ plane and use any left-hand visual overrides.")]
    private bool mirrorHeldPose;

    [Header("Dropping")]
    [SerializeField] private Transform dropOrigin;
    [SerializeField] private Vector3 dropOffset = new Vector3(0f, 0.5f, 0.75f);
    [SerializeField, Min(0f)] private float dropSpeed = 2f;

    [Header("Debug")]
    [SerializeField, Tooltip("Log inventory observation, slot selection, and held visual changes.")]
    private bool debug;

    private IInventory inventory;
    private ItemEquipComponent[] hands;


    private bool observingInventory;
    private GameObject heldVisual;
    private ItemDataSO heldItem;
    private FixedString64Bytes heldItemId;
    private ItemBehaviour heldBehaviour;
    private int heldSlotIndex = -1;
    private bool refreshing;
    private bool clearing;
    private readonly NetworkVariable<int> selectedSlot = new(-1);
    private readonly NetworkVariable<BehaviourSnapshot> behaviourState = new(new BehaviourSnapshot());
    private readonly NetworkVariable<EquipAnchorPose> replicatedAnchor = new(default,
        NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    private Transform proxyAnchor;
    private uint equipmentSession;
    private bool networkUsePending;
    private bool awaitingSelection;
    private uint previousSelectionSession;
    private readonly System.Collections.Generic.Queue<(string Action, bool Pressed)> queuedUse = new();

    public sealed class BehaviourSnapshot : INetworkSerializable, System.IEquatable<BehaviourSnapshot>
    {
        public int Slot;
        public uint Session;
        public FixedString64Bytes ItemId;
        public string State = string.Empty;
        public FixedList32Bytes<uint> CompactState;

        static BehaviourSnapshot()
        {
            UserNetworkVariableSerialization<BehaviourSnapshot>.DuplicateValue = CopySnapshot;
        }

        private static void CopySnapshot(in BehaviourSnapshot source, ref BehaviourSnapshot destination)
        {
            if (source == null)
            {
                destination = null;
                return;
            }

            destination ??= new BehaviourSnapshot();
            destination.Slot = source.Slot;
            destination.Session = source.Session;
            destination.ItemId = source.ItemId;
            destination.State = source.State;
            destination.CompactState = source.CompactState;
        }

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref Slot);
            serializer.SerializeValue(ref Session);
            serializer.SerializeValue(ref ItemId);
            byte wordCount = (byte)CompactState.Length;
            serializer.SerializeValue(ref wordCount);
            if (wordCount == 0)
            {
                if (serializer.IsReader) CompactState.Clear();
                SerializeTextState(serializer);
                return;
            }

            if (serializer.IsReader)
            {
                if (wordCount > CompactState.Capacity)
                    throw new System.OverflowException("Item snapshot exceeds the compact state capacity.");
                State = string.Empty;
                CompactState.Length = wordCount;
            }

            for (int index = 0; index < wordCount; index++)
            {
                uint word = serializer.IsReader ? 0u : CompactState[index];
                serializer.SerializeValue(ref word);
                if (serializer.IsReader) CompactState[index] = word;
            }
        }

        private void SerializeTextState<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            FixedString4096Bytes text = serializer.IsReader ? default : new FixedString4096Bytes(State);
            serializer.SerializeValue(ref text);
            if (serializer.IsReader) State = text.Length == 0 ? string.Empty : text.ToString();
        }

        public bool Equals(BehaviourSnapshot other) => other != null && Slot == other.Slot && Session == other.Session
            && ItemId.Equals(other.ItemId) && CompactState.Equals(other.CompactState)
            && (CompactState.Length != 0 || string.Equals(State, other.State, System.StringComparison.Ordinal));
    }

    public struct EquipAnchorPose : INetworkSerializable, System.IEquatable<EquipAnchorPose>
    {
        public bool Valid;
        public Vector3 Position;
        public Quaternion Rotation;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref Valid);
            serializer.SerializeValue(ref Position);
            serializer.SerializeValue(ref Rotation);
        }

        public bool Equals(EquipAnchorPose other) => Valid == other.Valid
            && Position.Equals(other.Position) && Rotation.Equals(other.Rotation);
    }

    protected override void OnSpawned()
    {
        base.OnSpawned();
        selectedSlot.OnValueChanged += ApplySelectedSlot;
        behaviourState.OnValueChanged += ApplyBehaviourState;
        replicatedAnchor.OnValueChanged += ApplyAnchorPose;
        UpdateHeldAnchor();
        if (!IsServer) ApplySelectedSlot(-1, selectedSlot.Value);
        else PublishBehaviourState();
    }

    private void ApplySelectedSlot(int previous, int current)
    {
        if (SelectedSlotIndex == current) return;
        SelectedSlotIndex = current;
        RefreshHeldItem();
    }

    public IInventory Inventory => inventory;
    public int SelectedSlotIndex { get; private set; }
    public int VisibleSlotCount => IsInventoryAvailable()
        ? Mathf.Min(Mathf.Max(0, hotbarSize), Mathf.Max(0, inventory.InventorySize)) : 0;
    public uint HeldRevision { get; private set; }
    public uint HeldNetworkSession => IsUseSessionReady() ? behaviourState.Value.Session : 0;
    public ItemDataSO HeldItem => heldItem;
    public GameObject HeldVisual => heldVisual;
    /// <summary>Raised after the held item, visual, or selected held slot changes, including unequip.</summary>
    public event System.Action HeldItemChanged;

    /// <summary>Collects contextual touch actions exposed by the currently equipped item behaviour.</summary>
    public void CollectTouchActions(System.Collections.Generic.List<ItemTouchAction> actions)
    {
        if (actions == null) return;
        if (heldBehaviour is IItemTouchActionProvider provider)
            provider.CollectTouchActions(actions);
    }

    internal Transform LocalEquipAnchor => equipAnchor != null ? equipAnchor : transform;
    internal bool MirrorsHeldPose => mirrorHeldPose;

    private Transform GetVisualAnchor()
    {
        if (!IsSpawned || IsOwner) return LocalEquipAnchor;
        if (proxyAnchor == null)
        {
            // Camera rigs are commonly disabled on proxies. Their transforms remain
            // usable as authored fallbacks, but their children cannot be rendered.
            proxyAnchor = new GameObject("Proxy held item anchor").transform;
            proxyAnchor.SetParent(NetworkObject.transform, false);
            proxyAnchor.SetPositionAndRotation(LocalEquipAnchor.position, LocalEquipAnchor.rotation);
            ApplyAnchorPose(default, replicatedAnchor.Value);
        }
        return proxyAnchor;
    }

    private void UpdateHeldAnchor()
    {
        if (!IsSpawned) return;
        if (IsOwner)
        {
            Transform root = NetworkObject.transform;
            var pose = new EquipAnchorPose
            {
                Valid = true,
                Position = root.InverseTransformPoint(LocalEquipAnchor.position),
                Rotation = Quaternion.Inverse(root.rotation) * LocalEquipAnchor.rotation
            };
            var previous = replicatedAnchor.Value;
            if (!previous.Valid || (previous.Position - pose.Position).sqrMagnitude > 0.000001f
                || Quaternion.Angle(previous.Rotation, pose.Rotation) > 0.1f)
                replicatedAnchor.Value = pose;
        }
        else ApplyAnchorPose(default, replicatedAnchor.Value);

        if (heldVisual != null)
        {
            Transform anchor = GetVisualAnchor();
            if (heldVisual.transform.parent != anchor) heldVisual.transform.SetParent(anchor, false);
        }
    }

    private void ApplyAnchorPose(EquipAnchorPose previous, EquipAnchorPose current)
    {
        if (IsOwner || proxyAnchor == null || !current.Valid || !IsFinite(current.Position)) return;
        Quaternion rotation = current.Rotation;
        float length = Quaternion.Dot(rotation, rotation);
        if (float.IsNaN(length) || float.IsInfinity(length) || length < 0.0001f) return;
        proxyAnchor.localPosition = current.Position;
        proxyAnchor.localRotation = rotation.normalized;
    }

    private void ClearProxyAnchor()
    {
        if (proxyAnchor == null) return;
        if (Application.isPlaying) Destroy(proxyAnchor.gameObject);
        else DestroyImmediate(proxyAnchor.gameObject);
        proxyAnchor = null;
    }

    /// <summary>Drop selected items, or queue an owning client's validated server request. Client success means queued.</summary>
    public bool Drop(Vector3 direction, int quantity = 1)
    {
        if (!isActiveAndEnabled || refreshing || clearing || inventory is not UInventoryComponent source
            || GetSelectedItem() == null || direction.sqrMagnitude < 0.0001f) return false;
        if (!IsFinite(direction) || !source.DropsAllowed) return false;
        if (IsSpawned && !IsServer)
        {
            if (!IsOwner) return false;
            RequestDropRpc(SelectedSlotIndex, GetSelectedItem().NetworkId, direction, quantity);
            return true;
        }
        return DropAuthoritative(SelectedSlotIndex, direction, quantity);
    }

    private static bool IsFinite(Vector3 value) =>
        !float.IsNaN(value.x) && !float.IsInfinity(value.x) &&
        !float.IsNaN(value.y) && !float.IsInfinity(value.y) &&
        !float.IsNaN(value.z) && !float.IsInfinity(value.z);

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void RequestDropRpc(int slot, FixedString64Bytes expectedItem, Vector3 direction, int quantity, RpcParams rpc = default)
    {
        if (rpc.Receive.SenderClientId != OwnerClientId || !isActiveAndEnabled || !IsFinite(direction)
            || direction.sqrMagnitude < 0.0001f || slot < 0 || slot >= VisibleSlotCount
            || inventory is not UInventoryComponent source || source.Items == null
            || !source.IsSpawned || source.OwnerClientId != rpc.Receive.SenderClientId
            || !source.Items.TryGetValue(slot, out var item) || item.Item.NetworkId != expectedItem.ToString()) return;
        DropAuthoritative(slot, direction, quantity);
    }

    private bool DropAuthoritative(int slot, Vector3 direction, int quantity)
    {
        if (inventory is not UInventoryComponent source) return false;
        direction.Normalize();
        Vector3 position = dropOrigin != null ? dropOrigin.position : transform.TransformPoint(dropOffset);
        var result = source.TryDropItem(slot, position, Quaternion.LookRotation(direction),
            out UWorldItem pickup, quantity);
        if (!result.Success) { Log(result.Message); return false; }
        if (pickup != null && pickup.TryGetComponent<Rigidbody>(out var body))
        {
            body.isKinematic = false;
            body.useGravity = true;
            body.linearVelocity = direction * dropSpeed;
        }
        return true;
    }

    /// <summary>Replicated behaviours execute on the server. Client true means input consumed/request queued.</summary>
    public bool Use(string action, bool pressed)
    {
        if (!isActiveAndEnabled || !CanTick || refreshing || clearing || string.IsNullOrEmpty(action)) return false;
        if (IsSpawned && !IsServer && !IsOwner) return false;
        if (heldBehaviour == null || (pressed && !heldBehaviour.CanStartUse(action))) return false;
        if (!heldBehaviour.ReplicatesState) return heldBehaviour.Use(action, pressed);
        if (!heldBehaviour.HandlesAction(action) || System.Text.Encoding.UTF8.GetByteCount(action) > 61) return false;
        if (IsSpawned && !IsServer)
        {
            if (IsUseSessionReady())
            {
                RequestUseRpc(heldSlotIndex, heldItemId, behaviourState.Value.Session, action, pressed, false);
                networkUsePending = true;
            }
            else if (queuedUse.Count < 16) queuedUse.Enqueue((action, pressed));
            return true;
        }
        bool handled = heldBehaviour.Use(action, pressed);
        PublishBehaviourState();
        return handled;
    }

    /// <summary>Offer scroll input to the held behaviour on the local owner. True means it was consumed.</summary>
    public bool Scroll(float delta)
    {
        if (!isActiveAndEnabled || !CanTick || refreshing || clearing || heldBehaviour == null
            || delta == 0f || float.IsNaN(delta) || (IsSpawned && !IsOwner)) return false;
        return heldBehaviour.Scroll(delta);
    }

    /// <summary>Call on input focus loss or unpossession, even when gameplay input is blocked.</summary>
    public void CancelUse()
    {
        queuedUse.Clear();
        if (IsSpawned && !IsServer)
        {
            if (!IsOwner) return;
            if (networkUsePending && heldBehaviour?.ReplicatesState == true && MatchesHeldItem(behaviourState.Value))
                RequestUseRpc(heldSlotIndex, heldItemId, behaviourState.Value.Session, default, false, true);
        }
        networkUsePending = false;
        heldBehaviour?.CancelUse();
        PublishBehaviourState();
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void RequestUseRpc(int slot, FixedString64Bytes expectedItem, uint session,
        FixedString64Bytes action, bool pressed, bool cancel, RpcParams rpc = default)
    {
        if (rpc.Receive.SenderClientId != OwnerClientId || !isActiveAndEnabled || !CanTick
            || refreshing || clearing || heldBehaviour?.ReplicatesState != true
            || slot != heldSlotIndex || slot != SelectedSlotIndex || session != equipmentSession
            || heldItem == null || !heldItemId.Equals(expectedItem) || GetSelectedItem() != heldItem
            || inventory is not UInventoryComponent source || !source.IsSpawned
            || source.OwnerClientId != rpc.Receive.SenderClientId) return;
        if (cancel) heldBehaviour.CancelUse();
        else
        {
            string actionName = action.ToString();
            if (heldBehaviour.HandlesAction(actionName) && (!pressed || heldBehaviour.CanStartUse(actionName)))
                heldBehaviour.Use(actionName, pressed);
        }
        PublishBehaviourState();
    }

    private bool MatchesHeldItem(BehaviourSnapshot state) => state.Session != 0 && heldItem != null
        && state.Slot == heldSlotIndex && state.ItemId.Equals(heldItemId);

    private bool IsUseSessionReady() => MatchesHeldItem(behaviourState.Value)
        && (!awaitingSelection || behaviourState.Value.Session != previousSelectionSession);

    private void PublishBehaviourState()
    {
        if (!IsSpawned || !IsServer) return;
        BehaviourSnapshot snapshot = behaviourState.Value;
        string textState = string.Empty;
        FixedList32Bytes<uint> compactState = default;
        if (heldBehaviour?.ReplicatesState == true)
        {
            if (heldBehaviour is ICompactItemState compact) compactState = compact.CaptureCompactState();
            else textState = heldBehaviour.CaptureState() ?? string.Empty;
        }

        if (textState.Length != 0 && !string.Equals(textState, snapshot.State, System.StringComparison.Ordinal)
            && System.Text.Encoding.UTF8.GetByteCount(textState) > FixedString4096Bytes.UTF8MaxLengthInBytes)
            throw new System.ArgumentException("Item text snapshot exceeds the UTF-8 capacity.");

        snapshot.Slot = heldSlotIndex;
        snapshot.Session = equipmentSession;
        snapshot.ItemId = heldItemId;
        snapshot.State = textState;
        snapshot.CompactState = compactState;
        behaviourState.CheckDirtyState(forceCheck: true);
    }

    private void ApplyBehaviourState(BehaviourSnapshot previous, BehaviourSnapshot current)
    {
        if (IsServer || heldBehaviour?.ReplicatesState != true || !IsUseSessionReady()) return;
        if (heldBehaviour is ICompactItemState compact) compact.ApplyCompactState(current.CompactState);
        else heldBehaviour.ApplyState(current.State);
        awaitingSelection = false;
        if (!IsOwner || !CanTick) return;
        while (queuedUse.Count > 0)
        {
            var input = queuedUse.Dequeue();
            RequestUseRpc(heldSlotIndex, heldItemId, current.Session, input.Action, input.Pressed, false);
            networkUsePending = true;
        }
    }

    protected override void Tick(float deltaTime)
    {
        UpdateHeldAnchor();
        heldBehaviour?.Tick(deltaTime);
        PublishBehaviourState();
    }
    protected override void FixedTick(float deltaTime) => heldBehaviour?.FixedTick(deltaTime);

    protected override void OnDespawned()
    {
        awaitingSelection = false;
        selectedSlot.OnValueChanged -= ApplySelectedSlot;
        behaviourState.OnValueChanged -= ApplyBehaviourState;
        replicatedAnchor.OnValueChanged -= ApplyAnchorPose;
        StopObservingInventory();
        ClearHeldVisual();
        ClearProxyAnchor();
        base.OnDespawned();
    }

    protected override void OnEnable()
    {
        if (hands == null && startEmpty) SelectedSlotIndex = -1;
        hands = GetComponents<ItemEquipComponent>();
        base.OnEnable();
        Log("Enabled; observing inventory.");
        
        if (inventory == null)
        {
            inventory = inventoryComponent as IInventory;
        }

        if (inventory == null && inventoryComponent != null)
        {
            inventory = inventoryComponent.GetComponent<IInventory>();
        }
        
        ObserveInventory();
        
        
        RefreshHeldItem();
    }

    protected override void OnDisable()
    {
        Log("Disabled; removing subscriptions and clearing held visual.");
        StopObservingInventory();
        ClearHeldVisual();
        base.OnDisable();
    }

    protected override void OnDestroyed()
    {
        StopObservingInventory();
        ClearHeldVisual();
        ClearProxyAnchor();
        base.OnDestroyed();
    }

    protected override void BeginPlay()
    {
        base.BeginPlay();
        ObserveInventory();
        RefreshHeldItem();
    }

    protected override void EndPlay()
    {
        StopObservingInventory();
        ClearHeldVisual();
        base.EndPlay();
    }

    public void SetInventory(IInventory newInventory)
    {
        if (refreshing || clearing) throw new System.InvalidOperationException("Cannot replace inventory during equipment callbacks.");
        awaitingSelection = false;
        StopObservingInventory();
        inventory = newInventory;
        inventoryComponent = newInventory as Component;
        if (debug) Log($"Inventory assigned: {newInventory}.");
        SelectedSlotIndex = startEmpty ? -1 : 0;
        ClearHeldVisual();
        if (!isActiveAndEnabled) return;
        ObserveInventory();
        RefreshHeldItem();
    }

    private bool IsInventoryAvailable()
    {
        return inventory != null && (!(inventory is Object unityObject) || unityObject != null);
    }

    private void ObserveInventory()
    {
        if (observingInventory) return;
        if (!IsInventoryAvailable())
        {
            Log("Cannot observe inventory: assign a component implementing IInventory or call SetInventory.");
            return;
        }
        inventory.Changed += RefreshHeldItem;
        observingInventory = true;
        if (debug) Log($"Observing inventory with {inventory.InventorySize} slots; {VisibleSlotCount} hotbar slots available.");
    }

    private void StopObservingInventory()
    {
        if (!observingInventory) return;
        inventory.Changed -= RefreshHeldItem;
        observingInventory = false;
        Log("Stopped observing inventory.");
    }

    private bool AllowsEmptySelection => startEmpty || hands?.Length > 1;

    public bool TrySwapHeldItems(ItemEquipComponent other)
    {
        if (!CanSwapWith(other)) return false;
        if (IsSpawned && !IsServer)
        {
            if (!IsOwner) return false;
            RequestSwapRpc(other);
            return true;
        }

        int thisSlot = other.GetSelectedItem() != null ? other.SelectedSlotIndex : -1;
        int otherSlot = GetSelectedItem() != null ? SelectedSlotIndex : -1;
        if ((thisSlot < 0 && otherSlot < 0) || thisSlot >= VisibleSlotCount || otherSlot >= other.VisibleSlotCount)
            return false;

        // Assign both before either equipment session is rebuilt.
        SelectedSlotIndex = thisSlot;
        other.SelectedSlotIndex = otherSlot;
        RefreshHeldItem();
        other.RefreshHeldItem();
        return true;
    }

    private bool CanSwapWith(ItemEquipComponent other) => other != null && other != this
        && other.gameObject == gameObject && other.IsSpawned == IsSpawned
        && isActiveAndEnabled && other.isActiveAndEnabled && !refreshing && !clearing
        && !other.refreshing && !other.clearing && IsInventoryAvailable() && Inventory == other.Inventory;

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void RequestSwapRpc(NetworkBehaviourReference hand)
    {
        if (hand.TryGet(out ItemEquipComponent other, NetworkManager)) TrySwapHeldItems(other);
    }

    public bool CanSelectSlot(int slotIndex)
    {
        if (slotIndex < (AllowsEmptySelection ? -1 : 0) || slotIndex >= VisibleSlotCount) return false;
        if (slotIndex == -1) return true;
        if (hands == null || (startEmpty && GetItemInSlot(slotIndex) == null)) return false;
        foreach (ItemEquipComponent hand in hands)
            if (hand != this && hand.Inventory == Inventory && hand.SelectedSlotIndex == slotIndex)
                return false;
        return true;
    }

    public bool SelectSlot(int slotIndex)
    {
        if (IsSpawned && !IsServer && !IsOwner) return false;
        if (refreshing || clearing || !isActiveAndEnabled || slotIndex < (AllowsEmptySelection ? -1 : 0) || slotIndex >= VisibleSlotCount)
        {
            if (debug) Log($"Selection rejected: slot {slotIndex}, available slots {VisibleSlotCount}, active {isActiveAndEnabled}.");
            return false;
        }
        if (hands.Length > 1 && IsSpawned && !IsServer)
        {
            SelectSlotRpc(slotIndex);
            return true;
        }
        if (!CanSelectSlot(slotIndex)) return false;
        if (debug) Log($"Selecting slot {slotIndex}; previous slot {SelectedSlotIndex}.");
        if (IsSpawned && !IsServer && SelectedSlotIndex != slotIndex)
        {
            awaitingSelection = true;
            previousSelectionSession = behaviourState.Value.Session;
        }
        SelectedSlotIndex = slotIndex;
        if (IsSpawned && !IsServer) SelectSlotRpc(slotIndex);
        RefreshHeldItem();
        return true;
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void SelectSlotRpc(int slot, RpcParams rpc = default)
    {
        if (rpc.Receive.SenderClientId == OwnerClientId) SelectSlot(slot);
    }

    private void RefreshHeldItem()
    {
        if (refreshing || clearing || !isActiveAndEnabled) return;
        ItemDataSO previousItem = heldItem;
        GameObject previousVisual = heldVisual;
        int previousSlot = heldSlotIndex;
        refreshing = true;
        try { RefreshHeldItemInternal(); }
        finally
        {
            refreshing = false;
            NotifyHeldItemChanged(previousItem, previousVisual, previousSlot);
        }
        if (IsServer) PublishBehaviourState();
        else ApplyBehaviourState(default, behaviourState.Value);
    }

    private void RefreshHeldItemInternal()
    {
        int slotCount = VisibleSlotCount;
        if (debug) Log($"Refreshing held item; selected slot {SelectedSlotIndex}, available slots {slotCount}.");
        SelectedSlotIndex = slotCount == 0 || (AllowsEmptySelection && (SelectedSlotIndex < 0 || SelectedSlotIndex >= slotCount))
            ? -1 : Mathf.Clamp(SelectedSlotIndex, 0, slotCount - 1);
        ItemDataSO item = GetSelectedItem();
        // Clear the off hand when its slot empties so a later pickup cannot equip itself.
        if (startEmpty && item == null && (!IsSpawned || IsServer)) SelectedSlotIndex = -1;
        if (IsSpawned && IsServer) selectedSlot.Value = SelectedSlotIndex;
        UItemFragEquip fragment = item != null ? FindEquipFragment(item) : null;
        GameObject visualPrefab = fragment?.GetVisualPrefab(mirrorHeldPose);
        if (item != null && item == heldItem && heldSlotIndex == SelectedSlotIndex
            && heldInstanceId == GetSelectedInstanceId()
            && (heldVisual != null || visualPrefab == null)) return;
        ClearHeldVisual();
        if (!IsSpawned || IsServer)
        {
            unchecked { equipmentSession++; }
            if (equipmentSession == 0) equipmentSession++;
        }
        if (!isActiveAndEnabled || item == null) return;
        if (visualPrefab != null)
        {
            Transform anchor = GetVisualAnchor();
            heldVisual = Instantiate(visualPrefab, anchor, false);
            fragment.ApplyVisualPose(heldVisual.transform, mirrorHeldPose);
        }
        heldItem = item;
        heldInstanceId = GetSelectedInstanceId();
        heldItemId = new FixedString64Bytes(item.NetworkId ?? string.Empty);
        heldSlotIndex = SelectedSlotIndex;
        try
        {
            if (item.fragments != null)
                foreach (UItemFragment candidate in item.fragments)
                    if (candidate is UItemFragBehaviour factory)
                    {
                        heldBehaviour = factory.CreateBehaviour(new ItemBehaviourContext(
                            this, inventory, item, heldSlotIndex, heldVisual));
                        heldBehaviour?.Equip();
                        break;
                    }
        }
        catch
        {
            ClearHeldVisual();
            throw;
        }
        if (debug) Log($"Equipped {item.name} from slot {heldSlotIndex}.");
    }

    private string heldInstanceId;

    private string GetSelectedInstanceId() =>
        inventory?.Items != null && inventory.Items.TryGetValue(SelectedSlotIndex, out InventorySlot slot)
            ? slot.InstanceId : null;

    private ItemDataSO GetSelectedItem() => GetItemInSlot(SelectedSlotIndex);

    private ItemDataSO GetItemInSlot(int slotIndex)
    {
        if (slotIndex < 0 || !IsInventoryAvailable() || inventory.Items == null) return null;
        return inventory.Items.TryGetValue(slotIndex, out InventorySlot slot)
            && slot != null && slot.Quantity > 0 ? slot.Item : null;
    }

    private static UItemFragEquip FindEquipFragment(ItemDataSO item)
    {
        if (item == null || item.fragments == null) return null;
        foreach (UItemFragment fragment in item.fragments)
        {
            if (fragment is UItemFragEquip equipFragment) return equipFragment;
        }
        return null;
    }

    private void ClearHeldVisual()
    {
        if (clearing) return;
        ItemDataSO previousItem = heldItem;
        GameObject previousVisual = heldVisual;
        int previousSlot = heldSlotIndex;
        clearing = true;
        try { ClearHeldVisualInternal(); }
        finally
        {
            clearing = false;
            if (!refreshing) NotifyHeldItemChanged(previousItem, previousVisual, previousSlot);
        }
    }

    private void NotifyHeldItemChanged(ItemDataSO previousItem, GameObject previousVisual, int previousSlot)
    {
        if (ReferenceEquals(previousItem, heldItem) && ReferenceEquals(previousVisual, heldVisual)
            && previousSlot == heldSlotIndex) return;
        if (HeldItemChanged == null) return;
        foreach (System.Action listener in HeldItemChanged.GetInvocationList()) Cleanup(listener);
    }

    private void ClearHeldVisualInternal()
    {
        // Detach first: callbacks can disable/destroy this component recursively.
        HeldRevision++;
        ItemBehaviour behaviour = heldBehaviour;
        queuedUse.Clear();
        networkUsePending = false;
        GameObject visual = heldVisual;
        heldBehaviour = null;
        heldVisual = null;
        heldItem = null;
        heldInstanceId = null;
        heldItemId = default;
        heldSlotIndex = -1;
        if (behaviour != null)
        {
            Cleanup(behaviour.CancelUse);
            Cleanup(behaviour.Unequip);
            Cleanup(behaviour.Dispose);
        }
        if (visual == null) return;
        visual.SetActive(false);
        if (Application.isPlaying) Destroy(visual);
        else DestroyImmediate(visual);
    }

    private void Cleanup(System.Action callback)
    {
        try { callback(); }
        catch (System.Exception exception) { UnityEngine.Debug.LogException(exception, this); }
    }

    private void Log(string message)
    {
        if (!debug) return;
        UnityEngine.Debug.Log($"[ItemEquipComponent] {message}", this);
    }

}

