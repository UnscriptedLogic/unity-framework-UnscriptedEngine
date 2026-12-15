using System;
using UnityEngine;

namespace UnscriptedEngine.UI
{
    [Serializable]
    public sealed class RadialMenuOption
    {
        [SerializeField, Tooltip("Unique ID sent to the selection callback. Keep it stable when the label changes.")]
        private string id;
        [SerializeField, Tooltip("Optional text shown on the button.")]
        private string label;
        [SerializeField, Tooltip("Sprite shown in the prefab's icon Image. Empty hides that Image.")]
        private Sprite icon;
        [SerializeField, Tooltip("Optional sprite displayed in the prefab's dedicated background Image. Empty keeps the prefab art.")]
        private Sprite background;
        [SerializeField, Tooltip("Optional button prefab for this option. Empty uses the menu's default button prefab.")]
        private RadialMenuButton buttonPrefab;
        [SerializeField, Tooltip("Include this option in the ring. Hidden options take up no space.")]
        private bool visible = true;
        [SerializeField, Tooltip("Allow the button to be selected. Disabled options still take up a space in the ring.")]
        private bool interactable = true;

        public string Id => id;
        public string Label => label;
        public Sprite Icon => icon;
        public Sprite Background => background;
        public RadialMenuButton ButtonPrefab => buttonPrefab;
        public bool Visible => visible;
        public bool Interactable => interactable;

        public RadialMenuOption(string id, string label = null, Sprite icon = null, Sprite background = null,
            RadialMenuButton buttonPrefab = null, bool visible = true, bool interactable = true)
        {
            this.id = id;
            this.label = label;
            this.icon = icon;
            this.background = background;
            this.buttonPrefab = buttonPrefab;
            this.visible = visible;
            this.interactable = interactable;
        }
    }
}
