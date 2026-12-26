using System;
using NUnit.Framework;
using Unity.Profiling;
using UnityEngine;

namespace Box3D.Tests
{
    /// <summary>One warmed-up game tick with 100 awake bodies must not touch the managed heap.</summary>
    public class HotPathTests : Fixture
    {
        private const int Bodies = 100, Ticks = 200;

        private readonly B3uHit[] _hits = new B3uHit[16];
        private readonly B3uContactEvent[] _events = new B3uContactEvent[512];
        private object _sink;

        [Test]
        public void TwoHundredTicksAllocateNothing()
        {
            using var world = new Box3DWorld(new Box3DWorldDesc { DisableSleep = true });
            Floor(world);
            var root = new GameObject("Hot path");
            try
            {
                var sync = new Box3DTransformSync(world);
                Box3DBodyHandle first = default;
                for (int i = 0; i < Bodies; i++)
                {
                    Box3DBodyHandle body = Cube(world,
                        new Vector3(i % 5 * 1.05f, 0.5f + i / 25 * 1.05f, i / 5 % 5 * 1.05f));
                    var target = new GameObject();
                    target.transform.SetParent(root.transform);
                    Must(sync.Bind(body, target.transform));
                    first = i == 0 ? body : first;
                }
                Box3DBodyHandle stale = Cube(world, Vector3.up * 50f);
                Must(world.DestroyBody(stale));

                ulong cursor = 0;
                int events = 0, hits = 0, states = 0;
                TestDelegate ticks = () =>
                {
                    for (int i = 0; i < Ticks; i++)
                    {
                        states += Tick(world, sync, first, stale, ref cursor, ref events, ref hits);
                    }
                };
                ticks(); // JIT, P/Invoke stubs and solver storage
                states = events = hits = 0;

                // A meter that always reads zero would pass, so check both against known allocations first. Unity 6's
                // Mono does not implement the byte counter, which leaves the exact count to decide there.
                TestDelegate three = () =>
                {
                    for (int i = 0; i < 3; i++)
                    {
                        _sink = new byte[4096];
                    }
                };
                Assert.That(CountAllocations(three), Is.EqualTo(3), "the allocation counter is not working");
                bool threadCounter = ThreadBytes(three) >= 3 * 4096;

                Assert.That(CountAllocations(ticks), Is.Zero, "GC.Alloc samples");
                long bytes = ThreadBytes(ticks);
                Assert.That(bytes, Is.Zero, "bytes allocated on this thread");

                Assert.That(states, Is.EqualTo(2 * Ticks * Bodies));
                Assert.That(world.GetStats().AwakeBodies, Is.EqualTo(Bodies));
                Assert.That(events, Is.GreaterThan(Ticks * Bodies));
                Assert.That(hits, Is.GreaterThan(2 * Ticks));
                TestContext.WriteLine("GC.Alloc samples 0, thread bytes " + (threadCounter ? "0" : "unsupported by this runtime") +
                    " over " + Ticks + " ticks, " + Bodies + " awake bodies, " + events / 2 / Ticks + " contacts per tick, runtime " +
                    Environment.Version);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private int Tick(Box3DWorld world, Box3DTransformSync sync, Box3DBodyHandle body, Box3DBodyHandle stale,
            ref ulong cursor, ref int events, ref int hits)
        {
            world.AddForce(body, Vector3.up);
            ReadOnlySpan<B3uBodyState> states = world.StepAndReadStates(Dt);
            sync.Capture(states);
            sync.Apply(0.5f);
            int count;
            while ((count = world.ReadContacts(ref cursor, _events)) > 0)
            {
                events += count;
            }
            ulong second = cursor;
            events += world.ReadContacts(ref second).Length;
            var origin = new Vector3(2f, 20f, 2f);
            hits += world.Raycast(origin, Vector3.down, 40f, out _) ? 1 : 0;
            hits += world.RaycastAll(origin, Vector3.down, 40f, _hits);
            hits += world.SweepAll(origin, 0.25f, Vector3.down, 40f, _hits);
            world.ReadBrokenJoints();
            // Refusals are values too.
            if (world.AddImpulse(stale, Vector3.up).Error != Box3DError.StaleHandle || world.LastStep.IsError)
            {
                throw new InvalidOperationException();
            }
            return states.Length;
        }

        // Read the sample's Count. Its Value is the time spent in nanoseconds, where a quick allocation rounds to zero.
        private static long CountAllocations(TestDelegate action)
        {
            using var recorder = new ProfilerRecorder(ProfilerCategory.Memory, "GC.Alloc", 1,
                ProfilerRecorderOptions.CollectOnlyOnCurrentThread | ProfilerRecorderOptions.SumAllSamplesInFrame);
            recorder.Start();
            action();
            recorder.Stop();
            return recorder.Count == 0 ? 0 : recorder.GetSample(0).Count;
        }

        private static long ThreadBytes(TestDelegate action)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            action();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
    }
}
