using System;
using System.Numerics;
using Eutopos.Core.Capture;
using NUnit.Framework;

namespace Eutopos.Core.Tests
{
    public sealed class CaptureDriftTests
    {
        static FeatureWindow Sample(int median) => new FeatureWindow(3, 0, median, 30, 0, 0);

        [Test]
        public void MeasuredZeroWaitsThenHolds()
        {
            var guard = new CaptureDriftGuard();
            guard.Observe(Sample(0));
            Assert.That(guard.Low, Is.True);
            Assert.That(guard.HoldAuto, Is.False);
            guard.Observe(Sample(0));
            Assert.That(guard.Low, Is.True);
            Assert.That(guard.HoldAuto, Is.True);
        }

        [Test]
        public void PositiveRecoveryNeedsTwo()
        {
            var guard = new CaptureDriftGuard();
            guard.Observe(Sample(0));
            guard.Observe(Sample(0));
            guard.Observe(Sample(1));
            Assert.That(guard.Low, Is.False);
            Assert.That(guard.HoldAuto, Is.True);
            guard.Observe(Sample(0));
            guard.Observe(Sample(1));
            Assert.That(guard.HoldAuto, Is.True);
            guard.Observe(Sample(1));
            Assert.That(guard.HoldAuto, Is.False);
            Assert.That(guard.Unavailable, Is.False);
        }

        [Test]
        public void MissingIsUnknown()
        {
            var guard = new CaptureDriftGuard();
            guard.Observe(default);
            guard.Observe(default);
            Assert.That((guard.Low, guard.HoldAuto, guard.Unavailable), Is.EqualTo((false, false, false)));

            guard.Observe(Sample(0));
            guard.Observe(default);
            Assert.That(guard.Low, Is.False);
            guard.Observe(Sample(0));
            Assert.That(guard.HoldAuto, Is.False);
            guard.Observe(Sample(0));
            guard.Observe(Sample(1));
            guard.Observe(default);
            guard.Observe(Sample(1));
            Assert.That(guard.HoldAuto, Is.True);

            guard.Observe(default);
            Assert.That((guard.HoldAuto, guard.Unavailable), Is.EqualTo((true, false)));
            guard.Observe(default);
            Assert.That((guard.HoldAuto, guard.Unavailable), Is.EqualTo((false, true)));
            guard.Observe(default);
            Assert.That(guard.Unavailable, Is.True);
            guard.Observe(Sample(0));
            Assert.That((guard.HoldAuto, guard.Unavailable), Is.EqualTo((false, false)));
        }

        [Test]
        public void ResetClearsState()
        {
            var guard = new CaptureDriftGuard();
            guard.Observe(Sample(0));
            guard.Observe(Sample(0));
            Assert.That(guard.HoldAuto, Is.True);
            guard.Reset();
            Assert.That((guard.Low, guard.HoldAuto, guard.Unavailable), Is.EqualTo((false, false, false)));
            guard.Observe(Sample(0));
            Assert.That(guard.HoldAuto, Is.False);
            guard.Observe(Sample(0));
            guard.Observe(default);
            guard.Observe(default);
            Assert.That(guard.Unavailable, Is.True);
            guard.Reset();
            Assert.That(guard.Unavailable, Is.False);
        }

        [Test]
        public void OnlyAutoMapBlocked()
        {
            var guard = new CaptureDriftGuard();
            guard.Observe(Sample(0));
            guard.Observe(Sample(0));
            Assert.That(guard.BlocksShot(map: true, manual: false), Is.True);
            Assert.That(guard.BlocksShot(map: true, manual: true), Is.False);
            Assert.That(guard.BlocksShot(map: false, manual: false), Is.False);
            Assert.That(guard.BlocksShot(map: false, manual: true), Is.False);

            guard.Observe(Sample(1));
            guard.Observe(Sample(1));
            Assert.That(guard.BlocksShot(map: true, manual: false), Is.False);
            Assert.That(guard.BlocksShot(map: true, manual: true), Is.False);
            Assert.That(guard.BlocksShot(map: false, manual: false), Is.False);
            Assert.That(guard.BlocksShot(map: false, manual: true), Is.False);
        }

        [Test]
        public void DroughtRegression()
        {
            var guard = new CaptureDriftGuard();
            int[] medians = { 13, 0, 0, 0, 0, 7, 25 };
            bool[] expected = { false, false, true, true, true, true, false };
            for (int i = 0; i < medians.Length; i++)
            {
                guard.Observe(Sample(medians[i]));
                Assert.That(guard.HoldAuto, Is.EqualTo(expected[i]), $"window {i}");
            }
        }

        static FrameRecord Frame(float metres, float yaw, int segment = 1) => new FrameRecord
        {
            Position = new Vector3(metres, 0, 0),
            Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, (float)(yaw * Math.PI / 180)),
            Segment = segment,
        };

        [Test]
        public void PivotRequiresTwoShortTurns()
        {
            var a = Frame(0, 0);
            var b = Frame(0.01f, 14);
            var c = Frame(0.02f, 28);
            Assert.That(CaptureDriftGuard.RepeatedPivot(new[] { a, b, c }, 1), Is.True);
            Assert.That(CaptureDriftGuard.RepeatedPivot(new[] { a, b }, 1), Is.False);
            Assert.That(CaptureDriftGuard.RepeatedPivot(new[] { Frame(0.05f, 0), Frame(0, 14), c }, 1), Is.False);
            Assert.That(CaptureDriftGuard.RepeatedPivot(new[] { a, b, Frame(0.07f, 28) }, 1), Is.False);
            Assert.That(CaptureDriftGuard.RepeatedPivot(new[] { a, Frame(0.01f, 9), c }, 1), Is.False);
            Assert.That(CaptureDriftGuard.RepeatedPivot(new[] { a, b, Frame(0.02f, 23) }, 1), Is.False);
            Assert.That(CaptureDriftGuard.RepeatedPivot(new[] { a, Frame(0, 10), a }, 1), Is.True);
        }

        [Test]
        public void PivotUsesNormalizedOrientationAndRejectsZeroQuaternion()
        {
            var frames = new[] { Frame(0, 0), Frame(0.01f, 14), Frame(0.02f, 28) };
            frames[1].Rotation *= -2f;
            Assert.That(CaptureDriftGuard.RepeatedPivot(frames, 1), Is.True);
            frames[1].Rotation = -Quaternion.Identity;
            Assert.That(CaptureDriftGuard.RepeatedPivot(frames, 1), Is.False);
            frames[1].Rotation = default;
            Assert.That(CaptureDriftGuard.RepeatedPivot(frames, 1), Is.False);
        }

        [Test]
        public void PivotUsesOnlyLastThreeFramesOfCurrentSegment()
        {
            var a = Frame(0, 0);
            var b = Frame(0.01f, 14);
            var c = Frame(0.02f, 28);
            var previous = Frame(0, 0, 0);
            Assert.That(CaptureDriftGuard.RepeatedPivot(new[] { previous, a, b, c }, 1), Is.True);
            Assert.That(CaptureDriftGuard.RepeatedPivot(new[] { previous, b, c }, 1), Is.False);
            Assert.That(CaptureDriftGuard.RepeatedPivot(new[] { a, b, c }, 2), Is.False);
            Assert.That(CaptureDriftGuard.RepeatedPivot(new[] { a, b, c, c }, 1), Is.False);
        }
    }
}
