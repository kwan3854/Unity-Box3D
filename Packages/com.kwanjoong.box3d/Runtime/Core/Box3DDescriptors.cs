using UnityEngine;

namespace Box3D
{
    // C# 9 structs cannot initialise fields. Nullable backing fields keep `default` and object initialisers usable:
    // anything left unset reads as the documented default.

    /// <summary>World settings. <c>default</c> is a serial world with Earth gravity.</summary>
    public struct Box3DWorldDesc
    {
        private Vector3? _gravity;
        private int? _workerCount, _bodyCapacity, _jointCapacity, _pairCapacity, _eventCapacity;

        /// <summary>Default (0, -9.81, 0).</summary>
        public Vector3 Gravity { readonly get => _gravity ?? new Vector3(0f, -9.81f, 0f); set => _gravity = value; }

        /// <summary>Solver threads, 1 to 32. Default 1, which is also faster below a few hundred awake bodies.</summary>
        public int WorkerCount { readonly get => _workerCount ?? 1; set => _workerCount = value; }

        /// <summary>Hard limit on live bodies, up to 65536. Default 1024.</summary>
        public int BodyCapacity { readonly get => _bodyCapacity ?? 1024; set => _bodyCapacity = value; }

        /// <summary>Hard limit on live joints, up to 65536. Default 256.</summary>
        public int JointCapacity { readonly get => _jointCapacity ?? 256; set => _jointCapacity = value; }

        /// <summary>Touching shape pairs tracked for contact events. Default 4096.</summary>
        public int PairCapacity { readonly get => _pairCapacity ?? 4096; set => _pairCapacity = value; }

        /// <summary>Contact events retained for slow readers. Default 8192.</summary>
        public int EventCapacity { readonly get => _eventCapacity ?? 8192; set => _eventCapacity = value; }

        /// <summary>Keeps every body awake. Off by default.</summary>
        public bool DisableSleep { get; set; }
    }

    /// <summary>Initial body state. <c>default</c> is a dynamic body at the origin.</summary>
    public struct Box3DBodyDesc
    {
        private Box3DBodyType? _type;

        /// <summary>Default <see cref="Box3DBodyType.Dynamic"/>.</summary>
        public Box3DBodyType Type { readonly get => _type ?? Box3DBodyType.Dynamic; set => _type = value; }

        public Vector3 Position { get; set; }

        /// <summary>A zero quaternion means identity.</summary>
        public Quaternion Rotation { get; set; }

        /// <summary>Continuous collision against other moving bodies, for small fast projectiles. Dynamic bodies only.</summary>
        public bool IsBullet { get; set; }

        public static Box3DBodyDesc Static(Vector3 position, Quaternion rotation = default)
            => new Box3DBodyDesc { Type = Box3DBodyType.Static, Position = position, Rotation = rotation };

        public static Box3DBodyDesc Kinematic(Vector3 position, Quaternion rotation = default)
            => new Box3DBodyDesc { Type = Box3DBodyType.Kinematic, Position = position, Rotation = rotation };

        public static Box3DBodyDesc Dynamic(Vector3 position, Quaternion rotation = default)
            => new Box3DBodyDesc { Type = Box3DBodyType.Dynamic, Position = position, Rotation = rotation };
    }

    /// <summary>Surface, filter and placement of one shape. <c>default</c> collides with everything at water density.</summary>
    public struct Box3DShapeDesc
    {
        private float? _friction, _density;
        private ulong? _layerBits, _maskBits;

        /// <summary>Default 0.6.</summary>
        public float Friction { readonly get => _friction ?? 0.6f; set => _friction = value; }

        /// <summary>Bounciness, 0 to 1. Default 0.</summary>
        public float Restitution { get; set; }

        /// <summary>Mass per volume in kg/m³. Default 1000. Wood is about 600, stone 2400, steel 7800.</summary>
        public float Density { readonly get => _density ?? 1000f; set => _density = value; }

        /// <summary>Layers this shape is on. Default bit 0.</summary>
        public ulong LayerBits { readonly get => _layerBits ?? 1UL; set => _layerBits = value; }

        /// <summary>Layers this shape collides with. Both shapes must accept each other. Default all.</summary>
        public ulong MaskBits { readonly get => _maskBits ?? ulong.MaxValue; set => _maskBits = value; }

        /// <summary>Your own surface id. Contacts and hits report it, ready to index impact sounds.</summary>
        public ushort MaterialTag { get; set; }

        /// <summary>Reports overlaps without a collision response.</summary>
        public bool IsSensor { get; set; }

        /// <summary>Offset from the body origin, in body space.</summary>
        public Vector3 LocalPosition { get; set; }

        /// <summary>A zero quaternion means identity.</summary>
        public Quaternion LocalRotation { get; set; }
    }

    /// <summary>
    /// Attachment and strength of a joint. Frames are body-local: joints slide along the frame's X and hinge, spin or
    /// twist about its Z. <see cref="Box3DWorld.DescribeJoint"/> derives both frames from one world-space anchor.
    /// </summary>
    public struct Box3DJointDesc
    {
        public Box3DBodyHandle BodyA { get; set; }
        public Box3DBodyHandle BodyB { get; set; }

        /// <summary>Joint frame in the space of body A. A zero rotation means identity.</summary>
        public Pose FrameA { get; set; }

        /// <summary>Joint frame in the space of body B. A zero rotation means identity.</summary>
        public Pose FrameB { get; set; }

        /// <summary>Breaks above this force in newtons. Zero never breaks.</summary>
        public float MaxForce { get; set; }

        /// <summary>Breaks above this torque in newton metres. Zero never breaks.</summary>
        public float MaxTorque { get; set; }

        /// <summary>Lets the two jointed bodies collide with each other. Off by default.</summary>
        public bool CollideConnected { get; set; }
    }
}
