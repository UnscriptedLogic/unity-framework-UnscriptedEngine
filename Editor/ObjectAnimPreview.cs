using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace UnscriptedEngine.Editor
{
    internal sealed class ObjectAnimPreview
    {
        private const double EndPoseHold = 0.35;
        private static readonly string[] PositionPaths = { "m_LocalPosition.x", "m_LocalPosition.y", "m_LocalPosition.z" };
        private static readonly string[] RotationPaths = { "m_LocalRotation.x", "m_LocalRotation.y", "m_LocalRotation.z", "m_LocalRotation.w" };
        private static readonly string[] ScalePaths = { "m_LocalScale.x", "m_LocalScale.y", "m_LocalScale.z" };
        private static ObjectAnimPreview active;

        private readonly Behaviour source;
        private readonly Action repaintInspector;
        private readonly List<(ObjectAnimComponent Effect, Transform Target)> effects = new();
        private readonly List<(EditorCurveBinding Binding, PropertyModification OriginalValue, bool PrefabOverride)> properties = new();
        private AnimationModeDriver driver;
        private double startedAt;
        private double? holdStartedAt;
        private float duration;
        private int cycles;

        private ObjectAnimPreview(Behaviour source, Action repaintInspector)
        {
            this.source = source;
            this.repaintInspector = repaintInspector;
        }

        internal static bool IsActive => active != null;
        internal static bool IsPreviewing(Behaviour source) => active != null && active.source == source;

        internal static bool CanStart(Behaviour source) => source != null && source.isActiveAndEnabled &&
            IsSceneObject(source.transform) && !EditorApplication.isPlayingOrWillChangePlaymode &&
            (!AnimationMode.InAnimationMode() || (active != null && AnimationMode.InAnimationMode(active.driver)));

        internal static bool Start(Behaviour source, Action repaintInspector)
        {
            if (!CanStart(source)) return false;
            Stop();
            var preview = new ObjectAnimPreview(source, repaintInspector);
            active = preview;
            try
            {
                if (!preview.CaptureEffects())
                {
                    Stop();
                    return false;
                }
                preview.driver = ScriptableObject.CreateInstance<AnimationModeDriver>();
                preview.driver.hideFlags = HideFlags.HideAndDontSave;
                AnimationMode.StartAnimationMode(preview.driver);
                preview.startedAt = EditorApplication.timeSinceStartup;
                preview.Subscribe();
                preview.Tick();
                return active == preview;
            }
            catch (Exception exception)
            {
                Stop();
                Debug.LogException(exception, source);
                return false;
            }
        }

        private bool CaptureEffects()
        {
            ObjectAnimComponent[] candidates;
            if (source is ObjectAnimBrain brain)
            {
                candidates = brain.GetAnimationComponents();
                duration = brain.Duration;
                cycles = Mathf.Max(1, brain.Cycles);
            }
            else if (source is ObjectAnimComponent effect)
            {
                candidates = new[] { effect };
                duration = FindOwningBrain(effect)?.Duration ?? ObjectAnimBrain.DefaultDuration;
                cycles = 1;
            }
            else return false;

            if (!float.IsFinite(duration)) return false;
            var bound = new HashSet<(Transform, string)>();
            foreach (ObjectAnimComponent candidate in candidates)
            {
                if (candidate == null || !IsSceneObject(candidate.transform)) continue;
                Transform target = candidate.Target;
                if (!IsSceneObject(target) || !candidate.BeginPreview()) continue;
                effects.Add((candidate, target));
                if (candidate is not ObjectAnimRotate && candidate is not ObjectAnimScale)
                    BindProperties(target, PositionPaths, bound);
                if (candidate is not ObjectAnimMove && candidate is not ObjectAnimScale)
                    BindProperties(target, RotationPaths, bound);
                if (candidate is not ObjectAnimMove && candidate is not ObjectAnimRotate)
                    BindProperties(target, ScalePaths, bound);
            }
            return effects.Count > 0;
        }

        private static ObjectAnimBrain FindOwningBrain(ObjectAnimComponent effect)
        {
            for (Transform scope = effect.transform; scope != null; scope = scope.parent)
            {
                if (scope.TryGetComponent(out ObjectAnimBrain brain) &&
                    Array.IndexOf(brain.GetAnimationComponents(), effect) >= 0) return brain;
            }
            return null;
        }

        private void BindProperties(Transform target, string[] paths, HashSet<(Transform, string)> bound)
        {
            using var serialized = new SerializedObject(target);
            foreach (string path in paths)
            {
                if (!bound.Add((target, path))) continue;
                SerializedProperty property = serialized.FindProperty(path);
                var rest = new PropertyModification
                {
                    target = target,
                    propertyPath = path,
                    value = property.floatValue.ToString("R", CultureInfo.InvariantCulture)
                };
                properties.Add((EditorCurveBinding.FloatCurve(string.Empty, typeof(Transform), path), rest, property.prefabOverride));
            }
        }

        private static bool IsSceneObject(Transform value) => value != null && !EditorUtility.IsPersistent(value) &&
            value.gameObject.scene.IsValid() && value.gameObject.scene.isLoaded;

        private void Subscribe()
        {
            EditorApplication.update += Tick;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorApplication.quitting += Stop;
            AssemblyReloadEvents.beforeAssemblyReload += Stop;
            EditorSceneManager.sceneSaving += OnSceneSaving;
            PrefabStage.prefabSaving += OnPrefabSaving;
            Selection.selectionChanged += Stop;
        }

        private void Tick()
        {
            if (source == null || !source.isActiveAndEnabled || !AnimationMode.InAnimationMode(driver))
            {
                Stop();
                return;
            }
            foreach ((ObjectAnimComponent effect, Transform target) in effects)
            {
                if (effect != null && effect.isActiveAndEnabled && effect.HasPreviewPose && effect.Target == target) continue;
                Stop();
                return;
            }

            double now = EditorApplication.timeSinceStartup;
            double elapsed = now - startedAt;
            if (holdStartedAt.HasValue)
            {
                if (now - holdStartedAt.Value >= EndPoseHold) Stop();
                return;
            }
            bool finished = elapsed >= (double)duration * cycles;
            if (finished) holdStartedAt = now;
            try
            {
                Sample(finished ? 1f : (float)((elapsed % duration) / duration));
                RefreshViews();
            }
            catch (Exception exception)
            {
                Stop();
                Debug.LogException(exception, source);
            }
        }

        private void Sample(float progress)
        {
            AnimationMode.BeginSampling();
            try
            {
                // Register the authored values before each temporary sample so Prefab Mode can restore overrides.
                foreach ((EditorCurveBinding binding, PropertyModification rest, bool prefabOverride) in properties)
                    AnimationMode.AddPropertyModification(binding, rest, prefabOverride);
                foreach ((ObjectAnimComponent effect, Transform _) in effects) effect.SamplePreview(progress);
            }
            finally { AnimationMode.EndSampling(); }
        }

        internal static void Stop()
        {
            ObjectAnimPreview preview = active;
            if (preview == null) return;
            active = null;
            preview.Release();
        }

        private void Release()
        {
            EditorApplication.update -= Tick;
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            EditorApplication.quitting -= Stop;
            AssemblyReloadEvents.beforeAssemblyReload -= Stop;
            EditorSceneManager.sceneSaving -= OnSceneSaving;
            PrefabStage.prefabSaving -= OnPrefabSaving;
            Selection.selectionChanged -= Stop;
            try
            {
                foreach ((ObjectAnimComponent effect, Transform _) in effects)
                    if (effect != null) effect.EndPreview();
            }
            finally
            {
                if (driver != null)
                {
                    if (AnimationMode.InAnimationMode(driver)) AnimationMode.StopAnimationMode(driver);
                    Object.DestroyImmediate(driver);
                }
                RefreshViews();
            }
        }

        private void RefreshViews()
        {
            EditorApplication.QueuePlayerLoopUpdate();
            SceneView.RepaintAll();
            repaintInspector?.Invoke();
        }

        private void OnPlayModeChanged(PlayModeStateChange _) => Stop();
        private void OnSceneSaving(Scene _, string path) => Stop();
        private void OnPrefabSaving(GameObject _) => Stop();
    }
}
