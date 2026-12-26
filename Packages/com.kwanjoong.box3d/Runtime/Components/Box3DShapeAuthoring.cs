#nullable enable
using System;
using UnityEngine;

namespace Box3D
{
    /// <summary>
    /// One Inspector-editable shape. Dimensions follow Unity's colliders: full box size, and heights that include the
    /// capsule caps. The Transform's scale applies.
    /// </summary>
    [Serializable]
    public sealed class Box3DShapeAuthoring
    {
        public Box3DShapeType Type = Box3DShapeType.Box;
        [Tooltip("Box edge lengths.")] public Vector3 Size = Vector3.one;
        [Tooltip("Sphere, capsule and cylinder.")] public float Radius = 0.5f;
        [Tooltip("Capsule and cylinder, end to end along Y.")] public float Height = 2f;
        [Tooltip("Convex hull and triangle mesh. Needs Read/Write enabled in its import settings.")]
        public Mesh? Mesh;
        public Vector3 Center;
        public Vector3 EulerAngles;

        [Header("Surface")]
        [Min(0f)] public float Friction = 0.6f;
        [Range(0f, 1f)] public float Restitution;
        [Min(0f), Tooltip("kg/m³. Water is 1000, wood about 600, stone 2400.")] public float Density = 1000f;
        [Tooltip("Surface id reported by contacts and queries.")] public ushort MaterialTag;
        public bool IsSensor;
        [Tooltip("Layers this shape collides with. Its own layer is the GameObject's.")]
        public LayerMask CollidesWith = ~0;

        /// <summary>Dimensions after scaling, as the bridge takes them. Shared by the runtime and the gizmos.</summary>
        internal readonly struct Dimensions
        {
            public readonly Pose Local;
            public readonly Vector3 HalfExtents;
            public readonly float Radius, HalfHeight;

            public Dimensions(Box3DShapeAuthoring shape, Vector3 scale)
            {
                var size = new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
                Local = new Pose(Vector3.Scale(shape.Center, scale), Quaternion.Euler(shape.EulerAngles));
                HalfExtents = Vector3.Scale(shape.Size, size) * 0.5f;
                Radius = shape.Radius * (shape.Type == Box3DShapeType.Sphere
                    ? Mathf.Max(Mathf.Max(size.x, size.y), size.z)
                    : Mathf.Max(size.x, size.z));
                HalfHeight = shape.Height * size.y * 0.5f;
                if (shape.Type == Box3DShapeType.Capsule)
                {
                    HalfHeight = Mathf.Max(0f, HalfHeight - Radius);
                }
            }
        }

        internal Box3DResult AddTo(Box3DWorld world, Box3DBodyHandle body, Vector3 scale, int layer)
        {
            var size = new Dimensions(this, scale);
            var desc = new Box3DShapeDesc
            {
                Friction = Friction,
                Restitution = Restitution,
                Density = Density,
                MaterialTag = MaterialTag,
                IsSensor = IsSensor,
                LayerBits = 1UL << layer,
                MaskBits = CollidesWith.value == ~0 ? ulong.MaxValue : (uint)CollidesWith.value,
                LocalPosition = size.Local.position,
                LocalRotation = size.Local.rotation
            };
            switch (Type)
            {
                case Box3DShapeType.Box: return world.AddBox(body, size.HalfExtents, desc);
                case Box3DShapeType.Sphere: return world.AddSphere(body, size.Radius, desc);
                case Box3DShapeType.Capsule: return world.AddCapsule(body, size.Radius, size.HalfHeight, desc);
                case Box3DShapeType.Cylinder: return world.AddCylinderHull(body, size.Radius, size.HalfHeight, desc);
            }
            if (Mesh == null || !Mesh.isReadable)
            {
                return Box3DError.InvalidGeometry;
            }
            Vector3[] vertices = Mesh.vertices;
            for (int i = 0; i < vertices.Length; i++)
            {
                vertices[i] = Vector3.Scale(vertices[i], scale);
            }
            if (Type == Box3DShapeType.ConvexHull)
            {
                return world.AddConvexHull(body, vertices, desc);
            }
            int[] triangles = Mesh.triangles;
            if (scale.x * scale.y * scale.z < 0f)
            {
                // Reverse winding within each face while preserving the order of the input faces.
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    (triangles[i], triangles[i + 1]) = (triangles[i + 1], triangles[i]);
                }
            }
            return world.AddTriangleMesh(body, vertices, triangles, desc);
        }
    }
}
