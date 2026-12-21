using UnityEngine;

namespace UnscriptedEngine.UI
{
    [DisallowMultipleComponent]
    [AddComponentMenu("UnscriptedEngine/UI/Animation/UIAnimMove")]
    public sealed class UIAnimMove : UIAnimComponent
    {
        [SerializeField, Tooltip("Offset from the resting position that the element starts from when it enters, in local UI units.")]
        private Vector2 enterOffset = new Vector2(-80f, 0f);
        [SerializeField, Tooltip("Offset from the resting position that the element moves to when it exits, in local UI units.")]
        private Vector2 exitOffset = new Vector2(80f, 0f);
        private Vector2 rest;
        private Vector2 from;
        private Vector2 to;

        public Vector2 EnterOffset { get => enterOffset; set => enterOffset = value; }
        public Vector2 ExitOffset { get => exitOffset; set => exitOffset = value; }

        protected override void CapturePose()
        {
            CachePositionEffects();
            rest = AnimatedPosition;
        }

        protected override void PrepareTransition(bool visible)
        {
            from = AnimatedPosition;
            to = visible ? rest : rest + exitOffset;
        }

        protected override void ApplyEntrancePose() => AnimatedPosition = rest + enterOffset;
        protected override void ApplyRestPose() => AnimatedPosition = rest;
        protected override void ApplyEndPose() => AnimatedPosition = to;
        protected override void SamplePose(float progress) => AnimatedPosition = Vector2.LerpUnclamped(from, to, progress);
    }
}
