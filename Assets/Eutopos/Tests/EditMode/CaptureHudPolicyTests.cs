using System;
using System.Numerics;
using Eutopos.Core.Capture;
using NUnit.Framework;

namespace Eutopos.Core.Tests
{
    public sealed class CaptureHudPolicyTests
    {
        [Test]
        public void AutoProgressReturnsOneWhenNoPreviousPhoto()
        {
            Assert.That(
                CaptureHudPolicy.AutoProgress(false, Vector3.Zero, Quaternion.Identity, Vector3.Zero, Quaternion.Identity),
                Is.EqualTo(1f));
        }

        [TestCase(0f, 0f, 0f)]
        [TestCase(0.2f, 0f, 0.5f)]
        [TestCase(0.4f, 0f, 1f)]
        [TestCase(0.8f, 0f, 1f)]
        [TestCase(0f, 5f, 0.5f)]
        [TestCase(0f, 10f, 1f)]
        [TestCase(0.1f, 8f, 0.8f)]
        public void AutoProgressUsesMaxOfDistanceAndTurnRatios(float moveM, float turnDeg, float expected)
        {
            var rot = Quaternion.CreateFromAxisAngle(Vector3.UnitY, turnDeg * (float)Math.PI / 180f);
            float actual = CaptureHudPolicy.AutoProgress(true, Vector3.UnitX * moveM, rot, Vector3.Zero, Quaternion.Identity);
            Assert.That(actual, Is.EqualTo(expected).Within(0.01f));
        }

        [Test]
        public void AutoProgressTreatsNegatedQuaternionAsZeroRotation()
        {
            float actual = CaptureHudPolicy.AutoProgress(
                true, Vector3.Zero, new Quaternion(0, 0, 0, -1), Vector3.Zero, Quaternion.Identity);
            Assert.That(actual, Is.EqualTo(0f).Within(0.001f));
        }

        [TestCase(false, false, false, 0f, TrackingIndicatorLevel.Error)]
        [TestCase(false, true, true, 0f, TrackingIndicatorLevel.Error)]
        [TestCase(true, false, false, 0f, TrackingIndicatorLevel.Warning)]
        [TestCase(true, true, true, 0f, TrackingIndicatorLevel.Warning)]
        [TestCase(true, true, false, 0.75f, TrackingIndicatorLevel.Warning)]
        [TestCase(true, true, false, 0.7f, TrackingIndicatorLevel.Ok)]
        public void TrackingLevelReflectsTrackingStabilityResumeAndSpeed(
            bool tracking, bool stable, bool needsResume, float speed, TrackingIndicatorLevel expected)
        {
            Assert.That(CaptureHudPolicy.TrackingLevel(tracking, stable, needsResume, speed), Is.EqualTo(expected));
        }

        [TestCase(false, false, true, false)]
        [TestCase(false, false, false, false)]
        [TestCase(false, true, false, false)]
        [TestCase(false, true, true, false)]
        [TestCase(true, false, false, false)]
        [TestCase(true, false, true, false)]
        [TestCase(true, true, false, false)]
        [TestCase(true, true, true, true)]
        public void ResumeBannerOnlySuggestsBridgeForStableMapCaptureWithEarlierPhotos(
            bool stable, bool recordingMap, bool hasEarlierMapPhotos, bool expectsBridge)
        {
            string message = CaptureHudPolicy.ResumeBannerMessage(stable, recordingMap, hasEarlierMapPhotos);
            if (expectsBridge)
                Assert.That(message, Does.Contain("earlier photo"));
            else
                Assert.That(message, Is.EqualTo(stable
                    ? "Tracking recovered · ready to resume"
                    : "Capture paused · waiting for stable tracking..."));
        }

