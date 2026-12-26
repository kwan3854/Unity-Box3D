using System.Runtime.InteropServices;
using UnityEngine;

namespace Box3D
{
    // Blittable records written by the native bridge. Field order and size are ABI v1 (box3d_unity.h).

    /// <summary>One body after a step. 64 bytes.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct B3uBodyState
    {
        public Box3DBodyHandle Handle;
        public Pose Pose;
        public Vector3 LinearVelocity;
        /// <summary>Radians per second.</summary>
        public Vector3 AngularVelocity;
        /// <summary>Zero while the body sleeps.</summary>
        public int Awake;

        public readonly bool IsAwake => Awake != 0;
    }

    /// <summary>One touching shape pair in one step. 72 bytes.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct B3uContactEvent
    {
        public Box3DBodyHandle BodyA, BodyB;
        /// <summary>The step that produced the event, counted from 1.</summary>
        public ulong Step;
        /// <summary>Strongest contact point. Zero for sensors.</summary>
        public Vector3 Point;
        /// <summary>Unit normal from A to B. Zero for sensors.</summary>
        public Vector3 Normal;
        /// <summary>Approach speed at <see cref="Point"/> before the step, in m/s. Drives impact loudness.</summary>
        public float NormalSpeed;
        /// <summary>Tangential speed at <see cref="Point"/> before the step, in m/s. Drives scrapes.</summary>
        public float SlipSpeed;
        /// <summary>Normal impulse summed over the pair, in N·s.</summary>
        public float Impulse;
        public ushort MaterialTagA, MaterialTagB;
        public Box3DContactPhase Phase;
        public int Sensor;

        public readonly bool IsSensor => Sensor != 0;
    }

    /// <summary>One ray or sweep hit. 40 bytes.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct B3uHit
    {
        public Box3DBodyHandle Body;
        public Vector3 Point, Normal;
        /// <summary>Distance travelled as a fraction of the query's maximum distance.</summary>
        public float Fraction;
        public ushort MaterialTag, Sensor;

        public readonly bool IsSensor => Sensor != 0;
    }

    /// <summary>Constraint load of one joint in the last step, in newtons and newton metres. 24 bytes.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct B3uJointLoad
    {
        public Vector3 Force, Torque;
    }

    /// <summary>World counters. Non-zero <c>Dropped*</c> values mean a capacity is too small. 72 bytes.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct B3uWorldStats
    {
        public ulong Steps;
        /// <summary>Bodies restored to their last finite pose after the solver produced a NaN.</summary>
        public ulong SanitizedBodies;
        /// <summary>Steps in which a spherical twist limit was suspended near a 180° swing.</summary>
        public ulong GuardedTwists;
        public ulong DroppedPairs, DroppedBreaks, EventsWritten;
        public int Bodies, AwakeBodies, Shapes, Joints, TouchingPairs, WorkerCount;
    }
}
