using NUnit.Framework;
using Box3D.Editor;
using UnityEngine;

namespace Box3D.Tests
{
    public class NativeTests
    {
        [Test]
        public unsafe void DesktopPluginStepsKinematicBody()
        {
            Assert.That(Native.b3u_abi_version(), Is.EqualTo(Native.AbiVersion));
            Assert.That(sizeof(Native.WorldDesc), Is.EqualTo(36));
            Assert.That(sizeof(Native.BodyDesc), Is.EqualTo(36));
            Assert.That(sizeof(B3uBodyState), Is.EqualTo(64));
            Assert.That(sizeof(B3uWorldStats), Is.EqualTo(72));
            Assert.That(sizeof(Native.ShapeDesc), Is.EqualTo(112));
            Assert.That(sizeof(Native.JointDesc), Is.EqualTo(104));
            Assert.That(sizeof(B3uJointLoad), Is.EqualTo(24));
            Assert.That(sizeof(B3uContactEvent), Is.EqualTo(72));
            Assert.That(sizeof(B3uHit), Is.EqualTo(40));

            var world = Native.b3u_world_create(new Native.WorldDesc { WorkerCount = 1 });
            Assert.That(world, Is.Not.Zero);
            try
            {
                var body = Native.b3u_body_create(world, new Native.BodyDesc
                {
                    Type = Box3DBodyType.Kinematic, Pose = Pose.identity
                });
                Assert.That(body, Is.Not.Zero);
                Assert.That(Native.b3u_body_add_shape(body, new Native.ShapeDesc
                {
                    Type = Box3DShapeType.Sphere, Radius = 0.25f,
                    LayerBits = 4, MaskBits = ulong.MaxValue, MaterialTag = 65534
                }), Is.EqualTo(1));
                Assert.That(Native.b3u_body_set_velocity(body, Vector3.forward, Vector3.up), Is.EqualTo(1));
                B3uBodyState state;
                var count = Native.b3u_world_step_and_read_states(world, 0.1f, 4, &state, 1);
                Assert.That(count, Is.EqualTo(1));
                Assert.That(state.Handle.Value, Is.EqualTo(body));
                Assert.That(state.Pose.position.z, Is.EqualTo(0.1f).Within(1e-5f));
                Assert.That(state.Pose.rotation.y, Is.GreaterThan(0));
                Assert.That(state.AngularVelocity.y, Is.EqualTo(1).Within(1e-5f));
                Assert.That(Native.b3u_world_raycast(world, Vector3.back, Vector3.forward * 2,
                    4, out var hit), Is.EqualTo(1));
                Assert.That(hit.Body.Value, Is.EqualTo(body));
                Assert.That(hit.MaterialTag, Is.EqualTo(65534));
                Assert.That(hit.Normal.z, Is.LessThan(-0.99f));
                Assert.That(Native.b3u_world_get_stats(world, out var stats), Is.EqualTo(1));
                Assert.That(stats.Steps, Is.EqualTo(1));
            }
            finally
            {
                Native.b3u_world_destroy(world);
            }
        }

        [Test]
        public void DesktopPluginMatchesBuildTarget()
        {
            var plugin = PluginInfo.Importer;
            Assert.That(plugin, Is.Not.Null);
            Assert.That(plugin.GetCompatibleWithEditor(), Is.True);
            Assert.That(plugin.GetCompatibleWithPlatform(PluginInfo.Target), Is.True);
            Assert.That(plugin.GetCompatibleWithAnyPlatform(), Is.False);
        }
    }
}