        [Test]
        public void StorageAlertTriggersOnlyBelowFiveAndOneGiB()
        {
            long oneGiB = 1L << 30;
            Assert.That(CaptureHudPolicy.StorageAlert(5L * oneGiB), Is.EqualTo(StorageAlertLevel.None));
            Assert.That(CaptureHudPolicy.StorageAlertText(5L * oneGiB), Is.Null);

            Assert.That(CaptureHudPolicy.StorageAlert(5L * oneGiB - 1), Is.EqualTo(StorageAlertLevel.Warning));
            Assert.That(CaptureHudPolicy.StorageAlertText((long)(3.8 * oneGiB)), Does.Contain("3.8 GiB"));

            Assert.That(CaptureHudPolicy.StorageAlert(oneGiB - 1), Is.EqualTo(StorageAlertLevel.Critical));
            Assert.That(CaptureHudPolicy.StorageAlertText((long)(0.8 * oneGiB)), Does.Contain("Critical"));
        }

        [TestCase(false, false, false, true, ShutterVisualMode.Manual)]
        [TestCase(false, true, false, true, ShutterVisualMode.AutoActive)]
        [TestCase(false, true, true, true, ShutterVisualMode.AutoPaused)]
        [TestCase(true, true, false, true, ShutterVisualMode.Manual)]
        [TestCase(false, true, false, false, ShutterVisualMode.Locked)]
        [TestCase(true, false, false, false, ShutterVisualMode.Locked)]
        public void ShutterModeAdaptsToStageAutoPauseAndLock(
            bool testStage, bool autoMode, bool autoPaused, bool canCapture, ShutterVisualMode expected)
        {
            Assert.That(CaptureHudPolicy.ShutterMode(testStage, autoMode, autoPaused, canCapture), Is.EqualTo(expected));
        }

        [Test]
        public void VolumeShutterOnlyActiveInManualAndTestAndLockedOnResumeOrDialog()
        {
            Assert.That(CaptureHudPolicy.CanUseVolumeShutter(
                isCameraScreen: true, isTestStage: false, autoMode: false, canCapture: true,
                needsResume: false, taking: false, paused: false, dialogOpen: false), Is.True);

            Assert.That(CaptureHudPolicy.CanUseVolumeShutter(
                isCameraScreen: true, isTestStage: true, autoMode: true, canCapture: true,
                needsResume: false, taking: false, paused: false, dialogOpen: false), Is.True);

            Assert.That(CaptureHudPolicy.CanUseVolumeShutter(
                isCameraScreen: true, isTestStage: false, autoMode: true, canCapture: true,
                needsResume: false, taking: false, paused: false, dialogOpen: false), Is.False);

            Assert.That(CaptureHudPolicy.CanUseVolumeShutter(
                isCameraScreen: true, isTestStage: false, autoMode: false, canCapture: true,
                needsResume: true, taking: false, paused: false, dialogOpen: false), Is.False);

            Assert.That(CaptureHudPolicy.CanUseVolumeShutter(
                isCameraScreen: true, isTestStage: true, autoMode: false, canCapture: true,
                needsResume: false, taking: false, paused: false, dialogOpen: true), Is.False);

            Assert.That(CaptureHudPolicy.CanUseVolumeShutter(
                isCameraScreen: false, isTestStage: false, autoMode: false, canCapture: true,
                needsResume: false, taking: false, paused: false, dialogOpen: false), Is.False);
        }

        [Test]
        public void AutoTriggerRespectsPauseAndDialog()
        {
            Assert.That(CaptureHudPolicy.CanAutoTrigger(true, true, false, true, false, false, false), Is.True);
            Assert.That(CaptureHudPolicy.CanAutoTrigger(true, true, true, true, false, false, false), Is.False);
            Assert.That(CaptureHudPolicy.CanAutoTrigger(true, true, false, true, false, false, true), Is.False);
            Assert.That(CaptureHudPolicy.CanAutoTrigger(false, true, false, true, false, false, false), Is.False);
        }

