using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using NUnit.Framework;
using UnityEngine;
#if UNITY_EDITOR
using Unity.Profiling;
#endif

namespace Box3D.Tests
{
    public class Box3DV02ExpansionTests : Fixture
    {
        [Test]
        public void DesktopFieldOffsetsMatchAbiOne()
        {
            Layout<Box3DBodyHandle>(8, ("Value", 0));
            Layout<Box3DJointHandle>(8, ("Value", 0));
            Layout<Vector3>(12, ("x", 0), ("y", 4), ("z", 8));
            Layout<Quaternion>(16, ("x", 0), ("y", 4), ("z", 8), ("w", 12));
            Layout<Pose>(28, ("position", 0), ("rotation", 12));
            Layout<Native.WorldDesc>(36, ("Gravity", 0), ("WorkerCount", 12), ("BodyCapacity", 16),
                ("JointCapacity", 20), ("PairCapacity", 24), ("EventCapacity", 28), ("DisableSleep", 32));
            Layout<B3uWorldStats>(72, ("Steps", 0), ("SanitizedBodies", 8), ("GuardedTwists", 16),
                ("DroppedPairs", 24), ("DroppedBreaks", 32), ("EventsWritten", 40), ("Bodies", 48),
                ("AwakeBodies", 52), ("Shapes", 56), ("Joints", 60), ("TouchingPairs", 64), ("WorkerCount", 68));
            Layout<Native.BodyDesc>(36, ("Pose", 0), ("Type", 28), ("Bullet", 32));
            Layout<B3uBodyState>(64, ("Handle", 0), ("Pose", 8), ("LinearVelocity", 36), ("AngularVelocity", 48),
                ("Awake", 60));
            Layout<Native.ShapeDesc>(112, ("LayerBits", 0), ("MaskBits", 8), ("LocalPose", 16),
                ("HalfExtents", 44), ("Radius", 56), ("HalfHeight", 60), ("Friction", 64), ("Restitution", 68),
                ("Density", 72), ("Type", 76), ("MaterialTag", 80), ("Sensor", 82), ("VertexCount", 84),
                ("IndexCount", 88), ("Vertices", 96), ("Indices", 104));
            Layout<Native.JointDesc>(104, ("BodyA", 0), ("BodyB", 8), ("FrameA", 16), ("FrameB", 44),
                ("MaxForce", 72), ("MaxTorque", 76), ("Length", 80), ("TwistMin", 84), ("TwistMax", 88),
                ("Type", 92), ("LimitTwist", 96), ("CollideConnected", 100));
            Layout<B3uJointLoad>(24, ("Force", 0), ("Torque", 12));
            Layout<B3uContactEvent>(72, ("BodyA", 0), ("BodyB", 8), ("Step", 16), ("Point", 24), ("Normal", 36),
                ("NormalSpeed", 48), ("SlipSpeed", 52), ("Impulse", 56), ("MaterialTagA", 60),
                ("MaterialTagB", 62), ("Phase", 64), ("Sensor", 68));
            Layout<B3uHit>(40, ("Body", 0), ("Point", 8), ("Normal", 20), ("Fraction", 32), ("MaterialTag", 36),
                ("Sensor", 38));
            Layout<B3uMassData>(40, ("Mass", 0), ("Center", 4), ("Diagonal", 16), ("OffDiagonal", 28));
            Layout<B3uRevoluteSettings>(44, ("LowerAngle", 0), ("UpperAngle", 4), ("TargetAngle", 8),
                ("Hertz", 12), ("DampingRatio", 16), ("MaxSpringTorque", 20), ("MotorSpeed", 24),
                ("MaxMotorTorque", 28), ("_limit", 32), ("_spring", 36), ("_motor", 40));
            Layout<B3uOverlap>(16, ("Body", 0), ("ShapeIndex", 8), ("MaterialTag", 12), ("Sensor", 14));
            Layout<B3uMover>(40, ("Origin", 0), ("A", 12), ("B", 24), ("Radius", 36));
            Layout<B3uMoverPlane>(72, ("Shape", 0), ("Normal", 16), ("Point", 28), ("Offset", 40),
                ("PushLimit", 44), ("Push", 48), ("_clipVelocity", 52), ("TriangleIndex", 56),
                ("ChildIndex", 60), ("MaterialIndex", 64));
            Layout<B3uPlaneResult>(16, ("Delta", 0), ("Iterations", 12));
        }

