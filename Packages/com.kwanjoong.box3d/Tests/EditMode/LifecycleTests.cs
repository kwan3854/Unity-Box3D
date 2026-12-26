using System;
using System.Collections;
using System.Runtime.CompilerServices;
using System.Threading;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace Box3D.Tests
{
    public class LifecycleTests : Fixture
    {
        private static Box3DWorld _forgotten;

        [Test]
        public void FiftyWorldsReturnEveryEngineByte()
        {
            for (int i = 0; i < 50; i++)
            {
                using (var world = new Box3DWorld(new Box3DWorldDesc { WorkerCount = i % 2 == 0 ? 1 : 4 }))
                {
                    Populate(world);
                    Run(world, 5);
                    Assert.That(Native.b3u_engine_bytes(), Is.GreaterThan(0));
                }
                Assert.That(Native.b3u_engine_bytes(), Is.Zero, "cycle " + i);
            }
        }

        [Test]
        public void DisposedWorldAnswersEverythingWithAnError()
        {
            var world = new Box3DWorld();
            Box3DBodyHandle body = Cube(world, Vector3.zero);
            Must(world.Step(Dt));
            world.Dispose();
            world.Dispose();

            Assert.That(world.IsDisposed && world.NativeId == 0 && world.States.IsEmpty, Is.True);
            Assert.That(world.Step(Dt).Error, Is.EqualTo(Box3DError.WorldDisposed));
            Assert.That(world.StepAndReadStates(Dt).Length, Is.Zero);
            Assert.That(world.LastStep.Error, Is.EqualTo(Box3DError.WorldDisposed));
            Assert.That(world.CreateBody(default).Error, Is.EqualTo(Box3DError.WorldDisposed));
            Assert.That(world.AddForce(body, Vector3.up).Error, Is.EqualTo(Box3DError.WorldDisposed));
            Assert.That(world.DestroyBody(body).Error, Is.EqualTo(Box3DError.WorldDisposed));
            Assert.That(world.DestroyJoint(default).Error, Is.EqualTo(Box3DError.WorldDisposed));
            Assert.That(world.CreateWeldJoint(default).Error, Is.EqualTo(Box3DError.WorldDisposed));
            Assert.That(world.Explode(Vector3.zero, 1f, 1f).Error, Is.EqualTo(Box3DError.WorldDisposed));
            Assert.That(world.SetGravity(Vector3.zero).Error, Is.EqualTo(Box3DError.WorldDisposed));
            Assert.That(world.IsAlive(body) || world.TryGetState(body, out _), Is.False);
            Assert.That(world.Raycast(Vector3.up * 5f, Vector3.down, 10f, out _), Is.False);
            ulong cursor = 0;
            Assert.That(world.ReadContacts(ref cursor).IsEmpty && world.ReadBrokenJoints().IsEmpty, Is.True);
            Assert.That(world.GetStats().Steps, Is.Zero);
        }

        [Test]
        public void StaleHandlesStayRejectedWhenTheirSlotIsReused()
        {
            using var world = new Box3DWorld(new Box3DWorldDesc { BodyCapacity = 2, JointCapacity = 1 });
            Box3DBodyHandle anchor = Box(world, Box3DBodyDesc.Static(Vector3.zero), Vector3.one);
            Box3DBodyHandle previous = default;
            for (int i = 0; i < 200; i++)
            {
                Box3DBodyHandle body = Cube(world, Vector3.up * 3f);
                Assert.That(body.Slot, Is.EqualTo(1));
                Assert.That(body, Is.Not.EqualTo(previous));
                Assert.That(world.IsAlive(previous), Is.False);
                Assert.That(world.AddImpulse(previous, Vector3.up).Error, Is.EqualTo(Box3DError.StaleHandle));
                Assert.That(world.AddSphere(previous, 1f).Error, Is.EqualTo(Box3DError.StaleHandle));

                Box3DJointHandle joint = Must(world.CreateWeldJoint(Must(world.DescribeJoint(anchor, body, Vector3.up))));
                Must(world.DestroyBody(body)); // takes the joint with it
                Assert.That(world.IsAlive(joint) || world.TryGetJointLoad(joint, out _), Is.False);
                Assert.That(world.DestroyJoint(joint).Error, Is.EqualTo(Box3DError.StaleHandle));
                Assert.That(world.DescribeJoint(anchor, body, Vector3.up).Error, Is.EqualTo(Box3DError.StaleHandle));
                previous = body;
            }
        }

        [Test]
        public void HandlesFromAnotherWorldNeverReachIt()
        {
            using var a = Weightless();
            using var b = Weightless();
            Box3DBodyHandle inA = Cube(a, Vector3.zero), inB = Cube(b, Vector3.zero), otherB = Cube(b, Vector3.right * 2f);
            Box3DJointHandle jointB = Must(b.CreateWeldJoint(Must(b.DescribeJoint(inB, otherB, Vector3.right))));

            Assert.That(a.AddImpulse(inB, Vector3.up * 1000f).Error, Is.EqualTo(Box3DError.ForeignHandle));
            Assert.That(a.DestroyBody(inB).Error, Is.EqualTo(Box3DError.ForeignHandle));
            Assert.That(a.DestroyJoint(jointB).Error, Is.EqualTo(Box3DError.ForeignHandle));
            Assert.That(a.CreateWeldJoint(new Box3DJointDesc { BodyA = inA, BodyB = inB }).Error,
                Is.EqualTo(Box3DError.ForeignHandle));
            Assert.That(a.IsAlive(inB) || a.IsAlive(jointB) || a.TryGetState(inB, out _), Is.False);
            Run(b, 1);
            Assert.That(b.IsAlive(inB) && b.IsAlive(jointB) && State(b, inB).LinearVelocity == Vector3.zero, Is.True);
        }

        [Test]
        public void RefusalsSayWhy()
        {
            using var world = new Box3DWorld(new Box3DWorldDesc { BodyCapacity = 3, JointCapacity = 1 });
            Box3DBodyHandle floor = Floor(world), box = Cube(world, Vector3.up), pusher = Must(world.CreateBody(
                Box3DBodyDesc.Kinematic(Vector3.up * 5f)));
            var nan = new Vector3(float.NaN, 0f, 0f);
            var triangle = new[] { Vector3.zero, Vector3.forward, Vector3.right };

            Assert.That(world.CreateBody(default).Error, Is.EqualTo(Box3DError.CapacityExceeded));
            Assert.That(world.CreateBody(Box3DBodyDesc.Dynamic(nan)).Error, Is.EqualTo(Box3DError.InvalidArgument));
            Assert.That(world.AddForce(floor, Vector3.up).Error, Is.EqualTo(Box3DError.WrongBodyType));
            Assert.That(world.AddForce(pusher, Vector3.up).Error, Is.EqualTo(Box3DError.WrongBodyType));
            Assert.That(world.SetVelocity(floor, Vector3.up).Error, Is.EqualTo(Box3DError.WrongBodyType));
            Assert.That(world.SetKinematic(floor, true).Error, Is.EqualTo(Box3DError.WrongBodyType));
            Assert.That(world.MoveTo(box, Vector3.up, Quaternion.identity, Dt).Error, Is.EqualTo(Box3DError.WrongBodyType));
            Assert.That(world.MoveTo(pusher, Vector3.up, Quaternion.identity, 0f).Error, Is.EqualTo(Box3DError.InvalidArgument));
            Assert.That(world.AddForce(box, nan).Error, Is.EqualTo(Box3DError.InvalidArgument));
            Assert.That(world.AddBox(box, Vector3.zero).Error, Is.EqualTo(Box3DError.InvalidGeometry));
            Assert.That(world.AddSphere(box, 1f, new Box3DShapeDesc { Friction = -1f }).Error, Is.EqualTo(Box3DError.InvalidArgument));
            Assert.That(world.AddTriangleMesh(box, triangle, new[] { 0, 1, 2 }).Error, Is.EqualTo(Box3DError.WrongBodyType));
            Assert.That(world.AddTriangleMesh(floor, triangle, new[] { 0, 1, 3 }).Error, Is.EqualTo(Box3DError.InvalidGeometry));
            Assert.That(world.AddConvexHull(box, triangle).Error, Is.EqualTo(Box3DError.InvalidGeometry));
            Assert.That(world.AddConvexHull(box, default).Error, Is.EqualTo(Box3DError.InvalidGeometry));
            Assert.That(world.Step(0f).Error, Is.EqualTo(Box3DError.InvalidArgument));
            Assert.That(world.StepAndReadStates(Dt, 0).IsEmpty && world.LastStep.IsError, Is.True);

            Box3DJointDesc joint = Must(world.DescribeJoint(floor, pusher, Vector3.up));
            Assert.That(world.CreateWeldJoint(joint).Error, Is.EqualTo(Box3DError.WrongBodyType));
            joint = Must(world.DescribeJoint(floor, box, Vector3.up));
            Assert.That(world.CreateDistanceJoint(joint, 0f).Error, Is.EqualTo(Box3DError.InvalidArgument));
            Assert.That(world.CreateSphericalJoint(joint, 1f, -1f).Error, Is.EqualTo(Box3DError.InvalidArgument));
            Must(world.CreateWeldJoint(joint));
            Assert.That(world.CreateWeldJoint(joint).Error, Is.EqualTo(Box3DError.CapacityExceeded));

            Must(world.SetKinematic(box, true));
            Assert.That(world.AddForce(box, Vector3.up).Error, Is.EqualTo(Box3DError.WrongBodyType));
            Must(world.MoveTo(box, Vector3.up * 2f, Quaternion.identity, Dt));
        }

        [Test]
        public void CreateReportsBadSettingsAndTheConstructorThrows()
        {
            Assert.That(Box3DWorld.Create(new Box3DWorldDesc { BodyCapacity = 0 }).Error, Is.EqualTo(Box3DError.InvalidArgument));
            Assert.That(Box3DWorld.Create(new Box3DWorldDesc { WorkerCount = 33 }).Error, Is.EqualTo(Box3DError.InvalidArgument));
            Assert.Throws<InvalidOperationException>(() => _ = new Box3DWorld(new Box3DWorldDesc { JointCapacity = 65537 }));

            var worlds = new System.Collections.Generic.List<Box3DWorld>();
            var small = new Box3DWorldDesc { BodyCapacity = 1, JointCapacity = 1, PairCapacity = 1, EventCapacity = 1 };
            Box3DResult<Box3DWorld> next;
            while ((next = Box3DWorld.Create(small)).IsOk)
            {
                worlds.Add(next.Value);
            }
            worlds.ForEach(world => world.Dispose());
            Assert.That(worlds.Count, Is.EqualTo(128));
            Assert.That(next.Error, Is.EqualTo(Box3DError.CapacityExceeded));
        }

        [Test]
        public void FinalizerReleasesWorldsNobodyDisposed()
        {
            // A finished thread leaves no stale references on a stack for a conservative collector to find.
            var thread = new Thread(() =>
            {
                for (int i = 0; i < 8; i++)
                {
                    Populate(new Box3DWorld());
                }
            });
            thread.Start();
            thread.Join();
            Assert.That(Native.b3u_engine_bytes(), Is.GreaterThan(0));
            Collect();
        }

        [Test]
        public void EditorHooksDoNotKeepAnAbandonedWorldAlive()
        {
            WeakReference world = Abandon(16);
            Collect();
            Assert.That(world.IsAlive, Is.False);
        }

        [UnityTest]
        public IEnumerator DomainReloadReleasesAWorldHeldByAStatic()
        {
            _forgotten = new Box3DWorld(new Box3DWorldDesc { WorkerCount = 4 });
            Populate(_forgotten);
            Run(_forgotten, 5);
            Assert.That(Native.b3u_engine_bytes(), Is.GreaterThan(0));

            EditorUtility.RequestScriptReload();
            yield return new WaitForDomainReload();

            Assert.That(_forgotten, Is.Null, "the domain did not reload");
            Assert.That(Native.b3u_engine_bytes(), Is.Zero);
        }

        [UnityTest]
        public IEnumerator LeavingPlayModeReleasesAWorldHeldByAStatic()
        {
            yield return new EnterPlayMode();
            _forgotten = new Box3DWorld();
            Populate(_forgotten);
            Assert.That(Native.b3u_engine_bytes(), Is.GreaterThan(0));

            yield return new ExitPlayMode();

            Assert.That(_forgotten == null || _forgotten.IsDisposed, Is.True);
            Assert.That(Native.b3u_engine_bytes(), Is.Zero);
        }

        private static void Populate(Box3DWorld world)
        {
            Box3DBodyHandle floor = Floor(world);
            Must(world.AddTriangleMesh(floor, new[] { Vector3.up, Vector3.up + Vector3.forward, Vector3.up + Vector3.right },
                new[] { 0, 1, 2 }));
            PlankBridge(world, 0f);
            Cube(world, Vector3.up * 5f);
        }

        // Builds the world deep in the stack, so its frame is overwritten before the collection.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static WeakReference Abandon(int depth)
        {
            Span<long> padding = stackalloc long[64];
            padding.Fill(depth);
            return depth > 0 && padding[depth] == depth ? Abandon(depth - 1) : new WeakReference(new Box3DWorld());
        }

        private static void Collect()
        {
            for (int i = 0; i < 20 && Native.b3u_engine_bytes() != 0; i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                Thread.Sleep(5);
            }
        }
    }
}
