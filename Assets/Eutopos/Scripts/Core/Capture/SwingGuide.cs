using System;
using System.Collections.Generic;
using System.Numerics;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Eutopos.Core.Capture
{
    public enum ArrowSide { None, Left, Right }

    // Pemilih sisi panah arah tanpa alokasi per frame, dengan histeresis > 150 derajat agar tidak bolak-balik.
    public sealed class DirectionArrow
    {
        public const double HideAngleDeg = 20.0;
        public const double HysteresisAngleDeg = 150.0;

        ArrowSide previousSide = ArrowSide.None;

        public ArrowSide Update(double? targetHeadingDeg, double cameraHeadingDeg)
        {
            if (!targetHeadingDeg.HasValue || !double.IsFinite(targetHeadingDeg.Value) || !double.IsFinite(cameraHeadingDeg))
            {
                previousSide = ArrowSide.None;
                return ArrowSide.None;
            }
            double diff = WalkCoverage.SignedAngleDiff(targetHeadingDeg.Value, cameraHeadingDeg);
            double absDiff = Math.Abs(diff);
            if (absDiff <= HideAngleDeg)
            {
                previousSide = ArrowSide.None;
                return ArrowSide.None;
            }
            if (absDiff > HysteresisAngleDeg && previousSide != ArrowSide.None)
                return previousSide;

            previousSide = diff >= 0.0 ? ArrowSide.Right : ArrowSide.Left;
            return previousSide;
        }

        public void Reset() => previousSide = ArrowSide.None;
    }

    // Meminta pemeta mengayunkan HP menghadap arah jalan dan arah balik di titik yang detailnya sehat.
    public sealed class SwingGuide
    {
        const double AskDistanceM = 8.0;
        const double CancelDistanceM = 2.0;
        const double ReaskDistanceM = 4.0;
        const double TwoWayRadiusM = 2.0;
        const double MaxViewAngleDeg = 30.0;
        const double LookBackM = 1.5;

        int? activeSegment;
        Vector3? lastPos;
        double nextAllowedTotalM;
        double reqX, reqZ, reqHeading;

        public bool Active { get; private set; }
        public double TargetHeadingDeg { get; private set; }
        public bool NeedForward { get; private set; }
        public bool NeedBack { get; private set; }
        public double SinceM { get; private set; }
        public double TotalM { get; private set; }
        public FrameRecord TriggerPhoto { get; private set; }
        public string LastEvent { get; private set; }
        public string LastReason { get; private set; }

        // Kamera di luar radius 2 m menyembunyikan pesan/panah ayunan tanpa membatalkan sebelum foto baru diambil.
        public bool IsCameraInRange(Vector3 cameraPosition) =>
            Active && WalkCoverage.HorizDist(reqX, reqZ, cameraPosition.X, cameraPosition.Z) <= CancelDistanceM;

        public void ObservePhoto(IReadOnlyList<FrameRecord> records, bool detailGood, bool atRisk)
        {
            LastEvent = null;
            LastReason = null;
            if (records == null || records.Count == 0) return;

            var current = records[records.Count - 1];
            if (!WalkCoverage.IsValidPose(current)) return;

            int seg = current.Segment;
            if (activeSegment.HasValue && activeSegment.Value != seg)
            {
                if (Active)
                {
                    LastEvent = "cancel";
                    LastReason = "segment";
                }
                Active = false;
                TriggerPhoto = null;
                NeedForward = false;
                NeedBack = false;
                SinceM = 0.0;
                TotalM = 0.0;
                nextAllowedTotalM = 0.0;
                activeSegment = seg;
                lastPos = current.Position;
                return;
            }

            if (!activeSegment.HasValue)
            {
                activeSegment = seg;
                lastPos = current.Position;
            }
            else if (lastPos.HasValue)
            {
                double step = WalkCoverage.HorizDist(lastPos.Value.X, lastPos.Value.Z, current.Position.X, current.Position.Z);
                SinceM += step;
                TotalM += step;
                lastPos = current.Position;
            }

            if (Active)
            {
                bool hasFwd = HasDirection(records, seg, reqX, reqZ, reqHeading);
                bool hasBack = HasDirection(records, seg, reqX, reqZ, reqHeading + 180.0);
                NeedForward = !hasFwd;
                NeedBack = !hasBack;
                TargetHeadingDeg = NeedForward ? reqHeading : NormalizeDeg(reqHeading + 180.0);

                if (hasFwd && hasBack)
                {
                    Active = false;
                    TriggerPhoto = null;
                    SinceM = 0.0;
                    NeedForward = false;
                    NeedBack = false;
                    LastEvent = "done";
                    LastReason = null;
                    return;
                }
                if (WalkCoverage.HorizDist(reqX, reqZ, current.Position.X, current.Position.Z) > CancelDistanceM)
                {
                    Active = false;
                    TriggerPhoto = null;
                    NeedForward = false;
                    NeedBack = false;
                    nextAllowedTotalM = TotalM + ReaskDistanceM;
                    LastEvent = "cancel";
                    LastReason = "distance";
                }
                return;
            }

            if (!TryHeading(records, records.Count - 1, seg, out double h)) return;

            bool curFwd = HasDirection(records, seg, current.Position.X, current.Position.Z, h);
            bool curBack = HasDirection(records, seg, current.Position.X, current.Position.Z, h + 180.0);
            if (curFwd && curBack)
            {
                SinceM = 0.0;
                return;
            }

            if (SinceM >= AskDistanceM && TotalM >= nextAllowedTotalM && detailGood && !atRisk)
            {
                Active = true;
                TriggerPhoto = current;
                reqX = current.Position.X;
                reqZ = current.Position.Z;
                reqHeading = h;
                NeedForward = !curFwd;
                NeedBack = !curBack;
                TargetHeadingDeg = NeedForward ? reqHeading : NormalizeDeg(reqHeading + 180.0);
                LastEvent = "request";
                LastReason = null;
            }
        }

        public void ObserveUndo(IReadOnlyList<FrameRecord> remaining)
        {
            LastEvent = null;
            LastReason = null;

            if (Active && (TriggerPhoto == null || remaining == null || !ContainsRecord(remaining, TriggerPhoto)))
            {
                Active = false;
                TriggerPhoto = null;
                NeedForward = false;
                NeedBack = false;
                LastEvent = "cancel";
                LastReason = "undo";
            }

            // Hitung ulang sejak dan total dari foto tersisa di segmen aktif tanpa memicu permintaan baru.
            SinceM = 0.0;
            TotalM = 0.0;
            lastPos = null;
            if (remaining == null || remaining.Count == 0 || !activeSegment.HasValue)
            {
                activeSegment = null;
                if (nextAllowedTotalM > ReaskDistanceM) nextAllowedTotalM = ReaskDistanceM;
                return;
            }

            int seg = activeSegment.Value;
            int foundInSeg = 0;
            for (int i = 0; i < remaining.Count; i++)
            {
                var r = remaining[i];
                if (!WalkCoverage.IsValidPose(r) || r.Segment != seg) continue;
                if (lastPos.HasValue)
                {
                    double step = WalkCoverage.HorizDist(lastPos.Value.X, lastPos.Value.Z, r.Position.X, r.Position.Z);
                    SinceM += step;
                    TotalM += step;
                }
                lastPos = r.Position;
                foundInSeg++;
                if (TryHeading(remaining, i, seg, out double h)
                    && HasDirectionUpTo(remaining, i, seg, r.Position.X, r.Position.Z, h)
                    && HasDirectionUpTo(remaining, i, seg, r.Position.X, r.Position.Z, h + 180.0))
                {
                    SinceM = 0.0;
                }
            }

            if (foundInSeg == 0) activeSegment = null;
            if (Active)
            {
                bool hasFwd = HasDirection(remaining, seg, reqX, reqZ, reqHeading);
                bool hasBack = HasDirection(remaining, seg, reqX, reqZ, reqHeading + 180.0);
                NeedForward = !hasFwd;
                NeedBack = !hasBack;
                TargetHeadingDeg = NeedForward ? reqHeading : NormalizeDeg(reqHeading + 180.0);
            }
            if (nextAllowedTotalM > TotalM + ReaskDistanceM) nextAllowedTotalM = TotalM + ReaskDistanceM;
        }

        public void Reset()
        {
            LastEvent = Active ? "cancel" : null;
            LastReason = Active ? "segment" : null;
            Active = false;
            TriggerPhoto = null;
            NeedForward = false;
            NeedBack = false;
            SinceM = 0.0;
            TotalM = 0.0;
            nextAllowedTotalM = 0.0;
            activeSegment = null;
            lastPos = null;
        }

        public static string DiagnosticLine(double seconds, string state, string reason, int? photoIndex,
            double sinceM, bool needForward, bool needBack) =>
            new JObject
            {
                ["event"] = "swing",
                ["t_s"] = seconds,
                ["state"] = state,
                ["reason"] = reason,
                ["photo_index"] = photoIndex,
                ["since_m"] = Math.Round(sinceM, 2),
                ["need_forward"] = needForward,
                ["need_back"] = needBack,
            }.ToString(Formatting.None);

        static bool TryHeading(IReadOnlyList<FrameRecord> records, int index, int segment, out double headingDeg)
        {
            var cur = records[index];
            for (int j = index - 1; j >= 0; j--)
            {
                var prev = records[j];
                if (!WalkCoverage.IsValidPose(prev) || prev.Segment != segment) continue;
                if (WalkCoverage.HorizDist(prev.Position.X, prev.Position.Z, cur.Position.X, cur.Position.Z) >= LookBackM)
                {
                    headingDeg = Math.Atan2(cur.Position.X - prev.Position.X, cur.Position.Z - prev.Position.Z) * (180.0 / Math.PI);
                    return true;
                }
            }
            headingDeg = 0.0;
            return false;
        }

        static bool HasDirection(IReadOnlyList<FrameRecord> records, int segment, double x, double z, double targetDeg) =>
            HasDirectionUpTo(records, records.Count - 1, segment, x, z, targetDeg);

        static bool HasDirectionUpTo(IReadOnlyList<FrameRecord> records, int maxIndex, int segment, double x, double z, double targetDeg)
        {
            const double rSq = TwoWayRadiusM * TwoWayRadiusM;
            for (int i = 0; i <= maxIndex; i++)
            {
                var r = records[i];
                if (!WalkCoverage.IsValidPose(r) || r.Segment != segment) continue;
                double dx = r.Position.X - x;
                double dz = r.Position.Z - z;
                if (dx * dx + dz * dz > rSq) continue;
                if (WalkCoverage.AngleDiff(WalkCoverage.ForwardDeg(r.Rotation), targetDeg) <= MaxViewAngleDeg)
                    return true;
            }
            return false;
        }

        static double NormalizeDeg(double deg)
        {
            double d = (deg + 180.0) % 360.0;
            if (d < 0.0) d += 360.0;
            return d - 180.0;
        }

        static bool ContainsRecord(IReadOnlyList<FrameRecord> records, FrameRecord target)
        {
            for (int i = 0; i < records.Count; i++)
            {
                if (ReferenceEquals(records[i], target)) return true;
                if (target.File != null && records[i].File == target.File) return true;
            }
            return false;
        }
    }
}
