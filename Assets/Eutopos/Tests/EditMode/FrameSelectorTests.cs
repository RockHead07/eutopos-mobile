using System;
using System.Numerics;
using NUnit.Framework;

namespace Eutopos.Core.Tests
{
    public class FrameSelectorTests
    {
        [Test]
        public void DropsUntrackedAndFastFramesAndPicksSharpestInWindow()
        {
            var s = new FrameSelector { WindowFrames = 4 };
            s.BeginWindow();

            // frame 1: tidak tracking -> dibuang meski tajam
            Assert.That(s.Consider(tracking: false, hasSpeed: false, 0f, 0f, 500.0), Is.False);
            // frame 2: terlalu cepat putar (> 30 deg/s) -> dibuang
            Assert.That(s.Consider(tracking: true, hasSpeed: true, 0.2f, 45f, 400.0), Is.False);
            // frame 3: layak, skor 12.5 -> jadi terbaik
            Assert.That(s.Consider(tracking: true, hasSpeed: true, 0.3f, 10f, 12.5), Is.True);
            // frame 4: layak, skor 35.0 -> mengalahkan frame 3
            Assert.That(s.Consider(tracking: true, hasSpeed: true, 0.7f, 25f, 35.0), Is.True);

            Assert.That(s.IsWindowComplete, Is.True);
            Assert.That(s.SeenFrames, Is.EqualTo(4));
            Assert.That(s.KeptFrames, Is.EqualTo(2));
            Assert.That(s.HasBest, Is.True);
            Assert.That(s.BestSharpness, Is.EqualTo(35.0).Within(1e-6));
        }

        [Test]
        public void DropsLinearSpeedOverLimit()
        {
            var s = new FrameSelector { WindowFrames = 3 };
            s.BeginWindow();
            Assert.That(s.Consider(true, true, 0.9f, 5f, 100.0), Is.False);
            Assert.That(s.Consider(true, true, 0.85f, 5f, 100.0), Is.False);
            Assert.That(s.Consider(true, true, 0.81f, 5f, 100.0), Is.False);
            Assert.That(s.IsWindowComplete, Is.True);
            Assert.That(s.HasBest, Is.False);
        }

        [Test]
        public void ComputeSpeedsMeasuresLinearAndAngularVelocity()
        {
            var p0 = new PoseSample(1_000_000_000L, Vector3.Zero, Quaternion.Identity, Vector3.UnitZ);
            var q1 = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 45f * MathF.PI / 180f);
            var p1 = new PoseSample(1_500_000_000L, new Vector3(0.5f, 0f, 0f), q1, Vector3.UnitZ);

            Assert.That(FrameSelector.ComputeSpeeds(p0, p1, out float lin, out float ang), Is.True);
            Assert.That(lin, Is.EqualTo(1.0f).Within(1e-3f));
            Assert.That(ang, Is.EqualTo(90f).Within(1e-2f));
        }

        [Test]
        public void PoseRingBufferMatchesNearestTimestampAndReportsOffsetMs()
        {
            var buf = new PoseRingBuffer(4);
            buf.Add(new PoseSample(1_000_000_000L, new Vector3(1, 0, 0), Quaternion.Identity, Vector3.UnitZ));
            buf.Add(new PoseSample(1_033_000_000L, new Vector3(2, 0, 0), Quaternion.Identity, Vector3.UnitZ));
            buf.Add(new PoseSample(1_066_000_000L, new Vector3(3, 0, 0), Quaternion.Identity, Vector3.UnitZ));

            Assert.That(buf.TryMatch(1_035_000_000L, out var best, out float offsetMs), Is.True);
            Assert.That(best.PositionU.X, Is.EqualTo(2f));
            Assert.That(offsetMs, Is.EqualTo(-2f).Within(1e-3f));
        }
    }
}
