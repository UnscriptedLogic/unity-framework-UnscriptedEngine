using System;
using System.Collections.Generic;

namespace UnscriptedEngine.Item
{
    public enum ItemTouchActionKind
    {
        Button,
        Toggle,
        Hold
    }

    /// <summary>
    /// Declarative contextual touch action exposed by an equipped ItemBehaviour
    /// so mobile HUDs can surface extra tool controls without depending on concrete item types.
    /// </summary>
    public readonly struct ItemTouchAction
    {
        public ItemTouchAction(
            string id,
            string label,
            Action<bool> onInput,
            ItemTouchActionKind kind = ItemTouchActionKind.Button,
            bool isActive = false,
            bool isEnabled = true)
        {
            Id = id ?? string.Empty;
            Label = label ?? string.Empty;
            OnInput = onInput;
            Kind = kind;
            IsActive = isActive;
            IsEnabled = isEnabled;
        }

        public string Id { get; }
        public string Label { get; }
        public ItemTouchActionKind Kind { get; }
        public bool IsActive { get; }
        public bool IsEnabled { get; }
        public Action<bool> OnInput { get; }
    }

    /// <summary>
    /// Optional interface for ItemBehaviour subclasses that use extra keyboard/mouse shortcuts
    /// (such as catalogue toggles, mode switches, or secondary tool keys) so touch HUDs can
    /// dynamically instantiate matching buttons while the item is equipped.
    /// </summary>
    public interface IItemTouchActionProvider
    {
        void CollectTouchActions(List<ItemTouchAction> actions);
    }
}
