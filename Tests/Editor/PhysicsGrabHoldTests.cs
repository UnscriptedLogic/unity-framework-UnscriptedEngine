using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnscriptedEngine.PhysicsGrab;

namespace UnscriptedEngine.Tests
{
    public sealed class PhysicsGrabHoldTests
    {
        private const float Step = .02f;
        private static readonly Vector3 ViewOrigin = new Vector3(0f, 1f, -5f);
        private Scene scene;
        private PhysicsScene physics;
        private Rigidbody body;
        private PhysicsGrabHold hold;
        private PhysicsGrabSettings settings;

        [SetUp]
        public void Setup()
        {
            scene = SceneManager.CreateScene("Physics Grab Test", new CreateSceneParameters(LocalPhysicsMode.Physics3D));
            physics = scene.GetPhysicsScene();
            body = CreateBody(new Vector3(0f, 1f, 0f));
            hold = new PhysicsGrabHold();
            settings = PhysicsGrabSettings.Default;
        }

        [TearDown]
        public void Cleanup()
        {
            hold.End();
            EditorSceneManager.CloseScene(scene, true);
        }

        private Rigidbody CreateBody(Vector3 position)
        {
            GameObject created = GameObject.CreatePrimitive(PrimitiveType.Cube);
            SceneManager.MoveGameObjectToScene(created, scene);
            created.transform.position = position;
            Rigidbody rigidbody = created.AddComponent<Rigidbody>();
            rigidbody.linearDamping = 0f;
            rigidbody.angularDamping = 0f;
            return rigidbody;
        }

        private void Simulate(int steps)
        {
            for (int index = 0; index < steps; index++)
            {
                hold.Step(Step, settings);
                physics.Simulate(Step);
            }
        }

        [Test]
        public void DynamicBodyMovesToHoldPointWithoutFalling()
        {
            Assert.IsTrue(hold.Begin(body, Vector3.zero, 3f, ViewOrigin, Vector3.forward));
            Assert.IsFalse(body.useGravity, "Gravity is paused while held.");
            Simulate(100);
            Assert.That(Vector3.Distance(body.position, new Vector3(0f, 1f, -2f)), Is.LessThan(.05f));
        }

        [Test]
        public void ReleaseRestoresGravityAndKeepsVelocityForThrows()
        {
            hold.Begin(body, Vector3.zero, 3f, ViewOrigin, Vector3.forward);
            Simulate(2);
            Vector3 velocity = body.linearVelocity;
            hold.End();
            Assert.IsTrue(body.useGravity);
            Assert.That(velocity.sqrMagnitude, Is.GreaterThan(.01f));
            Assert.That(Vector3.Distance(body.linearVelocity, velocity), Is.LessThan(1e-4f));
            Assert.IsFalse(PhysicsGrabHold.IsHeld(body));
        }

        [Test]
        public void HeldBodyCannotBeTakenBySecondHold()
        {
            PhysicsGrabHold other = new PhysicsGrabHold();
            hold.Begin(body, Vector3.zero, 3f, ViewOrigin, Vector3.forward);
            Assert.IsTrue(PhysicsGrabHold.IsHeld(body));
            Assert.IsFalse(other.Begin(body, Vector3.zero, 3f, ViewOrigin, Vector3.forward));
            hold.End();
            Assert.IsTrue(other.Begin(body, Vector3.zero, 3f, ViewOrigin, Vector3.forward));
            other.End();
        }

        [Test]
        public void OffCentreGrabPointIsWhatReachesTheHoldPoint()
        {
            Vector3 grabPoint = new Vector3(.5f, 0f, 0f);
            hold.Begin(body, grabPoint, 3f, ViewOrigin, Vector3.forward);
            Simulate(100);
            Vector3 worldGrab = body.position + body.rotation * grabPoint;
            Assert.That(Vector3.Distance(worldGrab, hold.HoldPoint), Is.LessThan(.05f));
        }

        [Test]
        public void KinematicBodyIsMovedDirectly()
        {
            body.isKinematic = true;
            hold.Begin(body, Vector3.zero, 2f, ViewOrigin, Vector3.forward);
            Simulate(1);
            Assert.That(Vector3.Distance(body.position, new Vector3(0f, 1f, -3f)), Is.LessThan(1e-3f));
        }

        [Test]
        public void FreezingHeldBodyPreservesItsCurrentRotation()
        {
            Assert.IsTrue(hold.Begin(body, Vector3.zero, 5f, ViewOrigin, Vector3.forward));
            Quaternion frozenRotation = Quaternion.Euler(25f, 40f, 15f);
            body.rotation = frozenRotation;
            Assert.IsTrue(PhysicsGrabToggles.Apply(body, PhysicsGrabToggle.Kinematic));
            Simulate(1);
            hold.End();
            physics.Simulate(Step);
            Assert.That(Quaternion.Angle(body.rotation, frozenRotation), Is.LessThan(.01f));
        }

