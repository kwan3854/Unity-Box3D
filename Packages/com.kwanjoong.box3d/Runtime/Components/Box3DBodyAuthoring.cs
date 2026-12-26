#nullable enable
using System;
using UnityEngine;

namespace Box3D
{
    /// <summary>
    /// Creates a body from this Transform while enabled, and lets the runner move the Transform. Has no Update.
    /// </summary>
    [AddComponentMenu("Box3D/Box3D Body")]
    [DisallowMultipleComponent]
    public sealed class Box3DBodyAuthoring : MonoBehaviour
    {
        [SerializeField, Tooltip("Defaults to the nearest runner among the parents.")]
        private Box3DWorldRunner? _runner;
        [SerializeField] private Box3DBodyType _type = Box3DBodyType.Dynamic;
        [SerializeField, Tooltip("Continuous collision against other moving bodies. For small, fast projectiles.")]
        private bool _isBullet;
        [SerializeField] private Box3DShapeAuthoring[] _shapes = { new Box3DShapeAuthoring() };

        private Box3DWorld? _world;
        private Box3DTransformSync? _transforms;
        private Box3DBodyHandle _handle;
        private bool _failed;

        /// <summary>Set before enabling the component.</summary>
        public Box3DWorldRunner? Runner
        {
            get => _runner != null ? _runner : GetComponentInParent<Box3DWorldRunner>(true);
            set => _runner = value;
        }

        /// <summary>Applied when the body is created. Use <see cref="Box3DWorld.SetKinematic"/> to switch a live body.</summary>
        public Box3DBodyType Type { get => _type; set => _type = value; }

        /// <summary>Applied when the body is created.</summary>
        public bool IsBullet { get => _isBullet; set => _isBullet = value; }

        /// <summary>Applied when the body is created. More than one shape makes a compound.</summary>
        public Box3DShapeAuthoring[] Shapes { get => _shapes; set => _shapes = value ?? Array.Empty<Box3DShapeAuthoring>(); }

        /// <summary>The world this body lives in. Null until it is created.</summary>
        public Box3DWorld? World => _world;

        /// <summary>The live body, created on demand while the component is enabled. <c>default</c> otherwise.</summary>
        public Box3DBodyHandle Handle
        {
            get
            {
                // Not isActiveAndEnabled: a joint may ask before this component's own OnEnable.
                if (!_failed && !_handle.IsValid && enabled && gameObject.activeInHierarchy && Application.isPlaying)
                {
                    Create();
                }
                return _handle;
            }
        }

        private void OnEnable() => _ = Handle;

        private void OnDisable()
        {
            _transforms?.Unbind(_handle);
            _world?.DestroyBody(_handle);
            _failed = false;
            _handle = default;
            _transforms = null;
            _world = null;
        }

        private void Create()
        {
            _failed = true; // A failed setup is retried on the next enable.
            Box3DWorldRunner? runner = Runner;
            if (runner == null)
            {
                Debug.LogError("Box3D body '" + name + "' has no runner. Parent it to one or assign it.", this);
                return;
            }
            _world = runner.World;
            _transforms = runner.Transforms;
            if (_world == null || _transforms == null)
            {
                return; // The runner has already reported why.
            }
            transform.GetPositionAndRotation(out Vector3 position, out Quaternion rotation);
            Box3DResult<Box3DBodyHandle> body = _world.CreateBody(new Box3DBodyDesc
            {
                Type = _type, Position = position, Rotation = rotation, IsBullet = _isBullet
            });
            if (!body.TryGetValue(out _handle))
            {
                Debug.LogError("Box3D body '" + name + "' could not be created: " + body.Error + ".", this);
                return;
            }
            for (int i = 0; i < _shapes.Length; i++)
            {
                Box3DResult added = _shapes[i] == null ? Box3DError.InvalidGeometry :
                    _shapes[i].AddTo(_world, _handle, transform.lossyScale, gameObject.layer);
                if (added.IsError)
                {
                    Debug.LogError("Box3D body '" + name + "', shape " + i + ": " + added.Error + ".", this);
                    // Keep Inspector and runtime indices identical, even on a partial compound failure.
                    _world.DestroyBody(_handle);
                    _world = null;
                    _handle = default;
                    return;
                }
            }
            _failed = false;
            if (_type != Box3DBodyType.Static)
            {
                _transforms.Bind(_handle, transform);
            }
        }
    }
}
