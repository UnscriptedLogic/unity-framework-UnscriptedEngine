using System;
using UnityEngine;

namespace UnscriptedEngine
{
    [Serializable]
    public sealed class UItemFragTier : UItemFragment
    {
        public override string ID => "tier";
        [field: SerializeField] public TierDefinition Tier { get; private set; }

        public static TierDefinition GetTier(ItemDataSO item)
        {
            if (item == null) return null;
            foreach (UItemFragment fragment in item.fragments)
            {
                if (fragment is UItemFragTier tier && tier.Tier != null) return tier.Tier;
            }
            return null;
        }
    }
}
