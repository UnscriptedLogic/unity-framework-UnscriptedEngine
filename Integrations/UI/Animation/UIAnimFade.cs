using UnityEngine;

namespace UnscriptedEngine.UI
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CanvasGroup))]
    [AddComponentMenu("UnscriptedEngine/UI/Animation/UIAnimFade")]
    public sealed class UIAnimFade : UIAnimComponent
    {
        [Range(0f, 1f)] [SerializeField] private float hiddenAlpha;
        private CanvasGroup canvasGroup;
        private float rest;
        private float from;
        private float to;

        public float HiddenAlpha { get => hiddenAlpha; set => hiddenAlpha = Mathf.Clamp01(value); }

        protected override void CapturePose()
        {
            canvasGroup = GetComponent<CanvasGroup>();
            rest = canvasGroup.alpha;
        }

        protected override void PrepareTransition(bool visible)
        {
            from = canvasGroup.alpha;
            to = visible ? rest : hiddenAlpha;
        }

        protected override void ApplyEntrancePose() => canvasGroup.alpha = hiddenAlpha;
        protected override void ApplyRestPose() => canvasGroup.alpha = rest;
        protected override void ApplyEndPose() => canvasGroup.alpha = to;
        protected override void SamplePose(float progress) => canvasGroup.alpha = Mathf.Clamp01(Mathf.LerpUnclamped(from, to, progress));
    }
}
