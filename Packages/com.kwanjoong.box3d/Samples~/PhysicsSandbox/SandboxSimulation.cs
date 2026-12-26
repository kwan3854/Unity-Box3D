using System;
using System.Collections.Generic;
using UnityEngine;

namespace Box3D.Samples
{
    /// <summary>Material tags. Contacts and hits carry them back, so they can index sounds and effects directly.</summary>
    public enum Surface : ushort { Ground, Stone, Wood, Metal }

    /// <summary>
    /// The whole simulation without a single GameObject: barrels of growing weight roll over a welded plank bridge into
    /// a stack of crates. Everything is scripted by step number, so two instances stay byte-identical.
    /// </summary>
    public sealed class SandboxSimulation : IDisposable
    {
        /// <summary>What the view needs to draw one body. A barrel's size is its radius, half width and radius.</summary>
        public readonly struct Part
        {
            public readonly Box3DBodyHandle Body;
            public readonly Surface Surface;
            public readonly Vector3 HalfSize;
            public readonly bool IsBarrel, IsStatic;

            public Part(Box3DBodyHandle body, Surface surface, Vector3 halfSize, bool isBarrel, bool isStatic)
            {
                Body = body;
                Surface = surface;
                HalfSize = halfSize;
                IsBarrel = isBarrel;
                IsStatic = isStatic;
            }
        }

        public const float SeamStrength = 12500f; // newtons. The third barrel gets close, the fourth is too heavy.
        public const int StepsPerRun = 1500;
        private const int PlankCount = 7, BarrelCount = 5, StepsPerBarrel = 200, FinaleStep = 1150;
        private const float DeckHeight = 2.4f;
        private static readonly Vector3 BarrelStart = new Vector3(-8.6f, 5.35f, 0f);

        private readonly List<Part> _parts = new List<Part>();
        private readonly Box3DBodyHandle[] _planks = new Box3DBodyHandle[PlankCount];
        private readonly Box3DBodyHandle[] _barrels = new Box3DBodyHandle[BarrelCount];
        private readonly Box3DJointHandle[] _seams = new Box3DJointHandle[PlankCount + 1];

        public SandboxSimulation()
        {
            World = new Box3DWorld(new Box3DWorldDesc { BodyCapacity = 64, JointCapacity = 16 });

            try
            {
                Build();
            }
            catch
            {
                World.Dispose();
                throw;
            }
        }

        private void Build()
        {
            Block(new Vector3(0f, -0.5f, 0f), new Vector3(60f, 0.5f, 60f), Surface.Ground);
            var left = Block(new Vector3(-5.5f, DeckHeight * 0.5f, 0f), new Vector3(2f, DeckHeight * 0.5f, 1.25f), Surface.Stone);
            var right = Block(new Vector3(7f, DeckHeight * 0.5f, 0f), new Vector3(3.5f, DeckHeight * 0.5f, 1.25f), Surface.Stone);
            Block(new Vector3(-7.4f, 3.7f, 0f), new Vector3(2.4f, 0.12f, 1.25f), Surface.Stone, Rotation(Vector3.forward, -28f));

            BuildBridge(left, right);
            for (int row = 0; row < 5; row++)
            {
                for (int i = 0; i < 5 - row; i++)
                {
                    var position = new Vector3(6.2f + (i + row * 0.5f) * 0.82f, DeckHeight + 0.4f + row * 0.8f, 0f);
                    Block(position, Vector3.one * 0.4f, Surface.Wood, density: 90f);
                }
            }
            // All barrels exist from the start. Launching one is a teleport, so nothing is created while running.
            for (int i = 0; i < BarrelCount; i++)
            {
                _barrels[i] = Barrel(new Vector3(-13f - 1.1f * i, 0.45f, 0f), 60f * (1 << i));
            }
        }

        public Box3DWorld World { get; }
        public IReadOnlyList<Part> Parts => _parts;
        public ReadOnlySpan<Box3DJointHandle> Seams => _seams;
        public ReadOnlySpan<Box3DBodyHandle> Planks => _planks;
        public Box3DBodyHandle Teleported { get; private set; }
        public int StepCount { get; private set; }
        public bool IsFinished => StepCount >= StepsPerRun;

