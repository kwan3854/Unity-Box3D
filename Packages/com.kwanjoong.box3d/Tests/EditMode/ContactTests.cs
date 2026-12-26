using NUnit.Framework;
using UnityEngine;

namespace Box3D.Tests
{
    public class ContactTests : Fixture
    {
        private const ushort Stone = 51, Wood = 60000;

        [Test]
        public void PagesDeliverEveryEventOnceInOrder()
        {
            using var world = new Box3DWorld(new Box3DWorldDesc { DisableSleep = true });
            Box3DBodyHandle floor = Floor(world, new Box3DShapeDesc { MaterialTag = Stone });
            Box3DBodyHandle box = Cube(world, Vector3.up * 0.5f, new Box3DShapeDesc { MaterialTag = Wood, Friction = 0.5f });
            Must(world.SetVelocity(box, new Vector3(4f, -6f, 0f)));
            Run(world, 40);
            Must(world.DestroyBody(box));
            Run(world, 1);

            ulong small = 0, large = 0, lastStep = 0;
            var page = new B3uContactEvent[3];
            var all = new B3uContactEvent[128];
            int total = world.ReadContacts(ref large, all), read = 0, began = 0, ended = 0, count;
            while ((count = world.ReadContacts(ref small, page)) > 0)
            {
                for (int i = 0; i < count; i++, read++)
                {
                    B3uContactEvent e = page[i];
                    Assert.That(e.Step, Is.EqualTo(all[read].Step).And.GreaterThanOrEqualTo(lastStep));
                    Assert.That(e.Phase, Is.EqualTo(all[read].Phase));
                    lastStep = e.Step;
                    bool floorFirst = e.BodyA == floor;
                    Assert.That(floorFirst ? e.BodyB : e.BodyA, Is.EqualTo(box));
                    Assert.That((floorFirst ? e.MaterialTagA : e.MaterialTagB, floorFirst ? e.MaterialTagB : e.MaterialTagA),
                        Is.EqualTo((Stone, Wood)));
                    Assert.That(floorFirst ? e.Normal.y : -e.Normal.y, Is.GreaterThan(0.99f));
                    if (e.Phase == Box3DContactPhase.Began && began++ == 0)
                    {
                        Assert.That(e.NormalSpeed, Is.EqualTo(6f).Within(0.5f));
                        Assert.That(e.SlipSpeed, Is.EqualTo(4f).Within(0.05f));
                        Assert.That(e.Impulse, Is.GreaterThan(5000f)); // 1000 kg stopped from 6 m/s
                    }
                    ended += e.Phase == Box3DContactPhase.Ended ? 1 : 0;
                }
            }
            Assert.That((read, small), Is.EqualTo((total, large)));
            Assert.That(small, Is.EqualTo(world.GetStats().EventsWritten));
            Assert.That(began, Is.GreaterThan(0).And.EqualTo(ended));
            Assert.That(page[(total - 1) % 3].Phase, Is.EqualTo(Box3DContactPhase.Ended));
        }

        [Test]
        public void SlowReaderResumesAtTheOldestRetainedEvent()
        {
            using var world = new Box3DWorld(new Box3DWorldDesc { DisableSleep = true, EventCapacity = 8 });
            Floor(world);
            Cube(world, Vector3.up * 0.5f);
            Run(world, 30);
            ulong cursor = 0;
            Assert.That(world.ReadContacts(ref cursor).Length, Is.EqualTo(8));
            Assert.That(cursor, Is.EqualTo(world.GetStats().EventsWritten).And.GreaterThan(8));
            Assert.That(world.ReadContacts(ref cursor).IsEmpty, Is.True);
            Run(world, 1);
            Assert.That(world.ReadContacts(ref cursor).Length, Is.EqualTo(1));
        }

        [Test]
        public void OwnPageHoldsAFixedNumberOfEvents()
        {
            using var world = new Box3DWorld(new Box3DWorldDesc { DisableSleep = true });
            Floor(world);
            for (int i = 0; i < 100; i++)
            {
                Cube(world, new Vector3(i % 10 * 2f, 0.5f, i / 10 * 2f));
            }
            Run(world, 6);
            ulong cursor = 0;
            int total = 0, length;
            while ((length = world.ReadContacts(ref cursor).Length) > 0)
            {
                Assert.That(length, Is.LessThanOrEqualTo(Box3DWorld.ContactPageSize));
                total += length;
            }
            Assert.That(total, Is.EqualTo((int)world.GetStats().EventsWritten).And.GreaterThan(Box3DWorld.ContactPageSize));
        }

        [Test]
        public void SensorsReportOverlapWithoutPushing()
        {
            using Box3DWorld world = Weightless();
            Box3DBodyHandle zone = Box(world, Box3DBodyDesc.Static(Vector3.zero), Vector3.one,
                new Box3DShapeDesc { IsSensor = true, MaterialTag = 9 });
            Box3DBodyHandle visitor = Cube(world, Vector3.left * 3f);
            Must(world.SetVelocity(visitor, Vector3.right * 6f));
            Run(world, 90);
            Assert.That(State(world, visitor).Pose.position.x, Is.EqualTo(6f).Within(0.01f));
            ulong cursor = 0;
            var events = world.ReadContacts(ref cursor);
            Assert.That(events.Length, Is.GreaterThan(2));
            Assert.That(events[0].IsSensor && events[0].Phase == Box3DContactPhase.Began, Is.True);
            Assert.That((events[0].BodyA, events[0].BodyB, events[0].MaterialTagA), Is.EqualTo((zone, visitor, (ushort)9)));
            Assert.That(events[events.Length - 1].Phase, Is.EqualTo(Box3DContactPhase.Ended));
        }
    }
}
