using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;

namespace Eutopos.Core.Capture
{
    public enum TrackingIndicatorLevel { Ok, Warning, Error }
    public enum StorageAlertLevel { None, Warning, Critical }
    public enum ShutterVisualMode { Manual, AutoActive, AutoPaused, Locked }
    public enum MapHintSource { None, AutoHeld, LinkGuard, Swing, Drift, HoldSteady }

    public readonly struct MapHintResult
    {
        public readonly string Message;
        public readonly MapHintSource Source;
        public bool IsWarning => Source != MapHintSource.None && Source != MapHintSource.Swing;

        public MapHintResult(string message, MapHintSource source)
        {
            Message = message;
            Source = source;
        }
    }

    /// <summary>
    /// Pure C# (zero UnityEngine dependency) HUD rules for Eutopos Capture camera screen:
    /// Auto progress ring, tracking indicator level, storage thresholds, Volume shutter guardrails, and English HUD/dialog copy.
    /// </summary>
    public static class CaptureHudPolicy
    {
        public const long StorageWarningBytes = 5L << 30;
        public const long StorageCriticalBytes = CapturePolicy.MinFreeBytes;
        public const int SoftMinMapPhotos = 10;

        static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        /// <summary>
        /// Radial progress [0..1] for Auto trigger based on max(distance / 0.4 m, angle / 10 deg).
        /// </summary>
        public static float AutoProgress(bool hasPrevious, Vector3 position, Quaternion rotation,
            Vector3 previousPosition, Quaternion previousRotation)
        {
            if (!hasPrevious) return 1f;

            float distRatio = Vector3.Distance(position, previousPosition) / CapturePolicy.MinMoveM;

            float rotLenSq = rotation.LengthSquared();
            float prevLenSq = previousRotation.LengthSquared();
            float turnRatio = 0f;
            if (rotLenSq > 1e-8f && prevLenSq > 1e-8f)
            {
                var q1 = Quaternion.Normalize(rotation);
                var q2 = Quaternion.Normalize(previousRotation);
                float dot = Math.Abs(Quaternion.Dot(q1, q2));
                if (dot > 1f) dot = 1f;
                float angleDeg = (float)(2.0 * Math.Acos(dot) * (180.0 / Math.PI));
                turnRatio = angleDeg / CapturePolicy.MinTurnDeg;
            }

            float ratio = Math.Max(distRatio, turnRatio);
            if (ratio <= 0f) return 0f;
            return ratio >= 1f ? 1f : ratio;
        }

        public static TrackingIndicatorLevel TrackingLevel(bool tracking, bool isStable, bool needsResume, float speed)
        {
            if (!tracking) return TrackingIndicatorLevel.Error;
            if (needsResume || !isStable || speed > CapturePolicy.MaxSpeedMps)
                return TrackingIndicatorLevel.Warning;
            return TrackingIndicatorLevel.Ok;
        }

        public static string ResumeBannerMessage(bool stable, bool recordingMap, bool hasEarlierMapPhotos)
        {
            if (!stable) return "Capture paused · waiting for stable tracking...";
            if (recordingMap && hasEarlierMapPhotos)
                return "Tracking recovered · aim at a detail from an earlier photo, then resume.";
            return "Tracking recovered · ready to resume";
        }

        public static StorageAlertLevel StorageAlert(long freeBytes)
        {
            if (freeBytes < StorageCriticalBytes) return StorageAlertLevel.Critical;
            if (freeBytes < StorageWarningBytes) return StorageAlertLevel.Warning;
            return StorageAlertLevel.None;
        }

        public static string StorageAlertText(long freeBytes)
        {
            var level = StorageAlert(freeBytes);
            if (level == StorageAlertLevel.None) return null;
            double gib = Math.Max(0, freeBytes) / (double)(1L << 30);
            string formatted = gib.ToString("0.0", Invariant);
            return level == StorageAlertLevel.Critical
                ? $"Critical storage ({formatted} GiB left)"
                : $"Low storage ({formatted} GiB left)";
        }

        public static bool HoldShutter(bool isTest, bool autoMode, bool autoPaused, bool holdAuto) =>
            !isTest && autoMode && !autoPaused && holdAuto;

        public static string MapHint(bool stable, bool needsResume, LinkGuard linkGuard, bool linkGuardEnabled,
            CaptureDriftGuard guard, bool auto, ManualGuidance manual, double now, double featureHintUntil) =>
            EvaluateMapHint(stable, needsResume, linkGuard, linkGuardEnabled, null, false, 0.0, guard, auto, manual, now, featureHintUntil).Message;

