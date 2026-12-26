#nullable enable
using System;
using UnityEngine;

namespace Box3D
{
    public sealed partial class Box3DWorld
    {
        // Sets of Box3DBodyType, one bit each.
        private const int AnyType = 0b111, Movable = 0b110, KinematicOnly = 0b010, DynamicOnly = 0b100;

        /// <summary>Creates a body without shapes. Add at least one, or a dynamic body has no mass.</summary>
        public Box3DResult<Box3DBodyHandle> CreateBody(in Box3DBodyDesc desc)
        {
            var body = new Box3DBodyHandle(Native.b3u_body_create(_id, new Native.BodyDesc
            {
                Pose = new Pose(desc.Position, desc.Rotation),
                Type = desc.Type,
                Bullet = desc.IsBullet ? 1 : 0
            }));
            if (body.IsValid)
            {
                _types[body.Slot] = desc.Type;
                return body;
            }
            bool valid = IsFinite(desc.Position) && IsFinite(desc.Rotation) && desc.Type >= Box3DBodyType.Static &&
                         desc.Type <= Box3DBodyType.Dynamic;
            return WorldError(valid ? Box3DError.CapacityExceeded : Box3DError.InvalidArgument);
        }

        /// <summary>Destroys a body, its shapes and every joint attached to it.</summary>
        public Box3DResult DestroyBody(Box3DBodyHandle body)
            => Owns(body.Value) && Native.b3u_body_destroy(body.Value) != 0 ? Box3DResult.Ok : Explain(body, AnyType);

        public bool IsAlive(Box3DBodyHandle body)
        {
            bool alive = Owns(body.Value) && Native.b3u_body_is_alive(body.Value) != 0;
            GC.KeepAlive(this);
            return alive;
        }

        /// <summary>Reads one body, static ones included. For all of them, read the span from <see cref="StepAndReadStates"/>.</summary>
        public bool TryGetState(Box3DBodyHandle body, out B3uBodyState state)
        {
            state = default;
            bool alive = Owns(body.Value) && Native.b3u_body_get_state(body.Value, out state) != 0;
            GC.KeepAlive(this);
            return alive;
        }

        /// <summary>Adds a box. Call the Add methods repeatedly to build a compound body.</summary>
        public Box3DResult AddBox(Box3DBodyHandle body, Vector3 halfExtents, in Box3DShapeDesc shape = default)
        {
            Native.ShapeDesc desc = Describe(Box3DShapeType.Box, shape);
            desc.HalfExtents = halfExtents;
            return AddShape(body, desc);
        }

        public Box3DResult AddSphere(Box3DBodyHandle body, float radius, in Box3DShapeDesc shape = default)
        {
            Native.ShapeDesc desc = Describe(Box3DShapeType.Sphere, shape);
            desc.Radius = radius;
            return AddShape(body, desc);
        }

        /// <summary>Adds a capsule along the shape's local Y.</summary>
        /// <param name="halfHeight">Half the distance between the cap centres. The total height is 2 × (halfHeight + radius).</param>
        public Box3DResult AddCapsule(Box3DBodyHandle body, float radius, float halfHeight,
            in Box3DShapeDesc shape = default)
        {
            Native.ShapeDesc desc = Describe(Box3DShapeType.Capsule, shape);
            desc.Radius = radius;
            desc.HalfHeight = halfHeight;
            return AddShape(body, desc);
        }

        /// <summary>Adds a 12-sided prism along the shape's local Y. Box3D has no analytic cylinder.</summary>
        /// <param name="radius">Distance from the axis to each of the 12 edges.</param>
        /// <param name="halfHeight">Half the total height.</param>
        public Box3DResult AddCylinderHull(Box3DBodyHandle body, float radius, float halfHeight,
            in Box3DShapeDesc shape = default)
        {
            Native.ShapeDesc desc = Describe(Box3DShapeType.Cylinder, shape);
            desc.Radius = radius;
            desc.HalfHeight = halfHeight;
            return AddShape(body, desc);
        }

        /// <summary>Adds the convex hull of a point cloud, simplified to 128 vertices. The points are copied.</summary>
        public unsafe Box3DResult AddConvexHull(Box3DBodyHandle body, ReadOnlySpan<Vector3> points,
            in Box3DShapeDesc shape = default)
        {
            Native.ShapeDesc desc = Describe(Box3DShapeType.ConvexHull, shape);
            fixed (Vector3* vertices = points)
            {
                desc.Vertices = vertices;
                desc.VertexCount = points.Length;
                return AddShape(body, desc);
            }
        }

