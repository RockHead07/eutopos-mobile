using System;
using System.Numerics;
using Eutopos.Core.Capture;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Eutopos.Core.Tests
{
    public sealed class MovementCoachTests
    {
        const string Turn = "Take a step sideways. Turning in place loses tracking.";
        const string Still = "Move to capture more points.";
        static Quaternion Yaw(float deg) => Quaternion.CreateFromAxisAngle(Vector3.UnitY, deg * (float)Math.PI / 180);

        static void Sample(MovementCoach coach, double t, float x = 0, float angle = 0,
            int segment = 0, bool tracking = true) =>
            coach.Observe(Vector3.UnitX * x, Yaw(angle), t, tracking, segment);

        [Test]
        public void SlowPivotAfterFiveSecondsIsA()
        {
            var g = new MovementCoach();
            for (int i = 0; i < 50; i++) Sample(g, i / 10d, i * 0.002f, i * 0.3f);
            Assert.That(g.Message, Is.Null);
            Sample(g, 5, 0.1f, 15);
            Assert.That(g.Message, Is.EqualTo(Turn));
            Assert.That(g.RotationDeg, Is.EqualTo(15).Within(0.001));
            Assert.That(g.DistanceM, Is.EqualTo(0.1f).Within(0.001));
        }

        [TestCase(0.5f)]
        [TestCase(0.30f)]
        public void WalkingDoesNotWarn(float distance)
        {
            var g = new MovementCoach();
            Sample(g, 0);
            Sample(g, 5, distance, 15);
            Assert.That(g.Message, Is.Null);
            Sample(g, 10, distance);
            Assert.That(g.Message, Is.EqualTo(Turn));
        }

        [Test]
        public void StillPromptClearsFromItsOwnOrigin()
        {
            var g = new MovementCoach();
            Sample(g, 1, -0.2f);
            Sample(g, 6);
            Assert.That(g.Message, Is.EqualTo(Still));
            Sample(g, 7, 0.29f);
            Assert.That(g.Message, Is.EqualTo(Still));
            Sample(g, 8, 0.30f);
            Assert.That(g.Message, Is.Null);
        }

        [Test]
        public void TenDegreesIsStillAndBacktrackingAddsRotation()
        {
            var g = new MovementCoach();
            Sample(g, 0);
            Sample(g, 5, 0, 10);
            Assert.That(g.Message, Is.EqualTo(Still));
            g.Reset();
            Sample(g, 6);
            Sample(g, 8, 0, 8);
            Sample(g, 11);
            Assert.That(g.Message, Is.EqualTo(Turn));
            Assert.That(g.RotationDeg, Is.EqualTo(16).Within(0.001));
        }

        [Test]
        public void SegmentTrackingLossAndExplicitResetRestartWindow()
        {
            var g = new MovementCoach();
            Sample(g, 0);
            Sample(g, 5);
            Assert.That(g.Message, Is.EqualTo(Still));
            Sample(g, 6, segment: 1);
            Assert.That(g.Message, Is.Null);
            Sample(g, 10, segment: 1);
            Assert.That(g.Message, Is.Null);
            Sample(g, 11, segment: 1);
            Assert.That(g.Message, Is.EqualTo(Still));
            Sample(g, 12, segment: 1, tracking: false);
            Assert.That(g.Message, Is.Null);
            Sample(g, 16, segment: 1);
            Sample(g, 17, segment: 1);
            Assert.That(g.Message, Is.Null);
            g.Reset();
            Sample(g, 22, segment: 1);
            Assert.That(g.Message, Is.Null);
        }

        [Test]
        public void DismissalStartsWhenPromptActuallyBecomesVisible()
        {
            var g = new MovementCoach();
            Sample(g, 0);
            Sample(g, 5);
            Sample(g, 8, 0.25f);
            g.MarkShown(Vector3.UnitX * 0.25f);
            Sample(g, 9, 0.31f);
            Assert.That(g.Message, Is.EqualTo(Still));
            Sample(g, 10, 0.55f);
            Assert.That(g.Message, Is.Null);
        }

        [Test]
        public void TurningReplacesStillAdviceUntilUserStepsAway()
        {
            var g = new MovementCoach();
            Sample(g, 0);
            Sample(g, 5);
            Assert.That(g.Message, Is.EqualTo(Still));
            Sample(g, 6, 0.01f, 15);
            Assert.That(g.Message, Is.EqualTo(Turn));
            Sample(g, 11, 0.01f, 15);
            Assert.That(g.Message, Is.EqualTo(Turn));
            Sample(g, 12, 0.32f, 15);
            Assert.That(g.Message, Is.Null);
        }

        [Test]
        public void SlidingWindowDropsOldTravelAndRotation()
        {
            var g = new MovementCoach();
            Sample(g, 0);
            Sample(g, 1, 1, 30);
            Sample(g, 5, 1, 30);
            Assert.That(g.Message, Is.Null);
            Sample(g, 6.1, 1, 30);
            Assert.That(g.Message, Is.EqualTo(Still));
            Assert.That(g.RotationDeg, Is.EqualTo(0).Within(0.001));
        }

        [Test]
        public void BenchOverrideAndDiagnostics()
        {
            Assert.That(BenchConfig.Parse("{\"movement_window_s\":0}").MovementWindowS, Is.EqualTo(5));
            var cfg = BenchConfig.Parse("{\"movement_window_s\":2.5}");
            Assert.That(cfg.MovementWindowS, Is.EqualTo(2.5));
            var g = new MovementCoach(cfg.MovementWindowS);
            Sample(g, 0);
            Sample(g, 2.5, 0.1f, 15);
            var line = JObject.Parse(g.DiagnosticLine(2.5, g.Condition, true, 12));
            Assert.That((string)line["event"], Is.EqualTo("movement_prompt"));
            Assert.That((double)line["t_s"], Is.EqualTo(2.5));
            Assert.That((string)line["condition"], Is.EqualTo("A"));
            Assert.That((bool)line["visible"], Is.True);
            Assert.That((double)line["distance_m"], Is.EqualTo(0.1).Within(0.001));
            Assert.That((double)line["rotation_deg"], Is.EqualTo(15).Within(0.001));
            Assert.That((int)line["points_p50"], Is.EqualTo(12));
            var off = JObject.Parse(g.DiagnosticLine(3, "A", false, null));
            Assert.That((bool)off["visible"], Is.False);
            Assert.That(off["points_p50"].Type, Is.EqualTo(JTokenType.Null));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void MovementNoLongerOverridesMapHints(bool auto)
        {
            var guard = new CaptureDriftGuard();
            guard.Observe(new FeatureWindow(3, 0, 0, 0, 0, 0));
            var movement = new MovementCoach();
            Sample(movement, 0);
            Sample(movement, 5);
            Assert.That(movement.Condition, Is.EqualTo("B"));
            string Message(bool stable, bool resume) => CaptureHudPolicy.MapHint(
                stable, resume, new LinkGuard(), true, guard, auto, new ManualGuidance(), 5, 8);
            Assert.That(Message(true, false), Does.Contain("Few details"));
            Assert.That(Message(false, false), Is.Null);
            Assert.That(Message(true, true), Is.Null);
        }
    }
}
