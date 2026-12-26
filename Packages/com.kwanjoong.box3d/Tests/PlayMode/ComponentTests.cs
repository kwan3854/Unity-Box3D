using System;
using System.Collections;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;
using Object = UnityEngine.Object;

namespace Box3D.Tests
{
    /// <summary>The optional component workflow, driven by the real player loop at a fixed frame rate.</summary>
    public class ComponentTests
    {
        private GameObject _root;
        private Box3DWorldRunner _runner;
        private long _bytesBefore;

        [SetUp]
        public void CreateRunner()
        {
            _bytesBefore = Native.b3u_engine_bytes();
            Time.captureDeltaTime = Time.fixedDeltaTime;
            _root = new GameObject("Root");
            _root.SetActive(false);
            _runner = _root.AddComponent<Box3DWorldRunner>();
        }

        [UnityTearDown]
        public IEnumerator DestroyRunner()
        {
            Time.captureDeltaTime = 0f;
            if (_root != null)
            {
                Object.Destroy(_root);
            }
            yield return null;
            Assert.That(Native.b3u_engine_bytes(), Is.LessThanOrEqualTo(_bytesBefore), "this test leaked a world");
        }

        [UnityTest]
        public IEnumerator BodiesFallLandAndMoveTheirTransforms()
        {
            Body("Floor", Vector3.down * 0.5f, Box3DBodyType.Static).transform.localScale = new Vector3(20f, 1f, 20f);
            Box3DBodyAuthoring box = Body("Box", new Vector3(8f, 3f, 0f));
            int steps = 0;
            _runner.Stepped += runner => steps += runner.World.LastStep.IsOk ? 1 : 0;
            _root.SetActive(true);
            yield return Steps(120);
            Assert.That(steps, Is.InRange(119, 121));
            Assert.That(box.transform.position.y, Is.EqualTo(0.5f).Within(0.02f), "lands on the scaled floor");
            Assert.That(_runner.World.TryGetState(box.Handle, out B3uBodyState state) && !state.IsAwake, Is.True);
        }

        [UnityTest]
        public IEnumerator JointsWorkWhicheverSideEnablesFirst([Values] bool jointFirst)
        {
            Box3DBodyAuthoring early = Body("Early", Vector3.zero), late = Body("Late", Vector3.right);
            Box3DJointAuthoring joint = Join(jointFirst ? early : late, jointFirst ? late : early);
            _root.SetActive(true);
            Assert.That(_runner.World.IsAlive(joint.Handle), Is.True);
            Assert.That(_runner.World.GetStats().Bodies, Is.EqualTo(2));
            Assert.That(_runner.Transforms.Count, Is.EqualTo(2));
            yield return Steps(30);
            Assert.That(Vector3.Distance(early.transform.position, late.transform.position), Is.EqualTo(1f).Within(0.01f));
            Assert.That(early.transform.position.y, Is.LessThan(-1f), "the pair falls together");
        }

        [UnityTest]
        public IEnumerator OverloadedJointShowsStressThenBreaks()
        {
            Box3DBodyAuthoring sign = Body("Sign", Vector3.up * 2f); // 1000 kg on a weld to the world
            Box3DJointAuthoring joint = Join(sign, null);
            joint.MaxForce = 20000f;
            _root.SetActive(true);
            yield return Steps(60);
            Assert.That(joint.Stress, Is.EqualTo(0.49f).Within(0.02f));
            Assert.That(joint.IsBroken, Is.False);
            Assert.That(sign.transform.position.y, Is.EqualTo(2f).Within(0.02f));

            void Pull(Box3DWorldRunner runner) => runner.World.AddForce(sign.Handle, Vector3.down * 30000f);
            _runner.Stepped += Pull;
            yield return Steps(10);
            Assert.That(joint.IsBroken, Is.True);
            Assert.That(joint.Stress, Is.Zero);
            Assert.That(_runner.World.ReadBrokenJoints()[0], Is.EqualTo(joint.Handle));

            joint.enabled = false;
            _runner.Stepped -= Pull;
            joint.enabled = true;
            Assert.That(joint.IsBroken, Is.False, "re-enabling mends it");
            Assert.That(_runner.World.GetStats().Bodies, Is.EqualTo(2), "one sign and one world anchor");
        }

