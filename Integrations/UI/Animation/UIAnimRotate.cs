using UnityEngine;

namespace UnscriptedEngine.UI
{
    [DisallowMultipleComponent]
    [AddComponentMenu("UnscriptedEngine/UI/Animation/UIAnimRotate")]
    public sealed class UIAnimRotate : UIAnimComponent
    {
        [Tooltip("Z rotation offset in degrees.")]
        [SerializeField] private float enterAngle = -15f;
        [SerializeField] private float exitAngle = 15f;
        [SerializeField, Tooltip("Rotation pivot offset from the RectTransform pivot, in local UI units.")]
        private Vector2 pivotOffset;
        private Quaternion rest;
        private Quaternion from;
        private Quaternion to;
        private Vector3 restScale;
        private Vector3 positionCorrection;
        private UIAnimScale scaleAnimation;

        internal Vector2 PositionCorrection => positionCorrection;
        public float EnterAngle { get => enterAngle; set => enterAngle = value; }
        public float ExitAngle { get => exitAngle; set => exitAngle = value; }
        public Vector2 PivotOffset { get => pivotOffset; set => pivotOffset = value; }

        protected override void CapturePose()
        {
            rest = Target.localRotation;
            scaleAnimation = GetComponent<UIAnimScale>();
            restScale = Target.localScale + (scaleAnimation != null ? scaleAnimation.ScaleDelta : Vector3.zero);
        }

        protected override void PrepareTransition(bool visible)
        {
            from = Target.localRotation;
            to = visible ? rest : rest * Quaternion.Euler(0f, 0f, exitAngle);
        }

        protected override void ApplyEntrancePose() => ApplyRotation(rest * Quaternion.Euler(0f, 0f, enterAngle));
        protected override void ApplyRestPose() => ApplyRotation(rest);
        protected override void ApplyEndPose() => ApplyRotation(to);
        protected override void SamplePose(float progress) => ApplyRotation(Quaternion.SlerpUnclamped(from, to, progress));

        private void ApplyRotation(Quaternion rotation)
        {
            Vector3 pivot = Vector3.Scale(pivotOffset, restScale);
            ApplyPositionCorrection(ref positionCorrection, rest * pivot - rotation * pivot);
            Target.localRotation = rotation;
            if (scaleAnimation != null) scaleAnimation.UpdatePositionCorrection(rotation);
        }
    }
}
