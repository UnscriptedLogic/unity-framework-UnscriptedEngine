using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace UnscriptedEngine.UI.Tests
{
    public sealed class RadialMenuLayoutTests
    {
        private GameObject root;
        private RadialMenuLayout layout;

        [SetUp]
        public void CreateLayout()
        {
            root = new GameObject("Radial layout", typeof(RectTransform), typeof(RadialMenuLayout));
            layout = root.GetComponent<RadialMenuLayout>();
            ConfigureLayout(360f, true);
        }

        [TearDown]
        public void DestroyLayout() => Object.DestroyImmediate(root);

        [Test]
        public void FullRingLeavesOneIntervalBetweenFirstAndLast()
        {
            AssertPlacement(0, 4, new Vector2(0, 40));
            AssertPlacement(1, 4, new Vector2(40, 0));
            AssertPlacement(2, 4, new Vector2(0, -40));
            AssertPlacement(3, 4, new Vector2(-40, 0));
        }

        [Test]
        public void PartialArcIncludesEndpointsAndHonorsDirection()
        {
            ConfigureLayout(180f, false);
            AssertPlacement(0, 3, new Vector2(0, 40));
            AssertPlacement(1, 3, new Vector2(-40, 0));
            AssertPlacement(2, 3, new Vector2(0, -40));
            AssertPlacement(0, 1, new Vector2(0, 40));
        }

        [Test]
        public void LayoutSkipsInactiveChildrenAndKeepsAuthoredDimensions()
        {
            RectTransform first = CreateChild("First", new Vector2(87, 45));
            CreateChild("Hidden", new Vector2(55, 69)).gameObject.SetActive(false);
            RectTransform last = CreateChild("Last", new Vector2(100, 41));

            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)root.transform);

            Assert.That(Vector2.Distance(first.anchoredPosition, new Vector2(0, 40)), Is.LessThan(0.01f));
            Assert.That(Vector2.Distance(last.anchoredPosition, new Vector2(0, -40)), Is.LessThan(0.01f));
            Assert.That(first.rect.size, Is.EqualTo(new Vector2(87, 45)));
            Assert.That(last.rect.size, Is.EqualTo(new Vector2(100, 41)));
        }

        [Test]
        public void RadialSpreadUsesLayoutCenterAndRestoresPlacementAfterPreview()
        {
            SerializedObject settings = new(layout);
            Vector2 center = new(10f, -5f);
            settings.FindProperty("centerOffset").vector2Value = center;
            settings.ApplyModifiedPropertiesWithoutUndo();
            RectTransform first = CreateChild("First", new Vector2(87, 45));
            RectTransform second = CreateChild("Second", new Vector2(73, 46));
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)root.transform);
            UIAnimRadialSpread spread = root.AddComponent<UIAnimRadialSpread>();
            spread.EnterDuration = spread.ExitDuration = 1f;

            spread.BeginEditorPreview(true);
            Assert.That(first.anchoredPosition, Is.EqualTo(center));
            Assert.That(second.anchoredPosition, Is.EqualTo(center));
            spread.SampleEditorPreview(true, 0.5f);
            Assert.That(first.anchoredPosition.y, Is.EqualTo(15f).Within(0.01f));
            Assert.That(first.rect.size, Is.EqualTo(new Vector2(87, 45)));
            spread.EndEditorPreview();
            Assert.That(first.anchoredPosition.y, Is.EqualTo(35f).Within(0.01f));

            spread.BeginEditorPreview(false);
            spread.SampleEditorPreview(false, 1f);
            Assert.That(first.anchoredPosition, Is.EqualTo(center));
            Assert.That(second.anchoredPosition, Is.EqualTo(center));
            spread.EndEditorPreview();
            Assert.That(second.anchoredPosition.y, Is.EqualTo(-45f).Within(0.01f));
        }

        [Test]
        public void StaggerRunsInReverseOnExitAndCenterWaitsForLastButton()
        {
            RectTransform first = CreateChild("First", new Vector2(86, 86));
            RectTransform second = CreateChild("Second", new Vector2(86, 86));
            CanvasGroup center = root.AddComponent<CanvasGroup>();
            UIAnimRadialSpread spread = root.AddComponent<UIAnimRadialSpread>();
            spread.EnterDuration = spread.ExitDuration = 1f;
            SerializedObject settings = new(spread);
            settings.FindProperty("enterStagger").floatValue = 0.25f;
            settings.FindProperty("exitStagger").floatValue = 0.25f;
            settings.FindProperty("centerVisuals").objectReferenceValue = center;
            settings.FindProperty("centerEnterDuration").floatValue = 0.2f;
            settings.FindProperty("centerExitDuration").floatValue = 0.2f;
            settings.ApplyModifiedPropertiesWithoutUndo();

            spread.BeginEditorPreview(true);
            spread.SampleEditorPreview(true, 0.2f);
            Assert.That(first.anchoredPosition.y, Is.GreaterThan(0f));
            Assert.That(second.anchoredPosition.y, Is.Zero);
            spread.SampleEditorPreview(true, 1.25f);
            Assert.That(second.anchoredPosition.y, Is.EqualTo(-40f).Within(0.01f));
            Assert.That(center.alpha, Is.Zero);
            spread.SampleEditorPreview(true, 1.35f);
            Assert.That(center.alpha, Is.EqualTo(0.5f).Within(0.01f));
            spread.EndEditorPreview();

            spread.BeginEditorPreview(false);
            spread.SampleEditorPreview(false, 0.2f);
            Assert.That(first.anchoredPosition.y, Is.EqualTo(40f).Within(0.01f));
            Assert.That(second.anchoredPosition.y, Is.GreaterThan(-40f));
            spread.SampleEditorPreview(false, 1.25f);
            Assert.That(first.anchoredPosition.y, Is.Zero);
            Assert.That(center.alpha, Is.EqualTo(1f));
            spread.SampleEditorPreview(false, 1.35f);
            Assert.That(center.alpha, Is.EqualTo(0.5f).Within(0.01f));
            spread.EndEditorPreview();
            Assert.That(center.alpha, Is.EqualTo(1f));
        }

        private void ConfigureLayout(float arc, bool clockwise)
        {
            SerializedObject settings = new(layout);
            settings.FindProperty("radius").floatValue = 40f;
            settings.FindProperty("arcSpan").floatValue = arc;
            settings.FindProperty("clockwise").boolValue = clockwise;
            settings.ApplyModifiedPropertiesWithoutUndo();
        }

        private void AssertPlacement(int index, int count, Vector2 expected)
        {
            layout.GetPlacement(index, count, out Vector2 actual, out Quaternion rotation);
            Assert.That(Vector2.Distance(actual, expected), Is.LessThan(0.01f));
            Assert.That(rotation, Is.EqualTo(Quaternion.identity));
        }

        private RectTransform CreateChild(string childName, Vector2 size)
        {
            RectTransform child = new GameObject(childName, typeof(RectTransform)).GetComponent<RectTransform>();
            child.SetParent(root.transform, false);
            child.sizeDelta = size;
            return child;
        }
    }
}
