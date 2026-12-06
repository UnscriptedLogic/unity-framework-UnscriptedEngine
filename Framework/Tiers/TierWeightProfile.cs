using System;
using UnityEngine;

namespace UnscriptedEngine
{
    [CreateAssetMenu(menuName = "UnscriptedEngine/Tiers/Tier Weight Profile", fileName = "Tier Weight Profile")]
    public sealed class TierWeightProfile : ScriptableObject
    {
        [Serializable]
        private struct Entry
        {
            public TierDefinition tier;
            [Min(0f)] public float weight;
        }

        [SerializeField, Tooltip("Used for candidates with no assigned tier.")]
        private TierDefinition defaultTier;
        [SerializeField, Tooltip("Relative weights. List each enabled tier once. Zero and unlisted tiers are excluded.")]
        private Entry[] weights = Array.Empty<Entry>();

        public TierDefinition ResolveTier(TierDefinition tier) => tier != null ? tier : defaultTier;

        internal float GetWeight(TierDefinition tier)
        {
            if (tier == null) return 0f;
            foreach (Entry entry in weights)
            {
                if (entry.tier == tier)
                    return float.IsFinite(entry.weight) && entry.weight > 0f ? entry.weight : 0f;
            }
            return 0f;
        }
    }
}
