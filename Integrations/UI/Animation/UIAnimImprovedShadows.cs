using System;
using UnityEngine;

namespace UnscriptedEngine.UI
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(ImprovedShadow))]
    [AddComponentMenu("UnscriptedEngine/UI/Animation/UIAnimImprovedShadows")]
    public sealed class UIAnimImprovedShadows : UIAnimComponent
    {
        [Serializable]
        private struct LayerTransition
        {
            public Color color;
            public Vector2 offset;
            public float angle;
            public bool useGraphicAlpha;
            [Min(0f), Tooltip("Seconds to wait after the component's transition delay.")]
            public float delay;

            public ImprovedShadow.ShadowPose Pose => new ImprovedShadow.ShadowPose(color, offset, angle, useGraphicAlpha);
        }

        [SerializeField, Tooltip("Starting values for the entrance. Layer 0 is the primary shadow.")]
        private LayerTransition[] enterShadows = Array.Empty<LayerTransition>();
        [SerializeField, Tooltip("Target values for the exit. Layer 0 is the primary shadow.")]
        private LayerTransition[] exitShadows = Array.Empty<LayerTransition>();

        private ImprovedShadow shadow;
        private ImprovedShadow.ShadowPose[] from = Array.Empty<ImprovedShadow.ShadowPose>();
        private ImprovedShadow.ShadowPose[] to = Array.Empty<ImprovedShadow.ShadowPose>();
        private ImprovedShadow.ShadowPose[] sampled = Array.Empty<ImprovedShadow.ShadowPose>();
        private float[] layerDelays = Array.Empty<float>();
        private float maxLayerDelay;
        private bool playingEntrance;

        protected override float AdditionalDelay => maxLayerDelay;
        protected override void CapturePose() => shadow = GetComponent<ImprovedShadow>();

        protected override void PrepareTransition(bool visible)
        {
            playingEntrance = visible;
            ResizeBuffers();
            LayerTransition[] transitions = visible ? enterShadows : exitShadows;
            maxLayerDelay = 0f;
            for (int i = 0; i < sampled.Length; i++)
            {
                from[i] = shadow.GetRenderedShadow(i);
                to[i] = visible ? shadow.GetBaseShadow(i) : GetConfiguredPose(exitShadows, i);
                layerDelays[i] = i < transitions.Length ? Mathf.Max(0f, transitions[i].delay) : 0f;
                maxLayerDelay = Mathf.Max(maxLayerDelay, layerDelays[i]);
            }
        }

        protected override void ApplyEntrancePose()
        {
            ResizeBuffers();
            for (int i = 0; i < sampled.Length; i++)
                sampled[i] = GetConfiguredPose(enterShadows, i);
            shadow.SetAnimatedShadows(sampled);
        }

        protected override void ApplyRestPose()
        {
            if (shadow != null) shadow.SetAnimatedShadows(null);
        }

        protected override void ApplyEndPose()
        {
            if (playingEntrance)
                ApplyRestPose();
            else
            {
                Array.Copy(to, sampled, sampled.Length);
                shadow.SetAnimatedShadows(sampled);
            }
        }

        protected override void SamplePose(float progress)
        {
            for (int i = 0; i < sampled.Length; i++)
                sampled[i] = Interpolate(from[i], to[i], progress);
            shadow.SetAnimatedShadows(sampled);
        }

        protected override void SampleTransition(float seconds, float transitionDuration)
        {
            if (maxLayerDelay <= 0f)
            {
                base.SampleTransition(seconds, transitionDuration);
                return;
            }

            for (int i = 0; i < sampled.Length; i++)
            {
                float layerTime = seconds - layerDelays[i];
                if (layerTime < 0f)
                    sampled[i] = from[i];
                else if (layerTime >= transitionDuration)
                    sampled[i] = to[i];
                else
                    sampled[i] = Interpolate(from[i], to[i], EvaluateEasing(layerTime, transitionDuration));
            }
            shadow.SetAnimatedShadows(sampled);
        }

        private static ImprovedShadow.ShadowPose Interpolate(ImprovedShadow.ShadowPose start, ImprovedShadow.ShadowPose end, float progress) =>
            new ImprovedShadow.ShadowPose(
                Color.LerpUnclamped(start.color, end.color, progress),
                Vector2.LerpUnclamped(start.offset, end.offset, progress),
                start.angle + Mathf.DeltaAngle(start.angle, end.angle) * progress,
                progress < 0.5f ? start.useGraphicAlpha : end.useGraphicAlpha);

        private void ResizeBuffers()
        {
            int count = shadow.ShadowCount;
            Array.Resize(ref from, count);
            Array.Resize(ref to, count);
            Array.Resize(ref sampled, count);
            Array.Resize(ref layerDelays, count);
        }

        private ImprovedShadow.ShadowPose GetConfiguredPose(LayerTransition[] poses, int index) =>
            index < poses.Length ? poses[index].Pose : shadow.GetBaseShadow(index);
    }
}
