using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace UnscriptedEngine.UI
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RectTransform))]
    [AddComponentMenu("UnscriptedEngine/UI/RadialMenuButton")]
    public sealed class RadialMenuButton : MonoBehaviour
    {
        [SerializeField, Tooltip("Button that receives pointer clicks and EventSystem navigation and submit.")]
        private Button button;
        [SerializeField, Tooltip("Optional Image for the option icon. Leave raycasts off on this graphic.")]
        private Image icon;
        [SerializeField, Tooltip("Optional separate Image for per-option background art. It can sit over a prefab's decorative surface.")]
        private Image spriteBackground;
        [SerializeField, Tooltip("Optional text label. Empty option labels hide this graphic.")]
        private TMP_Text label;
        [SerializeField, Tooltip("Keep icon sprites at their original aspect ratio within the icon rectangle.")]
        private bool preserveIconAspect = true;

        private Action<string> selected;
        private string optionId;
        private bool bound;

        public RectTransform Rect => (RectTransform)transform;
        public Button Control => button;
        public string OptionId => optionId;

        internal void Bind(RadialMenuOption option, Action<string> onSelected)
        {
            Unbind();
            optionId = option.Id;
            selected = onSelected;
            button.interactable = option.Interactable;
            if (icon != null)
            {
                icon.sprite = option.Icon;
                icon.preserveAspect = preserveIconAspect;
                icon.enabled = option.Icon != null;
            }
            if (spriteBackground != null && option.Background != null)
            {
                spriteBackground.sprite = option.Background;
                spriteBackground.enabled = true;
            }
            if (label != null)
            {
                label.text = option.Label;
                label.enabled = !string.IsNullOrEmpty(option.Label);
            }
            button.onClick.AddListener(SelectOption);
            bound = true;
        }

        internal void Unbind()
        {
            if (bound && button != null) button.onClick.RemoveListener(SelectOption);
            bound = false;
            selected = null;
        }

        private void OnDestroy() => Unbind();

        private void SelectOption()
        {
            if (button.isActiveAndEnabled && button.IsInteractable()) selected?.Invoke(optionId);
        }
    }
}