        public static MapHintResult EvaluateMapHint(bool stable, bool needsResume, LinkGuard linkGuard, bool linkGuardEnabled,
            SwingGuide swingGuide, bool swingGuideEnabled, double cameraHeadingDeg,
            CaptureDriftGuard guard, bool auto, ManualGuidance manual, double now, double featureHintUntil,
            bool swingInRange = true)
        {
            if (!stable || needsResume) return default;
            if (guard.HoldAuto && auto)
                return new MapHintResult("Auto held. Aim at a sign or doorway to resume.", MapHintSource.AutoHeld);
            if (linkGuardEnabled)
            {
                string linkMessage = linkGuard?.Message(now);
                if (linkMessage != null) return new MapHintResult(linkMessage, MapHintSource.LinkGuard);
            }
            if (swingGuideEnabled && swingGuide != null && swingGuide.Active && swingInRange)
            {
                string swingMsg = SwingMessage(swingGuide, cameraHeadingDeg, auto);
                if (swingMsg != null) return new MapHintResult(swingMsg, MapHintSource.Swing);
            }
            string drift = DriftMessage(guard, auto);
            if (drift != null) return new MapHintResult(drift, MapHintSource.Drift);
            string steady = manual.Hint(!auto, now, featureHintUntil);
            return steady != null ? new MapHintResult(steady, MapHintSource.HoldSteady) : default;
        }

        public static string SwingMessage(SwingGuide swing, double cameraHeadingDeg, bool autoMode)
        {
            if (swing == null || !swing.Active) return null;
            if (WalkCoverage.AngleDiff(swing.TargetHeadingDeg, cameraHeadingDeg) <= DirectionArrow.HideAngleDeg)
                return autoMode ? "Good. Hold steady." : "Good. Take a photo here.";
            if (swing.NeedForward)
            {
                return autoMode
                    ? "Face forward along your route. Keep stepping as you turn."
                    : "Face forward along your route. Keep stepping and tap as you turn.";
            }
            return autoMode
                ? "Now face back along your route. Keep stepping as you turn."
                : "Now face back along your route. Keep stepping and tap as you turn.";
        }

        public static string DriftMessage(CaptureDriftGuard guard, bool autoMode, bool pivot = false)
        {
            if (guard.HoldAuto && autoMode) return "Auto held. Aim at a sign or doorway to resume.";
            if (guard.HoldAuto || guard.Low) return "Few details. Aim at a sign or doorway.";
            if (guard.Unavailable) return "Feature data unavailable. Check your view.";
            return null;
        }

        public static ShutterVisualMode ShutterMode(bool isTestStage, bool autoMode, bool autoPaused, bool canCapture)
        {
            if (!canCapture) return ShutterVisualMode.Locked;
            if (isTestStage || !autoMode) return ShutterVisualMode.Manual;
            return autoPaused ? ShutterVisualMode.AutoPaused : ShutterVisualMode.AutoActive;
        }

        /// <summary>
        /// Hardware Volume keys only trigger capture in Manual mode or Test Photos stage,
        /// and stay locked when NeedsResume, tracking unstable, taking, paused, or a modal dialog is open.
        /// </summary>
        public static bool CanUseVolumeShutter(bool isCameraScreen, bool isTestStage, bool autoMode,
            bool canCapture, bool needsResume, bool taking, bool paused, bool dialogOpen) =>
            isCameraScreen && (isTestStage || !autoMode) && canCapture && !needsResume && !taking && !paused && !dialogOpen;

        /// <summary>
        /// Auto-capture only fires in Map Capture stage when Auto is active (not paused) and no modal is open.
        /// </summary>
        public static bool CanAutoTrigger(bool isRecordStage, bool autoMode, bool autoPaused,
            bool canCapture, bool taking, bool paused, bool dialogOpen) =>
            isRecordStage && autoMode && !autoPaused && canCapture && !taking && !paused && !dialogOpen;

        public static bool NeedsExitConfirmation(int mapCount, int testCount) => mapCount > 0 || testCount > 0;

        public static string ExitDialogMessage(int mapCount, int testCount)
        {
            int total = Math.Max(0, mapCount) + Math.Max(0, testCount);
            string noun = total == 1 ? "photo is" : "photos are";
            return $"Exit to Home? {total} {noun} saved as a draft and can be resumed later.";
        }

        public static string FinishRecordDialogMessage(int mapCount, float distanceM, out bool hasSoftWarning,
            int gapsOver12M = 0, double longestGapM = 0)
        {
            hasSoftWarning = mapCount < SoftMinMapPhotos;
            string dist = Math.Max(0f, distanceM).ToString("0.0", Invariant);
            string noun = mapCount == 1 ? "photo" : "photos";
            string baseMsg = hasSoftWarning
                ? $"Only {mapCount} map {noun} captured ({dist} m). Maps with fewer than {SoftMinMapPhotos} photos may fail reconstruction. Continue to test photos anyway?"
                : $"Continue to test photo capture? {mapCount} map {noun} ({dist} m) recorded.";
            if (gapsOver12M <= 0) return baseMsg;
            string longest = Math.Max(0.0, longestGapM).ToString("0.0", Invariant);
            string lead = gapsOver12M == 1 ? "1 stretch lacks" : $"{gapsOver12M} stretches lack";
            return $"{baseMsg} {lead} photos facing both ways along the route (longest {longest} m). Visitors may not be recognized there.";
        }

