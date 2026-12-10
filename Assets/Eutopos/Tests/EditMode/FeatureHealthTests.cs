using System.Numerics;
using Eutopos.Core.Capture;
using NUnit.Framework;

namespace Eutopos.Core.Tests
{
    public sealed class FeatureHealthTests
    {
        [Test]
        public void WindowCountsEmptyAndPopulatedFrames()
        {
            var health = new FeatureHealth();
            health.AddFrame(0.1, new Vector3[0], Vector3.Zero);
            health.AddFrame(0.2, new Vector3[10], Vector3.Zero);
            health.AddFrame(0.3, new Vector3[50], Vector3.Zero);

            var window = health.Flush(1);
            Assert.That((window.Frames, window.PointsMin, window.PointsP50, window.PointsMax),
                Is.EqualTo((3, 0, 10, 50)));
        }

        [Test]
        public void BelowFloorUsesCameraHeightAndCountsIndividualPoints()
        {
            var health = new FeatureHealth();
            var camera = new Vector3(0, 1.4f, 0);
            health.AddFrame(0.1, new[] { new Vector3(0, -1f, 0), new Vector3(0, 0.5f, 0) }, camera);
            health.AddFrame(0.2, new[] { new Vector3(0, 0.5f, 0) }, camera);

            Assert.That(health.Flush(1).BelowFloorRatio, Is.EqualTo(1d / 3).Within(1e-8));
        }

        [Test]
        public void NearUsesThreeDimensionalDistanceFromCamera()
        {
            var health = new FeatureHealth();
            var camera = new Vector3(1, 2, 3);
            health.AddFrame(0.1, new[]
            {
                camera + new Vector3(4, 0, 0),
                camera + new Vector3(3, 3, 0),
                camera,
            }, camera);

            Assert.That(health.Flush(1).NearRatio, Is.EqualTo(2d / 3).Within(1e-8));
        }

        [Test]
        public void EmptyWindowIsZeroAndFlushClearsSamples()
        {
            var health = new FeatureHealth();
            Assert.That(health.Flush(1), Is.EqualTo(default(FeatureWindow)));
            health.AddFrame(1.5, new[] { Vector3.Zero }, Vector3.Zero);
            Assert.That(health.Flush(2).Frames, Is.EqualTo(1));
            Assert.That(health.Flush(3), Is.EqualTo(default(FeatureWindow)));
        }

        [Test]
        public void FlushUsesOnlyTheLastSecond()
        {
            var health = new FeatureHealth();
            health.AddFrame(0.9, new Vector3[50], Vector3.Zero);
            health.AddFrame(1.0, new Vector3[10], Vector3.Zero);
            health.AddFrame(1.9, new Vector3[20], Vector3.Zero);

            var window = health.Flush(2);
            Assert.That((window.Frames, window.PointsMin, window.PointsP50, window.PointsMax),
                Is.EqualTo((2, 10, 10, 20)));
        }

        [Test]
        public void HintRequiresConsecutiveLowWindowsAndHonorsCooldown()
        {
            var health = new FeatureHealth();
            var low = new FeatureWindow(1, 2, 2, 2, 0, 0);

            Assert.That(health.ShouldShowHint(default, 10, 0), Is.False);
            Assert.That(health.ShouldShowHint(low, 10, 1), Is.False);
            Assert.That(health.ShouldShowHint(default, 10, 2), Is.False);
            Assert.That(health.ShouldShowHint(low, 10, 3), Is.False);
            Assert.That(health.ShouldShowHint(low, 10, 4), Is.True);
            Assert.That(health.ShouldShowHint(low, 10, 13.9), Is.False);
            Assert.That(health.ShouldShowHint(low, 10, 14), Is.True);
            Assert.That(health.ShouldShowHint(low, 0, 30), Is.False);
            Assert.That(health.ShouldShowHint(low, 10, 31), Is.False);
        }

        [Test]
        public void ResetWindowClearsSamplesAndStreakButKeepsHintCooldown()
        {
            var health = new FeatureHealth();
            var low = new FeatureWindow(1, 3, 3, 3, 0, 0);
            Assert.That(health.ShouldShowHint(low, 10, 1), Is.False);
            Assert.That(health.ShouldShowHint(low, 10, 2), Is.True);
            health.AddFrame(2, new[] { Vector3.Zero }, Vector3.Zero);
            health.ResetWindow();

            Assert.That(health.Flush(3).Frames, Is.Zero);
            Assert.That(health.ShouldShowHint(low, 10, 3), Is.False);
            Assert.That(health.ShouldShowHint(low, 10, 4), Is.False);
            health.ResetWindow();
            Assert.That(health.ShouldShowHint(low, 10, 12), Is.False);
            Assert.That(health.ShouldShowHint(low, 10, 13), Is.True);
        }

        [Test]
        public void IsLowRequiresAnEnabledThresholdAndANonemptyWindow()
        {
            var health = new FeatureHealth();
            health.AddFrame(0.5, new Vector3[10], Vector3.Zero);
            var window = health.Flush(1);

            Assert.That(FeatureHealth.IsLow(window, 0), Is.False);
            Assert.That(FeatureHealth.IsLow(window, -1), Is.False);
            Assert.That(FeatureHealth.IsLow(window, 10), Is.False);
            Assert.That(FeatureHealth.IsLow(window, 11), Is.True);
            Assert.That(FeatureHealth.IsLow(health.Flush(2), 11), Is.False);
        }
    }
}
