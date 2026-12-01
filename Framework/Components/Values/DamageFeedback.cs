using System;
using Unity.Netcode;
using UnityEngine;

namespace UnscriptedEngine
{
    /// <summary>Accepted HP loss, independent of presentation and game-specific receivers.</summary>
    public readonly struct DamageReport
    {
        public readonly Transform Target;
        public readonly Transform Source;
        public readonly Vector3 Position;
        public readonly float Amount;

        public DamageReport(Transform target, Transform source, Vector3 position, float amount)
        {
            Target = target;
            Source = source;
            Position = position;
            Amount = amount;
        }
    }

    public static class DamageFeedback
    {
        public static event Action<DamageReport> Applied;
        public static Transform CurrentSource { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            Applied = null;
            CurrentSource = null;
        }

        /// <summary>Preserve the original shooter across a receiver adapter that only accepts an actor.</summary>
        public static SourceScope WithSource(Transform source) => new SourceScope(source);

        public readonly struct SourceScope : IDisposable
        {
            private readonly Transform previous;
            internal SourceScope(Transform source)
            {
                previous = CurrentSource;
                CurrentSource = source;
            }
            public void Dispose() => CurrentSource = previous;
        }

        public static void Report(Transform target, float amount, Transform source = null)
        {
            NetworkManager manager = NetworkManager.Singleton;
            if (target == null || !float.IsFinite(amount) || amount <= 0f ||
                manager != null && manager.IsListening && !manager.IsServer) return;
            Applied?.Invoke(new DamageReport(target, source != null ? source : CurrentSource, target.position, amount));
        }
    }
}
