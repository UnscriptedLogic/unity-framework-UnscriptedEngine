using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace UnscriptedEngine.UI
{
    [AddComponentMenu("UnscriptedEngine/UI/Layout/RadialMenuLayout")]
    public sealed class RadialMenuLayout : LayoutGroup
    {
        public enum ButtonRotation { Upright, Radial, Tangential }

        [SerializeField, Min(0), Tooltip("Distance from the ring center to each button pivot, in canvas units.")]
        private float radius = 170f;
        [SerializeField, Tooltip("Offset of the ring center from the center of this RectTransform, in canvas units.")]
        private Vector2 centerOffset;
        [SerializeField, Range(0, 360), Tooltip("First button bearing in degrees. Zero is up. Positive angles turn clockwise.")]
        private float startAngle;
        [SerializeField, Range(0, 360), Tooltip("Angle covered by the ordered buttons. A partial arc includes both endpoints. A full ring leaves one button gap between the last and first.")]
        private float arcSpan = 360f;
        [SerializeField, Tooltip("Place successive buttons clockwise from the start. Clear to go counterclockwise.")]
        private bool clockwise = true;
        [SerializeField, Tooltip("Keep buttons upright, point their top away from the center, or turn their top along the direction of travel.")]
        private ButtonRotation buttonRotation;
        [SerializeField, Tooltip("Give every button the same dimensions. Clear to use each prefab's authored size.")]
        private bool overrideButtonSize;
        [SerializeField, Tooltip("Shared width and height in canvas units when Override Button Size is enabled.")]
        private Vector2 buttonSize = new Vector2(96f, 72f);

        internal float RadiusMultiplier { get; private set; } = 1f;
        private IReadOnlyList<float> buttonRadii;

        public void GetPlacement(int index, int count, out Vector2 position, out Quaternion rotation)
        {
            float bearing = GetBearing(index, count);
            position = GetPosition(bearing, index);
            float angle = buttonRotation == ButtonRotation.Upright ? 0f : -bearing;
            if (buttonRotation == ButtonRotation.Tangential) angle -= clockwise ? 90f : -90f;
            rotation = Quaternion.Euler(0f, 0f, angle);
        }

        private float GetBearing(int index, int count)
        {
            float span = Mathf.Clamp(arcSpan, 0f, 360f);
            int intervals = span >= 360f ? count : count - 1;
            float direction = clockwise ? 1f : -1f;
            return startAngle + direction * span * index / Mathf.Max(1, intervals);
        }

        internal float GetButtonRadiusMultiplier(int index) => buttonRadii != null && buttonRadii.Count > 0
            ? buttonRadii[Mathf.Min(index, buttonRadii.Count - 1)]
            : RadiusMultiplier;

        private Vector2 GetPosition(float bearing, int index)
        {
            float radians = bearing * Mathf.Deg2Rad;
            float distance = Mathf.Max(0f, radius) * Mathf.Max(0f, GetButtonRadiusMultiplier(index));
            return centerOffset + new Vector2(Mathf.Sin(radians), Mathf.Cos(radians)) * distance;
        }

        internal int RefreshButtonLayout()
        {
            CalculateLayoutInputHorizontal();
            SetLayoutHorizontal();
            return rectChildren.Count;
        }

        internal void SetRadiusProfile(float multiplier, IReadOnlyList<float> perButton = null)
        {
            multiplier = Mathf.Max(0f, multiplier);
            if (perButton == null && buttonRadii == null && RadiusMultiplier == multiplier) return;
            RadiusMultiplier = multiplier;
            buttonRadii = perButton;
            if (!isActiveAndEnabled) return;
            // Only the positions change during animation. Normal layout passes handle child and size changes.
            for (int index = 0; index < rectChildren.Count; index++)
            {
                RectTransform child = rectChildren[index];
                if (child != null && child.parent == rectTransform && child.gameObject.activeInHierarchy)
                    child.anchoredPosition3D = GetPosition(GetBearing(index, rectChildren.Count), index);
            }
        }

        public Vector2 GetButtonSize(RectTransform button)
        {
            return overrideButtonSize
                ? new Vector2(Mathf.Max(1f, buttonSize.x), Mathf.Max(1f, buttonSize.y))
                : button.rect.size;
        }

        public override void CalculateLayoutInputVertical() { }

        public override void SetLayoutHorizontal()
        {
            m_Tracker.Clear();
            for (int index = 0; index < rectChildren.Count; index++)
            {
                RectTransform child = rectChildren[index];
                GetPlacement(index, rectChildren.Count, out Vector2 position, out Quaternion rotation);
                Vector2 size = GetButtonSize(child);
                m_Tracker.Add(this, child, DrivenTransformProperties.Anchors | DrivenTransformProperties.AnchoredPosition3D |
                    DrivenTransformProperties.Rotation | DrivenTransformProperties.SizeDelta);
                child.anchorMin = child.anchorMax = new Vector2(0.5f, 0.5f);
                child.sizeDelta = size;
                child.anchoredPosition3D = position;
                child.localRotation = rotation;
            }
        }

        public override void SetLayoutVertical() { }
    }
}
