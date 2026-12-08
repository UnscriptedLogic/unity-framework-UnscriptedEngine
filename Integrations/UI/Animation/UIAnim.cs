using System;
using UnityEngine;
using UnityEngine.Scripting.APIUpdating;

namespace UnscriptedEngine.UI
{
    /// <summary>One UI visual's interruptible move, scale and alpha transition.</summary>
    [MovedFrom(true, "UnscriptedEngine.Prototypes.UIAnims", "UnscriptedEngine.Prototypes.UIAnims")]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RectTransform), typeof(CanvasGroup))]
    public sealed class UIAnim : UIAnimComponent
    {
        [SerializeField]
        [Tooltip("Local UI offset from the resting pose at the start of an entrance.")]
        private Vector2 enterOffset = new Vector2(-80f, 0f);
        [SerializeField]
        [Tooltip("Local UI offset from the resting pose at the end of an exit.")]
        private Vector2 exitOffset = new Vector2(80f, 0f);
        [SerializeField]
        [Range(0f, 1f)]
        [Tooltip("CanvasGroup alpha at the hidden pose. Use one for a solid moving wipe.")]
        private float hiddenAlpha;
        [SerializeField]
        [Min(0f)]
        [Tooltip("Hidden scale relative to the resting local scale; one preserves size.")]
        private float hiddenScale = 1f;
        [Header("Debug")]
        [SerializeField]
        [Tooltip("Show resting bounds and labeled entrance/exit offsets when selected.")]
        private bool showGizmos;

        private RectTransform target;
        private CanvasGroup group;
        private Vector2 restPosition;
        private Vector3 restScale;
        private float restAlpha;
        private Vector2 startPosition;
        private Vector2 endPosition;
        private Vector3 startScale;
        private Vector3 endScale;
        private float startAlpha;
        private float endAlpha;
        public event Action<UIAnim, bool> Completed;

        public Vector2 EnterOffset { get => enterOffset; set => enterOffset = value; }
        public Vector2 ExitOffset { get => exitOffset; set => exitOffset = value; }
        public float HiddenAlpha { get => hiddenAlpha; set => hiddenAlpha = Mathf.Clamp01(value); }
        public float HiddenScale { get => hiddenScale; set => hiddenScale = Mathf.Max(0f, value); }

        protected override void CapturePose()
        {
            target = (RectTransform)transform;
            group = GetComponent<CanvasGroup>();
            CachePositionEffects();
            restPosition = AnimatedPosition;
            restScale = target.localScale;
            restAlpha = group.alpha;
        }

        protected override void PrepareTransition(bool visible)
        {
            startPosition = AnimatedPosition;
            startScale = target.localScale;
            startAlpha = group.alpha;
            endPosition = visible ? restPosition : restPosition + exitOffset;
            endScale = visible ? restScale : restScale * hiddenScale;
            endAlpha = visible ? restAlpha : hiddenAlpha;
        }

        protected override void ApplyEntrancePose()
        {
            AnimatedPosition = restPosition + enterOffset;
            target.localScale = restScale * hiddenScale;
            group.alpha = hiddenAlpha;
        }

        protected override void ApplyEndPose()
        {
            AnimatedPosition = endPosition;
            target.localScale = endScale;
            group.alpha = endAlpha;
        }

        protected override void SamplePose(float value)
        {
            AnimatedPosition = Vector2.LerpUnclamped(startPosition, endPosition, value);
            target.localScale = Vector3.LerpUnclamped(startScale, endScale, value);
            group.alpha = Mathf.Clamp01(Mathf.LerpUnclamped(startAlpha, endAlpha, value));
        }

        protected override void OnCompleted(bool visible) => Completed?.Invoke(this, visible);

        protected override void ApplyRestPose()
        {
            if (target != null) { AnimatedPosition = restPosition; target.localScale = restScale; }
            if (group != null) group.alpha = restAlpha;
        }

        private void OnDrawGizmosSelected()
        {
            if (!showGizmos) return;
            RectTransform rect = (RectTransform)transform;
            Vector3 origin = rect.position;
            Vector3 entrance = origin + rect.TransformVector(enterOffset);
            Vector3 exit = origin + rect.TransformVector(exitOffset);
            Gizmos.color = Color.cyan;
            Gizmos.DrawLine(origin, entrance);
            Gizmos.color = Color.yellow;
            Gizmos.DrawLine(origin, exit);
            Vector3[] corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            for (int index = 0; index < 4; index++) Gizmos.DrawLine(corners[index], corners[(index + 1) % 4]);
#if UNITY_EDITOR
            UnityEditor.Handles.Label(entrance, "UIAnim entrance");
            UnityEditor.Handles.Label(exit, "UIAnim exit");
#endif
        }
    }
}