        [UnityTest]
        public IEnumerator EveryJointTypeHoldsUpInAScene([Values] Box3DJointType type)
        {
            Box3DBodyAuthoring wall = Body("Wall", Vector3.zero, Box3DBodyType.Static), part = Body("Part", Vector3.right * 2f);
            wall.transform.rotation = Quaternion.Euler(0f, 30f, 0f);
            Box3DJointAuthoring joint = Join(part, wall);
            joint.Type = type;
            joint.Axis = Vector3.up;
            joint.Anchor = Vector3.left;
            _root.SetActive(true);
            yield return Steps(5);
            Assert.That(_runner.World.IsAlive(joint.Handle), Is.True);
            Assert.That(_runner.World.GetStats().SanitizedBodies, Is.Zero);
        }

        [UnityTest]
        public IEnumerator InterpolationMovesTheTransformEveryFrame()
        {
            Time.captureDeltaTime = Time.fixedDeltaTime / 4f;
            Box3DBodyAuthoring puck = Body("Puck", Vector3.zero);
            _root.SetActive(true);
            _runner.World.SetGravity(Vector3.zero);
            _runner.World.SetVelocity(puck.Handle, Vector3.right * 10f);
            yield return Steps(20);
            float last = puck.transform.position.x;
            for (int i = 0; i < 16; i++)
            {
                yield return null;
                float moved = puck.transform.position.x - last;
                last += moved;
                Assert.That(moved, Is.EqualTo(10f * Time.captureDeltaTime).Within(2e-3f), "frame " + i);
            }
        }

        [UnityTest]
        public IEnumerator DisablingABodyRemovesIt()
        {
            Box3DBodyAuthoring box = Body("Box", Vector3.up);
            _root.SetActive(true);
            Box3DBodyHandle first = box.Handle;
            box.gameObject.SetActive(false);
            Assert.That(_runner.World.IsAlive(first) || box.Handle.IsValid, Is.False);
            Assert.That(_runner.Transforms.Count, Is.Zero);
            box.gameObject.SetActive(true);
            Assert.That(_runner.World.IsAlive(box.Handle) && box.Handle != first, Is.True);
            Object.Destroy(box.gameObject);
            yield return null;
            Assert.That(_runner.World.GetStats().Bodies, Is.Zero);
        }

        [UnityTest]
        public IEnumerator BodiesOutliveTheirRunnerQuietly()
        {
            Box3DBodyAuthoring box = Body("Box", Vector3.up);
            Box3DJointAuthoring joint = Join(box, null);
            _root.SetActive(true);
            Box3DWorld world = _runner.World;
            yield return Steps(3);
            Object.Destroy(_runner);
            yield return null;
            Assert.That(world.IsDisposed, Is.True);
            Assert.That(joint.Stress, Is.Zero);
            Object.Destroy(box.gameObject);
            yield return null; // Any exception or error log fails the test.
        }

        [Test]
        public void ShapesFollowTheTransformScale()
        {
            Mesh wedge = new Mesh
            {
                vertices = new[] { new Vector3(-1f, 0f, -1f), new Vector3(0f, 0f, 1f), new Vector3(1f, 0f, -1f), Vector3.up },
                triangles = new[] { 0, 1, 2 }
            };
            Box3DShapeType[] types = (Box3DShapeType[])Enum.GetValues(typeof(Box3DShapeType));
            float[] tops = { 1.5f, 1f, 3f, 3f, 3f, 0f }; // box, sphere, capsule, hull, cylinder, mesh
            for (int i = 0; i < types.Length; i++)
            {
                Box3DBodyAuthoring body = Body(types[i].ToString(), Vector3.right * 10f * i, Box3DBodyType.Static);
                body.transform.localScale = types[i] == Box3DShapeType.Sphere ? new Vector3(1f, 2f, 1f)
                    : new Vector3(-2f, 3f, 2f); // mirrored on X
                body.Shapes = new[] { new Box3DShapeAuthoring { Type = types[i], Mesh = wedge } };
                body.gameObject.layer = 5;
            }
            _root.SetActive(true);
            for (int i = 0; i < types.Length; i++)
            {
                Assert.That(_runner.World.Raycast(new Vector3(10f * i, 9f, 0f), Vector3.down, 20f, out B3uHit hit, 1UL << 5),
                    Is.True, types[i].ToString());
                Assert.That(hit.Point.y, Is.EqualTo(tops[i]).Within(0.02f), types[i].ToString());
            }
            Object.Destroy(wedge);
        }

