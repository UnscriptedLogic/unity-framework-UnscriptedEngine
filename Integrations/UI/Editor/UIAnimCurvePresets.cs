using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace UnscriptedEngine.UI
{
    internal static class UIAnimCurvePresets
    {
        internal static void ShowMenu(UIAnimComponent component)
        {
            GenericMenu menu = new GenericMenu();
            AddPreset(menu, component, "Linear", () => AnimationCurve.Linear(0f, 0f, 1f, 1f));
            AddPreset(menu, component, "Ease In", () => CreateCurve(0f, 3f));
            AddPreset(menu, component, "Ease Out", () => CreateCurve(3f, 0f));
            AddPreset(menu, component, "Ease In–Out", () => CreateCurve(0f, 0f));
            AddPreset(menu, component, "Ease Out–In", () => new AnimationCurve(
                new Keyframe(0f, 0f, 3f, 3f), new Keyframe(0.5f, 0.5f), new Keyframe(1f, 1f, 3f, 3f)));
            AddPreset(menu, component, "Overshoot", () => new AnimationCurve(
                new Keyframe(0f, 0f, 2f, 2f), new Keyframe(0.7f, 1.12f), new Keyframe(1f, 1f)));
            AddPreset(menu, component, "Anticipate", () => new AnimationCurve(
                new Keyframe(0f, 0f), new Keyframe(0.3f, -0.12f), new Keyframe(1f, 1f, 2f, 2f)));
            AddPreset(menu, component, "Bounce", () => new AnimationCurve(
                new Keyframe(0f, 0f, 0f, 0f), new Keyframe(0.55f, 1f, 3.5f, -2f),
                new Keyframe(0.72f, 0.84f), new Keyframe(0.84f, 1f, 2f, -1f),
                new Keyframe(0.92f, 0.96f), new Keyframe(1f, 1f, 1f, 0f)));
            AddPreset(menu, component, "Step", () => new AnimationCurve(
                new Keyframe(0f, 0f, 0f, float.PositiveInfinity),
                new Keyframe(0.5f, 1f, float.PositiveInfinity, 0f), new Keyframe(1f, 1f)));
            menu.AddSeparator(string.Empty);
            menu.AddItem(new GUIContent("Mirror Timing"), false, () => ApplyCurve(component, MirrorTiming));
            menu.ShowAsContext();
        }

        private static AnimationCurve CreateCurve(float startTangent, float endTangent) => new AnimationCurve(
            new Keyframe(0f, 0f, startTangent, startTangent), new Keyframe(1f, 1f, endTangent, endTangent));

        private static void AddPreset(GenericMenu menu, UIAnimComponent component, string name, Func<AnimationCurve> create)
        {
            menu.AddItem(new GUIContent(name), false, () => ApplyCurve(component, _ => create()));
        }

        private static void ApplyCurve(UIAnimComponent component, Func<AnimationCurve, AnimationCurve> edit)
        {
            if (component == null) return;
            using SerializedObject settings = new SerializedObject(component);
            SerializedProperty easing = settings.FindProperty("easing");
            easing.animationCurveValue = edit(easing.animationCurveValue);
            settings.ApplyModifiedProperties();
        }

        private static AnimationCurve MirrorTiming(AnimationCurve source)
        {
            Keyframe[] originalKeys = source.keys;
            List<Keyframe> mirroredKeys = new List<Keyframe>(originalKeys.Length);
            for (int index = originalKeys.Length - 1; index >= 0; index--)
            {
                Keyframe key = originalKeys[index];
                WeightedMode mode = key.weightedMode switch
                {
                    WeightedMode.In => WeightedMode.Out,
                    WeightedMode.Out => WeightedMode.In,
                    _ => key.weightedMode
                };
                float time = 1f - key.time;
                mirroredKeys.Add(new Keyframe(time, key.value,
                    MirrorTangent(key.outTangent), MirrorTangent(key.inTangent),
                    key.outWeight, key.inWeight) { weightedMode = mode });

                if (index == 0) continue;
                Keyframe previous = originalKeys[index - 1];
                if (key.value == previous.value ||
                    (!float.IsInfinity(key.inTangent) && !float.IsInfinity(previous.outTangent)))
                    continue;

                // Unity holds the left key on a step. Add a key just after the reflected jump.
                float stepTime = time + Mathf.Min(0.00001f, (key.time - previous.time) * 0.5f);
                if (stepTime > time && stepTime < 1f - previous.time)
                    mirroredKeys.Add(new Keyframe(stepTime, previous.value, float.PositiveInfinity, float.PositiveInfinity));
            }

            return new AnimationCurve(mirroredKeys.ToArray()) { preWrapMode = source.postWrapMode, postWrapMode = source.preWrapMode };
        }

        private static float MirrorTangent(float tangent) => float.IsInfinity(tangent) ? tangent : -tangent;
    }
}
