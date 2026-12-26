using System;
using NUnit.Framework;
using UnityEngine;

namespace Box3D.Tests
{
    public class MotionAndQueryTests : Fixture
    {
        [Test]
        public void TwelveSidedCylinderRolls()
        {
            using var world = new Box3DWorld();
            Floor(world);
            Box3DBodyHandle barrel = Must(world.CreateBody(Box3DBodyDesc.Dynamic(new Vector3(0f, 0.51f, 0f),
                Quaternion.Euler(0f, 0f, 90f))));
            Must(world.AddCylinderHull(barrel, 0.5f, 0.6f, new Box3DShapeDesc { Density = 600f }));
            Must(world.SetVelocity(barrel, Vector3.forward * 4f, Vector3.right * 8f));
            for (int i = 0; i < 120; i++)
            {
                Run(world, 1);
                // The centre rides between the prism's inner and outer radius, 0.483 and 0.5.
                Assert.That(State(world, barrel).Pose.position.y, Is.InRange(0.45f, 0.57f));
            }
            Assert.That(State(world, barrel).Pose.position.z, Is.GreaterThan(4f));
            Assert.That(Mathf.Abs(State(world, barrel).Pose.position.x), Is.LessThan(0.1f));
        }

        [Test]
        public void ForcesFollowNewton()
        {
            using Box3DWorld world = Weightless();
            var light = new Box3DShapeDesc { Density = 2f }; // a 1 m cube, so 2 kg
            Box3DBodyHandle pushed = Cube(world, Vector3.zero, light), kicked = Cube(world, Vector3.right * 5f, light);
            Box3DBodyHandle spun = Cube(world, Vector3.left * 5f, light);
            Must(world.AddImpulse(kicked, Vector3.forward * 6f));
            for (int i = 0; i < 60; i++)
            {
                Must(world.AddForce(pushed, Vector3.up * 4f));
                Must(world.AddTorque(spun, Vector3.up / 3f)); // inertia 2/6
                Run(world, 1);
            }
            Assert.That(State(world, pushed).LinearVelocity.y, Is.EqualTo(2f).Within(0.02f));
            Assert.That(State(world, kicked).LinearVelocity.z, Is.EqualTo(3f).Within(0.02f));
            Assert.That(State(world, spun).AngularVelocity.y, Is.EqualTo(1f).Within(0.02f));
            Must(world.SetGravity(Vector3.right * 10f));
            Run(world, 60);
            Assert.That(State(world, pushed).LinearVelocity.x, Is.EqualTo(10f).Within(0.1f));
        }

        [Test]
        public void KinematicBodiesReachTheirTargetAndCarryLoads()
        {
            using var world = new Box3DWorld();
            Box3DBodyHandle lift = Box(world, Box3DBodyDesc.Kinematic(Vector3.zero), new Vector3(2f, 0.1f, 2f));
            Box3DBodyHandle load = Cube(world, Vector3.up * 0.6f);
            for (int i = 1; i <= 60; i++)
            {
                Must(world.MoveTo(lift, Vector3.up * (i / 60f), Quaternion.identity, Dt));
                Run(world, 1);
                Assert.That(State(world, lift).Pose.position.y, Is.EqualTo(i / 60f).Within(1e-3f));
            }
            Assert.That(State(world, load).Pose.position.y, Is.EqualTo(1.6f).Within(0.05f));

            // Grab the load, move it, let go.
            Must(world.SetKinematic(load, true));
            Must(world.Place(load, Vector3.up * 5f));
            Run(world, 10);
            Assert.That(State(world, load).Pose.position.y, Is.EqualTo(5f).Within(1e-4f));
            Must(world.SetKinematic(load, false));
            Run(world, 10);
            Assert.That(State(world, load).LinearVelocity.y, Is.LessThan(-1f));
        }

        [Test]
        public void SleepingBodiesReportItAndWakeOnRequest()
        {
            using var world = new Box3DWorld();
            Floor(world);
            Box3DBodyHandle box = Cube(world, Vector3.up * 0.5f);
            Run(world, 150);
            Assert.That(State(world, box).IsAwake, Is.False);
            Assert.That(world.StepAndReadStates(Dt).Length, Is.EqualTo(1), "sleeping bodies are still reported");
            Assert.That(world.GetStats().AwakeBodies, Is.Zero);
            Must(world.WakeUp(box));
            Assert.That(State(world, box).IsAwake, Is.True);
        }

        [Test]
        public void ExplosionsPushOutwards()
        {
            using Box3DWorld world = Weightless();
            Box3DBodyHandle left = Cube(world, Vector3.left * 2f), right = Cube(world, Vector3.right * 2f);
            Box3DBodyHandle far = Cube(world, Vector3.right * 20f);
            Must(world.Explode(Vector3.zero, 5f, 2000f));
            Run(world, 1);
            Assert.That(State(world, left).LinearVelocity.x, Is.LessThan(-0.1f));
            Assert.That(State(world, right).LinearVelocity.x, Is.GreaterThan(0.1f));
            Assert.That(State(world, far).LinearVelocity, Is.EqualTo(Vector3.zero));
        }

