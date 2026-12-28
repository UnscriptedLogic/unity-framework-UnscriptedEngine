using System;
using UnityEngine;
using UnityEngine.Events;

namespace UnscriptedEngine
{
    /// <summary>
    /// Splits a TaggedFloatValue's changes into increases and decreases. Runs on every peer that
    /// receives the value. A client can report one change on network spawn if the synced value
    /// differs from the prefab value.
    /// </summary>
    [AddComponentMenu("Unscripted Engine/Values/TaggedFloatValueChangeDetector")]
    public sealed class TaggedFloatValueChangeDetector : MonoBehaviour
    {
        [SerializeField]
        [Tooltip("Value to watch, such as an actor's health.")]
        private TaggedFloatValue target;

        [SerializeField]
        [Tooltip("Invoked when the value goes up. Passes the positive amount gained.")]
        private UnityEvent<float> onIncreased = new UnityEvent<float>();

        [SerializeField]
        [Tooltip("Invoked when the value goes down. Passes the positive amount lost.")]
        private UnityEvent<float> onDecreased = new UnityEvent<float>();

        private float previousValue;

        public TaggedFloatValue Target => target;
        public UnityEvent<float> OnIncreased => onIncreased;
        public UnityEvent<float> OnDecreased => onDecreased;

        /// <summary>Passes the previous value, then the current value.</summary>
        public event Action<float, float> Changed;

        private void OnEnable()
        {
            if (target == null)
            {
                return;
            }

            previousValue = target.Value;
            target.OnValueChanged.AddListener(HandleValueChanged);
        }

        private void OnDisable()
        {
            if (target != null)
            {
                target.OnValueChanged.RemoveListener(HandleValueChanged);
            }
        }

        private void HandleValueChanged(float _)
        {
            // Read the live value: an earlier listener may have changed it again, making the argument stale.
            float currentValue = target.Value;
            float oldValue = previousValue;
            if (currentValue == oldValue)
            {
                return;
            }

            previousValue = currentValue;
            Changed?.Invoke(oldValue, currentValue);

            if (currentValue > oldValue)
            {
                onIncreased.Invoke(currentValue - oldValue);
            }
            else
            {
                onDecreased.Invoke(oldValue - currentValue);
            }
        }
    }
}
