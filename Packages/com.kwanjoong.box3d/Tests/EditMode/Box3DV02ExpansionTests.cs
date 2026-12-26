using System;
using System.Runtime.CompilerServices;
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
