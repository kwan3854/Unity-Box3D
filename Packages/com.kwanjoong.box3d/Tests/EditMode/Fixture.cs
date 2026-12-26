using System;
using System.Runtime.InteropServices;
using NUnit.Framework;
using UnityEngine;

namespace Box3D.Tests
{
    /// <summary>Scene building blocks shared by the suites. Every test must return all native memory.</summary>
    public abstract class Fixture
    {
        protected const float Dt = 1f / 60f;

        private long _bytesBefore;

        [SetUp]
        public void CountNativeMemory() => _bytesBefore = Native.b3u_engine_bytes();

        // Relative, so one leak fails one test. LifecycleTests checks for an absolute zero.
        [TearDown]
        public void ExpectNoLeak()
            => Assert.That(Native.b3u_engine_bytes(), Is.LessThanOrEqualTo(_bytesBefore), "this test leaked a world");

        protected static Box3DWorld Weightless() => new Box3DWorld(new Box3DWorldDesc { Gravity = Vector3.zero });

        protected static Box3DBodyHandle Box(Box3DWorld world, in Box3DBodyDesc desc, Vector3 halfExtents,
            in Box3DShapeDesc shape = default)
        {
            Box3DBodyHandle body = Must(world.CreateBody(desc));
            Must(world.AddBox(body, halfExtents, shape));
            return body;
        }

        /// <summary>A 1 m cube.</summary>
        protected static Box3DBodyHandle Cube(Box3DWorld world, Vector3 position, in Box3DShapeDesc shape = default)
            => Box(world, Box3DBodyDesc.Dynamic(position), Vector3.one * 0.5f, shape);

        /// <summary>A 100 m floor with its top at y = 0.</summary>
        protected static Box3DBodyHandle Floor(Box3DWorld world, in Box3DShapeDesc shape = default)
            => Box(world, Box3DBodyDesc.Static(Vector3.down * 0.5f), new Vector3(50f, 0.5f, 50f), shape);

        protected static void Run(Box3DWorld world, int steps)
        {
            for (int i = 0; i < steps; i++)
            {
                Must(world.Step(Dt));
            }
        }

        protected static B3uBodyState State(Box3DWorld world, Box3DBodyHandle body)
        {
            Assert.That(world.TryGetState(body, out B3uBodyState state), Is.True);
            return state;
        }

        protected static void Must(Box3DResult result) => Assert.That(result.Error, Is.EqualTo(Box3DError.None));

        protected static T Must<T>(Box3DResult<T> result)
        {
            Assert.That(result.Error, Is.EqualTo(Box3DError.None));
            return result.Value;
        }

        /// <summary>
        /// Compares every byte except the handle, which is unique to its world by design. Slots must still line up.
        /// </summary>
        protected static bool SameBytes(ReadOnlySpan<B3uBodyState> a, ReadOnlySpan<B3uBodyState> b)
        {
            if (a.Length != b.Length)
            {
                return false;
            }
            for (int i = 0; i < a.Length; i++)
            {
                ReadOnlySpan<byte> x = MemoryMarshal.AsBytes(a.Slice(i, 1)).Slice(sizeof(ulong));
                ReadOnlySpan<byte> y = MemoryMarshal.AsBytes(b.Slice(i, 1)).Slice(sizeof(ulong));
                if (a[i].Handle.Slot != b[i].Handle.Slot || !x.SequenceEqual(y))
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>
        /// Four welded 5 kg planks along X, held at both ends by posts. The seams carry the given break force.
        /// </summary>
        protected static Bridge PlankBridge(Box3DWorld world, float maxForce)
        {
            var wood = new Box3DShapeDesc { Density = 25f, MaterialTag = 7 };
            var bridge = new Bridge { Planks = new Box3DBodyHandle[4], Seams = new Box3DJointHandle[5] };
            Box3DBodyHandle previous = Box(world, Box3DBodyDesc.Static(new Vector3(-0.75f, 3f, 0f)),
                new Vector3(0.25f, 0.5f, 0.5f));
            for (int i = 0; i <= 4; i++)
            {
                Box3DBodyHandle next = i < 4
                    ? Box(world, Box3DBodyDesc.Dynamic(new Vector3(i, 3f, 0f)), new Vector3(0.5f, 0.1f, 0.5f), wood)
                    : Box(world, Box3DBodyDesc.Static(new Vector3(3.75f, 3f, 0f)), new Vector3(0.25f, 0.5f, 0.5f));
                Box3DJointDesc seam = Must(world.DescribeJoint(previous, next, new Vector3(i - 0.5f, 3f, 0f)));
                seam.MaxForce = maxForce;
                bridge.Seams[i] = Must(world.CreateWeldJoint(seam));
                if (i < 4)
                {
                    bridge.Planks[i] = next;
                }
                previous = next;
            }
            return bridge;
        }

        protected struct Bridge
        {
            public Box3DBodyHandle[] Planks;
            public Box3DJointHandle[] Seams;
        }
    }
}
