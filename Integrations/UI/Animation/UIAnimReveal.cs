using UnityEngine;
using UnityEngine.UI;

namespace UnscriptedEngine.UI
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Image))]
    [AddComponentMenu("UnscriptedEngine/UI/Animation/UIAnimReveal")]
    public sealed class UIAnimReveal : UIAnimComponent
    {
        private enum Direction { LeftToRight, RightToLeft, BottomToTop, TopToBottom }

        private static readonly int RevealId = Shader.PropertyToID("_Reveal");
        private static readonly int BoundsId = Shader.PropertyToID("_RevealBounds");
        private static readonly int ExternalAlphaId = Shader.PropertyToID("_RevealExternalAlpha");

        [SerializeField, Tooltip("Direction the reveal edge travels on entrance.")]
        private Direction direction;
        [SerializeField, Tooltip("Use a separate exit direction. Otherwise the exit retraces the entrance.")]
        private bool overrideExitDirection;
        [SerializeField, Tooltip("Direction the edge travels on exit when Override Exit Direction is enabled.")]
        private Direction exitDirection;
        [SerializeField, Range(0f, 1f)]
        [Tooltip("Width of the fading edge as a fraction of the image. Zero makes a sharp edge.")]
        private float edgeSoftness = 0.1f;

        private Image image;
        private Material originalMaterial;
        private Material revealMaterial;
        private Direction activeDirection;
        private float reveal = 1f;
        private float from;
        private float to;

        private static bool SupportsReveal(Material material) =>
            material != null && material.HasProperty(RevealId) && material.HasProperty(BoundsId);

#if UNITY_EDITOR
        public bool SupportsImageMaterial
        {
            get
            {
                Image targetImage = GetComponent<Image>();
                return targetImage != null &&
                    (targetImage.material == targetImage.defaultMaterial || SupportsReveal(targetImage.material));
            }
        }
#endif

        protected override void CapturePose() => image = GetComponent<Image>();

        protected override void PrepareTransition(bool visible)
        {
            // Keep the current edge in place when reversing a partially completed wipe.
            if (reveal <= 0f || reveal >= 1f)
                activeDirection = !visible && overrideExitDirection ? Opposite(exitDirection) : direction;

            from = reveal;
            to = visible ? 1f : 0f;
        }

        protected override void ApplyEntrancePose()
        {
            activeDirection = direction;
            SetReveal(0f);
        }
        protected override void ApplyRestPose() => SetReveal(1f);
        protected override void ApplyEndPose() => SetReveal(to);
        protected override void SamplePose(float progress) => SetReveal(Mathf.Lerp(from, to, progress));

        // The shader describes the edge for increasing opacity. Exit decreases opacity.
        private static Direction Opposite(Direction value) => value switch
        {
            Direction.LeftToRight => Direction.RightToLeft,
            Direction.RightToLeft => Direction.LeftToRight,
            Direction.BottomToTop => Direction.TopToBottom,
            _ => Direction.BottomToTop
        };

        private void SetReveal(float value)
        {
            reveal = value;
            if (value >= 1f)
            {
                ReleaseMaterial();
                return;
            }

            if (revealMaterial == null)
            {
                Material currentMaterial = image.material;
                if (currentMaterial == image.defaultMaterial)
                {
                    Shader shader = Resources.Load<Shader>("UnscriptedEngine/UIAnimReveal");
                    if (shader == null) return;
                    revealMaterial = new Material(shader);
                }
                else
                {
                    if (!SupportsReveal(currentMaterial)) return;
                    originalMaterial = currentMaterial;
                    revealMaterial = new Material(currentMaterial);
                }

                revealMaterial.hideFlags = HideFlags.HideAndDontSave;
                image.material = revealMaterial;
            }

            Rect rect = image.GetPixelAdjustedRect();
            Vector4 bounds = new Vector4(rect.xMin, rect.yMin, rect.width, rect.height);
            Vector4 settings = new Vector4(reveal, edgeSoftness, (int)activeDirection, 0f);
            Sprite sprite = image.overrideSprite;
            float externalAlpha = sprite != null && sprite.associatedAlphaSplitTexture != null ? 1f : 0f;
            ApplySettings(revealMaterial, bounds, settings, externalAlpha);

            // A stencil mask can render with a cached derivative of the assigned material.
            Material renderingMaterial = image.materialForRendering;
            if (renderingMaterial != null && renderingMaterial != revealMaterial && renderingMaterial.shader == revealMaterial.shader)
                ApplySettings(renderingMaterial, bounds, settings, externalAlpha);
        }

        private static void ApplySettings(Material material, Vector4 bounds, Vector4 settings, float externalAlpha)
        {
            material.SetVector(BoundsId, bounds);
            material.SetVector(RevealId, settings);
            if (material.HasProperty(ExternalAlphaId))
                material.SetFloat(ExternalAlphaId, externalAlpha);
        }

        private void ReleaseMaterial()
        {
            if (revealMaterial == null) return;
            if (image != null && image.material == revealMaterial) image.material = originalMaterial;
            if (Application.isPlaying) Destroy(revealMaterial);
            else DestroyImmediate(revealMaterial);
            revealMaterial = null;
            originalMaterial = null;
        }

        protected override void OnDestroy()
        {
            ReleaseMaterial();
            base.OnDestroy();
        }
    }
}
