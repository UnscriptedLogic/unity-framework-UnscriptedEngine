using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Scripting.APIUpdating;

namespace UnscriptedEngine.UI
{
    /// <summary>Coordinates visual pieces and gates their shared input until entrance completes.</summary>
    [MovedFrom(true, "UnscriptedEngine.Prototypes.UIAnims", "UnscriptedEngine.Prototypes.UIAnims")]
    [AddComponentMenu("UnscriptedEngine/UI/Animation/UIAnimGroup")]
    public sealed class UIAnimGroup : MonoBehaviour
    {
        [SerializeField]
        [Tooltip("Independent visual transitions belonging to this group. Duplicate references are ignored.")]
        private UIAnimComponent[] animations = Array.Empty<UIAnimComponent>();
        [SerializeField]
        [Tooltip("Child content group to block during motion. Keep it separate from the screen controller's group.")]
        private CanvasGroup interactionGroup;

        private readonly List<UIAnimComponent> members = new List<UIAnimComponent>();
        private readonly HashSet<UIAnimComponent> pending = new HashSet<UIAnimComponent>();
        private bool showing;
        private bool bound;

        public event Action<bool> Completed;
        public bool IsPlaying { get; private set; }
        public IReadOnlyList<UIAnimComponent> Animations => members;

        private void OnEnable() => Bind();

        private void Bind()
        {
            if (bound) return;
            members.Clear();
            foreach (UIAnimComponent animation in animations)
            {
                if (animation == null || members.Contains(animation)) continue;
                members.Add(animation);
                animation.TransitionCompleted += HandleCompleted;
                animation.Disabled += HandleDisabled;
            }
            bound = true;
        }

        public void Show() => Play(true);
        public void Hide() => Play(false);

        public void HideImmediately()
        {
            Bind();
            Stop();
            foreach (UIAnimComponent animation in members) if (animation != null) animation.HideImmediately();
            SetInteraction(false);
        }

        private void Play(bool visible)
        {
            Bind();
            // Members need their playing state to retarget from the current pose.
            pending.Clear();
            showing = visible;
            SetInteraction(false);
            foreach (UIAnimComponent animation in members)
                if (animation != null && animation.isActiveAndEnabled) pending.Add(animation);
            IsPlaying = true;
            if (pending.Count == 0) { Finish(); return; }
            foreach (UIAnimComponent animation in members)
            {
                if (animation == null || !animation.isActiveAndEnabled) continue;
                if (visible) animation.Show(); else animation.Hide();
            }
        }

        private void HandleCompleted(UIAnimComponent animation, bool visible)
        {
            if (visible == showing) RetireMember(animation);
        }

        private void HandleDisabled(UIAnimComponent animation) => RetireMember(animation);

        private void RetireMember(UIAnimComponent animation)
        {
            if (!isActiveAndEnabled || !IsPlaying || !pending.Remove(animation)) return;
            if (pending.Count == 0) Finish();
        }

        private void Finish()
        {
            IsPlaying = false;
            SetInteraction(showing);
            Completed?.Invoke(showing);
        }

        private void SetInteraction(bool enabled)
        {
            if (interactionGroup == null) return;
            interactionGroup.interactable = enabled;
            interactionGroup.blocksRaycasts = enabled;
        }

        public void Stop()
        {
            IsPlaying = false;
            pending.Clear();
            foreach (UIAnimComponent animation in members) if (animation != null) animation.Stop();
        }

        private void OnDisable()
        {
            Stop();
            foreach (UIAnimComponent animation in members)
            {
                if (animation == null) continue;
                animation.TransitionCompleted -= HandleCompleted;
                animation.Disabled -= HandleDisabled;
                animation.ResetPose();
            }
            bound = false;
            SetInteraction(false);
        }
    }
}
