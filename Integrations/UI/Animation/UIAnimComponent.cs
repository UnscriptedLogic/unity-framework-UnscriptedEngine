using System;
using UnityEngine;

namespace UnscriptedEngine.UI
{
    [RequireComponent(typeof(RectTransform))]
    public abstract class UIAnimComponent : MonoBehaviour
    {
        [SerializeField]
        [Min(0f)]
        [Tooltip("Entrance duration in seconds, excluding its delay.")]
        private float enterDuration = 0.28f;
        [SerializeField]
        [Min(0f)]
        [Tooltip("Exit duration in seconds, excluding its delay.")]
        private float exitDuration = 0.18f;
        [SerializeField]
        [Min(0f)]
        [Tooltip("Delay before the entrance starts; useful for layered composition.")]
        private float enterDelay;
        [SerializeField]
        [Min(0f)]
        [Tooltip("Delay before the exit starts.")]
        private float exitDelay;
        [SerializeField]
        [Tooltip("Normalized motion curve. Values outside zero to one permit intentional overshoot.")]
        private AnimationCurve easing = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
        [SerializeField]
        [Tooltip("Continue animating when gameplay time scale is zero.")]
        private bool useUnscaledTime = true;

        private float elapsed;
        private float delay;
        private float duration;
        private float completionTime;
        private bool captured;
        private bool showing;
        private UIAnimRotate positionRotation;
        private UIAnimScale positionScale;

        public event Action<UIAnimComponent, bool> TransitionCompleted;
        internal event Action<UIAnimComponent> Disabled;
        public bool IsPlaying { get; private set; }
        public bool IsVisible { get; private set; } = true;
        protected RectTransform Target => (RectTransform)transform;
        protected Vector2 AnimatedPosition
        {
            get => Target.anchoredPosition - PivotPositionCorrection;
            set => Target.anchoredPosition = value + PivotPositionCorrection;
        }

        private Vector2 PivotPositionCorrection =>
            (positionRotation != null ? positionRotation.PositionCorrection : Vector2.zero) +
            (positionScale != null ? positionScale.PositionCorrection : Vector2.zero);

        protected void CachePositionEffects()
        {
            positionRotation = GetComponent<UIAnimRotate>();
            positionScale = GetComponent<UIAnimScale>();
        }

        protected void ApplyPositionCorrection(ref Vector3 previous, Vector3 correction)
        {
            Vector3 delta = correction - previous;
            if (delta.sqrMagnitude > 0f) Target.anchoredPosition3D += delta;
            previous = correction;
        }
        public float EnterDuration { get => enterDuration; set => enterDuration = Mathf.Max(0f, value); }
        public float ExitDuration { get => exitDuration; set => exitDuration = Mathf.Max(0f, value); }
        public float EnterDelay { get => enterDelay; set => enterDelay = Mathf.Max(0f, value); }
        public float ExitDelay { get => exitDelay; set => exitDelay = Mathf.Max(0f, value); }
        public AnimationCurve Easing { get => easing; set => easing = value; }
        public bool UseUnscaledTime { get => useUnscaledTime; set => useUnscaledTime = value; }

        public void Show() => Play(true);
        public void Hide() => Play(false);

        public void HideImmediately()
        {
            CaptureRestPose();
            Stop();
            ApplyEntrancePose();
            IsVisible = false;
        }

        public void ShowImmediately()
        {
            CaptureRestPose();
            Stop();
            ApplyRestPose();
            IsVisible = true;
        }

        private void Play(bool visible)
        {
            if (!isActiveAndEnabled) return;
            CaptureRestPose();
            bool interrupted = IsPlaying;
            Stop();
            if (visible && !interrupted && !IsVisible) HideImmediately();
            showing = visible;
            PrepareTransition(visible);
            delay = visible ? enterDelay : exitDelay;
            duration = visible ? enterDuration : exitDuration;
            completionTime = delay + duration + AdditionalDelay;
            elapsed = 0f;
            IsPlaying = true;
            if (completionTime <= 0f) { Finish(); return; }
            UpdateManager.RegisterUpdate(this, Tick);
        }

        private void CaptureRestPose()
        {
            if (captured) return;
            CapturePose();
            captured = true;
        }

        private void Tick(float deltaTime) => Advance(useUnscaledTime ? Time.unscaledDeltaTime : deltaTime);

        /// <summary>Deterministic stepping for previews; runtime uses UpdateManager.</summary>
        public void Advance(float seconds)
        {
            if (!IsPlaying || !isActiveAndEnabled || float.IsNaN(seconds) || float.IsInfinity(seconds)) return;
            elapsed += Mathf.Max(0f, seconds);
            if (elapsed < delay) return;
            if (elapsed >= completionTime) { Finish(); return; }
            SampleTransition(elapsed - delay, duration);
        }

        protected virtual float AdditionalDelay => 0f;

        protected virtual void SampleTransition(float seconds, float transitionDuration) =>
            SamplePose(EvaluateEasing(seconds, transitionDuration));

        protected float EvaluateEasing(float seconds, float transitionDuration)
        {
            float progress = transitionDuration <= 0f ? 1f : Mathf.Clamp01(seconds / transitionDuration);
            return easing != null ? easing.Evaluate(progress) : progress;
        }

#if UNITY_EDITOR
        public float GetEditorPreviewDuration(bool visible) =>
            (visible ? enterDelay + enterDuration : exitDelay + exitDuration) + AdditionalDelay;

        public void BeginEditorPreview(bool visible)
        {
            CapturePose();
            if (visible) ApplyEntrancePose();
            PrepareTransition(visible);
        }

        public void SampleEditorPreview(bool visible, float seconds)
        {
            float previewDelay = visible ? enterDelay : exitDelay;
            float previewDuration = visible ? enterDuration : exitDuration;
            if (seconds < previewDelay) return;
            if (seconds >= GetEditorPreviewDuration(visible)) ApplyEndPose();
            else SampleTransition(seconds - previewDelay, previewDuration);
        }

        public void EndEditorPreview() => ApplyRestPose();
#endif

        private void Finish()
        {
            ApplyEndPose();
            IsVisible = showing;
            Stop();
            OnCompleted(IsVisible);
            TransitionCompleted?.Invoke(this, IsVisible);
        }

        public void Stop()
        {
            IsPlaying = false;
            UpdateManager.Unregister(this);
        }

        public void ResetPose()
        {
            Stop();
            if (captured) ApplyRestPose();
            captured = false;
            IsVisible = true;
        }

        protected abstract void CapturePose();
        protected abstract void PrepareTransition(bool visible);
        protected abstract void ApplyEntrancePose();
        protected abstract void ApplyRestPose();
        protected abstract void ApplyEndPose();
        protected abstract void SamplePose(float progress);
        protected virtual void OnCompleted(bool visible) { }

        protected virtual void OnDisable()
        {
            ResetPose();
            Disabled?.Invoke(this);
        }
        protected virtual void OnDestroy() => Stop();
    }
}
