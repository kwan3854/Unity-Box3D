using System.Runtime.InteropServices;
using UnityEngine;

namespace Box3D
{
    /// <summary>
    /// Raw C ABI v1, for code that manages its own buffers. Pin caller-owned arrays only for the duration of each call.
    /// <see cref="Box3DWorld"/> wraps all of it.
    /// </summary>
    public static unsafe class Native
    {
        public const string Library = "box3d_unity";
        public const uint AbiVersion = 1;

        [StructLayout(LayoutKind.Sequential)]
        public struct WorldDesc
        {
            public Vector3 Gravity;
            public int WorkerCount, BodyCapacity, JointCapacity, PairCapacity, EventCapacity, DisableSleep;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct BodyDesc
        {
            public Pose Pose;
            public Box3DBodyType Type;
            public int Bullet;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct ShapeDesc
        {
            public ulong LayerBits, MaskBits;
            public Pose LocalPose;
            public Vector3 HalfExtents;
            public float Radius, HalfHeight, Friction, Restitution, Density;
            public Box3DShapeType Type;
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
            public Box3DJointType Type;
            public int LimitTwist, CollideConnected;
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
        public static extern int b3u_world_get_stats(uint world, out B3uWorldStats stats);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        public static extern int b3u_world_explode(uint world, Vector3 position, float radius, float impulsePerArea);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        public static extern int b3u_world_step(uint world, float dt, int substeps);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        public static extern int b3u_world_read_states(uint world, B3uBodyState* states, int capacity);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        public static extern int b3u_world_step_and_read_states(uint world, float dt, int substeps,
            B3uBodyState* states, int capacity);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        public static extern int b3u_world_read_contacts(uint world, ref ulong cursor, B3uContactEvent* events, int capacity);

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
        public static extern int b3u_body_get_state(ulong body, out B3uBodyState state);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        public static extern ulong b3u_joint_create(uint world, in JointDesc desc);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        public static extern int b3u_joint_destroy(ulong joint);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        public static extern int b3u_joint_is_alive(ulong joint);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        public static extern int b3u_joint_get_load(ulong joint, out B3uJointLoad load);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        public static extern int b3u_world_raycast(uint world, Vector3 origin, Vector3 translation,
            ulong mask, out B3uHit hit);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        public static extern int b3u_world_raycast_all(uint world, Vector3 origin, Vector3 translation,
            ulong mask, B3uHit* hits, int capacity);

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        public static extern int b3u_world_sweep_all(uint world, Vector3 a, Vector3 b, float radius,
            Vector3 translation, ulong mask, B3uHit* hits, int capacity);
    }
}
