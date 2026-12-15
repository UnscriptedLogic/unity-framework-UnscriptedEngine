using System.Collections.Generic;
using UnityEngine;

namespace UnscriptedEngine.UI
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RadialMenuLayout))]
    [AddComponentMenu("UnscriptedEngine/UI/Animation/UIAnimRadialSpread")]
    public sealed class UIAnimRadialSpread : UIAnimComponent
    {
        [SerializeField, Range(0f, 1f)]
        [Tooltip("Fraction of the resting ring radius while hidden. Zero gathers all buttons at the layout's center offset.")]
        private float hiddenRadiusFraction;
        [SerializeField, Min(0f), Tooltip("Seconds between consecutive buttons when opening, in layout order.")]
        private float enterStagger;
        [SerializeField, Min(0f), Tooltip("Seconds between consecutive buttons when closing.")]
        private float exitStagger;
        [SerializeField, Tooltip("Gather the buttons in reverse layout order so the last button out is the first button back.")]
        private bool reverseExitOrder = true;
        [SerializeField, Tooltip("Optional center visuals to fade after the last button settles. Put this group outside other animated opacity groups.")]
        private CanvasGroup centerVisuals;
        [SerializeField, Min(0f), Tooltip("Seconds to fade the center in after the last button reaches the ring.")]
        private float centerEnterDuration = 0.09f;
        [SerializeField, Min(0f), Tooltip("Seconds to fade the center out after the last button returns.")]
        private float centerExitDuration = 0.09f;

        private readonly List<float> startRadii = new();
        private readonly List<float> sampledRadii = new();
        private RadialMenuLayout layout;
        private float rest;
        private float from;
        private float to;
        private float stagger;
        private bool reverseOrder;
        private float restAlpha;
        private float fromAlpha;
        private float toAlpha;
        private float buttonsEndTime;
        private float centerDuration;
        private float additionalDelay;

        protected override float AdditionalDelay => additionalDelay;

        protected override void CapturePose()
        {
            layout = GetComponent<RadialMenuLayout>();
            rest = layout.RadiusMultiplier;
            if (centerVisuals != null) restAlpha = centerVisuals.alpha;
        }

        protected override void PrepareTransition(bool visible)
        {
            from = layout.RadiusMultiplier;
            to = visible ? rest : HiddenRadius;
            stagger = Mathf.Max(0f, visible ? enterStagger : exitStagger);
            reverseOrder = !visible && reverseExitOrder;
            int count = layout.RefreshButtonLayout();
            startRadii.Clear();
            for (int index = 0; index < count; index++)
                startRadii.Add(Mathf.Max(0f, layout.GetButtonRadiusMultiplier(index)));

            float duration = visible ? EnterDuration : ExitDuration;
            buttonsEndTime = count > 0 ? duration + (count - 1) * stagger : 0f;
            fromAlpha = centerVisuals != null ? centerVisuals.alpha : 0f;
            toAlpha = visible ? restAlpha : 0f;
            centerDuration = centerVisuals != null && !Mathf.Approximately(fromAlpha, toAlpha)
                ? Mathf.Max(0f, visible ? centerEnterDuration : centerExitDuration)
                : 0f;
            additionalDelay = Mathf.Max(0f, buttonsEndTime + centerDuration - duration);
        }

        private float HiddenRadius => rest * Mathf.Clamp01(hiddenRadiusFraction);

        protected override void ApplyEntrancePose() => ApplyPose(HiddenRadius, 0f);
        protected override void ApplyRestPose() => ApplyPose(rest, restAlpha);
        protected override void ApplyEndPose() => ApplyPose(to, toAlpha);

        private void ApplyPose(float radius, float alpha)
        {
            layout.SetRadiusProfile(radius);
            if (centerVisuals != null) centerVisuals.alpha = alpha;
        }

        protected override void SampleTransition(float seconds, float transitionDuration)
        {
            sampledRadii.Clear();
            for (int index = 0; index < startRadii.Count; index++)
            {
                int order = reverseOrder ? startRadii.Count - 1 - index : index;
                float time = seconds - order * stagger;
                float progress = time <= 0f ? 0f : GetTravelProgress(time, transitionDuration);
                sampledRadii.Add(Mathf.LerpUnclamped(startRadii[index], to, progress));
            }
            SamplePose(GetTravelProgress(seconds, transitionDuration));
            if (centerVisuals == null || seconds < buttonsEndTime) return;
            float centerProgress = centerDuration > 0f ? (seconds - buttonsEndTime) / centerDuration : 1f;
            centerVisuals.alpha = Mathf.SmoothStep(fromAlpha, toAlpha, centerProgress);
        }

        private float GetTravelProgress(float seconds, float duration) =>
            seconds >= duration ? 1f : EvaluateEasing(seconds, duration);

        protected override void SamplePose(float progress) =>
            layout.SetRadiusProfile(Mathf.LerpUnclamped(from, to, progress), sampledRadii);
    }
}
