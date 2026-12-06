using System;
using System.Collections.Generic;

namespace UnscriptedEngine
{
    /// <summary>Prepares candidates for repeated draws with replacement. Supply the random source for each draw.</summary>
    public sealed class TierSelector<T>
    {
        private sealed class Group
        {
            public readonly List<T> Candidates = new();
            public readonly double CumulativeWeight;

            public Group(double cumulativeWeight) => CumulativeWeight = cumulativeWeight;
        }

        private readonly List<Group> groups = new();
        private readonly double totalWeight;

        public bool HasCandidates => groups.Count > 0;

        public TierSelector(IEnumerable<T> candidates, Func<T, TierDefinition> getTier, TierWeightProfile profile)
        {
            if (profile == null)
            {
                Group group = new(1d);
                group.Candidates.AddRange(candidates);
                if (group.Candidates.Count > 0) groups.Add(group);
                return;
            }

            Dictionary<TierDefinition, Group> groupsByTier = new();
            foreach (T candidate in candidates)
            {
                TierDefinition tier = profile.ResolveTier(getTier(candidate));
                if (tier == null) continue;
                if (!groupsByTier.TryGetValue(tier, out Group group))
                {
                    float weight = profile.GetWeight(tier);
                    if (weight <= 0f) continue;
                    totalWeight += weight;
                    group = new Group(totalWeight);
                    groupsByTier.Add(tier, group);
                    groups.Add(group);
                }
                group.Candidates.Add(candidate);
            }
        }

        public bool TryPick(Random random, out T candidate)
        {
            if (!HasCandidates)
            {
                candidate = default;
                return false;
            }

            Group selected = groups[0];
            if (groups.Count > 1)
            {
                double roll = random.NextDouble() * totalWeight;
                foreach (Group group in groups)
                {
                    selected = group;
                    if (roll < group.CumulativeWeight) break;
                }
            }
            candidate = selected.Candidates[random.Next(selected.Candidates.Count)];
            return true;
        }
    }
}
