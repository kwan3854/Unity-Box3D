using System;
using System.Runtime.InteropServices;

namespace Box3D
{
    /// <summary>
    /// Generational body handle, the size of a <c>ulong</c>. A destroyed body's handle is never reissued, so keeping a
    /// stale one is safe. Reads fail and a stale query exclusion matches nothing.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public readonly struct Box3DBodyHandle : IEquatable<Box3DBodyHandle>
    {
        /// <summary>The raw ABI handle, for calls into <see cref="Native"/>.</summary>
        public readonly ulong Value;

        public Box3DBodyHandle(ulong value) => Value = value;

        /// <summary>False only for <c>default</c>. Ask <see cref="Box3DWorld.IsAlive(Box3DBodyHandle)"/> whether the body still exists.</summary>
        public bool IsValid => Value != 0;

        /// <summary>Index below the world's body capacity, unique among live bodies. Useful for side tables.</summary>
        public int Slot => (ushort)Value;

        public bool Equals(Box3DBodyHandle other) => Value == other.Value;
        public override bool Equals(object obj) => obj is Box3DBodyHandle other && Equals(other);
        public override int GetHashCode() => Value.GetHashCode();
        public static bool operator ==(Box3DBodyHandle left, Box3DBodyHandle right) => left.Value == right.Value;
        public static bool operator !=(Box3DBodyHandle left, Box3DBodyHandle right) => left.Value != right.Value;

        /// <summary>Allocates. For logs and the debugger.</summary>
        public override string ToString() => IsValid ? "Body 0x" + Value.ToString("X") : "Body (none)";
    }

    /// <summary>Generational joint handle. It goes stale when the joint breaks or either of its bodies is destroyed.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public readonly struct Box3DJointHandle : IEquatable<Box3DJointHandle>
    {
        /// <summary>The raw ABI handle, for calls into <see cref="Native"/>.</summary>
        public readonly ulong Value;

        public Box3DJointHandle(ulong value) => Value = value;

        /// <summary>False only for <c>default</c>. Ask <see cref="Box3DWorld.IsAlive(Box3DJointHandle)"/> whether the joint still holds.</summary>
        public bool IsValid => Value != 0;

        internal int Slot => (ushort)Value;

        public bool Equals(Box3DJointHandle other) => Value == other.Value;
        public override bool Equals(object obj) => obj is Box3DJointHandle other && Equals(other);
        public override int GetHashCode() => Value.GetHashCode();
        public static bool operator ==(Box3DJointHandle left, Box3DJointHandle right) => left.Value == right.Value;
        public static bool operator !=(Box3DJointHandle left, Box3DJointHandle right) => left.Value != right.Value;

        /// <summary>Allocates. For logs and the debugger.</summary>
        public override string ToString() => IsValid ? "Joint 0x" + Value.ToString("X") : "Joint (none)";
    }
}
