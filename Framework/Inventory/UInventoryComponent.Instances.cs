using System;
using System.Collections.Generic;
using UnscriptedEngine.Item;

namespace UnscriptedEngine
{
    public partial class UInventoryComponent
    {
        /// <summary>Edits by durable identity, on the server or offline only.</summary>
        public bool TrySetInstanceState(string instanceId, string state)
        {
            if (!CanMutate || publishingChanges || slots == null || string.IsNullOrEmpty(instanceId)) return false;
            int index = -1;
            InventorySlot current = null;
            foreach (KeyValuePair<int, InventorySlot> pair in slots)
            {
                if (pair.Value.InstanceId != instanceId) continue;
                index = pair.Key;
                current = pair.Value;
                break;
            }
            if (current == null || !ItemInstanceState.IsValid(current.Item, state)) return false;
            slots[index] = new InventorySlot(current.Item, 1, instanceId, state);
            PublishChanged();
            return true;
        }

        internal bool TryAcceptPickup(InventorySlot pickup)
        {
            if (pickup.InstanceId == null) return TryAddItem(pickup.Item, pickup.Quantity).Success;
            if (!CanMutate || publishingChanges || slots == null || pickup.Quantity != 1 ||
                !ItemInstanceState.IsValid(pickup.Item, pickup.InstanceState) ||
                IsSpawned && ItemNetworkCatalog.Resolve(pickup.Item.NetworkId) != pickup.Item ||
                ContainsInstance(pickup.InstanceId)) return false;
            OperationResult result = PlanAddItem(pickup.Item, 1, out _, false);
            if (!result.Success) return false;
            slots.Add(result.SlotIndex, pickup);
            PublishChanged(() => EventBus.PublishNotification(new EB_InventoryAddedItem
            {
                Inventory = this, ItemAdded = pickup.Item, SlotIndex = result.SlotIndex, Quantity = 1
            }));
            return true;
        }

        internal bool CanRestoreContents => CanMutate && !publishingChanges && slots != null;

        internal void ReplaceSavedContents(Dictionary<int, InventorySlot> contents)
        {
            slots.Clear();
            foreach (KeyValuePair<int, InventorySlot> entry in contents) slots.Add(entry.Key, entry.Value);
        }

        internal void NotifyRestoredContents() => PublishChanged();

        internal bool ContainsInstance(string id)
        {
            if (slots == null) return false;
            foreach (InventorySlot slot in slots.Values)
                if (slot.InstanceId == id) return true;
            return false;
        }
    }
}
