#nullable enable
using System;
using UnityEngine;

namespace Box3D
{
    public sealed partial class Box3DWorld
    {
        /// <summary>
        /// Fills in both body-local frames from one world-space frame, using where the bodies are now. Set the break
        /// thresholds on the result, then pass it to a Create method.
        /// </summary>
        /// <param name="worldRotation">X is the slide axis and Z the hinge, spin or twist axis. Defaults to identity.</param>
        public Box3DResult<Box3DJointDesc> DescribeJoint(Box3DBodyHandle bodyA, Box3DBodyHandle bodyB,
            Vector3 worldAnchor, Quaternion worldRotation = default)
        {
            if (!TryGetState(bodyA, out B3uBodyState a))
            {
                return Explain(bodyA, AnyType);
            }
            if (!TryGetState(bodyB, out B3uBodyState b))
            {
                return Explain(bodyB, AnyType);
            }
            if (Quaternion.Dot(worldRotation, worldRotation) == 0f)
            {
                worldRotation = Quaternion.identity;
            }
            return new Box3DJointDesc
            {
                BodyA = bodyA,
                BodyB = bodyB,
                FrameA = ToLocal(a.Pose, worldAnchor, worldRotation),
                FrameB = ToLocal(b.Pose, worldAnchor, worldRotation)
            };
        }

        /// <summary>Glues two bodies together. With a threshold it becomes a breakable seam.</summary>
        public Box3DResult<Box3DJointHandle> CreateWeldJoint(in Box3DJointDesc desc)
            => CreateJoint(Box3DJointType.Weld, desc);

        /// <summary>Holds the two frame origins a fixed distance apart.</summary>
        public Box3DResult<Box3DJointHandle> CreateDistanceJoint(in Box3DJointDesc desc, float length)
            => CreateJoint(Box3DJointType.Distance, desc, length);

        /// <summary>A hinge about the frame's Z.</summary>
        public Box3DResult<Box3DJointHandle> CreateRevoluteJoint(in Box3DJointDesc desc)
            => CreateJoint(Box3DJointType.Revolute, desc);

        /// <summary>Replaces the hinge stops, spring and motor settings. Wakes both bodies.</summary>
        public Box3DResult SetRevoluteSettings(Box3DJointHandle joint, in B3uRevoluteSettings settings)
            => JointMutation(joint, Owns(joint.Value) && Native.b3u_joint_set_revolute(joint.Value, settings) != 0);

        /// <summary>
        /// Makes an existing distance joint free between these lengths. Zero minimum gives a rope (5 mm solver
        /// minimum). Equal limits give a rod. Both lengths are in metres.
        /// </summary>
        public Box3DResult SetDistanceRange(Box3DJointHandle joint, float minLength, float maxLength)
            => JointMutation(joint, Owns(joint.Value) &&
                Native.b3u_joint_set_distance_range(joint.Value, minLength, maxLength) != 0);

        private Box3DResult JointMutation(Box3DJointHandle joint, bool ok)
        {
            GC.KeepAlive(this);
            if (ok)
            {
                return Box3DResult.Ok;
            }
            if (joint.IsValid && !Owns(joint.Value))
            {
                return WorldError(Box3DError.ForeignHandle);
            }
            return WorldError(IsAlive(joint) ? Box3DError.InvalidArgument : Box3DError.StaleHandle);
        }

        /// <summary>
        /// Suppresses physical contacts and sensor events between two bodies.
        /// Each distinct ignored pair uses one joint slot until restored or either body is destroyed.
        /// </summary>
        public Box3DResult SetPairIgnore(Box3DBodyHandle bodyA, Box3DBodyHandle bodyB, bool ignore)
        {
            bool ok = Native.b3u_world_set_pair_ignore(_id, bodyA.Value, bodyB.Value, ignore ? 1 : 0) != 0;
            GC.KeepAlive(this);
            return ok ? Box3DResult.Ok : ExplainJoint(bodyA, bodyB, needsDynamic: false);
        }

        /// <summary>A slider along the frame's X, without rotation.</summary>
        public Box3DResult<Box3DJointHandle> CreatePrismaticJoint(in Box3DJointDesc desc)
            => CreateJoint(Box3DJointType.Prismatic, desc);