        [Test]
        public void HeldBodyTurnsWithViewYaw()
        {
            hold.Begin(body, Vector3.zero, 5f, ViewOrigin, Vector3.forward);
            hold.SetView(ViewOrigin, Vector3.right);
            Simulate(150);
            Assert.That(Quaternion.Angle(body.rotation, Quaternion.Euler(0f, 90f, 0f)), Is.LessThan(2f));
        }

        [Test]
        public void PositionLockKeepsBodyInPlaceButAllowsRotation()
        {
            Assert.IsTrue(PhysicsGrabToggles.Apply(body, PhysicsGrabToggle.LockPosition));
            Vector3 start = body.position;
            hold.Begin(body, Vector3.zero, 3f, ViewOrigin, Vector3.forward);
            hold.SetView(ViewOrigin, Vector3.right);
            Simulate(150);
            Assert.That(Vector3.Distance(body.position, start), Is.LessThan(1e-3f));
            Assert.That(Quaternion.Angle(body.rotation, Quaternion.Euler(0f, 90f, 0f)), Is.LessThan(2f));
        }

        [Test]
        public void RotationLockMovesBodyWithoutTurning()
        {
            Assert.IsTrue(PhysicsGrabToggles.Apply(body, PhysicsGrabToggle.LockRotation));
            hold.Begin(body, Vector3.zero, 5f, ViewOrigin, Vector3.forward);
            hold.SetView(ViewOrigin, Vector3.right);
            Simulate(150);
            Assert.That(Quaternion.Angle(body.rotation, Quaternion.identity), Is.LessThan(.01f));
            Assert.That(Vector3.Distance(body.position, ViewOrigin + Vector3.right * 5f), Is.LessThan(.05f));
        }

        [Test]
        public void TogglesFlipAndPartialLocksCountAsOff()
        {
            Assert.IsTrue(PhysicsGrabToggles.Apply(body, PhysicsGrabToggle.Kinematic));
            Assert.IsTrue(body.isKinematic);
            Assert.IsFalse(PhysicsGrabToggles.Apply(body, PhysicsGrabToggle.Kinematic));

            body.constraints = RigidbodyConstraints.FreezePositionX;
            Assert.IsFalse(PhysicsGrabToggles.IsEnabled(body, PhysicsGrabToggle.LockPosition));
            Assert.IsTrue(PhysicsGrabToggles.Apply(body, PhysicsGrabToggle.LockPosition));
            Assert.AreEqual(RigidbodyConstraints.FreezePosition, body.constraints);
            Assert.IsFalse(PhysicsGrabToggles.Apply(body, PhysicsGrabToggle.LockPosition));
            Assert.AreEqual(RigidbodyConstraints.None, body.constraints);
        }

        [Test]
        public void InvalidViewAndDistanceInputAreRejected()
        {
            Assert.IsFalse(hold.Begin(body, Vector3.zero, 3f, ViewOrigin, Vector3.zero));
            Assert.IsFalse(hold.Begin(body, new Vector3(float.NaN, 0f, 0f), 3f, ViewOrigin, Vector3.forward));
            Assert.IsTrue(hold.Begin(body, Vector3.zero, 3f, ViewOrigin, Vector3.forward));
            Assert.IsFalse(hold.SetView(new Vector3(float.PositiveInfinity, 0f, 0f), Vector3.forward));
            hold.SetDistance(100f, 1f, 10f);
            Assert.AreEqual(10f, hold.Distance);
            hold.SetDistance(float.NaN, 1f, 10f);
            Assert.AreEqual(10f, hold.Distance);
            hold.SetDistance(0f, 1f, 10f);
            Assert.AreEqual(1f, hold.Distance);
        }

        [Test]
        public void AngularVelocityTakesShortestPathAndIsClamped()
        {
            Vector3 velocity = PhysicsGrabHold.CalculateAngularVelocity(Quaternion.identity, Quaternion.Euler(0f, 270f, 0f), settings);
            Assert.That(velocity.y, Is.LessThan(0f), "270 degrees should turn the short way (-90).");
            Assert.That(velocity.magnitude, Is.LessThanOrEqualTo(settings.MaxAngularSpeed + 1e-4f));
            Assert.AreEqual(Vector3.zero, PhysicsGrabHold.CalculateAngularVelocity(Quaternion.identity, Quaternion.identity, settings));
        }
    }
}
