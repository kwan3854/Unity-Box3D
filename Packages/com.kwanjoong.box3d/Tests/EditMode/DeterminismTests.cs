using System;
using System.Runtime.InteropServices;
using NUnit.Framework;
using UnityEngine;

namespace Box3D.Tests
{
    public class DeterminismTests : Fixture
    {
        [TestCase(1, 1)]
        [TestCase(1, 4)]
        public void IdenticalWorldsStayByteIdentical(int workersA, int workersB)
        {
            using Box3DWorld a = BuildScene(workersA), b = BuildScene(workersB);
            for (int step = 1; step <= 300; step++)
            {
                if (step % 90 == 0)
                {
                    Must(a.Explode(new Vector3(1.5f, 0.5f, 0f), 6f, 400f));
                    Must(b.Explode(new Vector3(1.5f, 0.5f, 0f), 6f, 400f));
                }
                ReadOnlySpan<B3uBodyState> x = a.StepAndReadStates(Dt), y = b.StepAndReadStates(Dt);
                Assert.That(x.Length, Is.EqualTo(64));
                Assert.That(SameBytes(x, y), Is.True, "step " + step);
            }
            Assert.That(a.GetStats().EventsWritten, Is.EqualTo(b.GetStats().EventsWritten));
            Assert.That(a.GetStats().SanitizedBodies, Is.Zero);
            TestContext.WriteLine("300 steps x 64 bodies identical, final FNV-1a-64 " + Hash(a.States).ToString("x16"));
        }

        private static Box3DWorld BuildScene(int workers)
        {
            var world = new Box3DWorld(new Box3DWorldDesc { WorkerCount = workers });
            Floor(world);
            PlankBridge(world, 0f);
            for (int i = 0; i < 60; i++)
            {
                Cube(world, new Vector3(i % 4 + 0.013f * (i % 7), 4f + 1.02f * (i / 12), i / 4 % 3 - 1f),
                    new Box3DShapeDesc { Density = 200f });
            }
            return world;
        }

        private static ulong Hash(ReadOnlySpan<B3uBodyState> states)
        {
            ulong hash = 14695981039346656037UL;
            for (int i = 0; i < states.Length; i++)
            {
                foreach (byte value in MemoryMarshal.AsBytes(states.Slice(i, 1)).Slice(sizeof(ulong)))
                {
                    hash = (hash ^ value) * 1099511628211UL;
                }
            }
            return hash;
        }
    }
}