        [Test]
        public void SetupMistakesAreReported()
        {
            var orphan = new GameObject("Orphan");
            LogAssert.Expect(LogType.Error, new Regex("'Orphan' has no runner"));
            orphan.AddComponent<Box3DBodyAuthoring>();
            Object.Destroy(orphan);

            var hollow = Body("Hollow", Vector3.zero);
            hollow.Shapes = new[]
            {
                new Box3DShapeAuthoring { Type = Box3DShapeType.TriangleMesh }, new Box3DShapeAuthoring()
            };
            LogAssert.Expect(LogType.Error, new Regex("'Hollow', shape 0: InvalidGeometry"));
            _root.SetActive(true);
            Assert.That(hollow.Handle.IsValid, Is.False);
            Assert.That(_runner.World.GetStats().Bodies, Is.Zero);
            Assert.That(_runner.Transforms.Count, Is.Zero);
        }

        [Test]
        public void FailedWorldJointReleasesAnchorAndDisposedRunnerNeverSignals()
        {
            var joint = Join(Body("Fixed", Vector3.zero, Box3DBodyType.Static), null);
            LogAssert.Expect(LogType.Error, new Regex("joint on 'Fixed'.*WrongBodyType"));
            _root.SetActive(true);
            Assert.That(joint.Handle.IsValid, Is.False);
            Assert.That(_runner.World.GetStats().Bodies, Is.EqualTo(1));
            _runner.World.Dispose();
            _runner.Stepped += _ => Assert.Fail("rejected step");
            _runner.SendMessage("FixedUpdate");
        }

        [UnityTest]
        public IEnumerator ImportedSandboxPreservesAuthoredChildrenAndLighting()
        {
            // Samples~ is optional. Resolve its controller only when the sample has been imported.
            Type type = Type.GetType("Box3D.Samples.Box3DSandboxDemo, Box3D.Samples.PhysicsSandbox");
            if (type == null)
            {
                Assert.Ignore("Import Physics Sandbox to exercise its scene lifecycle.");
            }
            var authored = new GameObject("Authored");
            authored.transform.SetParent(_root.transform);
            var light = authored.AddComponent<Light>();
            light.intensity = 3f;
            var mode = RenderSettings.ambientMode;
            var sky = RenderSettings.ambientSkyColor;
            var demo = (Behaviour)_root.AddComponent(type);
            type.GetField("_sun", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .SetValue(demo, light);
            _root.SetActive(true);
            yield return Steps(2);
            Assert.That(demo.enabled, Is.True);
            Assert.That(type.GetProperty("TwinsMatch").GetValue(demo), Is.True);
            demo.enabled = false;
            yield return null;
            Assert.That(authored != null && _root.transform.childCount == 1, Is.True);
            Assert.That(light.intensity, Is.EqualTo(3f).Within(.001f));
            Assert.That(RenderSettings.ambientMode, Is.EqualTo(mode));
            Assert.That(RenderSettings.ambientSkyColor, Is.EqualTo(sky));
        }

        [UnityTest]
        public IEnumerator RunnerTicksAllocateNothing()
        {
            Body("Floor", Vector3.down * 0.5f, Box3DBodyType.Static).transform.localScale = new Vector3(40f, 1f, 40f);
            for (int i = 0; i < 25; i++)
            {
                Body("Box " + i, new Vector3(i % 5 * 1.2f, 0.6f + i / 5 * 1.1f, 0f));
            }
            _root.SetActive(true);
            yield return Steps(20);
            var fixedUpdate = (Action)Delegate.CreateDelegate(typeof(Action), _runner, "FixedUpdate");
            var update = (Action)Delegate.CreateDelegate(typeof(Action), _runner, "Update");
            Assert.That(() =>
            {
                for (int i = 0; i < 100; i++)
                {
                    fixedUpdate();
                    update();
                }
            }, Is.Not.AllocatingGCMemory());
        }

        private Box3DBodyAuthoring Body(string name, Vector3 position, Box3DBodyType type = Box3DBodyType.Dynamic)
        {
            var child = new GameObject(name);
            child.transform.SetParent(_root.transform);
            child.transform.position = position;
            var body = child.AddComponent<Box3DBodyAuthoring>();
            body.Type = type;
            return body;
        }

        private static Box3DJointAuthoring Join(Box3DBodyAuthoring body, Box3DBodyAuthoring other)
        {
            var joint = body.gameObject.AddComponent<Box3DJointAuthoring>();
            joint.ConnectedBody = other;
            return joint;
        }

        private static IEnumerator Steps(int count)
        {
            for (int i = 0; i < count; i++)
            {
                yield return new WaitForFixedUpdate();
            }
            yield return null;
        }
    }
}
