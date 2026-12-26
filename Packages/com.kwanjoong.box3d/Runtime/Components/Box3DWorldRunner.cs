#nullable enable
using System;
using UnityEngine;

namespace Box3D
{
    /// <summary>
    /// Owns a <see cref="Box3DWorld"/> and drives it from FixedUpdate. It is the only ticking component of the
    /// authoring workflow. Code that steps its own <see cref="Box3DWorld"/> does not need it.
    /// </summary>
    /// <remarks>
    /// Runs late, so forces added in any other FixedUpdate count in the same step, and interpolated Transforms are
    /// ready before LateUpdate cameras read them.
    /// </remarks>
    [AddComponentMenu("Box3D/Box3D World Runner")]
    [DefaultExecutionOrder(1000)]
    [DisallowMultipleComponent]
    public sealed class Box3DWorldRunner : MonoBehaviour
    {
        [SerializeField] private Vector3 _gravity = new Vector3(0f, -9.81f, 0f);
        [SerializeField, Range(1, 16), Tooltip("Solver substeps per FixedUpdate.")]
        private int _substeps = 4;
        [SerializeField, Range(1, 32), Tooltip("Solver threads. One is faster below a few hundred awake bodies.")]
        private int _workerCount = 1;
        [SerializeField, Tooltip("Blend Transforms between the last two steps when rendering faster than FixedUpdate.")]
        private bool _interpolate = true;
        [Header("Capacity")]
        [SerializeField, Range(1, 65536)] private int _bodyCapacity = 1024;
        [SerializeField, Range(1, 65536)] private int _jointCapacity = 256;

        private Box3DWorld? _world;
        private Box3DTransformSync? _transforms;
        private bool _closed; // creation failed or the runner is gone, so do not try again

        /// <summary>
        /// Raised after each step, once Transform poses are captured. Read contacts and broken joints from the
        /// runner's <see cref="World"/> here. It is also a safe point to change the world.
        /// </summary>
        public event Action<Box3DWorldRunner>? Stepped;

        /// <summary>
        /// The running world, created on first use in Play Mode so other components can enable in any order. Null if
        /// creation failed.
        /// </summary>
        public Box3DWorld? World
        {
            get
            {
                Open();
                return _world;
            }
        }

        /// <summary>Body to Transform bindings. Bind bodies you create in code here. Null when <see cref="World"/> is.</summary>
        public Box3DTransformSync? Transforms
        {
            get
            {
                Open();
                return _transforms;
            }
        }

        public bool Interpolate { get => _interpolate; set => _interpolate = value; }

        private void Open()
        {
            if (_world != null || _closed || !Application.isPlaying)
            {
                return;
            }
            Box3DResult<Box3DWorld> result = Box3DWorld.Create(new Box3DWorldDesc
            {
                Gravity = _gravity,
                WorkerCount = _workerCount,
                BodyCapacity = _bodyCapacity,
                JointCapacity = _jointCapacity
            });
            if (!result.TryGetValue(out Box3DWorld world))
            {
                Debug.LogError("Box3D world could not be created: " + result.Error + ".", this);
                _closed = true;
                return;
            }
            _world = world;
            _transforms = new Box3DTransformSync(world);
        }

        private void FixedUpdate()
        {
            Open();
            if (_world == null || _transforms == null)
            {
                return;
            }
            var states = _world.StepAndReadStates(Time.fixedDeltaTime, _substeps);
            if (_world.LastStep.IsError)
            {
                return;
            }
            _transforms.Capture(states);
            if (!_interpolate)
            {
                _transforms.Apply();
            }
            Stepped?.Invoke(this);
        }

        private void Update()
        {
            if (_interpolate)
            {
                _transforms?.Apply((Time.time - Time.fixedTime) / Time.fixedDeltaTime);
            }
        }

        private void OnDestroy()
        {
            // Keep the reference. Components torn down after the runner then get WorldDisposed instead of a new world.
            _closed = true;
            _world?.Dispose();
        }
    }
}
