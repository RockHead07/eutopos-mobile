using System;
using System.Numerics;
using NUnit.Framework;

namespace Eutopos.Core.Tests
{
    public class MultiFrameCollectorTests
    {
        static Vector3 FwdYaw(float yawDeg)
        {
            float r = yawDeg * MathF.PI / 180f;
            return new Vector3(MathF.Sin(r), 0f, MathF.Cos(r));
        }

        [Test]
        public void EnforcesSpacingAndBecomesReadyAcrossSeamWrap()
        {
            var c = new MultiFrameCollector<int>();
            c.Begin(10f);
            Assert.That(c.TryAdd(10.0f, 1, FwdYaw(170f)), Is.EqualTo(CollectorState.Collecting));
            // terlalu cepat (< 0.4 dtk) -> diabaikan
            Assert.That(c.CanAcceptAt(10.2f), Is.False);
            Assert.That(c.TryAdd(10.2f, 99, FwdYaw(-170f)), Is.EqualTo(CollectorState.Collecting));
            Assert.That(c.Count, Is.EqualTo(1));

            Assert.That(c.TryAdd(10.4f, 2, FwdYaw(175f)), Is.EqualTo(CollectorState.Collecting));
            Assert.That(c.TryAdd(10.8f, 3, FwdYaw(180f)), Is.EqualTo(CollectorState.Collecting));
            // 170 ke -170 lintas batas +-180 = 20 derajat >= MinViewSpreadDeg -> Ready
            Assert.That(c.TryAdd(11.2f, 4, FwdYaw(-170f)), Is.EqualTo(CollectorState.Ready));
            Assert.That(c.Count, Is.EqualTo(4));
            Assert.That(c.SpreadDeg, Is.EqualTo(20f).Within(1e-3f));
            Assert.That(c.HasDiverseView, Is.True);
        }

        [Test]
        public void FourNarrowFramesKeepCollectingUntilWiderAngleOrTimeout()
        {
            var c = new MultiFrameCollector<int>();
            c.Begin(0f);
            c.TryAdd(0.0f, 1, FwdYaw(0f));
            c.TryAdd(0.5f, 2, FwdYaw(2f));
            c.TryAdd(1.0f, 3, FwdYaw(4f));
            // 4 frame tapi spread baru 6 derajat (< 20) -> tetap Collecting
            Assert.That(c.TryAdd(1.5f, 4, FwdYaw(6f)), Is.EqualTo(CollectorState.Collecting));
            Assert.That(c.Count, Is.EqualTo(4));
            Assert.That(c.HasDiverseView, Is.False);

            // pengguna mulai memutar HP ke 25 derajat -> mengganti frame redundan, langsung Ready
            Assert.That(c.TryAdd(2.0f, 5, FwdYaw(25f)), Is.EqualTo(CollectorState.Ready));
            Assert.That(c.Count, Is.EqualTo(4));
            Assert.That(c.SpreadDeg, Is.EqualTo(25f).Within(1e-3f));
            Assert.That(c.HasDiverseView, Is.True);
        }

        [Test]
        public void TimeoutWithTwoFramesIsReadyAndWithOneFrameGivesUp()
        {
            var ready = new MultiFrameCollector<int>();
            ready.Begin(100f);
            ready.TryAdd(100f, 1, FwdYaw(0f));
            ready.TryAdd(101f, 2, FwdYaw(5f));
            Assert.That(ready.Tick(105.9f), Is.EqualTo(CollectorState.Collecting));
            Assert.That(ready.Tick(106.0f), Is.EqualTo(CollectorState.Ready));
            Assert.That(ready.Count, Is.EqualTo(2));

            var giveUp = new MultiFrameCollector<int>();
            giveUp.Begin(200f);
            giveUp.TryAdd(200f, 1, FwdYaw(0f));
            Assert.That(giveUp.Tick(206.0f), Is.EqualTo(CollectorState.GiveUp));
            Assert.That(giveUp.Count, Is.EqualTo(1));
        }
    }
}