        [Test]
        public void ExitDialogPreservesDraftAndSkipsWhenEmpty()
        {
            Assert.That(CaptureHudPolicy.NeedsExitConfirmation(0, 0), Is.False);
            Assert.That(CaptureHudPolicy.NeedsExitConfirmation(1, 0), Is.True);
            Assert.That(CaptureHudPolicy.NeedsExitConfirmation(0, 2), Is.True);
            string msg = CaptureHudPolicy.ExitDialogMessage(12, 0);
            Assert.That(msg, Does.Contain("12 photos"));
            Assert.That(msg, Does.Contain("draft"));
            Assert.That(msg.ToLowerInvariant(), Does.Not.Contain("discard"));
        }

        [Test]
        public void FinishRecordDialogAddsSoftWarningBelowTenPhotos()
        {
            string warnMsg = CaptureHudPolicy.FinishRecordDialogMessage(4, 3.2f, out bool warn);
            Assert.That(warn, Is.True);
            Assert.That(warnMsg, Does.Contain("4"));
            Assert.That(warnMsg, Does.Contain("fail reconstruction"));

            string okMsg = CaptureHudPolicy.FinishRecordDialogMessage(10, 12.5f, out bool okWarn);
            Assert.That(okWarn, Is.False);
            Assert.That(okMsg, Does.Contain("10 map photos"));
            Assert.That(okMsg, Does.Contain("12.5 m"));
        }

        [Test]
        public void SegmentNoticeMatchesEachCase()
        {
            Assert.That(CaptureHudPolicy.SegmentNotice(true, 0, false),
                Is.EqualTo("New segment. Gray frames are earlier photos at approximate positions."));
            Assert.That(CaptureHudPolicy.SegmentNotice(true, 0, false, true),
                Is.EqualTo("Position corrected. Gray frames are earlier photos at approximate positions."));
            Assert.That(CaptureHudPolicy.SegmentNotice(false, 3, false), Is.EqualTo(
                "New segment. 3 earlier photos are saved. Their frames are hidden because their position could not be confirmed."));
            Assert.That(CaptureHudPolicy.SegmentNotice(false, 3, true), Is.EqualTo(
                "Draft reopened. Earlier frames are hidden because a new AR session uses a new coordinate frame."));
            Assert.That(CaptureHudPolicy.SegmentNotice(false, 0, false), Is.Null);
            Assert.That(CaptureHudPolicy.SegmentNotice(false, 0, true), Is.Null);
        }

        [Test]
        public void SegmentNoticePositionCorrectedRespectsReopenedAndEmptyHistory()
        {
            Assert.That(CaptureHudPolicy.SegmentNotice(true, 3, true, true), Is.EqualTo(
                "Draft reopened. Earlier frames are hidden because a new AR session uses a new coordinate frame."));
            Assert.That(CaptureHudPolicy.SegmentNotice(false, 0, false, true), Is.Null);
        }

