namespace UnscriptedEngine
{
    // Immutable runtime snapshot. Inventory operations replace it when quantity changes.
    public sealed class InventorySlot
    {
        public ItemDataSO Item { get; }
        public int Quantity { get; }
        public string InstanceId { get; }
        // Instance payload stays on the authority. Clients receive identity for equip/session checks.
        public string InstanceState { get; }

        public InventorySlot(ItemDataSO item, int quantity)
            : this(item, quantity, null, null) { }

        internal InventorySlot(ItemDataSO item, int quantity, string instanceId, string instanceState)
        {
            Item = item;
            Quantity = quantity;
            InstanceId = instanceId;
            InstanceState = instanceState;
        }
        internal static InventorySlot Create(ItemDataSO item, int quantity)
        {
            IItemInstanceState codec = ItemInstanceState.Find(item);
            if (codec == null) return new InventorySlot(item, quantity);
            if (quantity != 1) throw new System.InvalidOperationException("Instance items occupy one slot each.");
            string state = codec.CreateState(item);
            if (!ItemInstanceState.IsValid(item, state))
                throw new System.InvalidOperationException($"Invalid instance defaults for {item.name}.");
            return new InventorySlot(item, 1, System.Guid.NewGuid().ToString("N"), state);
        }
    }
}
