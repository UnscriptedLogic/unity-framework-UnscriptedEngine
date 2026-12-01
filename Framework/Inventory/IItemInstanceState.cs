namespace UnscriptedEngine
{
    /// <summary>Opt-in definition codec for bounded, server-owned item instance data.</summary>
    public interface IItemInstanceState
    {
        bool IsLegacyFallback { get; }
        string CreateState(ItemDataSO definition);
        bool IsValidState(ItemDataSO definition, string state);
    }

    internal static class ItemInstanceState
    {
        internal const int MaxStateLength = 2048;

        internal static IItemInstanceState Find(ItemDataSO item)
        {
            IItemInstanceState fallback = null;
            if (item == null || item.fragments == null) return null;
            foreach (UItemFragment fragment in item.fragments)
            {
                if (fragment is not IItemInstanceState codec) continue;
                if (!codec.IsLegacyFallback) return codec;
                fallback ??= codec;
            }
            return fallback;
        }

        internal static bool IsValid(ItemDataSO item, string state)
        {
            return !string.IsNullOrEmpty(state) && state.Length <= MaxStateLength &&
                Find(item)?.IsValidState(item, state) == true;
        }
    }
}