        /// <summary>Adds a triangle mesh to a static body. Winding follows Unity: clockwise faces outwards. Both spans are copied.</summary>
        public unsafe Box3DResult AddTriangleMesh(Box3DBodyHandle body, ReadOnlySpan<Vector3> vertices,
            ReadOnlySpan<int> triangles, in Box3DShapeDesc shape = default)
        {
            Native.ShapeDesc desc = Describe(Box3DShapeType.TriangleMesh, shape);
            fixed (Vector3* points = vertices)
            fixed (int* indices = triangles)
            {
                desc.Vertices = points;
                desc.VertexCount = vertices.Length;
                desc.Indices = indices;
                desc.IndexCount = triangles.Length;
                return AddShape(body, desc);
            }
        }

        /// <summary>Teleports a body and wakes it. Velocity is kept.</summary>
        public Box3DResult Place(Box3DBodyHandle body, Vector3 position, Quaternion rotation = default)
            => Owns(body.Value) && Native.b3u_body_place(body.Value, new Pose(position, rotation)) != 0
                ? Box3DResult.Ok
                : Explain(body, AnyType);

        /// <summary>
        /// Gives a kinematic body the velocity that reaches a pose after <paramref name="dt"/>, so it pushes and
        /// carries what it touches. Call it before each step.
        /// </summary>
        public Box3DResult MoveTo(Box3DBodyHandle body, Vector3 position, Quaternion rotation, float dt)
            => Owns(body.Value) && Native.b3u_body_move_to(body.Value, new Pose(position, rotation), dt) != 0
                ? Box3DResult.Ok
                : Explain(body, KinematicOnly);

        /// <summary>Switches a body between kinematic and dynamic. A change clears its velocity and wakes it.</summary>
        public Box3DResult SetKinematic(Box3DBodyHandle body, bool kinematic)
        {
            if (!Owns(body.Value) || Native.b3u_body_set_kinematic(body.Value, kinematic ? 1 : 0) == 0)
            {
                return Explain(body, Movable);
            }
            _types[body.Slot] = kinematic ? Box3DBodyType.Kinematic : Box3DBodyType.Dynamic;
            return Box3DResult.Ok;
        }

        /// <summary>Sets both velocities, in m/s and rad/s.</summary>
        public Box3DResult SetVelocity(Box3DBodyHandle body, Vector3 linear, Vector3 angular = default)
            => Owns(body.Value) && Native.b3u_body_set_velocity(body.Value, linear, angular) != 0
                ? Box3DResult.Ok
                : Explain(body, Movable);

        /// <summary>Applies a force in newtons at the centre of mass during the next step. Repeat it every step.</summary>
        public Box3DResult AddForce(Box3DBodyHandle body, Vector3 force)
            => Owns(body.Value) && Native.b3u_body_add_force(body.Value, force) != 0
                ? Box3DResult.Ok
                : Explain(body, DynamicOnly);

        /// <summary>Applies a torque in newton metres during the next step. Repeat it every step.</summary>
        public Box3DResult AddTorque(Box3DBodyHandle body, Vector3 torque)
            => Owns(body.Value) && Native.b3u_body_add_torque(body.Value, torque) != 0
                ? Box3DResult.Ok
                : Explain(body, DynamicOnly);

        /// <summary>Changes velocity at once, by an impulse in N·s at the centre of mass.</summary>
        public Box3DResult AddImpulse(Box3DBodyHandle body, Vector3 impulse)
            => Owns(body.Value) && Native.b3u_body_add_impulse(body.Value, impulse) != 0
                ? Box3DResult.Ok
                : Explain(body, DynamicOnly);

        /// <summary>Force in N at a world-space point during the next step.</summary>
        public Box3DResult ApplyForceAtPoint(Box3DBodyHandle body, Vector3 force, Vector3 worldPoint)
            => BodyMutation(body, DynamicOnly, Owns(body.Value) &&
                Native.b3u_body_apply_force_at_point(body.Value, force, worldPoint) != 0);

        /// <summary>Instantaneous impulse in N·s at a world-space point.</summary>
        public Box3DResult ApplyImpulseAtPoint(Box3DBodyHandle body, Vector3 impulse, Vector3 worldPoint)
            => BodyMutation(body, DynamicOnly, Owns(body.Value) &&
                Native.b3u_body_apply_impulse_at_point(body.Value, impulse, worldPoint) != 0);

