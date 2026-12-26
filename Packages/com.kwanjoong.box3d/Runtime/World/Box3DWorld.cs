#nullable enable
using System;
using UnityEngine;

namespace Box3D
{
    /// <summary>
    /// One native simulation. A plain C# object: create it, step it from wherever you drive your simulation, dispose it.
    /// </summary>
    /// <remarks>
    /// <para>Serialize calls, including disposal. Both state readers share one buffer. All consumers of
    /// ReadContacts(ref cursor) share one page. ReadBrokenJoints drains into its own reusable buffer.
    /// Finish reading or copy each prefix before the next call that uses that buffer.</para>
    /// <para>After <see cref="Dispose"/> every call fails with <see cref="Box3DError.WorldDisposed"/> or returns an empty
    /// result. A forgotten world is released by its finalizer, and in the Editor also before a domain reload and when
    /// Play Mode ends.</para>
    /// </remarks>
    public sealed partial class Box3DWorld : IDisposable
    {
        /// <summary>Events returned by one <see cref="ReadContacts(ref ulong)"/> call.</summary>
        public const int ContactPageSize = 256;

        // Creating and destroying worlds scans process-wide native slots, and finalizers run on their own thread.
        // Everything else touches only the slot of its own world.
        private static readonly object LifetimeGate = new object();

        private uint _id;
        private int _stateCount;
        private Box3DError _lastStep = Box3DError.None;
        private readonly B3uBodyState[] _states;
        private readonly B3uContactEvent[] _contacts = new B3uContactEvent[ContactPageSize];
        private readonly Box3DJointHandle[] _broken;
        private readonly Box3DBodyHandle[] _issuedBodies;
        private readonly Box3DJointHandle[] _issuedJoints;
        private readonly Box3DBodyType[] _types; // by body slot, to explain a rejected call
#if UNITY_EDITOR
        private readonly EditorGuard? _guard;
#endif

        /// <summary>Creates a world, or throws. Use <see cref="Create"/> to handle a failure as a value.</summary>
        /// <exception cref="InvalidOperationException">The settings are invalid or the native plug-in is unusable.</exception>
        public Box3DWorld(Box3DWorldDesc desc = default) : this(OpenOrThrow(desc), desc) { }

        private Box3DWorld(uint id, in Box3DWorldDesc desc)
        {
            _id = id; // First, so the finalizer covers a failed allocation below.
            _states = new B3uBodyState[desc.BodyCapacity];
            _issuedBodies = new Box3DBodyHandle[desc.BodyCapacity];
            _issuedJoints = new Box3DJointHandle[desc.JointCapacity];
            _types = new Box3DBodyType[desc.BodyCapacity];
            _broken = new Box3DJointHandle[desc.JointCapacity];
#if UNITY_EDITOR
            if (UnityEditorInternal.InternalEditorUtility.CurrentThreadIsMainThread())
            {
                _guard = new EditorGuard(this);
            }
#endif
        }

        ~Box3DWorld() => Close();

        /// <summary>Creates a world without throwing.</summary>
        public static Box3DResult<Box3DWorld> Create(in Box3DWorldDesc desc = default)
        {
            Box3DError error = Open(desc, out uint id);
            return error == Box3DError.None ? new Box3DWorld(id, desc) : Box3DResult<Box3DWorld>.Fail(error);
        }

        /// <summary>Borrowed ID for serialized raw queries. Leave lifetime, type changes and handle creation
        /// to this wrapper. Keep the owner alive for the entire raw call. Zero once disposed.</summary>
        public uint NativeId => _id;

        public bool IsDisposed => _id == 0;
        public int BodyCapacity => _states.Length;
        public int JointCapacity => _broken.Length;

        /// <summary>
        /// Outcome of the latest step. <see cref="StepAndReadStates"/> returns an empty span both on failure and when
        /// there is nothing movable to report. This tells them apart.
        /// </summary>
        public Box3DResult LastStep => _lastStep == Box3DError.None ? Box3DResult.Ok : Box3DResult.Fail(_lastStep);

        /// <summary>The span returned by the latest <see cref="StepAndReadStates"/> or <see cref="ReadStates"/>.</summary>
        public ReadOnlySpan<B3uBodyState> States => new ReadOnlySpan<B3uBodyState>(_states, 0, _stateCount);

        /// <summary>Frees the simulation with every body and joint. Safe to call twice.</summary>
        public void Dispose()
        {
            Close();
            _stateCount = 0;
#if UNITY_EDITOR
            _guard?.Unsubscribe();
#endif
            GC.SuppressFinalize(this);
        }

        /// <summary>Advances the simulation without copying states back.</summary>
        /// <param name="dt">Seconds, from 1 µs to 1 s. Keep it constant for repeatable results.</param>
        /// <param name="substeps">Solver substeps, 1 to 128. Four suits 50 to 60 Hz.</param>
        public Box3DResult Step(float dt, int substeps = 4)
        {
            RecordStep(Native.b3u_world_step(_id, dt, substeps) != 0, dt, substeps, combined: false);
            return LastStep;
        }