        [Test]
        public void RaysAndSweepsReturnTheNearestFirst()
        {
            using Box3DWorld world = Weightless();
            var boxes = new Box3DBodyHandle[4];
            for (int i = 3; i >= 0; i--) // created far to near
            {
                boxes[i] = Box(world, Box3DBodyDesc.Static(Vector3.forward * (4f + 3f * i)), Vector3.one * 0.5f,
                    new Box3DShapeDesc { LayerBits = 1UL << i, MaterialTag = (ushort)(100 + i) });
            }
            Assert.That(world.Raycast(Vector3.zero, Vector3.forward * 7f, 20f, out B3uHit hit), Is.True);
            Assert.That((hit.Body, hit.MaterialTag), Is.EqualTo((boxes[0], (ushort)100)));
            Assert.That(hit.Fraction * 20f, Is.EqualTo(3.5f).Within(1e-3f));
            Assert.That(hit.Point.z, Is.EqualTo(3.5f).Within(1e-3f));
            Assert.That(hit.Normal.z, Is.EqualTo(-1f).Within(1e-3f));
            Assert.That(world.Raycast(Vector3.zero, Vector3.forward, 20f, out hit, 0b1100) && hit.Body == boxes[2], Is.True);
            Assert.That(world.Raycast(Vector3.zero, Vector3.forward, 3f, out _), Is.False);
            Assert.That(world.Raycast(Vector3.zero, Vector3.zero, 3f, out _), Is.False);

            var hits = new B3uHit[8];
            Assert.That(world.RaycastAll(Vector3.zero, Vector3.forward, 20f, hits), Is.EqualTo(4));
            for (int i = 0; i < 4; i++)
            {
                Assert.That(hits[i].Body, Is.EqualTo(boxes[i]));
            }
            Assert.That(world.RaycastAll(Vector3.zero, Vector3.forward, 20f, hits.AsSpan(0, 2)), Is.EqualTo(2));
            Assert.That(hits[1].Body, Is.EqualTo(boxes[1]), "a short buffer keeps the nearest");
            Assert.That(world.RaycastAll(Vector3.zero, Vector3.forward, 20f, Span<B3uHit>.Empty), Is.Zero);

            // 0.6 m above the boxes' top edge a ray misses, a fat enough sphere does not, and a capsule reaches down.
            Vector3 above = Vector3.up * 1.1f;
            Assert.That(world.RaycastAll(above, Vector3.forward, 20f, hits), Is.Zero);
            Assert.That(world.SweepAll(above, 0.5f, Vector3.forward, 20f, hits), Is.Zero);
            Assert.That(world.SweepAll(above, 0.7f, Vector3.forward, 20f, hits), Is.EqualTo(4));
            Assert.That(world.SweepAll(above, Vector3.zero, 0.1f, Vector3.forward, 20f, hits, 0b0010), Is.EqualTo(1));
            Assert.That(hits[0].Body, Is.EqualTo(boxes[1]));
            Assert.That(hits[0].Fraction * 20f, Is.EqualTo(6.4f).Within(0.02f));
        }

        [Test]
        public void EveryShapeIsWhereItWasPut()
        {
            using Box3DWorld world = Weightless();
            Box3DBodyHandle body = Must(world.CreateBody(Box3DBodyDesc.Static(Vector3.zero, Quaternion.Euler(0f, 90f, 0f))));
            Must(world.AddSphere(body, 0.5f, At(0, 1)));
            Must(world.AddCapsule(body, 0.25f, 0.5f, At(4, 2)));
            Must(world.AddCylinderHull(body, 0.5f, 0.9f, At(8, 4)));
            Must(world.AddConvexHull(body, new[]
            {
                Vector3.up * 0.4f, new Vector3(-1f, 0f, -1f), new Vector3(1f, 0f, -1f), Vector3.forward
            }, At(12, 8)));
            Must(world.AddTriangleMesh(body, new[] { new Vector3(-1f, 0.3f, -1f), new Vector3(0f, 0.3f, 1f), new Vector3(1f, 0.3f, -1f) },
                new[] { 0, 1, 2 }, At(16, 16)));
            float[] tops = { 0.5f, 0.75f, 0.9f, 0.4f, 0.3f };
            for (int i = 0; i < tops.Length; i++)
            {
                // Local +Z points along world +X on a body turned 90° about Y.
                Assert.That(world.Raycast(new Vector3(4f * i, 5f, 0f), Vector3.down, 10f, out B3uHit hit, 1UL << i), Is.True);
                Assert.That(hit.Point.y, Is.EqualTo(tops[i]).Within(0.01f), "shape " + i);
                Assert.That(hit.Normal.y, Is.GreaterThan(0.5f), "shape " + i);
            }

            static Box3DShapeDesc At(float z, ulong layer)
                => new Box3DShapeDesc { LocalPosition = Vector3.forward * z, LayerBits = layer };
        }

        [Test]
        public void CompoundsAndFiltersCombine()
        {
            using var world = new Box3DWorld();
            Floor(world, new Box3DShapeDesc { LayerBits = 1 });
            Box3DBodyHandle dumbbell = Must(world.CreateBody(Box3DBodyDesc.Dynamic(Vector3.up * 2f)));
            Must(world.AddSphere(dumbbell, 0.5f, new Box3DShapeDesc { LocalPosition = Vector3.left }));
            Must(world.AddSphere(dumbbell, 0.5f, new Box3DShapeDesc { LocalPosition = Vector3.right }));
            Box3DBodyHandle ghost = Cube(world, new Vector3(5f, 2f, 0f), new Box3DShapeDesc { MaskBits = ~1UL });
            Run(world, 120);
            Assert.That(State(world, dumbbell).Pose.position.y, Is.EqualTo(0.5f).Within(0.02f));
            Assert.That(State(world, ghost).Pose.position.y, Is.LessThan(-5f));
        }
    }
}