        [Test]
        public void SegmentNoticeStateKeepsPositionCorrectedAcrossTrackingFlickerBeforeResume()
        {
            var overlay = new OverlaySegments();
            overlay.Start(0, 0);
            var mapPhotos = new[] { new FrameRecord { Segment = 0 } };
            var testPhotos = Array.Empty<FrameRecord>();
            var state = new SegmentNoticeState();
            state.Reset(reopened: false, existingPhotos: 0);

            // Lompatan posisi (epoch 0 -> 1, segmen 0 -> 1)
            bool epochChanged = overlay.Observe(1, 1);
            Assert.That(state.NeedsNoticeUpdate(tracking: true, segmentChanged: true, epochChanged: epochChanged), Is.True);
            state.UpdateNotice(mapPhotos, testPhotos, overlay, baseSegment: 0);

            // Frame stabil berikutnya tidak mengulang hitung
            Assert.That(state.NeedsNoticeUpdate(tracking: true, segmentChanged: false, epochChanged: false), Is.False);

            // Tracking berkedip sebelum pengguna menekan Resume (epoch tetap 1, segmen 1 -> 2)
            bool flickerEpoch = overlay.Observe(2, 1);
            Assert.That(state.NeedsNoticeUpdate(tracking: false, segmentChanged: true, epochChanged: flickerEpoch), Is.False);
            Assert.That(state.NeedsNoticeUpdate(tracking: true, segmentChanged: false, epochChanged: false), Is.True);
            state.UpdateNotice(mapPhotos, testPhotos, overlay, baseSegment: 0);

            Assert.That(state.ConsumeOnResume(), Is.EqualTo(
                "Position corrected. Gray frames are earlier photos at approximate positions."));

            // Setelah Resume, putus tracking dekat tanpa perubahan epoch memakai pesan segmen baru biasa
            bool nextEpoch = overlay.Observe(3, 1);
            Assert.That(state.NeedsNoticeUpdate(tracking: false, segmentChanged: true, epochChanged: nextEpoch), Is.False);
            Assert.That(state.NeedsNoticeUpdate(tracking: true, segmentChanged: false, epochChanged: false), Is.True);
            state.UpdateNotice(mapPhotos, testPhotos, overlay, baseSegment: 0);

            Assert.That(state.ConsumeOnResume(), Is.EqualTo(
                "New segment. Gray frames are earlier photos at approximate positions."));
        }

        [Test]
        public void SegmentNoticeStatePreservesReopenedNoticeAndIgnoresPreReopenHiddenPhotos()
        {
            var overlay = new OverlaySegments();
            overlay.Start(1, 0);
            var preReopenPhotos = new[] { new FrameRecord { Segment = 0 }, new FrameRecord { Segment = 0 } };
            var testPhotos = Array.Empty<FrameRecord>();
            var state = new SegmentNoticeState();
            state.Reset(reopened: true, existingPhotos: preReopenPhotos.Length);

            // Tracking berkedip atau melompat sebelum Resume ditekan: pesan Draft reopened tetap terjaga
            bool epochChanged = overlay.Observe(2, 1);
            Assert.That(state.NeedsNoticeUpdate(tracking: true, segmentChanged: true, epochChanged: epochChanged), Is.False);
            Assert.That(state.ConsumeOnResume(), Is.EqualTo(
                "Draft reopened. Earlier frames are hidden because a new AR session uses a new coordinate frame."));

            // Setelah Resume, sebelum foto baru diambil di sesi ini, foto pra-reopen tidak dilaporkan sebagai hidden
            bool postResumeEpoch = overlay.Observe(3, 2);
            Assert.That(state.NeedsNoticeUpdate(tracking: true, segmentChanged: true, epochChanged: postResumeEpoch), Is.True);
            state.UpdateNotice(preReopenPhotos, testPhotos, overlay, baseSegment: 1);
            Assert.That(state.ConsumeOnResume(), Is.Null);
        }

        [Test]
        public void TelemetryAndDurationFormatStably()
        {
            Assert.That(CaptureHudPolicy.TelemetryLine(false, 1, 0f), Is.EqualTo("1 photo · 0.0 m"));
            Assert.That(CaptureHudPolicy.TelemetryLine(false, 321, 51.6f), Is.EqualTo("321 photos · 51.6 m"));
            Assert.That(CaptureHudPolicy.TelemetryLine(true, 3, 51.6f), Is.EqualTo("3 / 5 test photos"));
            Assert.That(CaptureHudPolicy.DurationText(new TimeSpan(0, 11, 45)), Is.EqualTo("00:11:45"));
            Assert.That(CaptureHudPolicy.DurationText(new TimeSpan(26, 5, 9)), Is.EqualTo("26:05:09"));
            Assert.That(CaptureHudPolicy.DurationText(TimeSpan.FromSeconds(-5)), Is.EqualTo("00:00:00"));
        }
    }
}