        /// <summary>
        /// Advances the simulation and copies the state of every kinematic and dynamic body back, in one native call when nonempty. An empty result requires a liveness check.
        /// Sleeping bodies are included. The order is stable while bodies live.
        /// </summary>
        /// <inheritdoc cref="Step"/>
        public unsafe ReadOnlySpan<B3uBodyState> StepAndReadStates(float dt, int substeps = 4)
        {
            fixed (B3uBodyState* states = _states)
            {
                _stateCount = Native.b3u_world_step_and_read_states(_id, dt, substeps, states, _states.Length);
            }
            RecordStep(_stateCount > 0, dt, substeps, combined: true);
            return States;
        }

        /// <summary>Copies the current states without stepping, for example after <see cref="Place"/>.</summary>
        public unsafe ReadOnlySpan<B3uBodyState> ReadStates()
        {
            fixed (B3uBodyState* states = _states)
            {
                _stateCount = Native.b3u_world_read_states(_id, states, _states.Length);
            }
            GC.KeepAlive(this);
            return States;
        }

        /// <summary>
        /// Copies contact events that <paramref name="cursor"/> has not seen yet, oldest first, and advances it. Each
        /// reader keeps its own cursor and starts at zero. A reader that falls behind by more than
        /// <see cref="Box3DWorldDesc.EventCapacity"/> events resumes at the oldest one retained.
        /// </summary>
        /// <returns>The number of events written. Equal to the destination length means there may be more.</returns>
        public unsafe int ReadContacts(ref ulong cursor, Span<B3uContactEvent> destination)
        {
            fixed (B3uContactEvent* events = destination)
            {
                int count = Native.b3u_world_read_contacts(_id, ref cursor, events, destination.Length);
                GC.KeepAlive(this);
                return count;
            }
        }

        /// <summary>
        /// As the other overload, into the world's own page of <see cref="ContactPageSize"/> events. Loop until it
        /// returns an empty span.
        /// </summary>
        public ReadOnlySpan<B3uContactEvent> ReadContacts(ref ulong cursor)
            => new ReadOnlySpan<B3uContactEvent>(_contacts, 0, ReadContacts(ref cursor, _contacts));

        /// <summary>
        /// Reads only sensor Began, Stays and Ended events. Use a separate cursor starting at zero.
        /// Skipped physical contacts also advance this cursor, even when no sensor events are returned.
        /// </summary>
        public unsafe int ReadSensors(ref ulong cursor, Span<B3uContactEvent> destination)
        {
            fixed (B3uContactEvent* events = destination)
            {
                int count = Native.b3u_world_read_sensors(_id, ref cursor, events, destination.Length);
                GC.KeepAlive(this);
                return count;
            }
        }

        /// <summary>
        /// Takes the joints that broke since the last call, oldest first. This empties the queue, so give it a single
        /// consumer. The handles are already stale. Use them as keys.
        /// </summary>
        public unsafe ReadOnlySpan<Box3DJointHandle> ReadBrokenJoints()
        {
            fixed (Box3DJointHandle* handles = _broken)
            {
                int count = Native.b3u_world_read_broken_joints(_id, (ulong*)handles, _broken.Length);
                GC.KeepAlive(this);
                return new ReadOnlySpan<Box3DJointHandle>(_broken, 0, count);
            }
        }

        /// <summary>Counters for profiling and capacity tuning. All zero once disposed.</summary>
        public B3uWorldStats GetStats()
        {
            bool ok = Native.b3u_world_get_stats(_id, out B3uWorldStats stats) != 0;
            GC.KeepAlive(this);
            return ok ? stats : default;
        }

        /// <summary>Changes gravity. Sleeping bodies keep sleeping until something wakes them.</summary>
        public Box3DResult SetGravity(Vector3 gravity)
            => WorldMutation(Native.b3u_world_set_gravity(_id, gravity) != 0);

        /// <summary>Pushes every dynamic body in range away from a point.</summary>
        /// <param name="impulsePerArea">N·s per square metre of exposed surface. Negative values pull.</param>
        public Box3DResult Explode(Vector3 position, float radius, float impulsePerArea)
            => WorldMutation(Native.b3u_world_explode(_id, position, radius, impulsePerArea) != 0);

        private Box3DResult WorldMutation(bool ok)
        {
            GC.KeepAlive(this);
            return ok ? Box3DResult.Ok : WorldError(Box3DError.InvalidArgument);
        }

        private void RecordStep(bool stepped, float dt, int substeps, bool combined)
        {
            bool valid = dt >= 1e-6f && dt <= 1f && substeps >= 1 && substeps <= 128;
            // A successful combined step can return zero for an empty or static-only world.
            bool live = stepped || (_id != 0 && Native.b3u_world_get_stats(_id, out _) != 0);
            _lastStep = !live ? Box3DError.WorldDisposed :
                stepped || (combined && valid) ? Box3DError.None : Box3DError.InvalidArgument;
            GC.KeepAlive(this);
        }

