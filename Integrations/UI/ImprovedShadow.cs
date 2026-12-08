using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Pool;
using UnityEngine.Scripting.APIUpdating;
using UnityEngine.UI;

namespace UnscriptedEngine.UI
{
    [MovedFrom(true, "UnscriptedEngine.UI", "UnscriptedEngine.UI", "AngledShadow")]
    [AddComponentMenu("UnscriptedEngine/UI/Improved Shadow")]
    public sealed class ImprovedShadow : Shadow
    {
        [Serializable]
        private sealed class ShadowLayer
        {
            public Color color = new Color(0f, 0f, 0f, 0.5f);
            public Vector2 offset = new Vector2(1f, -1f);
            [Range(-180f, 180f)] public float angle;
            public bool useGraphicAlpha = true;
        }

        [Serializable]
        internal struct ShadowPose
        {
            public Color color;
            public Vector2 offset;
            public float angle;
            public bool useGraphicAlpha;

            public ShadowPose(Color color, Vector2 offset, float angle, bool useGraphicAlpha)
            {
                this.color = color;
                this.offset = offset;
                this.angle = angle;
                this.useGraphicAlpha = useGraphicAlpha;
            }
        }

        private const int MaxMeshVertices = 64999;

        [SerializeField, Range(-180f, 180f)]
        [Tooltip("Shadow rotation in degrees around the graphic's pivot. Positive angles turn counterclockwise.")]
        private float angle;
        [SerializeField]
        [Tooltip("Extra shadow layers drawn over the primary shadow, in list order.")]
        private ShadowLayer[] additionalShadows = Array.Empty<ShadowLayer>();
        private ShadowPose[] animatedShadows;

        public int ShadowCount => additionalShadows.Length + 1;

        internal ShadowPose GetBaseShadow(int index)
        {
            if (index == 0) return new ShadowPose(effectColor, effectDistance, angle, useGraphicAlpha);

            ShadowLayer layer = additionalShadows[index - 1];
            return new ShadowPose(layer.color, layer.offset, layer.angle, layer.useGraphicAlpha);
        }

        internal ShadowPose GetRenderedShadow(int index) =>
            animatedShadows != null && index < animatedShadows.Length ? animatedShadows[index] : GetBaseShadow(index);

        internal void SetAnimatedShadows(ShadowPose[] poses)
        {
            if (animatedShadows == null && poses == null) return;
            animatedShadows = poses;
            if (graphic != null) graphic.SetVerticesDirty();
        }

#if UNITY_EDITOR
        public void GetShadowSettings(int index, out Color color, out Vector2 offset, out float angle, out bool useGraphicAlpha)
        {
            ShadowPose pose = GetBaseShadow(index);
            color = pose.color;
            offset = pose.offset;
            angle = pose.angle;
            useGraphicAlpha = pose.useGraphicAlpha;
        }
#endif

        public float Angle
        {
            get => angle;
            set
            {
                if (angle == value)
                    return;

                angle = value;
                if (graphic != null)
                    graphic.SetVerticesDirty();
            }
        }

        public override void ModifyMesh(VertexHelper vertices)
        {
            if (!IsActive())
                return;

            using var pooledSource = ListPool<UIVertex>.Get(out var source);
            vertices.GetUIVertexStream(source);
            if (source.Count == 0 || source.Count > MaxMeshVertices / 2)
                return;

            using var pooledOutput = ListPool<UIVertex>.Get(out var output);
            int extraCount = Mathf.Min(additionalShadows.Length, MaxMeshVertices / source.Count - 2);
            int requiredCapacity = source.Count * (extraCount + 2);
            if (output.Capacity < requiredCapacity)
                output.Capacity = requiredCapacity;

            for (int i = 0; i <= extraCount; i++)
            {
                ShadowPose pose = GetRenderedShadow(i);
                AppendShadow(source, output, pose.color, pose.offset, pose.angle, pose.useGraphicAlpha);
            }
            output.AddRange(source);

            vertices.Clear();
            vertices.AddUIVertexTriangleStream(output);
        }

        private static void AppendShadow(List<UIVertex> source, List<UIVertex> output,
            Color32 color, Vector2 offset, float angle, bool useGraphicAlpha)
        {
            float radians = angle * Mathf.Deg2Rad;
            float cosine = Mathf.Cos(radians);
            float sine = Mathf.Sin(radians);
            foreach (UIVertex original in source)
            {
                UIVertex shadow = original;
                Vector3 position = original.position;
                shadow.position = new Vector3(
                    position.x * cosine - position.y * sine + offset.x,
                    position.x * sine + position.y * cosine + offset.y,
                    position.z);
                shadow.color = color;
                if (useGraphicAlpha)
                    shadow.color.a = (byte)(color.a * original.color.a / 255);
                output.Add(shadow);
            }
        }
    }
}
