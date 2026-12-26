namespace Box3D
{
    /// <summary>How a body moves. Values match the C ABI.</summary>
    public enum Box3DBodyType { Static, Kinematic, Dynamic }

    /// <summary>Collision geometry. Values match the C ABI.</summary>
    public enum Box3DShapeType { Box, Sphere, Capsule, ConvexHull, Cylinder, TriangleMesh }

    /// <summary>Joint kinds. Values match the C ABI.</summary>
    public enum Box3DJointType { Weld, Distance, Revolute, Prismatic, Spherical, Wheel }

    /// <summary>Lifecycle of a touching shape pair. Values match the C ABI.</summary>
    public enum Box3DContactPhase { Began, Stays, Ended }
}