        private static void Layout<T>(int size, params (string name, int offset)[] fields) where T : unmanaged
        {
            Assert.That(Marshal.SizeOf<T>(), Is.EqualTo(size), typeof(T).Name);
            foreach (var field in fields)
            {
                Assert.That(Marshal.OffsetOf<T>(field.name).ToInt32(), Is.EqualTo(field.offset),
                    typeof(T).Name + "." + field.name);
            }
        }

        [Test]
        public unsafe void AdditionsKeepAbiOneAndUseDesktopLayouts()
        {
            Assert.That(Native.b3u_abi_version(), Is.EqualTo(1));
            Assert.That(sizeof(B3uMassData), Is.EqualTo(40));
            Assert.That(sizeof(B3uRevoluteSettings), Is.EqualTo(44));
            Assert.That(sizeof(B3uOverlap), Is.EqualTo(16));
            Assert.That(sizeof(B3uMover), Is.EqualTo(40));
            Assert.That(sizeof(B3uMoverPlane), Is.EqualTo(72));
            Assert.That(sizeof(B3uPlaneResult), Is.EqualTo(16));
        }

        [Test]
        public void WorldPointUsesShiftedCenterAndLocalInertia()
        {
            using var w = Weightless();
            var b = Cube(w, new Vector3(0, 0, 5), new Box3DShapeDesc { Density = 1 });
            Assert.That(w.TryGetMassData(b, out var mass), Is.True);
            Assert.That(mass.Mass, Is.EqualTo(1).Within(1e-5f));
            mass.Mass = 4;
            mass.Center = new Vector3(0, 0, .25f);
            mass.Diagonal = new Vector3(2, 3, 4);
            mass.OffDiagonal = new Vector3(.2f, .3f, -.4f);
            Must(w.SetMassData(b, mass));
            Assert.That(w.TryGetMassData(b, out var result), Is.True);
            Assert.That(result.OffDiagonal, Is.EqualTo(mass.OffDiagonal));
            mass.OffDiagonal = default;
            Must(w.SetMassData(b, mass));
            Must(w.ApplyImpulseAtPoint(b, new Vector3(0, 4, 0), new Vector3(0, 0, 6.25f)));
            Assert.That(State(w, b).AngularVelocity.x, Is.EqualTo(-2).Within(.001f));
            Assert.That(State(w, b).LinearVelocity.y, Is.EqualTo(1).Within(.001f));
            Must(w.SetVelocity(b, default));
            Must(w.ApplyForceAtPoint(b, new Vector3(0, 240, 0), new Vector3(1, 0, 5.25f)));
            Run(w, 1);
            Assert.That(State(w, b).AngularVelocity.z, Is.EqualTo(1).Within(.001f));
            mass.Diagonal = default;
            Assert.That(w.SetMassData(b, mass).Error, Is.EqualTo(Box3DError.InvalidArgument));
        }

        [Test]
        public void HingeMotorStopsAndSpringReturnsToTarget()
        {
            using var w = Weightless();
            var b = Cube(w, default, new Box3DShapeDesc { Density = 1 });
            var d = new Box3DJointDesc { BodyA = Must(w.CreateBody(Box3DBodyDesc.Static(default))), BodyB = b };
            var j = Must(w.CreateRevoluteJoint(d));
            var drive = new B3uRevoluteSettings
            {
                EnableLimit = true, LowerAngle = -.3f, UpperAngle = .5f,
                EnableMotor = true, MotorSpeed = 2, MaxMotorTorque = 20
            };
            Must(w.SetRevoluteSettings(j, drive));
            Assert.That(w.SetDistanceRange(j, 0, 1).Error, Is.EqualTo(Box3DError.InvalidArgument));
            Run(w, 60);
            Assert.That(State(w, b).Pose.rotation.z, Is.EqualTo(Math.Sin(.25)).Within(.01));
            drive.EnableMotor = false;
            drive.EnableSpring = true;
            drive.Hertz = 4;
            drive.DampingRatio = 1;
            drive.MaxSpringTorque = 40;
            drive.TargetAngle = -.2f;
            Must(w.SetRevoluteSettings(j, drive));
            Run(w, 90);
            Assert.That(State(w, b).Pose.rotation.z, Is.EqualTo(Math.Sin(-.1)).Within(.01));
        }

