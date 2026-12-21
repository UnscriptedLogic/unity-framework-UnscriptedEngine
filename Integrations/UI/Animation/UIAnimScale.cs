using UnityEngine;
using UnityEngine.Serialization;

namespace UnscriptedEngine.UI
{
    [DisallowMultipleComponent]
    [AddComponentMenu("UnscriptedEngine/UI/Animation/UIAnimScale")]
    public sealed class UIAnimScale : UIAnimComponent, ISerializationCallbackReceiver
    {
        [SerializeField, Tooltip("Hidden X and Y scale as multipliers of the resting scale.")]
        private Vector2 hiddenScaleXY = new Vector2(0.9f, 0.9f);
        [SerializeField, Tooltip("Scale pivot offset from the RectTransform pivot, in local UI units.")]
        private Vector2 pivotOffset;
        [SerializeField, HideInInspector, FormerlySerializedAs("hiddenScale")]
        private float legacyUniformScale = -1f;
        [SerializeField, HideInInspector] private float hiddenDepthScale = 1f;
        private Vector3 rest;
        private Vector3 from;
        private Vector3 to;
        private Vector3 positionCorrection;

        /// <summary>Hidden X and Y scale as multipliers of the resting scale.</summary>
        public Vector2 HiddenScaleXY { get => hiddenScaleXY; set => hiddenScaleXY = value; }

        internal Vector2 PositionCorrection => positionCorrection;
        internal Vector3 ScaleDelta { get; private set; }
        private Vector3 HiddenPose => Vector3.Scale(rest, new Vector3(hiddenScaleXY.x, hiddenScaleXY.y, hiddenDepthScale));

        protected override void CapturePose()
        {
            rest = Target.localScale;
        }

        protected override void PrepareTransition(bool visible)
        {
            from = Target.localScale;
            to = visible ? rest : HiddenPose;
        }

        protected override void ApplyEntrancePose() => ApplyScale(HiddenPose);
        protected override void ApplyRestPose() => ApplyScale(rest);
        protected override void ApplyEndPose() => ApplyScale(to);
        protected override void SamplePose(float progress) => ApplyScale(Vector3.LerpUnclamped(from, to, progress));

        private void ApplyScale(Vector3 scale)
        {
            RectTransform rect = Target;
            ScaleDelta = rest - scale;
            rect.localScale = scale;
            UpdatePositionCorrection(rect.localRotation);
        }

        internal void UpdatePositionCorrection(Quaternion rotation)
        {
            ApplyPositionCorrection(ref positionCorrection, rotation * Vector3.Scale(pivotOffset, ScaleDelta));
        }

        void ISerializationCallbackReceiver.OnBeforeSerialize() { }

        void ISerializationCallbackReceiver.OnAfterDeserialize()
        {
            if (legacyUniformScale < 0f) return;
            hiddenScaleXY = new Vector2(legacyUniformScale, legacyUniformScale);
            hiddenDepthScale = legacyUniformScale;
            legacyUniformScale = -1f;
        }
    }
}
