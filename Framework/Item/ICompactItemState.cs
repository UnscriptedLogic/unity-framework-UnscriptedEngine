using Unity.Collections;

namespace UnscriptedEngine.Item
{
    /// <summary>Inline binary snapshots for replicated item behaviours with frequently changing state.</summary>
    public interface ICompactItemState
    {
        /// <summary>Capture up to seven 32-bit words without mutating gameplay.</summary>
        FixedList32Bytes<uint> CaptureCompactState();
        /// <summary>Apply a server snapshot to client presentation.</summary>
        void ApplyCompactState(FixedList32Bytes<uint> state);
    }
}