        /// <summary>One fixed step. No allocation, and one native call for the step and all states.</summary>
        public ReadOnlySpan<B3uBodyState> Step(float dt)
        {
            Teleported = default;
            int barrel = StepCount / StepsPerBarrel;
            if (StepCount % StepsPerBarrel == 50 && barrel < BarrelCount)
            {
                Teleported = _barrels[barrel];
                Require(World.Place(Teleported, BarrelStart, BarrelRotation));
                Require(World.SetVelocity(Teleported, Vector3.right));
            }
            if (StepCount == FinaleStep)
            {
                Blast(new Vector3(7.8f, DeckHeight, 0.6f));
            }
            var states = World.StepAndReadStates(dt);
            Require(World.LastStep);
            if (states.IsEmpty)
            {
                throw new InvalidOperationException("The sandbox has no moving bodies.");
            }
            StepCount++;
            return states;
        }

        /// <summary>Kicks the body in a slot. Both twins create bodies in the same order, so slots agree and handles do not.</summary>
        public void Kick(int slot, Vector3 velocity)
        {
            foreach (Part part in _parts)
            {
                if (part.Body.Slot == slot && !part.IsStatic)
                {
                    Require(World.SetVelocity(part.Body, velocity));
                }
            }
        }

        public void Blast(Vector3 position) => Require(World.Explode(position, 3.5f, 220f));

        internal static void Require(Box3DResult result)
        {
            if (result.IsError)
            {
                throw new InvalidOperationException("Box3D sandbox failed with " + result.Error);
            }
        }

        private static T Require<T>(Box3DResult<T> result)
        {
            Require(result.ToResult());
            return result.Value;
        }

        public void Dispose() => World.Dispose();

        // Planks welded end to end. Each seam breaks on its own once it carries more than SeamStrength.
        private void BuildBridge(Box3DBodyHandle previous, Box3DBodyHandle right)
        {
            const float left = -3.5f;
            var plank = new Vector3(0.49f, 0.07f, 1f);
            for (int i = 0; i <= PlankCount; i++)
            {
                Box3DBodyHandle next = i < PlankCount
                    ? _planks[i] = Block(new Vector3(left + 0.5f + i, DeckHeight - plank.y, 0f), plank, Surface.Wood, density: 200f)
                    : right;
                var anchor = new Vector3(left + i, DeckHeight - plank.y, 0f);
                Box3DJointDesc seam = Require(World.DescribeJoint(previous, next, anchor));
                seam.MaxForce = SeamStrength;
                _seams[i] = Require(World.CreateWeldJoint(seam));
                previous = next;
            }
        }

        private Box3DBodyHandle Block(Vector3 position, Vector3 halfSize, Surface surface, Quaternion rotation = default,
            float density = 0f)
        {
            bool isStatic = density == 0f;
            Box3DBodyHandle body = Require(World.CreateBody(isStatic
                ? Box3DBodyDesc.Static(position, rotation)
                : Box3DBodyDesc.Dynamic(position, rotation)));
            Require(World.AddBox(body, halfSize, new Box3DShapeDesc { Density = density, MaterialTag = (ushort)surface }));
            _parts.Add(new Part(body, surface, halfSize, false, isStatic));
            return body;
        }

        // Keep the simulation runnable outside the player. Both axes supplied here are unit vectors.
        private static Quaternion Rotation(Vector3 axis, float degrees)
        {
            double halfAngle = degrees * Math.PI / 360;
            Vector3 v = axis * (float)Math.Sin(halfAngle);
            return new Quaternion(v.x, v.y, v.z, (float)Math.Cos(halfAngle));
        }

        private static readonly Quaternion BarrelRotation = Rotation(Vector3.right, 90f); // local Y, the axis, along Z

        private Box3DBodyHandle Barrel(Vector3 position, float density)
        {
            const float radius = 0.45f, halfWidth = 0.7f;
            Box3DBodyHandle body = Require(World.CreateBody(Box3DBodyDesc.Dynamic(position, BarrelRotation)));
            Require(World.AddCylinderHull(body, radius, halfWidth,
                new Box3DShapeDesc { Density = density, Friction = 0.8f, MaterialTag = (ushort)Surface.Metal }));
            _parts.Add(new Part(body, Surface.Metal, new Vector3(radius, halfWidth, radius), true, false));
            return body;
        }
    }
}
