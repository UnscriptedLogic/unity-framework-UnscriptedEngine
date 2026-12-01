using System;
using System.Collections.Generic;
using UnscriptedEngine.Item;
using UnscriptedEngine.Saving;
using UnityEngine;

namespace UnscriptedEngine
{
    /// <summary>Persists a fixed set of inventories together. Keys are stable IDs assigned by the caller.</summary>
    public sealed class InventorySaveModule : ISaveModule
    {
        [Serializable] private sealed class Document { public Contents[] inventories; }
        [Serializable] private sealed class Contents { public string key; public Entry[] entries; }
        [Serializable] private sealed class Entry
        {
            public int slot;
            public string item;
            public int quantity;
            public string instanceId;
            public string instanceState;
        }

        private readonly Dictionary<string, UInventoryComponent> bindings = new Dictionary<string, UInventoryComponent>();
        public string Id { get; }
        public int Version => 2;

        public InventorySaveModule(string id, IReadOnlyDictionary<string, UInventoryComponent> inventories)
        {
            Id = id;
            HashSet<UInventoryComponent> unique = new HashSet<UInventoryComponent>();
            foreach (KeyValuePair<string, UInventoryComponent> pair in inventories)
            {
                if (string.IsNullOrWhiteSpace(pair.Key) || pair.Value == null || !unique.Add(pair.Value))
                    throw new ArgumentException("An inventory needs one stable save key.");
                bindings.Add(pair.Key, pair.Value);
            }
        }

        public string Capture(ISaveSerializer serializer)
        {
            List<Contents> captured = new List<Contents>();
            foreach (KeyValuePair<string, UInventoryComponent> pair in bindings)
            {
                if (!pair.Value.CanRestoreContents) throw new InvalidOperationException("Inventory save requires authority and initialization.");
                List<Entry> entries = new List<Entry>();
                foreach (KeyValuePair<int, InventorySlot> entry in pair.Value.Items)
                {
                    InventorySlot slot = entry.Value;
                    if (string.IsNullOrEmpty(slot.Item.NetworkId) || ItemNetworkCatalog.Resolve(slot.Item.NetworkId) != slot.Item)
                        throw new InvalidOperationException("Cannot save an item missing from the catalog.");
                    entries.Add(new Entry { slot = entry.Key, item = slot.Item.NetworkId, quantity = slot.Quantity,
                        instanceId = slot.InstanceId, instanceState = slot.InstanceState });
                }
                captured.Add(new Contents { key = pair.Key, entries = entries.ToArray() });
            }
            return serializer.Serialize(new Document { inventories = captured.ToArray() });
        }

        public Action PrepareRestore(string payload, int version, ISaveSerializer serializer)
        {
            // Old project saves with no inventory section leave current starting items in place.
            if (payload == null) return () => { };
            if (version != 1 && version != Version) throw new ArgumentException("Unsupported inventory save version.");
            Document data = serializer.Deserialize<Document>(payload);
            Dictionary<UInventoryComponent, Dictionary<int, InventorySlot>> staged = new();
            HashSet<string> identities = new HashSet<string>(StringComparer.Ordinal);
            if (data.inventories == null || data.inventories.Length > bindings.Count)
                throw new ArgumentException("Invalid inventory save.");
            foreach (Contents section in data.inventories)
            {
                if (section?.key == null || !bindings.TryGetValue(section.key, out UInventoryComponent inventory) ||
                    !inventory.CanRestoreContents || staged.ContainsKey(inventory) || section.entries == null ||
                    section.entries.Length > inventory.InventorySize)
                    throw new ArgumentException("Invalid inventory binding or capacity.");
                Dictionary<int, InventorySlot> contents = new();
                HashSet<int> reserved = new HashSet<int>();
                HashSet<ItemDataSO> singular = new HashSet<ItemDataSO>();
                foreach (Entry entry in section.entries)
                    if (entry == null || entry.slot < 0 || entry.slot >= inventory.InventorySize || !reserved.Add(entry.slot))
                        throw new ArgumentException("Invalid or duplicate saved slot.");
                foreach (Entry entry in section.entries)
                {
                    if (entry == null || entry.slot < 0 || entry.slot >= inventory.InventorySize || entry.quantity < 1 ||
                        contents.ContainsKey(entry.slot) || string.IsNullOrEmpty(entry.item))
                        throw new ArgumentException("Invalid saved slot.");
                    ItemDataSO item = ItemNetworkCatalog.Resolve(entry.item);
                    if (item == null) throw new ArgumentException("Unknown saved item.");
                    bool individual = ItemInstanceState.Find(item) != null;
                    if (UInventoryComponent.IsForceSingular(item) &&
                        (!singular.Add(item) || entry.quantity > UInventoryComponent.GetStackCapacity(item)))
                        throw new ArgumentException("Invalid saved quantity for singular item.");
                    if (!individual && entry.quantity > UInventoryComponent.GetStackCapacity(item))
                        throw new ArgumentException("Saved stack exceeds capacity.");
                    bool modernInstance = !string.IsNullOrEmpty(entry.instanceId);
                    if (modernInstance)
                    {
                        if (entry.quantity != 1 || !Guid.TryParseExact(entry.instanceId, "N", out Guid id) || id.ToString("N") != entry.instanceId ||
                            !identities.Add(entry.instanceId) || !ItemInstanceState.IsValid(item, entry.instanceState))
                            throw new ArgumentException("Invalid or duplicate saved instance.");
                        contents.Add(entry.slot, new InventorySlot(item, 1, entry.instanceId, entry.instanceState));
                    }
                    else
                    {
                        if (!string.IsNullOrEmpty(entry.instanceState)) throw new ArgumentException("Saved state has no instance identity.");
                        if (individual && entry.quantity > inventory.InventorySize - reserved.Count + 1)
                            throw new ArgumentException("Insufficient slots to migrate a legacy weapon stack.");
                        contents.Add(entry.slot, InventorySlot.Create(item, individual ? 1 : entry.quantity));
                        for (int copy = 1, index = 0; individual && copy < entry.quantity; copy++, index++)
                        {
                            while (reserved.Contains(index)) index++;
                            reserved.Add(index);
                            contents.Add(index, InventorySlot.Create(item, 1));
                        }
                    }
                }
                staged.Add(inventory, contents);
            }
            return () =>
            {
                foreach (UInventoryComponent inventory in staged.Keys)
                    if (!inventory.CanRestoreContents) throw new InvalidOperationException("Inventory is no longer available.");
                foreach (UInventoryComponent inventory in UnityEngine.Object.FindObjectsByType<UInventoryComponent>(FindObjectsInactive.Include))
                    if (!staged.ContainsKey(inventory))
                        foreach (string id in identities)
                            if (inventory.ContainsInstance(id)) throw new InvalidOperationException("Saved item already exists in another inventory.");
                foreach (UWorldItem pickup in UnityEngine.Object.FindObjectsByType<UWorldItem>(FindObjectsInactive.Include))
                    if (identities.Contains(pickup.CarriedInstanceId)) throw new InvalidOperationException("Saved item already exists as a pickup.");
                foreach (KeyValuePair<UInventoryComponent, Dictionary<int, InventorySlot>> entry in staged)
                    entry.Key.ReplaceSavedContents(entry.Value);
                foreach (UInventoryComponent inventory in staged.Keys) inventory.NotifyRestoredContents();
            };
        }
    }
}
