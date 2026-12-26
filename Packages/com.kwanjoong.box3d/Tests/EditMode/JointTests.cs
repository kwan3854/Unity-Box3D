using System;
using NUnit.Framework;
using UnityEngine;

namespace Box3D.Tests
{
    public class JointTests : Fixture
    {
        [Test]
        public void SeparateAnchorsGiveARodAnAxis()
        {
            using var w = Weightless();
            var a = Must(w.CreateBody(Box3DBodyDesc.Static(default)));
            var b = Cube(w, Vector3.right);
            var frames = Must(w.DescribeJoint(a, b, Vector3.zero, Vector3.right, Quaternion.identity));
            Must(w.CreateDistanceJoint(frames, 2));
            Run(w, 60);
            Assert.That(State(w, b).Pose.position.x, Is.EqualTo(2).Within(.01f));
        }

        [Test]
        public void PlankBridgeHoldsItsRatingAndSnapsOverIt()
        {
            using var world = new Box3DWorld(new Box3DWorldDesc { DisableSleep = true });
            Bridge bridge = PlankBridge(world, 400f);
            Run(world, 120);
            Assert.That(world.ReadBrokenJoints().IsEmpty, Is.True, "20 kg of planks is within the rating");
            Assert.That(State(world, bridge.Planks[1]).Pose.position.y, Is.EqualTo(3f).Within(0.1f));

            // The end seams share the full 196 N weight of the planks. The centre seam carries almost no shear.
            Assert.That(world.TryGetJointLoad(bridge.Seams[0], out B3uJointLoad left), Is.True);
            Assert.That(world.TryGetJointLoad(bridge.Seams[4], out B3uJointLoad right), Is.True);
            Assert.That(Mathf.Abs(left.Force.y) + Mathf.Abs(right.Force.y), Is.EqualTo(196.2f).Within(4f));

            int broken = 0;
            for (int i = 0; i < 60 && broken == 0; i++)
            {
                Must(world.AddForce(bridge.Planks[1], Vector3.down * 2000f));
                Must(world.Step(Dt));
                foreach (Box3DJointHandle joint in world.ReadBrokenJoints())
                {
                    Assert.That(Array.IndexOf(bridge.Seams, joint), Is.GreaterThanOrEqualTo(0));
                    Assert.That(world.IsAlive(joint), Is.False);
                    broken++;
                }
            }
            Assert.That(broken, Is.GreaterThan(0));
            Assert.That(world.GetStats().Joints, Is.EqualTo(5 - broken));
            Assert.That(world.ReadBrokenJoints().IsEmpty, Is.True, "reading empties the queue");
        }

        [Test]
        public void TorqueAloneBreaksAWeld()
        {
            using Box3DWorld world = Weightless();
            Box3DBodyHandle anchor = Must(world.CreateBody(Box3DBodyDesc.Static(Vector3.zero)));
            Box3DBodyHandle shaft = Cube(world, Vector3.zero, new Box3DShapeDesc { Density = 1f });
            Box3DJointDesc desc = Must(world.DescribeJoint(anchor, shaft, Vector3.zero));
            desc.MaxTorque = 5f;
            Box3DJointHandle weld = Must(world.CreateWeldJoint(desc));
            Must(world.AddTorque(shaft, Vector3.forward * 1f));
            Run(world, 1);
            Assert.That(world.IsAlive(weld), Is.True);
            Must(world.AddTorque(shaft, Vector3.forward * 100f));
            Run(world, 1);
            Assert.That(world.IsAlive(weld), Is.False);
            Assert.That(world.ReadBrokenJoints()[0], Is.EqualTo(weld));
        }

        [Test]
        public void SphericalTwistLimitSurvivesSingularSwings()
        {
            using Box3DWorld world = Weightless();
            Box3DBodyHandle anchor = Must(world.CreateBody(Box3DBodyDesc.Static(Vector3.zero)));
            Box3DBodyHandle arm = Cube(world, Vector3.zero, new Box3DShapeDesc { Density = 1f });
            Box3DJointDesc desc = Must(world.DescribeJoint(anchor, arm, Vector3.zero));
            Must(world.CreateSphericalJoint(desc, -Mathf.PI, Mathf.PI));
            // Exactly 180° of swing leaves twist undefined, then 180° of twist, then recovery.
            Quaternion[] poses = { new Quaternion(1f, 0f, 0f, 0f), new Quaternion(0f, 0f, 1f, 0f), Quaternion.identity };
            for (int i = 0; i < 90; i++)
            {
                Must(world.Place(arm, Vector3.zero, poses[i % 3]));
                Must(world.SetVelocity(arm, Vector3.zero, new Vector3(1f, 0f, 30f)));
                Run(world, 1);
                B3uBodyState state = State(world, arm);
                Assert.That(float.IsFinite(state.Pose.position.sqrMagnitude + state.AngularVelocity.sqrMagnitude), Is.True);
                Assert.That(Quaternion.Dot(state.Pose.rotation, state.Pose.rotation), Is.EqualTo(1f).Within(1e-3f));
            }
            Assert.That(world.GetStats().GuardedTwists, Is.EqualTo(30));
            Assert.That(world.GetStats().SanitizedBodies, Is.Zero);
        }