        public static string FinishTestDialogMessage(int mapCount, int testCount)
        {
            string mapNoun = mapCount == 1 ? "photo" : "photos";
            string testNoun = testCount == 1 ? "photo" : "photos";
            return $"Finish session and start upload? {mapCount} map {mapNoun} and {testCount} test {testNoun} are ready to package.";
        }

        public static string FinishTestDialogMessage(int mapCount, int testCount, bool testGuideActive, int places,
            out string title, out string confirmLabel, out bool warningAccent)
        {
            string baseMsg = FinishTestDialogMessage(mapCount, testCount);
            if (testGuideActive && places < TestGuide.TargetPlaces)
            {
                title = "Test photos may be too easy";
                confirmLabel = "Upload Anyway";
                warningAccent = true;
                return $"{baseMsg} Only {places} of {TestGuide.TargetPlaces} places were photographed in both walking directions, so the test result may be too optimistic.";
            }
            title = "Start Upload?";
            confirmLabel = "Start Upload";
            warningAccent = false;
            return baseMsg;
        }

        public static string SegmentNotice(bool previousKept, int hiddenPhotos, bool reopened, bool positionCorrected = false)
        {
            if (reopened && hiddenPhotos > 0)
                return "Draft reopened. Earlier frames are hidden because a new AR session uses a new coordinate frame.";
            if (positionCorrected && previousKept && !reopened)
                return "Position corrected. Gray frames are earlier photos at approximate positions.";
            if (previousKept)
                return "New segment. Gray frames are earlier photos at approximate positions.";
            if (hiddenPhotos > 0)
                return $"New segment. {hiddenPhotos} earlier photos are saved. Their frames are hidden because " +
                    "their position could not be confirmed.";
            return null;
        }

        public static string TelemetryLine(bool isTestStage, int count, float distanceM, int? testPlaces = null)
        {
            if (isTestStage)
            {
                if (testPlaces.HasValue)
                {
                    string testNoun = count == 1 ? "test photo" : "test photos";
                    return $"{count} {testNoun} · {testPlaces.Value} / {TestGuide.TargetPlaces} places";
                }
                return $"{count} / {CapturePolicy.MinTestPhotos} test photos";
            }
            string dist = Math.Max(0f, distanceM).ToString("0.0", Invariant);
            string noun = count == 1 ? "photo" : "photos";
            return $"{count} {noun} · {dist} m";
        }

        public static string DurationText(TimeSpan elapsed)
        {
            if (elapsed < TimeSpan.Zero) elapsed = TimeSpan.Zero;
            int totalHours = (int)elapsed.TotalHours;
            return $"{totalHours:00}:{elapsed.Minutes:00}:{elapsed.Seconds:00}";
        }
    }

    public sealed class SegmentNoticeState
    {
        bool noticeUpdatePending;
        bool positionCorrectedPending;
        bool reopenNoticePending;
        string pendingNotice;

        public void Reset(bool reopened, int existingPhotos)
        {
            noticeUpdatePending = false;
            positionCorrectedPending = false;
            pendingNotice = reopened ? CaptureHudPolicy.SegmentNotice(false, existingPhotos, true) : null;
            reopenNoticePending = pendingNotice != null;
        }

        public bool NeedsNoticeUpdate(bool tracking, bool segmentChanged, bool epochChanged)
        {
            noticeUpdatePending |= segmentChanged || epochChanged;
            positionCorrectedPending |= epochChanged;
            if (!tracking || !noticeUpdatePending) return false;
            noticeUpdatePending = false;
            return !reopenNoticePending;
        }

        public void UpdateNotice(
            IReadOnlyList<FrameRecord> mapPhotos,
            IReadOnlyList<FrameRecord> testPhotos,
            OverlaySegments overlay,
            int baseSegment)
        {
            int hiddenPhotos = 0;
            bool previousKept = false;
            Count(mapPhotos, overlay, baseSegment, ref previousKept, ref hiddenPhotos);
            Count(testPhotos, overlay, baseSegment, ref previousKept, ref hiddenPhotos);
            pendingNotice = CaptureHudPolicy.SegmentNotice(previousKept, hiddenPhotos, false, positionCorrectedPending);
        }

        public string ConsumeOnResume()
        {
            string message = pendingNotice;
            pendingNotice = null;
            positionCorrectedPending = false;
            reopenNoticePending = false;
            return message;
        }

        static void Count(
            IReadOnlyList<FrameRecord> photos,
            OverlaySegments overlay,
            int baseSegment,
            ref bool previousKept,
            ref int hiddenPhotos)
        {
            for (int i = 0; i < photos.Count; i++)
            {
                int segment = photos[i].Segment;
                if (segment < baseSegment) continue;
                if (!overlay.Shows(segment)) hiddenPhotos++;
                else if (segment != overlay.Current) previousKept = true;
            }
        }
    }
}
