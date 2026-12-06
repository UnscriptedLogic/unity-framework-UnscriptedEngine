using UnityEngine;

namespace UnscriptedEngine
{
    [CreateAssetMenu(menuName = "UnscriptedEngine/Tiers/Tier Definition", fileName = "Tier")]
    public sealed class TierDefinition : ScriptableObject
    {
        [SerializeField] private string displayName;
        [SerializeField, Min(1)] private int rank = 1;

        public string DisplayName => string.IsNullOrWhiteSpace(displayName) ? name : displayName;
        public int Rank => rank;
    }
}
