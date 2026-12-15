using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace UnscriptedEngine.UI.Tests
{
    public sealed class UIAnimGroupTests
    {
        [Test]
        public void ReopeningInterruptedEntrancePreservesCurrentPose()
        {
            GameObject root = new("Animated group", typeof(RectTransform));
            try
            {
                root.SetActive(false);
                UIAnimFade fade = root.AddComponent<UIAnimFade>();
                fade.EnterDuration = 1f;
                fade.ExitDuration = 1f;
                CanvasGroup visual = root.GetComponent<CanvasGroup>();
                UIAnimGroup group = root.AddComponent<UIAnimGroup>();
                SerializedObject settings = new(group);
                SerializedProperty members = settings.FindProperty("animations");
                members.arraySize = 1;
                members.GetArrayElementAtIndex(0).objectReferenceValue = fade;
                settings.ApplyModifiedPropertiesWithoutUndo();
                root.SetActive(true);

                group.HideImmediately();
                group.Show();
                fade.Advance(0.5f);
                group.Hide();
                fade.Advance(0.25f);
                float interruptedAlpha = visual.alpha;
                Assert.That(interruptedAlpha, Is.GreaterThan(0f));

                group.Show();

                Assert.That(visual.alpha, Is.EqualTo(interruptedAlpha).Within(0.0001f));
                fade.Advance(1f);
                Assert.That(visual.alpha, Is.EqualTo(1f));
                Assert.That(group.IsPlaying, Is.False);
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}