        [Test]
        public void SphericalTwistStopsAtItsLimit()
        {
            using Box3DWorld world = Weightless();
            Box3DBodyHandle anchor = Must(world.CreateBody(Box3DBodyDesc.Static(Vector3.zero)));
            Box3DBodyHandle arm = Cube(world, Vector3.zero, new Box3DShapeDesc { Density = 1f });
            Must(world.CreateSphericalJoint(Must(world.DescribeJoint(anchor, arm, Vector3.zero)), -0.5f, 0.5f));
            for (int i = 0; i < 120; i++)
            {
                Must(world.AddTorque(arm, Vector3.forward));
                Run(world, 1);
            }
            Assert.That(State(world, arm).Pose.rotation.eulerAngles.z, Is.EqualTo(0.5f * Mathf.Rad2Deg).Within(3f));
        }

        // The described frames must match where the bodies are, whatever their orientation. A wrong frame shows up as
        // a jump on the first step.
        [Test]
        public void DescribedJointsStartAtRest([Values] Box3DJointType type)
        {
            using Box3DWorld world = Weightless();
            Quaternion tiltA = Quaternion.Euler(20f, 50f, -35f), tiltB = Quaternion.Euler(-70f, 15f, 110f);
            Vector3 a = new Vector3(1f, 2f, 3f), b = new Vector3(2.5f, 1.5f, 4f), anchor = (a + b) * 0.5f;
            Box3DBodyHandle bodyA = Box(world, Box3DBodyDesc.Dynamic(a, tiltA), Vector3.one * 0.25f);
            Box3DBodyHandle bodyB = Box(world, Box3DBodyDesc.Dynamic(b, tiltB), Vector3.one * 0.25f);
            Box3DJointDesc desc = Must(world.DescribeJoint(bodyA, bodyB, anchor, Quaternion.Euler(10f, 80f, 40f)));
            Box3DResult<Box3DJointHandle> joint = type switch
            {
                Box3DJointType.Weld => world.CreateWeldJoint(desc),
                Box3DJointType.Revolute => world.CreateRevoluteJoint(desc),
                Box3DJointType.Prismatic => world.CreatePrismaticJoint(desc),
                Box3DJointType.Spherical => world.CreateSphericalJoint(desc),
                Box3DJointType.Wheel => world.CreateWheelJoint(desc),
                _ => world.CreateDistanceJoint(
                    new Box3DJointDesc { BodyA = bodyA, BodyB = bodyB }, Vector3.Distance(a, b))
            };
            Assert.That(world.IsAlive(Must(joint)), Is.True);
            Run(world, 30);
            Assert.That(Vector3.Distance(State(world, bodyA).Pose.position, a), Is.LessThan(1e-3f));
            Assert.That(Vector3.Distance(State(world, bodyB).Pose.position, b), Is.LessThan(1e-3f));
            Assert.That(Quaternion.Angle(State(world, bodyB).Pose.rotation, tiltB), Is.LessThan(0.1f));
        }

        [Test]
        public void HingesTurnAboutZAndSlidersMoveAlongX()
        {
            using Box3DWorld world = Weightless();
            Box3DBodyHandle anchor = Must(world.CreateBody(Box3DBodyDesc.Static(Vector3.zero)));
            Box3DBodyHandle door = Cube(world, Vector3.right, new Box3DShapeDesc { LayerBits = 2, MaskBits = 0 });
            Box3DBodyHandle drawer = Cube(world, Vector3.zero, new Box3DShapeDesc { LayerBits = 2, MaskBits = 0 });
            // Frame Z along world Y, frame X along world Z.
            Quaternion upright = Quaternion.LookRotation(Vector3.up, Vector3.right);
            Must(world.CreateRevoluteJoint(Must(world.DescribeJoint(anchor, door, Vector3.zero, upright))));
            Must(world.CreatePrismaticJoint(Must(world.DescribeJoint(anchor, drawer, Vector3.zero, upright))));
            for (int i = 0; i < 60; i++)
            {
                Must(world.AddTorque(door, new Vector3(300f, 300f, 300f)));
                Must(world.AddForce(drawer, new Vector3(1000f, 1000f, 1000f)));
                Run(world, 1);
            }
            B3uBodyState swung = State(world, door), slid = State(world, drawer);
            Assert.That(Mathf.Abs(swung.Pose.position.y), Is.LessThan(0.02f));
            Assert.That(swung.Pose.position.magnitude, Is.EqualTo(1f).Within(0.02f));
            Assert.That(swung.AngularVelocity.y, Is.GreaterThan(0.1f));
            Assert.That(slid.Pose.position.z, Is.EqualTo(0.5f).Within(0.05f)); // 1 m/s² for 1 s
            Assert.That(new Vector2(slid.Pose.position.x, slid.Pose.position.y).magnitude, Is.LessThan(0.02f));
        }
    }
}
