using Eutopos.Core.Capture;
using NUnit.Framework;

namespace Eutopos.Core.Tests
{
    public sealed class CaptureDriftHudTests
    {
        static FeatureWindow Sample(int median) => new FeatureWindow(3, 0, median, 30, 0, 0);

        [Test]
        public void AutoOnlyHold()
        {
            Assert.That(CaptureHudPolicy.HoldShutter(false, true, false, true), Is.True);
            Assert.That(CaptureHudPolicy.HoldShutter(true, true, false, true), Is.False);
            Assert.That(CaptureHudPolicy.HoldShutter(false, false, false, true), Is.False);
            Assert.That(CaptureHudPolicy.HoldShutter(false, true, true, true), Is.False);
            Assert.That(CaptureHudPolicy.HoldShutter(false, true, false, false), Is.False);
        }

        [Test]
        public void GuidancePriority()
        {
            var guard = new CaptureDriftGuard();
            Assert.That(CaptureHudPolicy.DriftMessage(guard, true, false), Is.Null);
            // Putar berulang tidak lagi tampil sebagai pesan tersendiri.
            Assert.That(CaptureHudPolicy.DriftMessage(guard, true, true), Is.Null);

            guard.Observe(Sample(0));
            Assert.That(CaptureHudPolicy.DriftMessage(guard, true, true), Does.Contain("Few details"));
            guard.Observe(Sample(0));
            Assert.That(CaptureHudPolicy.DriftMessage(guard, true, true),
                Does.Contain("Auto held").And.Contain("to resume"));
            Assert.That(CaptureHudPolicy.DriftMessage(guard, false, true),
                Does.Contain("Few details").And.Not.Contain("resume"));

            guard.Observe(default);
            Assert.That(CaptureHudPolicy.DriftMessage(guard, true, false), Does.Contain("Auto held"));
            guard.Observe(default);
            Assert.That(CaptureHudPolicy.DriftMessage(guard, true, true), Does.Contain("unavailable"));
            guard.Observe(Sample(3));
            Assert.That(CaptureHudPolicy.DriftMessage(guard, true, false), Is.Null);
        }

        [Test]
        public void RecoveryCannotOverridePauseOrTracking()
        {
            var gate = new CaptureTrackingGate();
            var guard = new CaptureDriftGuard();
            bool AutoReady(bool userPaused) => CaptureHudPolicy.CanAutoTrigger(true, true, userPaused,
                gate.CanCapture && !guard.BlocksShot(true, false), false, false, false);
            bool ManualVolume() => CaptureHudPolicy.CanUseVolumeShutter(true, false, false,
                gate.CanCapture, gate.NeedsResume, false, false, false);

            gate.Observe(0, true, false);
            gate.Observe(1, true, false);
            Assert.That(AutoReady(false), Is.True);
            guard.Observe(Sample(0));
            guard.Observe(Sample(0));
            Assert.That(AutoReady(false), Is.False);
            Assert.That(ManualVolume(), Is.True);
            Assert.That(CaptureHudPolicy.HoldShutter(false, true, true, guard.HoldAuto), Is.False);
            Assert.That(CaptureHudPolicy.HoldShutter(false, true, false, guard.HoldAuto), Is.True);

            gate.Interrupt();
            Assert.That(ManualVolume(), Is.False);
            gate.Observe(2, true, false);
            guard.Observe(Sample(5));
            gate.Observe(3, true, false);
            guard.Observe(Sample(5));
            Assert.That(guard.HoldAuto, Is.False);
            Assert.That(gate.IsStable, Is.True);
            Assert.That(AutoReady(false), Is.False);
            Assert.That(ManualVolume(), Is.False);
            gate.ConfirmResume();
            Assert.That(AutoReady(true), Is.False);
            Assert.That(AutoReady(false), Is.True);
            Assert.That(ManualVolume(), Is.True);
        }

        [Test]
        public void LateAutoResultBlocked()
        {
            var guard = new CaptureDriftGuard();
            guard.Observe(Sample(0));
            Assert.That(guard.BlocksShot(map: true, manual: false), Is.False);
            guard.Observe(Sample(0));
            Assert.That(guard.BlocksShot(map: true, manual: false), Is.True);
            Assert.That(guard.BlocksShot(map: true, manual: true), Is.False);
            Assert.That(guard.BlocksShot(map: false, manual: true), Is.False);
        }
    }
}
