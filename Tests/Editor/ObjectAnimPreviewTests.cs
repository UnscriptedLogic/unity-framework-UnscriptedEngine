using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnscriptedEngine.Editor;

namespace UnscriptedEngine.Tests
{
    public class ObjectAnimPreviewTests
    {
        private Scene scene;
        private ObjectAnimBrain brain;
        private ObjectAnimMove move;
        private ObjectAnimRotate rotate;
        private ObjectAnimScale scale;
        private Transform pivot;
        private int completed;

        [SetUp]
        public void SetUp()
        {
            scene = EditorSceneManager.NewPreviewScene();
            var root = new GameObject("Brain");
            SceneManager.MoveGameObjectToScene(root, scene);
            brain = root.AddComponent<ObjectAnimBrain>();
            brain.Duration = 0f;
            completed = 0;
            brain.Completed.AddListener(() => completed++);

            pivot = new GameObject("Pivot").transform;
            pivot.SetParent(root.transform, false);
            pivot.localPosition = Vector3.up;
            pivot.localRotation = Quaternion.Euler(30f, 0f, 0f);
            pivot.localScale = new Vector3(2f, 3f, 4f);

            move = pivot.gameObject.AddComponent<ObjectAnimMove>();
            move.Shape = ObjectAnimShape.Tween;
            move.Offset = Vector3.right;
            rotate = pivot.gameObject.AddComponent<ObjectAnimRotate>();
            rotate.Shape = ObjectAnimShape.Tween;
            rotate.Degrees = new Vector3(0f, 45f, 0f);
            scale = pivot.gameObject.AddComponent<ObjectAnimScale>();
            scale.Shape = ObjectAnimShape.Tween;
            scale.Multiplier = new Vector3(2f, 1f, 1f);
            brain.SetComponents(move, rotate, scale);
        }

        [TearDown]
        public void TearDown()
        {
            ObjectAnimPreview.Stop();
            EditorSceneManager.ClosePreviewScene(scene);
        }

        [Test]
        public void BrainPreviewAppliesAllChannelsThenRestoresWithoutCompletingRuntime()
        {
            Assert.That(ObjectAnimPreview.Start(brain, null), Is.True);
            Assert.That(pivot.localPosition, Is.EqualTo(Vector3.up + Vector3.right));
            Assert.That(Quaternion.Angle(pivot.localRotation, Quaternion.Euler(30f, 0f, 0f) * Quaternion.Euler(rotate.Degrees)), Is.LessThan(0.02f));
            Assert.That(pivot.localScale, Is.EqualTo(new Vector3(4f, 3f, 4f)));
            Assert.That(completed, Is.Zero);
            Assert.That(brain.IsPlaying, Is.False);

            ObjectAnimPreview.Stop();
            AssertRestored();

            brain.Play();
            Assert.That(completed, Is.EqualTo(1));
            brain.ResetPose();
        }

        [Test]
        public void SoloPreviewRestoresPreviousPreviewAndSamplesOnlyTheSelectedEffect()
        {
            Assert.That(ObjectAnimPreview.Start(brain, null), Is.True);
            Assert.That(ObjectAnimPreview.Start(scale, null), Is.True);
            Assert.That(pivot.localPosition, Is.EqualTo(Vector3.up));
            Assert.That(Quaternion.Angle(pivot.localRotation, Quaternion.Euler(30f, 0f, 0f)), Is.LessThan(0.02f));
            Assert.That(pivot.localScale, Is.EqualTo(new Vector3(4f, 3f, 4f)));
            Assert.That(AnimationMode.IsPropertyAnimated(pivot, "m_LocalScale.x"), Is.True);

            ObjectAnimPreview.Stop();
            AssertRestored();
        }

        private void AssertRestored()
        {
            Assert.That(pivot.localPosition, Is.EqualTo(Vector3.up));
            Assert.That(Quaternion.Angle(pivot.localRotation, Quaternion.Euler(30f, 0f, 0f)), Is.LessThan(0.02f));
            Assert.That(pivot.localScale, Is.EqualTo(new Vector3(2f, 3f, 4f)));
            Assert.That(ObjectAnimPreview.IsActive, Is.False);
            Assert.That(completed, Is.Zero);
        }
    }
}
