using System;
using NUnit.Framework;
using UnityEngine;

namespace Box3D.Tests
{
    public class TransformSyncTests : Fixture
    {
        private GameObject _target;

        [SetUp]
        public void CreateTarget() => _target = new GameObject("Target");

        [TearDown]
        public void DestroyTarget() => UnityEngine.Object.DestroyImmediate(_target);

        [Test]
        public void InterpolatesBetweenTheLastTwoSteps()
        {
            using Box3DWorld world = Weightless();
            Box3DBodyHandle body = Cube(world, Vector3.one);
            var sync = new Box3DTransformSync(world);
            Must(sync.Bind(body, _target.transform));
            Assert.That(_target.transform.position, Is.EqualTo(Vector3.one));

            Must(world.SetVelocity(body, Vector3.right * 60f, Vector3.up * 6f));
            sync.Capture(world.StepAndReadStates(Dt)); // 1 m and 0.1 rad per step
            B3uBodyState state = State(world, body);
            sync.Apply(0.25f);
            Assert.That(_target.transform.position.x, Is.EqualTo(1.25f).Within(1e-3f));
            Assert.That(Quaternion.Angle(Quaternion.identity, _target.transform.rotation),
                Is.EqualTo(0.025f * Mathf.Rad2Deg).Within(0.05f));
            sync.Apply(7f); // clamped
            Assert.That(_target.transform.position.Equals(state.Pose.position), Is.True);
            sync.Capture(world.StepAndReadStates(Dt));
            sync.Apply(0f);
            Assert.That(_target.transform.position.x, Is.EqualTo(2f).Within(1e-3f));
            sync.Apply();
            Assert.That(_target.transform.position.x, Is.EqualTo(3f).Within(1e-3f));
        }

        [Test]
        public void RestingBodiesAreNotWritten()
        {
            using var world = new Box3DWorld();
            Floor(world);
            Box3DBodyHandle body = Cube(world, Vector3.up * 0.6f);
            var sync = new Box3DTransformSync(world);
            Must(sync.Bind(body, _target.transform));
            for (int i = 0; i < 150; i++)
            {
                sync.Capture(world.StepAndReadStates(Dt));
                sync.Apply(0.5f);
            }
            Assert.That(State(world, body).IsAwake, Is.False);
            Assert.That(_target.transform.position.Equals(State(world, body).Pose.position), Is.True, "rests exactly on the pose");

            // Unity ignores writes of an unchanged pose, so look for a write by moving the Transform away first.
            _target.transform.position = Vector3.left;
            sync.Capture(world.StepAndReadStates(Dt));
            sync.Apply(0.5f);
            Assert.That(_target.transform.position, Is.EqualTo(Vector3.left));

            Must(world.AddImpulse(body, Vector3.up * 5000f));
            sync.Capture(world.StepAndReadStates(Dt));
            sync.Apply();
            Assert.That(_target.transform.position.Equals(State(world, body).Pose.position), Is.True);
        }

        [Test]
        public void SnapSkipsTheSweepAfterATeleport()
        {
            using Box3DWorld world = Weightless();
            Box3DBodyHandle body = Cube(world, Vector3.zero);
            var sync = new Box3DTransformSync(world);
            Must(sync.Bind(body, _target.transform));
            Must(world.Place(body, Vector3.up * 100f));
            Must(sync.Snap(body));
            sync.Capture(world.StepAndReadStates(Dt));
            sync.Apply(0.5f);
            Assert.That(_target.transform.position.y, Is.EqualTo(100f));
        }

        [Test]
        public void BindingsFollowBodyAndTransformLifetimes()
        {
            using Box3DWorld world = Weightless();
            Box3DBodyHandle first = Cube(world, Vector3.zero);
            var sync = new Box3DTransformSync(world);
            Assert.That(sync.Bind(first, null).Error, Is.EqualTo(Box3DError.InvalidArgument));
            Assert.That(sync.Bind(default, _target.transform).Error, Is.EqualTo(Box3DError.StaleHandle));
            Must(sync.Bind(first, _target.transform));

            // A new body in the recycled slot must not move the old body's Transform.
            Must(world.DestroyBody(first));
            Box3DBodyHandle second = Cube(world, Vector3.up * 9f);
            Assert.That(second.Slot, Is.EqualTo(first.Slot));
            Must(world.SetVelocity(second, Vector3.right));
            sync.Capture(world.StepAndReadStates(Dt));
            sync.Apply();
            Assert.That(_target.transform.position, Is.EqualTo(Vector3.zero));
            Assert.That(sync.Snap(second).Error, Is.EqualTo(Box3DError.StaleHandle));

            Assert.That(sync.Count, Is.Zero);
            var shortLived = new GameObject("Short-lived");
            Must(sync.Bind(second, shortLived.transform));
            Assert.That(sync.Count, Is.EqualTo(1));
            Assert.That(sync.Unbind(first), Is.False);
            UnityEngine.Object.DestroyImmediate(shortLived); // still settled, no intervening Capture
            sync.Apply();
            Assert.That(sync.Count, Is.Zero);
            Must(sync.Bind(second, _target.transform));
            Assert.That(sync.Unbind(second) && sync.Count == 0, Is.True);
        }
    }
}