        [Test]
        public void SlackRopeOnlyCatchesAtFullExtension()
        {
            using var w = Weightless();
            var b = Cube(w, Vector3.right);
            var d = new Box3DJointDesc { BodyA = Must(w.CreateBody(Box3DBodyDesc.Static(default))), BodyB = b };
            var j = Must(w.CreateDistanceJoint(d, 3));
            Must(w.SetDistanceRange(j, 0, 2));
            Assert.That(w.SetDistanceRange(j, 3, 2).Error, Is.EqualTo(Box3DError.InvalidArgument));
            Run(w, 15);
            Assert.That(w.TryGetJointLoad(j, out var load), Is.True);
            Assert.That(load.Force.x, Is.Zero);
            Assert.That(State(w, b).Pose.position.x, Is.EqualTo(1).Within(.001f));
            Must(w.SetVelocity(b, new Vector3(4, 0, 0)));
            Run(w, 30);
            Assert.That(State(w, b).Pose.position.x, Is.EqualTo(2).Within(.01f));
        }

        [Test]
        public void OverlapsReturnShapeIndicesAndRespectLiveLayersAndExclusions()
        {
            using var w = Weightless();
            var center = new Vector3(0, 0, 5);
            var extents = new Vector3(.1f, .1f, .1f);
            var a = Box(w, Box3DBodyDesc.Static(center), extents);
            Must(w.AddSphere(a, .15f, new Box3DShapeDesc { LocalPosition = Vector3.right, IsSensor = true }));
            const ulong layer = 1UL << 63;
            Must(w.SetShapeFilter(a, 1, layer, ulong.MaxValue));
            Must(w.SetShapeMaterial(a, 1, .05f, .75f, 65000));
            Span<B3uOverlap> hits = stackalloc B3uOverlap[3];
            Assert.That(w.OverlapAABB(center - Vector3.one, center + Vector3.one, hits), Is.EqualTo(2));
            Assert.That(w.OverlapSphere(center, 2, hits, layer), Is.EqualTo(1));
            Assert.That(hits[0].Body, Is.EqualTo(a));
            Assert.That(hits[0].IsSensor, Is.True);
            Assert.That(hits[0].ShapeIndex, Is.EqualTo(1));
            Assert.That(hits[0].MaterialTag, Is.EqualTo(65000));
            Assert.That(w.OverlapSphere(center, 2, hits, ignoreBody: a), Is.Zero);
            Assert.That(w.OverlapCapsule(center, center + Vector3.right, .1f, hits.Slice(0, 1)), Is.EqualTo(1));
            var query = new Vector3(0, 0, 3);
            var size = new Vector3(2.2f, .1f, .1f);
            Assert.That(w.OverlapBox(query, size, default, hits), Is.Zero);
            Assert.That(w.OverlapBox(query, size, new Quaternion(0, .70710678f, 0, .70710678f), hits), Is.EqualTo(1));
            Assert.That(hits[0].ShapeIndex, Is.Zero);
            Assert.That(w.OverlapSphere(center, 2, Span<B3uOverlap>.Empty), Is.Zero);
        }

        [Test]
        public void SensorCursorSkipsSolidsAndPairIgnoreRestoresStationaryContacts()
        {
            using var w = Weightless();
            var a = Box(w, Box3DBodyDesc.Static(default), Vector3.one * .5f);
            Must(w.AddSphere(a, 2, new Box3DShapeDesc { IsSensor = true, MaterialTag = 9 }));
            var b = Cube(w, new Vector3(0, .999f, 0));
            var events = new B3uContactEvent[4];
            ulong sensors = 0, all = 0;
            Run(w, 1);
            Assert.That(w.ReadSensors(ref sensors, events), Is.EqualTo(1));
            Assert.That(events[0].Phase, Is.EqualTo(Box3DContactPhase.Began));
            Assert.That(events[0].IsSensor, Is.True);
            Assert.That(events[0].MaterialTagA, Is.EqualTo(9));
            Assert.That(w.ReadContacts(ref all, events), Is.EqualTo(2));
            Must(w.SetPairIgnore(a, b, true));
            Must(w.SetPairIgnore(b, a, true));
            Assert.That(w.GetStats().Joints, Is.EqualTo(1));
            Run(w, 1);
            Assert.That(w.ReadSensors(ref sensors, events), Is.EqualTo(1));
            Assert.That(events[0].Phase, Is.EqualTo(Box3DContactPhase.Ended));
            Assert.That(w.GetStats().TouchingPairs, Is.Zero);
            Must(w.SetPairIgnore(b, a, false));
            Run(w, 2);
            Assert.That(w.GetStats().TouchingPairs, Is.EqualTo(2));
            Assert.That(w.ReadSensors(ref sensors, events), Is.EqualTo(2));
            Assert.That(events[1].Phase, Is.EqualTo(Box3DContactPhase.Stays));
            Must(w.SetShapeFilter(b, 0, 1, 0));
            Run(w, 1);
            Assert.That(w.GetStats().TouchingPairs, Is.Zero);
        }

