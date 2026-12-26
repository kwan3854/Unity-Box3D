#nullable enable
using System;
using UnityEngine;

namespace Box3D
{
    /// <summary>
    /// Writes body poses to Transforms in one pass, optionally interpolated between the last two steps. Bodies at rest
    /// cost no Transform write. Allocates only on construction. Main thread only.
    /// </summary>
    /// <example><code>
    /// // FixedUpdate
    /// sync.Capture(world.StepAndReadStates(Time.fixedDeltaTime));
    /// // Update
    /// sync.Apply((Time.time - Time.fixedTime) / Time.fixedDeltaTime);
    /// </code></example>
    public sealed class Box3DTransformSync
    {
        private struct Entry
        {
            public Box3DBodyHandle Body;
            public Transform? Target;
            public Pose Previous, Current;
            public bool Settled; // the Transform already shows Current
        }

        private readonly Box3DWorld _world;
        private readonly Entry[] _entries; // by body slot
        private int _end;

        public Box3DTransformSync(Box3DWorld world)
        {
            _world = world ?? throw new ArgumentNullException(nameof(world));
            _entries = new Entry[world.BodyCapacity];
        }

        /// <summary>Transforms currently bound.</summary>
        public int Count { get; private set; }

        /// <summary>Drives a Transform from a body, moving it to the body's pose at once. Replaces an earlier binding of the body.</summary>
        public Box3DResult Bind(Box3DBodyHandle body, Transform target)
        {
            if (target == null)
            {
                return Box3DError.InvalidArgument;
            }
            if (!_world.TryGetState(body, out B3uBodyState state))
            {
                return _world.IsDisposed ? Box3DError.WorldDisposed : Box3DError.StaleHandle;
            }
            // Live bodies never share a slot, so whatever is here belongs to this body or a dead one.
            ref Entry entry = ref _entries[body.Slot];
            if (!entry.Body.IsValid)
            {
                Count++;
            }
            entry = new Entry
            {
                Body = body, Target = target, Previous = state.Pose, Current = state.Pose, Settled = true
            };
            target.SetPositionAndRotation(state.Pose.position, state.Pose.rotation);
            _end = Math.Max(_end, body.Slot + 1);
            return Box3DResult.Ok;
        }

        /// <summary>Stops driving the body's Transform. False if it was not bound.</summary>
        public bool Unbind(Box3DBodyHandle body)
        {
            if (!body.IsValid || body.Slot >= _end || _entries[body.Slot].Body != body)
            {
                return false;
            }
            Remove(body.Slot);
            return true;
        }

        /// <summary>
        /// Shows a body at its current pose without sweeping there from the old one. Call it after
        /// <see cref="Box3DWorld.Place"/>.
        /// </summary>
        public Box3DResult Snap(Box3DBodyHandle body)
            => body.IsValid && body.Slot < _end && _entries[body.Slot].Body == body
                ? Bind(body, _entries[body.Slot].Target!)
                : Box3DError.StaleHandle;

        /// <summary>Records the states of one step. Call it once per step, with that step's span.</summary>
        public void Capture(ReadOnlySpan<B3uBodyState> states)
        {
            for (int i = 0; i < states.Length; i++)
            {
                ref readonly B3uBodyState state = ref states[i];
                int slot = state.Handle.Slot;
                if (slot >= _end || _entries[slot].Body != state.Handle)
                {
                    continue;
                }
                ref Entry entry = ref _entries[slot];
                entry.Previous = entry.Current;
                entry.Current = state.Pose;
                entry.Settled &= Same(entry.Previous, entry.Current);
            }
        }

        /// <summary>Writes the latest captured poses.</summary>
        public void Apply() => Apply(1f);

        /// <summary>Writes poses between the last two captures.</summary>
        /// <param name="alpha">0 is the previous step and 1 the latest. Values outside are clamped.</param>
        public void Apply(float alpha)
        {
            alpha = Mathf.Clamp01(alpha);
            for (int slot = 0; slot < _end; slot++)
            {
                ref Entry entry = ref _entries[slot];
                if (!entry.Body.IsValid)
                {
                    continue;
                }
                if (entry.Target == null || !_world.Owns(entry.Body))
                {
                    Remove(slot);
                    continue;
                }
                if (entry.Settled)
                {
                    continue;
                }
                entry.Settled = alpha == 1f || Same(entry.Previous, entry.Current);
                if (entry.Settled)
                {
                    entry.Target.SetPositionAndRotation(entry.Current.position, entry.Current.rotation);
                }
                else
                {
                    entry.Target.SetPositionAndRotation(
                        Vector3.LerpUnclamped(entry.Previous.position, entry.Current.position, alpha),
                        Quaternion.SlerpUnclamped(entry.Previous.rotation, entry.Current.rotation, alpha));
                }
            }
        }

        private void Remove(int slot)
        {
            _entries[slot] = default;
            Count--;
            while (_end > 0 && !_entries[_end - 1].Body.IsValid)
            {
                _end--;
            }
        }

        // Exact on purpose. Vector3 and Quaternion operators == tolerate small differences, which would freeze slow drift.
        private static bool Same(in Pose a, in Pose b) => a.position.Equals(b.position) && a.rotation.Equals(b.rotation);
    }
}
