#nullable enable
using UnityEditor;
using UnityEngine;

namespace Box3D.Editor
{
    /// <summary>
    /// Scene view overlays for the authoring components: collision outlines, joint frames and break load. The outlines
    /// use the same dimensions as the simulation, including the 12-sided cylinder.
    /// </summary>
    internal static class Box3DInspectorGizmos
    {
        private const GizmoType Always = GizmoType.Active | GizmoType.Selected | GizmoType.NonSelected;

        private static readonly Color StaticColor = new Color(0.62f, 0.68f, 0.75f);
        private static readonly Color KinematicColor = new Color(0.31f, 0.76f, 0.97f);
        private static readonly Color DynamicColor = new Color(0.55f, 0.85f, 0.45f);
        private static readonly Color SleepingColor = new Color(0.45f, 0.55f, 0.45f);
        private static readonly Color JointColor = new Color(0.98f, 0.85f, 0.35f);
        private static readonly Color WarnColor = new Color(1f, 0.6f, 0.15f);
        private static readonly Color BreakColor = new Color(1f, 0.25f, 0.2f);

        [DrawGizmo(Always | GizmoType.Pickable)]
        private static void DrawBody(Box3DBodyAuthoring body, GizmoType state)
        {
            bool selected = (state & GizmoType.InSelectionHierarchy) != 0;
            Color color = BodyColor(body);
            color.a = selected ? 1f : 0.35f;
            Transform transform = body.transform;
            var pose = Matrix4x4.TRS(transform.position, transform.rotation, Vector3.one);
            foreach (Box3DShapeAuthoring shape in body.Shapes)
            {
                DrawShape(shape, transform.lossyScale, pose, color);
            }
        }

        [DrawGizmo(Always)]
        private static void DrawJoint(Box3DJointAuthoring joint, GizmoType state)
        {
            bool selected = (state & GizmoType.InSelectionHierarchy) != 0;
            bool broken = joint.IsBroken;
            float stress = joint.Stress;
            Color color = broken ? BreakColor : StressColor(stress);
            color.a = selected ? 1f : 0.6f;

            Vector3 anchor = joint.WorldAnchor;
            Vector3 far = joint.Type == Box3DJointType.Distance ? joint.WorldConnectedAnchor : anchor;
            float size = HandleUtility.GetHandleSize(anchor);
            using (new Handles.DrawingScope(color))
            {
                DrawLink(joint.transform.position, anchor, broken);
                DrawLink(anchor, far, broken);
                if (joint.ConnectedBody != null)
                {
                    DrawLink(far, joint.ConnectedBody.transform.position, broken);
                }
                Vector3 view = Camera.current != null ? Camera.current.transform.forward : Vector3.forward;
                Handles.DrawSolidDisc(anchor, view, size * 0.045f);
                if (broken)
                {
                    DrawCross(anchor, view, size * 0.16f);
                }
                else if (joint.MaxForce > 0f || joint.MaxTorque > 0f)
                {
                    DrawGauge(anchor, view, size * 0.14f, stress);
                }
                if (selected)
                {
                    DrawAxis(joint, anchor, size * 0.7f);
                    Handles.Label(anchor + Vector3.up * size * 0.28f, Describe(joint, broken, stress), EditorStyles.whiteBoldLabel);
                }
            }
        }

        private static Color BodyColor(Box3DBodyAuthoring body)
        {
            if (body.World != null && body.World.TryGetState(body.Handle, out B3uBodyState state) &&
                body.Type == Box3DBodyType.Dynamic && !state.IsAwake)
            {
                return SleepingColor;
            }
            return body.Type == Box3DBodyType.Static ? StaticColor
                : body.Type == Box3DBodyType.Kinematic ? KinematicColor : DynamicColor;
        }

        private static void DrawShape(Box3DShapeAuthoring shape, Vector3 scale, Matrix4x4 body, Color color)
        {
            var size = new Box3DShapeAuthoring.Dimensions(shape, scale);
            Matrix4x4 matrix = body * Matrix4x4.TRS(size.Local.position, size.Local.rotation, Vector3.one);
            using (new Handles.DrawingScope(color, matrix))
            {
                switch (shape.Type)
                {
                    case Box3DShapeType.Box:
                        Handles.DrawWireCube(Vector3.zero, size.HalfExtents * 2f);
                        break;
                    case Box3DShapeType.Sphere:
                        DrawCapsule(size.Radius, 0f);
                        break;
                    case Box3DShapeType.Capsule:
                        DrawCapsule(size.Radius, size.HalfHeight);
                        break;
                    case Box3DShapeType.Cylinder:
                        DrawPrism(size.Radius, size.HalfHeight);
                        break;
                    default:
                        if (shape.Mesh != null)
                        {
                            Gizmos.color = color;
                            Gizmos.matrix = matrix;
                            Gizmos.DrawWireMesh(shape.Mesh, Vector3.zero, Quaternion.identity, scale);
                        }
                        break;
                }
            }
        }

