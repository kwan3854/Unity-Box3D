using NUnit.Framework;

namespace Box3D.Tests
{
    public class ResultTests
    {
        [Test]
        public void ForgottenResultsAreFailures()
        {
            Assert.That(default(Box3DResult).IsError, Is.True);
            Assert.That(default(Box3DResult).Error, Is.EqualTo(Box3DError.Uninitialized));
            Assert.That(default(Box3DResult<int>).IsOk, Is.False);
            Assert.That(Box3DResult.Fail(Box3DError.None).IsError, Is.True);
            Assert.That(Box3DResult<int>.Fail(Box3DError.None).IsError, Is.True);
        }

        [Test]
        public void ValuesAndErrorsConvertAndCompare()
        {
            Box3DResult<int> ok = 5, failed = Box3DError.StaleHandle;
            Assert.That(ok.IsOk && ok.Value == 5 && ok.TryGetValue(out int value) && value == 5, Is.True);
            Assert.That(ok.ToResult(), Is.EqualTo(Box3DResult.Ok));
            Assert.That(failed.TryGetValue(out _), Is.False);
            Assert.That(failed.Value, Is.Zero);
            Assert.That(failed.ValueOr(9), Is.EqualTo(9));
            Assert.That(failed.ToResult() == Box3DError.StaleHandle, Is.True);
            Assert.That(ok == 5 && ok != 6 && ok != failed && failed == Box3DError.StaleHandle, Is.True);
            Assert.That(ok.ToString(), Is.EqualTo("Ok(5)"));
            Assert.That(failed.ToString(), Is.EqualTo("Error(StaleHandle)"));
        }

        [Test]
        public void HandlesCompareByValue()
        {
            var a = new Box3DBodyHandle(0x1020003);
            Assert.That(a.IsValid && a.Slot == 3 && a == new Box3DBodyHandle(0x1020003), Is.True);
            Assert.That(a.GetHashCode(), Is.EqualTo(new Box3DBodyHandle(0x1020003).GetHashCode()));
            Assert.That(a != default, Is.True);
            Assert.That(default(Box3DBodyHandle).IsValid || default(Box3DJointHandle).IsValid, Is.False);
            Assert.That(new Box3DJointHandle(4), Is.EqualTo(new Box3DJointHandle(4)));
        }

        [Test]
        public void UnsetDescriptorFieldsReadAsDocumentedDefaults()
        {
            Box3DWorldDesc world = default;
            Assert.That(world.Gravity.y, Is.EqualTo(-9.81f));
            Assert.That((world.WorkerCount, world.BodyCapacity, world.JointCapacity), Is.EqualTo((1, 1024, 256)));
            Assert.That(new Box3DWorldDesc { Gravity = UnityEngine.Vector3.zero }.Gravity.y, Is.Zero);
            Assert.That(default(Box3DBodyDesc).Type, Is.EqualTo(Box3DBodyType.Dynamic));

            var shape = new Box3DShapeDesc { Friction = 0f };
            Assert.That((shape.Friction, shape.Density), Is.EqualTo((0f, 1000f)));
            Assert.That((shape.LayerBits, shape.MaskBits), Is.EqualTo((1UL, ulong.MaxValue)));
        }
    }
}