        /// <summary>A ball and socket.</summary>
        public Box3DResult<Box3DJointHandle> CreateSphericalJoint(in Box3DJointDesc desc)
            => CreateJoint(Box3DJointType.Spherical, desc);

        /// <summary>
        /// A ball and socket with limited twist about the frame's Z, in radians, clamped to ±0.99π. The limit pauses
        /// for steps in which the bodies swing through 180°, where twist is undefined.
        /// </summary>
        public Box3DResult<Box3DJointHandle> CreateSphericalJoint(in Box3DJointDesc desc, float twistMin, float twistMax)
            => CreateJoint(Box3DJointType.Spherical, desc, 0f, true, twistMin, twistMax);

        /// <summary>A wheel. Body B spins about the frame's Z and its suspension travels along the frame's X.</summary>
        public Box3DResult<Box3DJointHandle> CreateWheelJoint(in Box3DJointDesc desc)
            => CreateJoint(Box3DJointType.Wheel, desc);

        /// <summary>Removes a joint. It does not appear in <see cref="ReadBrokenJoints"/>.</summary>
        public Box3DResult DestroyJoint(Box3DJointHandle joint)
        {
            if (Owns(joint.Value) && Native.b3u_joint_destroy(joint.Value) != 0)
            {
                return Box3DResult.Ok;
            }
            return WorldError(joint.IsValid && !Owns(joint.Value) ? Box3DError.ForeignHandle : Box3DError.StaleHandle);
        }

        /// <summary>False once the joint broke, was destroyed, or lost a body.</summary>
        public bool IsAlive(Box3DJointHandle joint)
        {
            bool alive = Owns(joint.Value) && Native.b3u_joint_is_alive(joint.Value) != 0;
            GC.KeepAlive(this);
            return alive;
        }

        /// <summary>Reads what the joint carried in the last step, for stress cues before it breaks.</summary>
        public bool TryGetJointLoad(Box3DJointHandle joint, out B3uJointLoad load)
        {
            load = default;
            bool alive = Owns(joint.Value) && Native.b3u_joint_get_load(joint.Value, out load) != 0;
            GC.KeepAlive(this);
            return alive;
        }

        private Box3DResult<Box3DJointHandle> CreateJoint(Box3DJointType type, in Box3DJointDesc desc,
            float length = 0f, bool limitTwist = false, float twistMin = 0f, float twistMax = 0f)
        {
            ulong handle = Native.b3u_joint_create(_id, new Native.JointDesc
            {
                BodyA = desc.BodyA.Value,
                BodyB = desc.BodyB.Value,
                FrameA = desc.FrameA,
                FrameB = desc.FrameB,
                MaxForce = desc.MaxForce,
                MaxTorque = desc.MaxTorque,
                Length = length,
                TwistMin = twistMin,
                TwistMax = twistMax,
                Type = type,
                LimitTwist = limitTwist ? 1 : 0,
                CollideConnected = desc.CollideConnected ? 1 : 0
            });
            if (handle != 0)
            {
                return new Box3DJointHandle(handle);
            }

            return ExplainJoint(desc.BodyA, desc.BodyB);
        }

        private Box3DError ExplainJoint(Box3DBodyHandle a, Box3DBodyHandle b, bool needsDynamic = true)
        {
            Box3DError error = Explain(a, AnyType, Box3DError.None);
            if (error == Box3DError.None)
            {
                error = Explain(b, AnyType, Box3DError.None);
            }
            if (error != Box3DError.None)
            {
                return error;
            }
            if (needsDynamic && _types[a.Slot] != Box3DBodyType.Dynamic && _types[b.Slot] != Box3DBodyType.Dynamic)
            {
                return Box3DError.WrongBodyType;
            }
            return a != b && GetStats().Joints >= JointCapacity
                ? Box3DError.CapacityExceeded
                : Box3DError.InvalidArgument;
        }

        private static Pose ToLocal(in Pose body, Vector3 anchor, Quaternion rotation)
        {
            Quaternion inverse = Quaternion.Inverse(body.rotation);
            return new Pose(inverse * (anchor - body.position), inverse * rotation);
        }
    }
}