        [Test]
        public void MoverSlidesAlongSolidWallAndAllowsSoftPlanes()
        {
            using var w = Weightless();
            var wall = Box(w, Box3DBodyDesc.Static(new Vector3(0, 0, 5)), Vector3.one * .5f);
            var m = new B3uMover { Origin = Vector3.forward, A = Vector3.down * .3f, B = Vector3.up * .3f, Radius = .5f };
            var delta = Vector3.forward * 6;
            Assert.That(Must(w.CastMover(m, delta)), Is.EqualTo(.5f).Within(.01f));
            Assert.That(Must(w.CastMover(m, delta, ignoreBody: wall)), Is.EqualTo(1));
            m.Origin.z = 4.1f;
            Span<B3uMoverPlane> planes = stackalloc B3uMoverPlane[2];
            int count = w.CollideMover(m, planes);
            Assert.That(count, Is.EqualTo(1));
            planes = planes.Slice(0, count);
            Assert.That(planes[0].Normal.z, Is.LessThan(-.99f));
            Assert.That(planes[0].Shape.Body, Is.EqualTo(wall));
            var result = Must(Box3DWorld.SolvePlanes(new Vector3(1, 0, .5f), planes));
            Assert.That(result.Delta.z, Is.LessThan(-.08f));
            Assert.That(planes[0].Push, Is.GreaterThan(.58f));
            Assert.That(Must(Box3DWorld.ClipVector(new Vector3(1, 0, 2), planes)).z, Is.EqualTo(0).Within(.001f));
            planes[0].ClipVelocity = false;
            planes[0].PushLimit = .02f;
            Assert.That(Must(Box3DWorld.SolvePlanes(default, planes)).Delta.z, Is.EqualTo(-.02f).Within(.001f));
            Assert.That(Must(Box3DWorld.ClipVector(delta, planes)).z, Is.EqualTo(6));
        }

        [Test]
        public void MutationsRejectForeignStaleAndDisposedHandles()
        {
            using var w = Weightless();
            using var other = Weightless();
            var b = Cube(w, default);
            var a = Floor(w);
            var j = Must(w.CreateRevoluteJoint(new Box3DJointDesc { BodyA = a, BodyB = b }));
            Assert.That(other.SetShapeFilter(b, 0, 0, 0).Error, Is.EqualTo(Box3DError.ForeignHandle));
            Assert.That(other.SetRevoluteSettings(j, default).Error, Is.EqualTo(Box3DError.ForeignHandle));
            Assert.That(other.SetPairIgnore(a, b, true).Error, Is.EqualTo(Box3DError.ForeignHandle));
            Assert.That(w.ApplyForceAtPoint(a, default, default).Error, Is.EqualTo(Box3DError.WrongBodyType));
            Must(w.DestroyBody(b));
            Assert.That(w.SetDistanceRange(j, 0, 1).Error, Is.EqualTo(Box3DError.StaleHandle));
            Assert.That(w.SetShapeMaterial(b, 0, 1, 0, 1).Error, Is.EqualTo(Box3DError.StaleHandle));
            w.Dispose();
            Assert.That(w.CastMover(default, default).Error, Is.EqualTo(Box3DError.WorldDisposed));
            Assert.That(w.ApplyImpulseAtPoint(b, default, default).Error, Is.EqualTo(Box3DError.WorldDisposed));
        }

