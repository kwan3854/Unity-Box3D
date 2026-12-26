using System.Runtime.InteropServices;
using UnityEngine;

namespace Box3D
{
    /// <summary>Low-level C ABI v1. Pin caller-owned arrays only for the duration of each call.</summary>
    public static unsafe class Native
    {
        public const string Library = "box3d_unity";
        public const uint AbiVersion = 1;

        public enum BodyType { Static, Kinematic, Dynamic }
        public enum ShapeType { Box, Sphere, Capsule, Hull, Cylinder, Mesh }
        public enum JointType { Weld, Distance, Revolute, Prismatic, Spherical, Wheel }
        public enum ContactPhase { Began, Stays, Ended }

        [StructLayout(LayoutKind.Sequential)]
        public struct WorldDesc
        {
            public Vector3 Gravity;
            public int WorkerCount, BodyCapacity, JointCapacity, PairCapacity, EventCapacity, DisableSleep;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct WorldStats
        {
            public ulong Steps, SanitizedBodies, GuardedTwists, DroppedPairs, DroppedBreaks, EventsWritten;
            public int Bodies, AwakeBodies, Shapes, Joints, TouchingPairs, WorkerCount;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct BodyDesc
        {
            public Pose Pose;
            public BodyType Type;
            public int Bullet;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct BodyState
        {
            public ulong Handle;
            public Pose Pose;
            public Vector3 LinearVelocity, AngularVelocity;
            public int Awake;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct ShapeDesc
        {
            public ulong LayerBits, MaskBits;
            public Pose LocalPose;
            public Vector3 HalfExtents;
            public float Radius, HalfHeight, Friction, Restitution, Density;
            public ShapeType Type;
            public ushort MaterialTag, Sensor;
            public int VertexCount, IndexCount;
            public Vector3* Vertices;
            public int* Indices;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct JointDesc
        {
            public ulong BodyA, BodyB;
            public Pose FrameA, FrameB;
            public float MaxForce, MaxTorque, Length, TwistMin, TwistMax;
            public JointType Type;
            public int LimitTwist, CollideConnected;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct JointLoad
        {
            public Vector3 Force, Torque;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct ContactEvent
        {
            public ulong BodyA, BodyB, Step;
            public Vector3 Point, Normal;
            public float NormalSpeed, SlipSpeed, Impulse;
            public ushort MaterialTagA, MaterialTagB;
            public ContactPhase Phase;
            public int Sensor;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct Hit
        {
            public ulong Body;
            public Vector3 Point, Normal;
            public float Fraction;
            public ushort MaterialTag, Sensor;
        }

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        public static extern uint b3u_abi_version();

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        public static extern long b3u_engine_bytes();

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        public static extern uint b3u_world_create(in WorldDesc desc);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        public static extern int b3u_world_destroy(uint world);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        public static extern int b3u_world_set_gravity(uint world, Vector3 gravity);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        public static extern int b3u_world_get_stats(uint world, out WorldStats stats);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        public static extern int b3u_world_explode(uint world, Vector3 position, float radius, float impulsePerArea);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        public static extern int b3u_world_step(uint world, float dt, int substeps);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        public static extern int b3u_world_read_states(uint world, BodyState* states, int capacity);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        public static extern int b3u_world_step_and_read_states(uint world, float dt, int substeps,
            BodyState* states, int capacity);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        public static extern int b3u_world_read_contacts(uint world, ref ulong cursor, ContactEvent* events, int capacity);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        public static extern int b3u_world_read_broken_joints(uint world, ulong* handles, int capacity);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        public static extern ulong b3u_body_create(uint world, in BodyDesc desc);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        public static extern int b3u_body_destroy(ulong body);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        public static extern int b3u_body_is_alive(ulong body);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        public static extern int b3u_body_add_shape(ulong body, in ShapeDesc desc);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        public static extern int b3u_body_place(ulong body, Pose pose);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        public static extern int b3u_body_move_to(ulong body, Pose pose, float dt);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        public static extern int b3u_body_set_kinematic(ulong body, int kinematic);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        public static extern int b3u_body_set_velocity(ulong body, Vector3 linear, Vector3 angular);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        public static extern int b3u_body_add_force(ulong body, Vector3 force);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        public static extern int b3u_body_add_torque(ulong body, Vector3 torque);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        public static extern int b3u_body_add_impulse(ulong body, Vector3 impulse);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        public static extern int b3u_body_wake_up(ulong body);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        public static extern int b3u_body_get_state(ulong body, out BodyState state);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        public static extern ulong b3u_joint_create(uint world, in JointDesc desc);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        public static extern int b3u_joint_destroy(ulong joint);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        public static extern int b3u_joint_is_alive(ulong joint);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        public static extern int b3u_joint_get_load(ulong joint, out JointLoad load);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        public static extern int b3u_world_raycast(uint world, Vector3 origin, Vector3 translation,
            ulong mask, out Hit hit);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        public static extern int b3u_world_raycast_all(uint world, Vector3 origin, Vector3 translation,
            ulong mask, Hit* hits, int capacity);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        public static extern int b3u_world_sweep_all(uint world, Vector3 a, Vector3 b, float radius,
            Vector3 translation, ulong mask, Hit* hits, int capacity);
    }
}
