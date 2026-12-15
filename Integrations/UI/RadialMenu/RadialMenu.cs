using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace UnscriptedEngine.UI
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RectTransform))]
    [AddComponentMenu("UnscriptedEngine/UI/RadialMenu")]
    public sealed class RadialMenu : MonoBehaviour
    {
        [Header("Composition")]
        [SerializeField, Tooltip("Child CanvasGroup containing the visual content and all buttons. The menu controls its visibility and input.")]
        private CanvasGroup content;
        [SerializeField, Tooltip("Radial layout on the container reserved for spawned buttons, under Content.")]
        private RadialMenuLayout layout;
        [SerializeField, Tooltip("Default button prefab. Individual options can supply a different RadialMenuButton prefab.")]
        private RadialMenuButton buttonPrefab;
        [SerializeField, Tooltip("Optional entrance and exit effects. Leave the UIAnimGroup's Interaction Group empty so this menu owns input.")]
        private UIAnimGroup transition;

        [Header("Options")]
        [SerializeField, Tooltip("Options in placement order. Gameplay can replace the list with SetOptions.")]
        private List<RadialMenuOption> options = new();
        [SerializeField, Tooltip("Invoked with the option's stable ID when a button is activated.")]
        private UnityEvent<string> onOptionSelected = new();

        [Header("Presentation")]
        [SerializeField, Tooltip("Optional Image for background art, separate from any decorative material.")]
        private Image backgroundImage;
        [SerializeField, Tooltip("Sprite behind the ring. Empty hides the background art Image.")]
        private Sprite backgroundSprite;
        [SerializeField, Tooltip("Tint applied to the background art sprite.")]
        private Color backgroundTint = Color.white;
        [SerializeField, Tooltip("Optional Image for center artwork.")]
        private Image centerImage;
        [SerializeField, Tooltip("Sprite at the center of the menu. Empty hides the center art Image.")]
        private Sprite centerSprite;
        [SerializeField, Tooltip("Tint applied to the center art sprite.")]
        private Color centerTint = Color.white;
        [SerializeField, Tooltip("Optional text component for the center title.")]
        private TMP_Text titleLabel;
        [SerializeField, Tooltip("Title displayed in the center. Empty hides the text.")]
        private string title;

        [Header("Interaction")]
        [SerializeField, Tooltip("Open the menu on its first activation.")]
        private bool startsOpen = true;
        [SerializeField, Tooltip("Close the menu before invoking On Option Selected.")]
        private bool closeOnSelection;
        [SerializeField, Tooltip("Focus a button on opening for keyboard or gamepad navigation.")]
        private bool selectOnOpen = true;
        [SerializeField, Tooltip("Option to focus on opening. Empty or unavailable falls back to the first navigable button.")]
        private string initialSelectionId;
        [SerializeField, Tooltip("Restore the previous EventSystem selection on closing if the menu still owns focus.")]
        private bool restorePreviousSelection = true;

        private readonly List<RadialMenuButton> buttons = new();
        private bool? requestedOpen;
        private bool optionsDirty = true;
        private GameObject previousSelection;
        private Coroutine pendingEntrance;

        public bool IsOpen => requestedOpen ?? startsOpen;
        public UnityEvent<string> OnOptionSelected => onOptionSelected;

        private bool HasComposition => content != null && content.transform != transform &&
            content.transform.IsChildOf(transform) && layout != null && layout.transform.IsChildOf(content.transform);
        private bool HasTransition => transition != null && transition.isActiveAndEnabled;

        private void OnEnable()
        {
            if (!HasComposition)
            {
                Debug.LogWarning("RadialMenu needs a child Content CanvasGroup and a RadialMenuLayout within it.", this);
                return;
            }
            if (transition != null) transition.Completed += FinishVisibility;
            if (optionsDirty) RefreshOptions();
            if (IsOpen && transition != null && transition.enabled)
            {
                FinishVisibility(false);
                pendingEntrance = StartCoroutine(ShowAfterEnable());
            }
            else if (IsOpen) ShowContent();
            else FinishVisibility(false);
        }

        private void Start()
        {
            if (HasComposition && IsOpen && content.interactable && selectOnOpen &&
                EventSystem.current != null && EventSystem.current.currentSelectedGameObject == null)
                SelectButton(initialSelectionId);
        }

        private void OnDisable()
        {
            CancelPendingEntrance();
            if (transition != null)
            {
                transition.Completed -= FinishVisibility;
                transition.Stop();
            }
            if (!HasComposition) return;
            SetInteraction(false);
            ReleaseSelection();
        }

        public void Open() => SetOpen(true);
        public void Close() => SetOpen(false);
        public void Toggle() => SetOpen(!IsOpen);

        public void SetOpen(bool open)
        {
            if (IsOpen == open) return;
            requestedOpen = open;
            if (!isActiveAndEnabled || !HasComposition) return;
            CancelPendingEntrance();
            if (open)
            {
                ShowContent();
                return;
            }
            SetInteraction(false);
            ReleaseSelection();
            if (content.gameObject.activeSelf && HasTransition) transition.Hide();
            else FinishVisibility(false);
        }

        public void SetOptions(IEnumerable<RadialMenuOption> newOptions)
        {
            options = newOptions == null ? new List<RadialMenuOption>() : new List<RadialMenuOption>(newOptions);
            optionsDirty = true;
            if (isActiveAndEnabled && HasComposition) RefreshOptions();
        }

        public void SetTitle(string newTitle)
        {
            title = newTitle;
            if (titleLabel == null) return;
            titleLabel.text = title;
            titleLabel.enabled = !string.IsNullOrEmpty(title);
        }

        private void RefreshOptions()
        {
            EventSystem events = EventSystem.current;
            GameObject current = events != null ? events.currentSelectedGameObject : null;
            bool restoreMenuFocus = OwnsSelection(current) && !events.alreadySelecting;
            string focusedId = restoreMenuFocus ? current.GetComponentInParent<RadialMenuButton>()?.OptionId : null;
            if (restoreMenuFocus) events.SetSelectedGameObject(null);
            foreach (RadialMenuButton oldButton in buttons)
            {
                if (oldButton == null) continue;
                oldButton.Unbind();
                oldButton.gameObject.SetActive(false);
                Destroy(oldButton.gameObject);
            }
            buttons.Clear();
            ApplySprite(backgroundImage, backgroundSprite, backgroundTint);
            ApplySprite(centerImage, centerSprite, centerTint);
            SetTitle(title);
            HashSet<string> optionIds = new(System.StringComparer.Ordinal);
            foreach (RadialMenuOption option in options)
            {
                if (option == null || !option.Visible) continue;
                RadialMenuButton prefab = ResolveButtonPrefab(option, optionIds);
                if (prefab == null)
                {
                    Debug.LogWarning($"RadialMenu skipped option '{option.Id}'. Assign a unique ID and a prefab wired to its own Button.", this);
                    continue;
                }
                RadialMenuButton instance = Instantiate(prefab, layout.transform, false);
                instance.Bind(option, HandleSelection);
                instance.gameObject.SetActive(true);
                buttons.Add(instance);
            }
            optionsDirty = false;
            if (restoreMenuFocus && IsOpen && content.interactable) SelectButton(focusedId ?? initialSelectionId);
        }

        private RadialMenuButton ResolveButtonPrefab(RadialMenuOption option, HashSet<string> optionIds)
        {
            RadialMenuButton prefab = option.ButtonPrefab != null ? option.ButtonPrefab : buttonPrefab;
            return prefab != null && prefab.Control != null && prefab.Control.transform.IsChildOf(prefab.transform) &&
                !string.IsNullOrWhiteSpace(option.Id) && optionIds.Add(option.Id) ? prefab : null;
        }

        private static void ApplySprite(Image image, Sprite sprite, Color tint)
        {
            if (image == null) return;
            image.sprite = sprite;
            image.color = tint;
            image.enabled = sprite != null;
        }

        private void HandleSelection(string id)
        {
            if (!isActiveAndEnabled || !IsOpen || !content.interactable) return;
            if (closeOnSelection) Close();
            onOptionSelected.Invoke(id);
        }

        private IEnumerator ShowAfterEnable()
        {
            // The animation group and its members may enable after the menu.
            yield return null;
            pendingEntrance = null;
            ShowContent();
        }

        private void CancelPendingEntrance()
        {
            if (pendingEntrance == null) return;
            StopCoroutine(pendingEntrance);
            pendingEntrance = null;
        }

        private void ShowContent()
        {
            bool wasVisible = content.gameObject.activeSelf;
            SetInteraction(false);
            content.gameObject.SetActive(true);
            if (HasTransition)
            {
                if (!wasVisible) transition.HideImmediately();
                transition.Show();
            }
            else FinishVisibility(true);
        }

        private void FinishVisibility(bool visible)
        {
            SetInteraction(visible);
            if (!visible) content.gameObject.SetActive(false);
            else if (selectOnOpen) SelectButton(initialSelectionId);
        }

        private void SetInteraction(bool enabled)
        {
            content.interactable = enabled;
            content.blocksRaycasts = enabled;
        }

        private void SelectButton(string preferredId)
        {
            EventSystem events = EventSystem.current;
            if (events == null || events.alreadySelecting) return;
            RadialMenuButton target = null;
            foreach (RadialMenuButton entry in buttons)
            {
                if (entry == null || !entry.Control.IsActive() || !entry.Control.IsInteractable() ||
                    entry.Control.navigation.mode == Navigation.Mode.None) continue;
                if (target == null) target = entry;
                if (entry.OptionId != preferredId) continue;
                target = entry;
                break;
            }
            if (target == null) return;
            GameObject current = events.currentSelectedGameObject;
            if (current != null && !OwnsSelection(current)) previousSelection = current;
            events.SetSelectedGameObject(target.Control.gameObject);
        }

        private bool OwnsSelection(GameObject selection) =>
            selection != null && selection.transform.IsChildOf(layout.transform);

        private void ReleaseSelection()
        {
            EventSystem events = EventSystem.current;
            if (events != null && !events.alreadySelecting && OwnsSelection(events.currentSelectedGameObject))
                events.SetSelectedGameObject(restorePreviousSelection && previousSelection != null &&
                    previousSelection.activeInHierarchy ? previousSelection : null);
            previousSelection = null;
        }

#if UNITY_EDITOR
        private void OnDrawGizmosSelected()
        {
            if (Application.isPlaying || layout == null) return;
            List<RadialMenuButton> preview = new();
            HashSet<string> previewIds = new(System.StringComparer.Ordinal);
            foreach (RadialMenuOption option in options)
            {
                if (option == null || !option.Visible) continue;
                RadialMenuButton prefab = ResolveButtonPrefab(option, previewIds);
                if (prefab != null) preview.Add(prefab);
            }
            RectTransform root = (RectTransform)layout.transform;
            Matrix4x4 oldMatrix = Gizmos.matrix;
            Color oldColor = Gizmos.color;
            Gizmos.color = new Color(0.77f, 0.85f, 0.91f);
            for (int index = 0; index < preview.Count; index++)
            {
                layout.GetPlacement(index, preview.Count, out Vector2 position, out Quaternion rotation);
                Vector2 size = layout.GetButtonSize(preview[index].Rect);
                Gizmos.matrix = root.localToWorldMatrix * Matrix4x4.TRS(root.rect.center + position, rotation, Vector3.one);
                Gizmos.DrawWireCube(Vector2.Scale(new Vector2(0.5f, 0.5f) - preview[index].Rect.pivot, size), size);
            }
            Gizmos.matrix = oldMatrix;
            Gizmos.color = oldColor;
        }
#endif
    }
}
