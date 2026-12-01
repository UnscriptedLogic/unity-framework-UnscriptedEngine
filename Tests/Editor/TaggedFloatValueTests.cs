using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace UnscriptedEngine.Tests
{
    public sealed class TaggedFloatValueTests
    {
        private GameObject owner;
        private TaggedFloatValue value;

        [SetUp]
        public void SetUp()
        {
            owner = new GameObject("Tagged float test");
            value = owner.AddComponent<TaggedFloatValue>();
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(owner);
        }

        [Test]
        public void OfflineChangesClampAndOnlyNotifyWhenChanged()
        {
            int notifications = 0;
            float received = -1f;
            value.OnValueChanged.AddListener(next => { notifications++; received = next; });
            Assert.That(value.TrySetValue(150f), Is.True);
            Assert.That(value.Value, Is.EqualTo(100f));
            value.AddValue(-125f);
            Assert.That(value.Value, Is.Zero);
            Assert.That(received, Is.Zero);
            value.SetValue(-10f);
            Assert.That(notifications, Is.EqualTo(1));
            value.ResetValue();
            Assert.That(value.Value, Is.EqualTo(100f));
            Assert.That(notifications, Is.EqualTo(2));
        }

        [Test]
        public void CustomBoundsAndDisabledClampAreRespected()
        {
            SerializedObject settings = new SerializedObject(value);
            settings.FindProperty("minimum").floatValue = -20f;
            settings.FindProperty("maximum").floatValue = 40f;
            settings.ApplyModifiedPropertiesWithoutUndo();
            value.SetValue(-100f);
            Assert.That(value.Value, Is.EqualTo(-20f));
            value.SetValue(100f);
            Assert.That(value.Value, Is.EqualTo(40f));
            settings.Update();
            settings.FindProperty("clampValue").boolValue = false;
            settings.ApplyModifiedPropertiesWithoutUndo();
            value.SetValue(250f);
            Assert.That(value.Value, Is.EqualTo(250f));
        }

        [Test]
        public void ExplicitDamageReportsActualLossBeforeLethalListeners()
        {
            value.SetValue(7f);
            int reports = 0;
            DamageReport received = default;
            System.Action<DamageReport> listener = report => { reports++; received = report; };
            DamageFeedback.Applied += listener;
            value.OnValueChanged.AddListener(next => { if (next <= 0f) Assert.That(reports, Is.EqualTo(1)); });
            try
            {
                Assert.That(value.TryApplyDamage(999f, owner.transform), Is.True);
                Assert.That(received.Amount, Is.EqualTo(7f));
                Assert.That(received.Source, Is.EqualTo(owner.transform));
                Assert.That(value.TryApplyDamage(1f), Is.False);
                Assert.That(reports, Is.EqualTo(1));
            }
            finally { DamageFeedback.Applied -= listener; }
        }

        [Test]
        public void ConfigurationHealingAndRejectedDamageStaySilent()
        {
            int reports = 0;
            System.Action<DamageReport> listener = _ => reports++;
            DamageFeedback.Applied += listener;
            try
            {
                value.TrySetValue(20f);
                value.AddValue(10f);
                value.ResetValue();
                value.TryApplyDamage(float.NaN);
                value.TryApplyDamage(-1f);
                value.TryApplyDamage(0f);
                Assert.That(reports, Is.Zero);
            }
            finally { DamageFeedback.Applied -= listener; }
        }

        [Test]
        public void DamageSourceScopeRestoresNestedAttribution()
        {
            Assert.That(DamageFeedback.CurrentSource, Is.Null);
            using (DamageFeedback.WithSource(owner.transform))
            {
                using (DamageFeedback.WithSource(null)) Assert.That(DamageFeedback.CurrentSource, Is.Null);
                Assert.That(DamageFeedback.CurrentSource, Is.EqualTo(owner.transform));
            }
            Assert.That(DamageFeedback.CurrentSource, Is.Null);
        }

        [Test]
        public void NonFiniteInputsDoNotCorruptValueOrNotifyListeners()
        {
            value.SetValue(25f);
            int notifications = 0;
            value.OnValueChanged.AddListener(next => notifications++);
            Assert.That(value.TrySetValue(float.NaN), Is.False);
            Assert.That(value.TrySetValue(float.PositiveInfinity), Is.False);
            Assert.That(value.TrySetValue(float.NegativeInfinity), Is.False);
            Assert.That(value.Value, Is.EqualTo(25f));
            Assert.That(notifications, Is.Zero);
        }
    }
}
