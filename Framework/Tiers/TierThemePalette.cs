using System;
using UnityEngine;

namespace UnscriptedEngine
{
    [CreateAssetMenu(menuName = "UnscriptedEngine/Tiers/Tier Theme Palette", fileName = "Tier Theme Palette")]
    public sealed class TierThemePalette : ScriptableObject
    {
        [Serializable]
        private struct Entry
        {
            public TierDefinition tier;
            [ColorUsage(false)] public Color color;
        }

        [SerializeField] private Entry[] colors = Array.Empty<Entry>();

        public bool TryGetColor(TierDefinition tier, out Color color)
        {
            if (tier != null)
            {
                foreach (Entry entry in colors)
                {
                    if (entry.tier != tier) continue;
                    color = entry.color;
                    return true;
                }
            }
            color = default;
            return false;
        }
    }
}