        private Box3DError WorldError(Box3DError otherwise) => _id == 0 ? Box3DError.WorldDisposed : otherwise;

        // The bridge writes the world slot into bits 16 to 23 of every handle. Body and joint calls take no world, so
        // without this check a handle from another world would act on that world.
        private bool SameWorldSlot(ulong handle) => _id != 0 && (((uint)(handle >> 16) ^ _id) & 0xFF) == 0;

        // The native world slot can be reused. Match the entire issued generation before dispatch.
        internal bool Owns(Box3DBodyHandle body)
            => _id != 0 && body.IsValid && body.Slot < _issuedBodies.Length && _issuedBodies[body.Slot] == body;

        private bool Owns(Box3DJointHandle joint)
            => _id != 0 && joint.IsValid && joint.Slot < _issuedJoints.Length && _issuedJoints[joint.Slot] == joint;

        private static uint OpenOrThrow(in Box3DWorldDesc desc)
        {
            Box3DError error = Open(desc, out uint id);
            return error == Box3DError.None
                ? id
                : throw new InvalidOperationException("Box3DWorld could not be created: " + error + ".");
        }

        private static Box3DError Open(in Box3DWorldDesc desc, out uint id)
        {
            id = 0;
            // The bridge reads zero as "use the default". Here zero is a mistake.
            if (desc.WorkerCount < 1 || desc.WorkerCount > 32 || desc.BodyCapacity < 1 || desc.BodyCapacity > 65536 ||
                desc.JointCapacity < 1 || desc.JointCapacity > 65536 || desc.PairCapacity < 1 ||
                desc.PairCapacity > 1048576 || desc.EventCapacity < 1 || desc.EventCapacity > 4194304 ||
                !IsFinite(desc.Gravity))
            {
                return Box3DError.InvalidArgument;
            }
            try
            {
                // v0.1 also reports ABI 1. A null handle probes v0.2 without creating a world.
                if (Native.b3u_abi_version() != Native.AbiVersion || Native.b3u_body_get_mass_data(0, out _) != 0)
                {
                    return Box3DError.AbiVersionMismatch;
                }
                lock (LifetimeGate)
                {
                    id = Native.b3u_world_create(new Native.WorldDesc
                    {
                        Gravity = desc.Gravity,
                        WorkerCount = desc.WorkerCount,
                        BodyCapacity = desc.BodyCapacity,
                        JointCapacity = desc.JointCapacity,
                        PairCapacity = desc.PairCapacity,
                        EventCapacity = desc.EventCapacity,
                        DisableSleep = desc.DisableSleep ? 1 : 0
                    });
                }
                return id != 0 ? Box3DError.None : Box3DError.CapacityExceeded;
            }
            catch (Exception e) when (IsLoadFailure(e))
            {
                return LoadError(e);
            }
        }

        private static bool IsLoadFailure(Exception e)
            => e is EntryPointNotFoundException || e is DllNotFoundException || e is BadImageFormatException;

        private static Box3DError LoadError(Exception e)
            => e is EntryPointNotFoundException ? Box3DError.AbiVersionMismatch : Box3DError.NativeLibraryMissing;

        private void Close()
        {
            lock (LifetimeGate)
            {
                if (_id != 0)
                {
                    Native.b3u_world_destroy(_id);
                    _id = 0;
                }
            }
        }

        private const float MaxComponent = 100000f;
        private static bool IsFinite(Vector3 v)
            => Math.Abs(v.x) <= MaxComponent && Math.Abs(v.y) <= MaxComponent && Math.Abs(v.z) <= MaxComponent;

#if UNITY_EDITOR
        /// <summary>
        /// Releases a forgotten world at the two moments the Editor drops managed state. It holds the world weakly, so
        /// the subscription does not keep an abandoned world from being finalized first.
        /// </summary>
        private sealed class EditorGuard
        {
            private readonly WeakReference<Box3DWorld> _world;

            public EditorGuard(Box3DWorld world)
            {
                _world = new WeakReference<Box3DWorld>(world);
                UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += DisposeWorld;
                if (UnityEditor.EditorApplication.isPlaying)
                {
                    UnityEditor.EditorApplication.playModeStateChanged += OnPlayModeChanged;
                }
            }

            public void Unsubscribe()
            {
                UnityEditor.AssemblyReloadEvents.beforeAssemblyReload -= DisposeWorld;
                UnityEditor.EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            }

            private void OnPlayModeChanged(UnityEditor.PlayModeStateChange change)
            {
                if (change == UnityEditor.PlayModeStateChange.EnteredEditMode)
                {
                    DisposeWorld();
                }
            }

            private void DisposeWorld()
            {
                if (_world.TryGetTarget(out Box3DWorld? world))
                {
                    world.Dispose();
                }
                Unsubscribe();
            }
        }
#endif
    }
}