        private static void DrawCapsule(float radius, float halfHeight)
        {
            Vector3 top = Vector3.up * halfHeight;
            Handles.DrawWireDisc(top, Vector3.up, radius);
            Handles.DrawWireArc(top, Vector3.right, Vector3.back, 180f, radius);
            Handles.DrawWireArc(top, Vector3.forward, Vector3.right, 180f, radius);
            Handles.DrawWireArc(-top, Vector3.right, Vector3.forward, 180f, radius);
            Handles.DrawWireArc(-top, Vector3.forward, Vector3.left, 180f, radius);
            if (halfHeight > 0f)
            {
                Handles.DrawWireDisc(-top, Vector3.up, radius);
                for (int i = 0; i < 4; i++)
                {
                    Vector3 side = Quaternion.Euler(0f, 90f * i, 0f) * Vector3.right * radius;
                    Handles.DrawLine(side - top, side + top);
                }
            }
        }

        // Same vertices as the hull the bridge builds: 12 sides, the first on +X.
        private static void DrawPrism(float radius, float halfHeight)
        {
            Vector3 up = Vector3.up * halfHeight;
            Vector3 previous = Vector3.right * radius;
            for (int i = 1; i <= 12; i++)
            {
                float angle = i * Mathf.PI / 6f;
                var next = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
                Handles.DrawLine(previous + up, next + up);
                Handles.DrawLine(previous - up, next - up);
                Handles.DrawLine(next - up, next + up);
                previous = next;
            }
        }

        private static void DrawLink(Vector3 from, Vector3 to, bool broken)
        {
            if (broken)
            {
                Handles.DrawDottedLine(from, to, 4f);
            }
            else
            {
                Handles.DrawLine(from, to, 2f);
            }
        }

        // A ring that fills clockwise as the load nears the threshold.
        private static void DrawGauge(Vector3 center, Vector3 view, float radius, float stress)
        {
            Color color = Handles.color;
            Handles.color = new Color(color.r, color.g, color.b, color.a * 0.35f);
            Handles.DrawWireDisc(center, view, radius, 2f);
            Handles.color = color;
            Vector3 up = Camera.current != null ? Camera.current.transform.up : Vector3.up;
            Handles.DrawWireArc(center, view, up, -360f * Mathf.Clamp01(stress), radius, 4f);
        }

        private static void DrawCross(Vector3 center, Vector3 view, float size)
        {
            Quaternion facing = Quaternion.LookRotation(view);
            Vector3 a = facing * new Vector3(size, size), b = facing * new Vector3(size, -size);
            Handles.DrawLine(center - a, center + a, 4f);
            Handles.DrawLine(center - b, center + b, 4f);
        }

        private static void DrawAxis(Box3DJointAuthoring joint, Vector3 anchor, float length)
        {
            if (joint.Type == Box3DJointType.Weld || joint.Type == Box3DJointType.Distance)
            {
                return;
            }
            Quaternion frame = joint.WorldFrame;
            Vector3 axis = frame * (joint.Type == Box3DJointType.Prismatic ? Vector3.right : Vector3.forward);
            Handles.ArrowHandleCap(0, anchor, Quaternion.LookRotation(axis), length, EventType.Repaint);
            if (joint.Type == Box3DJointType.Wheel)
            {
                Vector3 travel = frame * Vector3.right * length * 0.6f;
                Handles.DrawDottedLine(anchor - travel, anchor + travel, 3f);
            }
        }

        private static Color StressColor(float stress)
            => stress < 0.5f
                ? Color.Lerp(JointColor, WarnColor, stress * 2f)
                : Color.Lerp(WarnColor, BreakColor, stress * 2f - 1f);

        private static string Describe(Box3DJointAuthoring joint, bool broken, float stress)
        {
            if (broken)
            {
                return joint.Type + " broken";
            }
            string limits = joint.MaxForce > 0f ? joint.MaxForce.ToString("0.#") + " N" : "";
            if (joint.MaxTorque > 0f)
            {
                limits += (limits.Length > 0 ? " / " : "") + joint.MaxTorque.ToString("0.#") + " N·m";
            }
            if (limits.Length == 0)
            {
                return joint.Type + ", unbreakable";
            }
            return joint.Type + ", breaks at " + limits + (Application.isPlaying ? "\nload " + stress.ToString("P0") : "");
        }
    }
}
