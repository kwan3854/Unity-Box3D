#nullable enable
using UnityEngine;

namespace Box3D
{
    /// <summary>
    /// Joins this body to another, or to the world, while enabled. Has no Update. Re-enable it to mend a broken joint.
    /// </summary>
    [AddComponentMenu("Box3D/Box3D Joint")]
    [RequireComponent(typeof(Box3DBodyAuthoring))]
    public sealed class Box3DJointAuthoring : MonoBehaviour
    {
        [SerializeField, Tooltip("Leave empty to attach to the world.")]
        private Box3DBodyAuthoring? _connectedBody;
        [SerializeField] private Box3DJointType _type = Box3DJointType.Weld;
        [SerializeField, Tooltip("Joint position in this Transform's space.")]
        private Vector3 _anchor;
        [SerializeField, Tooltip("Distance joints: the far end, in the connected Transform's space, or in world space.")]
        private Vector3 _connectedAnchor;
        [SerializeField, Tooltip("Hinge, spin, twist or slide axis in this Transform's space.")]
        private Vector3 _axis = Vector3.forward;
        [SerializeField, Tooltip("Spherical joints: limits the twist about the axis.")]
        private bool _limitTwist;
        [SerializeField, Tooltip("Degrees.")] private Vector2 _twistRange = new Vector2(-45f, 45f);
        [SerializeField] private bool _collideConnected;
        [Header("Break thresholds, 0 = unbreakable")]
        [SerializeField, Min(0f), Tooltip("Newtons.")] private float _maxForce;
        [SerializeField, Min(0f), Tooltip("Newton metres.")] private float _maxTorque;

        private Box3DWorld? _world;
        private Box3DBodyHandle _worldAnchor;
        private Box3DJointHandle _handle;

        // Applied when the joint is created. Set them before enabling the component.
        public Box3DBodyAuthoring? ConnectedBody { get => _connectedBody; set => _connectedBody = value; }
        public Box3DJointType Type { get => _type; set => _type = value; }
        public Vector3 Anchor { get => _anchor; set => _anchor = value; }
        public Vector3 ConnectedAnchor { get => _connectedAnchor; set => _connectedAnchor = value; }
        public Vector3 Axis { get => _axis; set => _axis = value; }
        public float MaxForce { get => _maxForce; set => _maxForce = value; }
        public float MaxTorque { get => _maxTorque; set => _maxTorque = value; }

        /// <summary>The joint. Stale after it breaks.</summary>
        public Box3DJointHandle Handle => _handle;

        /// <summary>True once the joint exists no more, whether overloaded or because a body went away.</summary>
        public bool IsBroken => _world != null && _handle.IsValid && !_world.IsAlive(_handle);

        /// <summary>Load in the last step as a share of the nearer threshold. It breaks above 1. Zero if unbreakable.</summary>
        public float Stress
        {
            get
            {
                if (_world == null || !_world.TryGetJointLoad(_handle, out B3uJointLoad load))
                {
                    return 0f;
                }
                float force = _maxForce > 0f ? load.Force.magnitude / _maxForce : 0f;
                float torque = _maxTorque > 0f ? load.Torque.magnitude / _maxTorque : 0f;
                return Mathf.Max(force, torque);
            }
        }

        internal Vector3 WorldAnchor => transform.TransformPoint(_anchor);

        internal Vector3 WorldConnectedAnchor
            => _connectedBody != null ? _connectedBody.transform.TransformPoint(_connectedAnchor) : _connectedAnchor;

        /// <summary>The axis as the bridge wants it: X to slide along, Z to turn about.</summary>
        internal Quaternion WorldFrame
        {
            get
            {
                Vector3 axis = transform.TransformDirection(_axis.sqrMagnitude > 0f ? _axis.normalized : Vector3.forward);
                if (_type == Box3DJointType.Prismatic)
                {
                    return Quaternion.FromToRotation(Vector3.right, axis);
                }
                // For wheels, put X, the suspension, as close to this Transform's up as the spin axis allows.
                Vector3 y = Vector3.Cross(axis, transform.up);
                return y.sqrMagnitude > 1e-6f
                    ? Quaternion.LookRotation(axis, y)
                    : Quaternion.FromToRotation(Vector3.forward, axis);
            }
        }

        private void OnEnable()
        {
            var body = GetComponent<Box3DBodyAuthoring>();
            Box3DBodyHandle self = body.Handle; // Creates the body if its own OnEnable has not run yet.
            _world = body.World;
            if (_world == null || !self.IsValid)
            {
                return;
            }
            Box3DBodyHandle other;
            if (_connectedBody != null)
            {
                other = _connectedBody.Handle;
            }
            else
            {
                var anchor = _world.CreateBody(Box3DBodyDesc.Static(WorldAnchor));
                if (!anchor.TryGetValue(out _worldAnchor))
                {
                    Debug.LogError("Box3D world anchor on '" + name + "' failed: " + anchor.Error + ".", this);
                    return;
                }
                other = _worldAnchor;
            }

            Box3DResult<Box3DJointHandle> joint = Create(_world, other, self);
            if (!joint.TryGetValue(out _handle))
            {
                if (_worldAnchor.IsValid)
                {
                    _world.DestroyBody(_worldAnchor);
                    _worldAnchor = default;
                }
                Debug.LogError("Box3D joint on '" + name + "' could not be created: " + joint.Error + ".", this);
            }
        }

        private void OnDisable()
        {
            if (_world != null)
            {
                _world.DestroyJoint(_handle);
                _world.DestroyBody(_worldAnchor);
            }
            _handle = default;
            _worldAnchor = default;
            _world = null;
        }

        private Box3DResult<Box3DJointHandle> Create(Box3DWorld world, Box3DBodyHandle other, Box3DBodyHandle self)
        {
            Vector3 far = _type == Box3DJointType.Distance ? WorldConnectedAnchor : WorldAnchor;
            Box3DResult<Box3DJointDesc> frames = world.DescribeJoint(other, self, far, WorldAnchor, WorldFrame);
            if (!frames.TryGetValue(out Box3DJointDesc desc))
            {
                return frames.Error;
            }
            desc.MaxForce = _maxForce;
            desc.MaxTorque = _maxTorque;
            desc.CollideConnected = _collideConnected;
            switch (_type)
            {
                case Box3DJointType.Weld: return world.CreateWeldJoint(desc);
                case Box3DJointType.Revolute: return world.CreateRevoluteJoint(desc);
                case Box3DJointType.Prismatic: return world.CreatePrismaticJoint(desc);
                case Box3DJointType.Wheel: return world.CreateWheelJoint(desc);
                case Box3DJointType.Spherical:
                    return _limitTwist
                        ? world.CreateSphericalJoint(desc, _twistRange.x * Mathf.Deg2Rad, _twistRange.y * Mathf.Deg2Rad)
                        : world.CreateSphericalJoint(desc);
                case Box3DJointType.Distance: return world.CreateDistanceJoint(desc, Vector3.Distance(far, WorldAnchor));
                default: return Box3DError.InvalidArgument;
            }
        }
    }
}