        [Test]
        public void RecycledNativeWorldCannotBeControlledByItsPreviousWrapper()
        {
            using var old = new Box3DWorld(new Box3DWorldDesc { BodyCapacity = 1, JointCapacity = 1 });
            Must(old.Step(Dt));
            Assert.That(old.StepAndReadStates(Dt).Length, Is.Zero);
            Must(old.LastStep);
            Assert.That(old.StepAndReadStates(float.NaN).Length, Is.Zero);
            Assert.That(old.LastStep.Error, Is.EqualTo(Box3DError.InvalidArgument));
            var original = Cube(old, default);
            Assert.That(Native.b3u_world_destroy(old.NativeId), Is.EqualTo(1)); // simulate a raw caller's mistake
            using var next = Weightless();
            Assert.That(next.NativeId & 255, Is.EqualTo(old.NativeId & 255));
            var a = Cube(next, default);
            var b = Cube(next, Vector3.up * 2);
            var j = Must(next.CreateRevoluteJoint(new Box3DJointDesc { BodyA = a, BodyB = b }));
            Assert.That(old.IsAlive(a) || old.IsAlive(b) || old.IsAlive(j), Is.False);
            Assert.That(old.DestroyBody(a).Error, Is.EqualTo(Box3DError.StaleHandle));
            Assert.That(old.SetKinematic(b, true).Error, Is.EqualTo(Box3DError.StaleHandle));
            Assert.That(old.DestroyJoint(j).Error, Is.EqualTo(Box3DError.StaleHandle));
            Assert.That(old.Step(Dt).Error, Is.EqualTo(Box3DError.WorldDisposed));
            Assert.That(old.StepAndReadStates(Dt).Length, Is.Zero);
            Assert.That(old.LastStep.Error, Is.EqualTo(Box3DError.WorldDisposed));
            Assert.That(old.GetStats().Steps, Is.Zero);
            Assert.That(next.DestroyBody(original).Error, Is.EqualTo(Box3DError.StaleHandle));
            Must(next.AddImpulse(b, Vector3.up));
            Assert.That(next.IsAlive(a) && next.IsAlive(j), Is.True);
            using var foreign = Weightless();
            Assert.That(foreign.DestroyJoint(j).Error, Is.EqualTo(Box3DError.ForeignHandle));
        }

        [Test]
        public void MissClearsHitAndDistancesCannotReverseQueries()
        {
            using var w = Weightless();
            Cube(w, Vector3.forward * 3);
            Assert.That(w.Raycast(default, Vector3.forward, 5, out var hit), Is.True);
            Assert.That(w.Raycast(default, Vector3.back, 5, out hit), Is.False);
            Assert.That(hit.Body.IsValid, Is.False);
            var hits = new B3uHit[1];
            foreach (float bad in new[] { -5f, 0f, float.NaN, float.PositiveInfinity, float.NegativeInfinity })
            {
                Assert.That(w.Raycast(default, Vector3.back, bad, out hit), Is.False);
                Assert.That(w.RaycastAll(default, Vector3.back, bad, hits), Is.Zero);
                Assert.That(w.SweepAll(default, .1f, Vector3.back, bad, hits), Is.Zero);
            }
        }

        [Test]
        public unsafe void DenseMoverPrefixFitsTheSolverAndPreservesCanaries()
        {
            using var w = Weightless();
            for (int i = 0; i < 257; i++)
            {
                Box(w, Box3DBodyDesc.Static(default), Vector3.one * .5f);
            }
            var mover = new B3uMover { Origin = Vector3.up * .95f, B = Vector3.up, Radius = .5f };
            var planes = new B3uMoverPlane[259];
            planes[0].Push = planes[257].Push = planes[258].Push = 42;
            int count = w.CollideMover(mover, planes.AsSpan(1, 257));
            Assert.That(count, Is.EqualTo(Native.MaxMoverPlanes));
            Must(Box3DWorld.SolvePlanes(default, planes.AsSpan(1, count)));
            Assert.That(planes[0].Push == 42 && planes[257].Push == 42, Is.True);
            fixed (B3uMoverPlane* p = planes)
            {
                Assert.That(Native.b3u_world_collide_mover(w.NativeId, mover, ulong.MaxValue, 0, p + 1, 257),
                    Is.EqualTo(257), "raw callers can perform their own reduction");
            }
            Assert.That(planes[258].Push, Is.EqualTo(42));
        }

        [Test]
        public void NonFiniteWorldFramesFailAtDescription()
        {
            using var w = Weightless();
            var a = Floor(w);
            var b = Cube(w, Vector3.up);
            Assert.That(w.DescribeJoint(a, b, new Vector3(float.NaN, 0, 0)).Error, Is.EqualTo(Box3DError.InvalidArgument));
            Assert.That(w.DescribeJoint(a, b, default, new Quaternion(0, 0, float.PositiveInfinity, 1)).Error,
                Is.EqualTo(Box3DError.InvalidArgument));
        }

