using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnscriptedEngine
{
    /// <summary>Modal UI leases. Disposing one panel never releases another panel's focus.</summary>
    public static class InputFocus
    {
        private sealed class Lease : IDisposable
        {
            internal UnityEngine.Object Owner;
            internal UController Controller;
            internal bool Global;
            public void Dispose() { leases.Remove(this); ApplyCursor(); }
        }

        private static readonly List<Lease> leases = new();
        private static bool gameplayCursorLocked;
        private static bool pointerCaptureBypassed;

        public static bool IsPointerCaptureBypassed => pointerCaptureBypassed;

        /// <summary>
        /// True when gameplay owns pointer/touch input (locked cursor on desktop/WebGL,
        /// or active gameplay capture without modal focus leases when pointer capture is bypassed).
        /// </summary>
        public static bool IsGameplayCaptured
        {
            get
            {
                Prune();
                return pointerCaptureBypassed
                    ? gameplayCursorLocked && leases.Count == 0
                    : Cursor.lockState == CursorLockMode.Locked;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetSession()
        {
            leases.Clear();
            gameplayCursorLocked = false;
            pointerCaptureBypassed = Application.isMobilePlatform;
            ApplyCursor();
        }

        public static void SetPointerCaptureBypassed(bool bypassed)
        {
            if (pointerCaptureBypassed == bypassed) return;
            pointerCaptureBypassed = bypassed;
            ApplyCursor();
        }

        public static IDisposable Acquire(UnityEngine.Object owner, UController controller = null)
        {
            if (owner == null) throw new ArgumentNullException(nameof(owner));
            var lease = new Lease { Owner = owner, Controller = controller, Global = controller == null };
            leases.Add(lease);
            ApplyCursor();
            return lease;
        }

        public static bool IsBlocked(UController controller)
        {
            Prune();
            foreach (var lease in leases)
                if (lease.Global || lease.Controller == controller) return true;
            return false;
        }

        public static void SetGameplayCursorLocked(bool locked)
        {
            gameplayCursorLocked = locked;
            ApplyCursor();
        }

        private static void Prune()
        {
            bool changed = false;
            for (int i = leases.Count - 1; i >= 0; i--)
                if (leases[i].Owner == null || (!leases[i].Global && leases[i].Controller == null))
                { leases.RemoveAt(i); changed = true; }
            if (changed) ApplyCursor();
        }

        private static void ApplyCursor()
        {
            bool locked = !pointerCaptureBypassed && gameplayCursorLocked && leases.Count == 0;
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }
    }
}
