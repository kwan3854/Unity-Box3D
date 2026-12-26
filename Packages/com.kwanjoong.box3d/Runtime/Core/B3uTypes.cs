using System.Runtime.InteropServices;
using UnityEngine;

namespace Box3D
{
    // Blittable records written by the native bridge. Field order and size are ABI v1 (box3d_unity.h).

    /// <summary>Mass in kg, local centre in metres and symmetric local inertia about that centre in kg·m².</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct B3uMassData
    {
        public float Mass;
        public Vector3 Center;
        /// <summary>XX, YY, ZZ.</summary>
        public Vector3 Diagonal;
        /// <summary>XY, XZ, YZ.</summary>
        public Vector3 OffDiagonal;
    }

    /// <summary>Replaces all hinge settings at once. Angles in radians, motor speed in rad/s, torques in N·m.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct B3uRevoluteSettings
    {
        public float LowerAngle, UpperAngle;
        /// <summary>Spring target between -π and π.</summary>
        public float TargetAngle;
        /// <summary>Supply a positive torque cap to drive the spring.</summary>
        public float Hertz, DampingRatio, MaxSpringTorque;
        public float MotorSpeed, MaxMotorTorque;
        private int _limit, _spring, _motor;

        public bool EnableLimit { readonly get => _limit != 0; set => _limit = value ? 1 : 0; }
        public bool EnableSpring { readonly get => _spring != 0; set => _spring = value ? 1 : 0; }
        public bool EnableMotor { readonly get => _motor != 0; set => _motor = value ? 1 : 0; }
    }

    /// <summary>One overlapping shape. A compound body can appear more than once.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct B3uOverlap
    {
        public Box3DBodyHandle Body;
        /// <summary>Zero-based index in successful add order on this body.</summary>
        public int ShapeIndex;
        public ushort MaterialTag, Sensor;
        public readonly bool IsSensor => Sensor != 0;
    }

    /// <summary>World origin and two cap centre offsets relative to that origin, in metres.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct B3uMover
    {
        public Vector3 Origin, A, B;
        public float Radius;
    }

    /// <summary>Collision plane from CollideMover. Point is relative to the mover origin.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct B3uMoverPlane
    {
        public B3uOverlap Shape;
        public Vector3 Normal, Point;
        /// <summary>Signed separation at a candidate delta is dot(Normal, delta) - Offset.</summary>
        public float Offset;
        /// <summary>Defaults to float.MaxValue on collision. Lower this to soften a surface.</summary>
        public float PushLimit;
        /// <summary>Written in metres by SolvePlanes.</summary>
        public float Push;
        private int _clipVelocity;
        public int TriangleIndex, ChildIndex, MaterialIndex;

        public bool ClipVelocity { readonly get => _clipVelocity != 0; set => _clipVelocity = value ? 1 : 0; }
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct B3uPlaneResult
    {
        public Vector3 Delta;
        public int Iterations;
    }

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
