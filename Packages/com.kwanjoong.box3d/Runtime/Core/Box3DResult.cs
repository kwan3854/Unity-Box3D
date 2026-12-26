using System;
using System.Collections.Generic;

namespace Box3D
{
    /// <summary>
    /// Why a call failed. Values are stable. <see cref="Uninitialized"/> is zero, so a forgotten
    /// <c>default(Box3DResult)</c> reads as a failure.
    /// </summary>
    public enum Box3DError
    {
        /// <summary>The result was never assigned.</summary>
        Uninitialized = 0,
        /// <summary>No error. Only a successful result carries it.</summary>
        None = 1,

        /// <summary>The world has been disposed.</summary>
        WorldDisposed = 10,
        /// <summary>The native plug-in is missing for this platform or architecture.</summary>
        NativeLibraryMissing = 11,
        /// <summary>The plug-in and the C# layer come from different package versions.</summary>
        AbiVersionMismatch = 12,

        /// <summary>A value is out of range, infinite or NaN.</summary>
        InvalidArgument = 20,
        /// <summary>The shape is empty or degenerate, or a mesh index is out of range.</summary>
        InvalidGeometry = 21,
        /// <summary>The body type does not support the call, such as a force on a static body or a mesh on a dynamic one.</summary>
        WrongBodyType = 22,

        /// <summary>The handle is <c>default</c>, or its body or joint is gone.</summary>
        StaleHandle = 30,
        /// <summary>The handle belongs to another world.</summary>
        ForeignHandle = 31,

        /// <summary>Every world, body or joint slot is in use.</summary>
        CapacityExceeded = 40,
    }

    /// <summary>Success or a <see cref="Box3DError"/>, for calls without a return value. Never throws, never allocates.</summary>
    public readonly struct Box3DResult : IEquatable<Box3DResult>
    {
        private readonly Box3DError _error;

        private Box3DResult(Box3DError error) => _error = error;

        /// <summary>The successful result.</summary>
        public static Box3DResult Ok => new Box3DResult(Box3DError.None);

        /// <summary>A failure. <see cref="Box3DError.None"/> is not one and becomes <see cref="Box3DError.Uninitialized"/>.</summary>
        public static Box3DResult Fail(Box3DError error)
            => new Box3DResult(error == Box3DError.None ? Box3DError.Uninitialized : error);

        public bool IsOk => _error == Box3DError.None;
        public bool IsError => _error != Box3DError.None;

        /// <summary><see cref="Box3DError.None"/> on success.</summary>
        public Box3DError Error => _error;

        public static implicit operator Box3DResult(Box3DError error) => Fail(error);

        public bool Equals(Box3DResult other) => _error == other._error;
        public override bool Equals(object obj) => obj is Box3DResult other && Equals(other);
        public override int GetHashCode() => (int)_error;
        public static bool operator ==(Box3DResult left, Box3DResult right) => left._error == right._error;
        public static bool operator !=(Box3DResult left, Box3DResult right) => left._error != right._error;

        /// <summary>Allocates. For logs and the debugger.</summary>
        public override string ToString() => IsOk ? "Ok" : "Error(" + _error + ")";
    }

    /// <summary>A value or a <see cref="Box3DError"/>. Reading <see cref="Value"/> of a failure returns <c>default</c>.</summary>
    public readonly struct Box3DResult<T> : IEquatable<Box3DResult<T>>
    {
        private readonly T _value;
        private readonly Box3DError _error;

        private Box3DResult(T value, Box3DError error)
        {
            _value = value;
            _error = error;
        }

        public static Box3DResult<T> Ok(T value) => new Box3DResult<T>(value, Box3DError.None);

        /// <summary>A failure. <see cref="Box3DError.None"/> is not one and becomes <see cref="Box3DError.Uninitialized"/>.</summary>
        public static Box3DResult<T> Fail(Box3DError error)
            => new Box3DResult<T>(default, error == Box3DError.None ? Box3DError.Uninitialized : error);

        public bool IsOk => _error == Box3DError.None;
        public bool IsError => _error != Box3DError.None;

        /// <summary><see cref="Box3DError.None"/> on success.</summary>
        public Box3DError Error => _error;

        /// <summary>The value, or <c>default</c> on failure. A <c>default</c> handle is rejected by every call that takes one.</summary>
        public T Value => _value;

        public bool TryGetValue(out T value)
        {
            value = _value;
            return IsOk;
        }

        public T ValueOr(T fallback) => IsOk ? _value : fallback;

        /// <summary>Drops the value and keeps the outcome.</summary>
        public Box3DResult ToResult() => IsOk ? Box3DResult.Ok : Box3DResult.Fail(_error);

        public static implicit operator Box3DResult<T>(T value) => Ok(value);
        public static implicit operator Box3DResult<T>(Box3DError error) => Fail(error);

        public bool Equals(Box3DResult<T> other)
            => _error == other._error && (IsError || EqualityComparer<T>.Default.Equals(_value, other._value));

        public override bool Equals(object obj) => obj is Box3DResult<T> other && Equals(other);
        public override int GetHashCode() => IsOk ? EqualityComparer<T>.Default.GetHashCode(_value) : (int)_error;
        public static bool operator ==(Box3DResult<T> left, Box3DResult<T> right) => left.Equals(right);
        public static bool operator !=(Box3DResult<T> left, Box3DResult<T> right) => !left.Equals(right);

        /// <summary>Allocates. For logs and the debugger.</summary>
        public override string ToString() => IsOk ? "Ok(" + _value + ")" : "Error(" + _error + ")";
    }
}