        [Test]
        public void FiveHundredWarmedTicksReuseCallerBuffers()
        {
            using var w = Weightless();
            var floor = Floor(w);
            Must(w.AddSphere(floor, 4, new Box3DShapeDesc { IsSensor = true }));
            var b = Cube(w, Vector3.up * 2);
            var anchor = Must(w.CreateBody(Box3DBodyDesc.Static(Vector3.right * 80)));
            var door = Cube(w, Vector3.right * 80);
            var weight = Cube(w, new Vector3(80, 2, 0));
            var hinge = Must(w.CreateRevoluteJoint(new Box3DJointDesc { BodyA = anchor, BodyB = door }));
            var rope = Must(w.CreateDistanceJoint(new Box3DJointDesc { BodyA = anchor, BodyB = weight }, 3));
            var settings = new B3uRevoluteSettings { EnableLimit = true, LowerAngle = -.5f, UpperAngle = .5f };
            var m = new B3uMover { Origin = Vector3.up * .45f, B = Vector3.up, Radius = .5f };
            var hits = new B3uOverlap[4];
            var events = new B3uContactEvent[2];
            var planes = new B3uMoverPlane[2];
            ulong cursor = 0;
            bool held = false;
            int Tick()
            {
                held = !held;
                if (!w.TryGetMassData(b, out var mass) || w.SetMassData(b, mass).IsError ||
                    w.SetShapeMaterial(floor, 0, .4f, 0, 9).IsError ||
                    w.SetShapeFilter(b, 0, held ? 1UL : 2UL, ulong.MaxValue).IsError ||
                    w.ApplyForceAtPoint(b, default, default).IsError ||
                    w.ApplyImpulseAtPoint(b, default, default).IsError ||
                    w.SetPairIgnore(b, weight, held).IsError ||
                    w.SetRevoluteSettings(hinge, settings).IsError || w.SetDistanceRange(rope, 0, 3).IsError)
                {
                    return -1;
                }
                int n = w.StepAndReadStates(Dt).Length;
                n += w.OverlapAABB(-Vector3.one, Vector3.one, hits, ignoreBody: b);
                n += w.OverlapSphere(default, 2, hits, ignoreBody: b);
                n += w.OverlapCapsule(default, Vector3.up, .2f, hits, ignoreBody: b);
                n += w.OverlapBox(default, Vector3.one, default, hits, ignoreBody: b);
                n += w.ReadSensors(ref cursor, events);
                n += w.CastMover(m, Vector3.up, ignoreBody: b).Value == 1 ? 1 : 0;
                int count = w.CollideMover(m, planes, ignoreBody: b);
                var batch = planes.AsSpan(0, count);
                n += Box3DWorld.SolvePlanes(default, batch).IsOk ? count : 0;
                n += Box3DWorld.ClipVector(Vector3.down, batch).IsOk ? 1 : 0;
                return n;
            }
            for (int i = 0; i < 50; i++)
            {
                Tick();
            }
            int total = 0;
            long samples = 0;
#if UNITY_EDITOR
            // Some Mono builds report zero thread bytes even for allocating code.
            using var recorder = new ProfilerRecorder(ProfilerCategory.Memory, "GC.Alloc", 1,
                ProfilerRecorderOptions.CollectOnlyOnCurrentThread | ProfilerRecorderOptions.SumAllSamplesInFrame);
            recorder.Start();
#endif
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 500; i++)
            {
                total += Tick();
            }
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
#if UNITY_EDITOR
            recorder.Stop();
            samples = !recorder.Valid ? -1 : recorder.Count == 0 ? 0 : recorder.GetSample(0).Count;
#endif
            CheckTicks(total, bytes, samples);
        }

        // Otherwise CoreCLR can hoist the allocation for NUnit's boxed expected value
        // above the second byte counter read.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void CheckTicks(int total, long bytes, long samples)
        {
            // Three bodies, eight overlaps, one sensor and three mover results per tick.
            Assert.That(total, Is.EqualTo(500 * 15));
            Assert.That(bytes, Is.Zero);
            Assert.That(samples, Is.Zero, "GC.Alloc samples (-1 means an invalid recorder)");
        }
    }
}
