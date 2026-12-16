using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace UnscriptedEngine
{
    [DisallowMultipleComponent]
    [AddComponentMenu("Unscripted Engine/Object Animation/" + nameof(ObjectAnimBrain))]
    public sealed class ObjectAnimBrain : MonoBehaviour
    {
        internal const float DefaultDuration = 0.3f;
        [Tooltip("Empty: use components on this object only. Explicit lists may include child visuals.")]
        [SerializeField] private ObjectAnimComponent[] components;
        [Min(0f)] [SerializeField] private float duration = DefaultDuration;
        [Tooltip("Total cycles, including the first. Zero repeats until Stop or ResetPose.")]
        [Min(0)] [SerializeField] private int cycles = 1;
        [SerializeField] private bool playOnEnable;
        [SerializeField] private bool useUnscaledTime;
        [SerializeField] private ObjectTimeScale timeScale;
        [SerializeField] private UnityEvent completed = new UnityEvent();
        private readonly List<ObjectAnimComponent> active = new();
        private double elapsed;
        private float playingDuration;
        private int playingCycles;
        private bool reversing;
        private bool holdAtStartOnReverse;

        public bool IsPlaying { get; private set; }
        public float Duration { get => duration; set => duration = Mathf.Max(0f, value); }
        public int Cycles { get => cycles; set => cycles = Mathf.Max(0, value); }
        public bool UseUnscaledTime { get => useUnscaledTime; set => useUnscaledTime = value; }
        public bool PlayOnEnable { get => playOnEnable; set => playOnEnable = value; }
        public ObjectTimeScale TimeScale { get => timeScale; set => timeScale = value; }
        public UnityEvent Completed => completed;

        internal ObjectAnimComponent[] GetAnimationComponents() =>
            components != null && components.Length > 0 ? components : GetComponents<ObjectAnimComponent>();

        /// <summary>Replace the composition, restoring the previous pose first.</summary>
        public void SetComponents(params ObjectAnimComponent[] values)
        {
            ResetPose();
            components = values == null ? null : (ObjectAnimComponent[])values.Clone();
        }

        [ContextMenu("Play")]
        public void Play()
        {
            ResetPose();
            if (!isActiveAndEnabled || (timeScale != null && !timeScale.DrivesMotion)) return;
            foreach (var component in GetAnimationComponents())
                if (component != null && !active.Contains(component) && component.Capture(this)) active.Add(component);
            if (active.Count == 0) return;
            elapsed = 0;
            reversing = false;
            holdAtStartOnReverse = false;
            playingDuration = duration;
            playingCycles = cycles;
            if (playingDuration <= 0f)
            {
                Sample(1f);
                completed.Invoke();
                return;
            }
            Sample(0f);
            StartClock();
        }

        /// <summary>Continue a captured single cycle toward its end, or start fresh.</summary>
        public void PlayForward()
        {
            if (!isActiveAndEnabled) return;
            if (active.Count == 0 || playingCycles != 1)
            {
                Play();
                return;
            }
            reversing = false;
            holdAtStartOnReverse = false;
            if (elapsed >= playingDuration)
            {
                Stop();
                return;
            }
            StartClock();
        }

        /// <summary>Rewind a captured single cycle from its current pose.</summary>
        public void PlayReverse()
        {
            if (!isActiveAndEnabled || active.Count == 0 || playingCycles != 1) return;
            holdAtStartOnReverse = false;
            if (elapsed <= 0)
            {
                ResetPose();
                return;
            }
            reversing = true;
            StartClock();
        }

        /// <summary>Rewind a single cycle from its current pose and retain the first curve sample until reset.</summary>
        public void PlayReverseAndHold()
        {
            if (!isActiveAndEnabled) return;
            if (active.Count == 0 || playingCycles != 1)
            {
                ResetPose();
                if (timeScale != null && !timeScale.DrivesMotion) return;
                foreach (var component in GetAnimationComponents())
                    if (component != null && !active.Contains(component) && component.Capture(this)) active.Add(component);
                if (active.Count == 0) return;
                playingDuration = duration;
                playingCycles = 1;
                elapsed = playingDuration;
            }
            holdAtStartOnReverse = true;
            if (elapsed <= 0 || playingDuration <= 0f)
            {
                elapsed = 0;
                Sample(0f);
                Stop();
                completed.Invoke();
                return;
            }
            reversing = true;
            StartClock();
        }

        private void StartClock()
        {
            if (IsPlaying) return;
            IsPlaying = true;
            UpdateManager.RegisterUpdate(this, Tick);
        }

        private void Tick(float deltaTime)
        {
            if (timeScale != null && !timeScale.DrivesMotion) { Stop(); return; }
            float seconds = useUnscaledTime ? Time.unscaledDeltaTime : deltaTime;
            if (timeScale != null)
            {
                seconds = timeScale.ScaleDelta(seconds);
                if (seconds <= 0f) return;
            }
            Advance(seconds);
        }

        /// <summary>Advance by seconds; also supports deterministic previews and tests.</summary>
        public void Advance(float seconds)
        {
            if (!IsPlaying || !isActiveAndEnabled || float.IsNaN(seconds) || float.IsInfinity(seconds)) return;
            float step = Mathf.Max(0f, seconds);
            if (reversing)
            {
                elapsed -= step;
                if (elapsed <= 0)
                {
                    elapsed = 0;
                    if (holdAtStartOnReverse)
                    {
                        Sample(0f);
                        Stop();
                    }
                    else ResetPose();
                    completed.Invoke();
                }
                else Sample((float)(elapsed / playingDuration));
                return;
            }
            elapsed += step;
            if (playingCycles > 0 && elapsed >= (double)playingDuration * playingCycles)
            {
                elapsed = (double)playingDuration * playingCycles;
                Sample(1f);
                Stop();
                completed.Invoke();
                return;
            }
            Sample((float)((elapsed % playingDuration) / playingDuration));
        }

        private void Sample(float progress)
        {
            foreach (var component in active) if (component != null) component.Sample(this, progress);
        }

        /// <summary>Stop the clock, retaining the current pose. ResetPose restores it.</summary>
        [ContextMenu("Stop")]
        public void Stop()
        {
            IsPlaying = false;
            UpdateManager.UnregisterUpdate(this);
        }

        [ContextMenu("Reset Pose")]
        public void ResetPose()
        {
            Stop();
            foreach (var component in active) if (component != null) component.Restore(this);
            active.Clear();
        }

        private void OnEnable() { if (playOnEnable) Play(); }
        private void OnDisable() => ResetPose();
    }
}