        /// <summary>Reads the current mass and local inertia of a dynamic body.</summary>
        public bool TryGetMassData(Box3DBodyHandle body, out B3uMassData data)
        {
            data = default;
            bool ok = Owns(body.Value) && Native.b3u_body_get_mass_data(body.Value, out data) != 0;
            GC.KeepAlive(this);
            return ok;
        }

        /// <summary>Overrides dynamic mass and positive-definite inertia. Adding shapes recomputes both.</summary>
        public Box3DResult SetMassData(Box3DBodyHandle body, in B3uMassData data)
            => BodyMutation(body, DynamicOnly, Owns(body.Value) && Native.b3u_body_set_mass_data(body.Value, data) != 0);

        /// <summary>Changes one shape's surface. Indices start at zero and follow successful add order.</summary>
        public Box3DResult SetShapeMaterial(Box3DBodyHandle body, int shapeIndex, float friction, float restitution,
            ushort materialTag)
            => BodyMutation(body, AnyType, Owns(body.Value) &&
                Native.b3u_shape_set_material(body.Value, shapeIndex, friction, restitution, materialTag) != 0);

        /// <summary>Changes one shape's filter and recomputes contacts on the next step.</summary>
        public Box3DResult SetShapeFilter(Box3DBodyHandle body, int shapeIndex, ulong layerBits, ulong maskBits)
            => BodyMutation(body, AnyType, Owns(body.Value) &&
                Native.b3u_shape_set_filter(body.Value, shapeIndex, layerBits, maskBits) != 0);

        private Box3DResult BodyMutation(Box3DBodyHandle body, int allowedTypes, bool ok)
        {
            GC.KeepAlive(this);
            return ok ? Box3DResult.Ok : Explain(body, allowedTypes);
        }

        public Box3DResult WakeUp(Box3DBodyHandle body)
            => Owns(body.Value) && Native.b3u_body_wake_up(body.Value) != 0 ? Box3DResult.Ok : Explain(body, Movable);

        private static Native.ShapeDesc Describe(Box3DShapeType type, in Box3DShapeDesc shape) => new Native.ShapeDesc
        {
            Type = type,
            LayerBits = shape.LayerBits,
            MaskBits = shape.MaskBits,
            LocalPose = new Pose(shape.LocalPosition, shape.LocalRotation),
            Friction = shape.Friction,
            Restitution = shape.Restitution,
            Density = shape.Density,
            MaterialTag = shape.MaterialTag,
            Sensor = (ushort)(shape.IsSensor ? 1 : 0)
        };

        private Box3DResult AddShape(Box3DBodyHandle body, in Native.ShapeDesc desc)
        {
            if (Owns(body.Value) && Native.b3u_body_add_shape(body.Value, desc) != 0)
            {
                return Box3DResult.Ok;
            }
            bool validSurface = desc.Friction >= 0f && desc.Friction <= float.MaxValue && desc.Restitution >= 0f &&
                                desc.Restitution <= float.MaxValue && desc.Density >= 0f &&
                                desc.Density <= float.MaxValue && IsFinite(desc.LocalPose.position) &&
                                IsFinite(desc.LocalPose.rotation);
            return Explain(body, desc.Type == Box3DShapeType.TriangleMesh ? 1 << (int)Box3DBodyType.Static : AnyType,
                validSurface ? Box3DError.InvalidGeometry : Box3DError.InvalidArgument);
        }

        // Cold path. The bridge reports only that it refused, so work out why.
        private Box3DError Explain(Box3DBodyHandle body, int allowedTypes,
            Box3DError otherwise = Box3DError.InvalidArgument)
        {
            if (_id == 0)
            {
                return Box3DError.WorldDisposed;
            }
            if (body.IsValid && !Owns(body.Value))
            {
                return Box3DError.ForeignHandle;
            }
            if (Native.b3u_body_is_alive(body.Value) == 0)
            {
                return Box3DError.StaleHandle;
            }
            return (allowedTypes >> (int)_types[body.Slot] & 1) != 0 ? otherwise : Box3DError.WrongBodyType;
        }

        private static bool IsFinite(Quaternion q) => Quaternion.Dot(q, q) <= float.MaxValue;
    }
}
