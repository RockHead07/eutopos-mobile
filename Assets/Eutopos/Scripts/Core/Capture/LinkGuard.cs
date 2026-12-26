using System;
using System.Collections.Generic;
using System.Numerics;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Eutopos.Core.Capture
{
    // Mendeteksi rentetan foto berputar di tempat pada bidang polos yang rawan memutus sambungan peta.
    public sealed class LinkGuard
    {
        const int MinHistory = 10;
        const int MaxHistory = 100;
        const int EnterRun = 2;
        const float MaxPivotDistanceM = 0.15f;
        const double MinPivotTurnDeg = 15.0;
        const double BadRatio = 0.35;
        const double GoodRatio = 0.60;
        const int BadPoints = 30;
        const int GoodPoints = 60;
        const double MessageDurationS = 8.0;
        const double MessageCooldownS = 15.0;

        public const string ReturnMessage = "Blank view. Return to the white frame, then continue.";
        public const string FallbackMessage = "Blank view. Aim at a sign or doorway.";

        readonly Queue<double> history = new Queue<double>(MaxHistory);
        readonly double[] sortBuffer = new double[MaxHistory];
        int badRun;
        FrameRecord lastGood;
        double? lastMessageStart;
        double? activeMessageStart;
        double? activeMessageUntil;

        public bool AtRisk { get; private set; }
        public FrameRecord ReturnTo { get; private set; }
        public double? LastEdgeRatio { get; private set; }
        public bool LastDetailGood { get; private set; }

        public void ObservePhoto(IReadOnlyList<FrameRecord> records, double? edgeEnergy, int? pointsP50, double now)
        {
            double? validEnergy = edgeEnergy.HasValue && double.IsFinite(edgeEnergy.Value) && edgeEnergy.Value >= 0
                ? edgeEnergy
                : null;
            if (!validEnergy.HasValue && !pointsP50.HasValue)
            {
                LastEdgeRatio = null;
                LastDetailGood = false;
                return;
            }

            double? ratio = null;
            if (validEnergy.HasValue)
            {
                double? median = history.Count >= MinHistory ? Median() : (double?)null;
                ratio = median.HasValue && median.Value > 0 ? validEnergy.Value / median.Value : 1.0;
                if (history.Count == MaxHistory) history.Dequeue();
                history.Enqueue(validEnergy.Value);
            }
            LastEdgeRatio = ratio;

            bool lowDetail = (ratio.HasValue && ratio.Value < BadRatio)
                || (pointsP50.HasValue && pointsP50.Value < BadPoints);
            bool goodDetail = (!ratio.HasValue || ratio.Value >= GoodRatio)
                && (!pointsP50.HasValue || pointsP50.Value >= GoodPoints);
            LastDetailGood = goodDetail;
            bool bad = lowDetail && IsPivot(records);
            FrameRecord current = records != null && records.Count > 0 ? records[records.Count - 1] : null;

            if (bad)
            {
                badRun++;
                if (!AtRisk && badRun >= EnterRun)
                {
                    AtRisk = true;
                    ReturnTo = lastGood != null && current != null && lastGood.Segment == current.Segment
                        && ContainsRecord(records, lastGood)
                        ? lastGood
                        : null;
                    TryShowMessage(now);
                }
                else if (AtRisk)
                {
                    TryShowMessage(now);
                }
                return;
            }

            badRun = 0;
            if (goodDetail)
            {
                lastGood = current;
                if (AtRisk)
                {
                    AtRisk = false;
                    ReturnTo = null;
                    activeMessageStart = null;
                    activeMessageUntil = null;
                }
            }
        }

        public string Message(double now)
        {
            if (!AtRisk || !activeMessageStart.HasValue || !activeMessageUntil.HasValue) return null;
            if (now < activeMessageStart.Value || now >= activeMessageUntil.Value) return null;
            return ReturnTo != null ? ReturnMessage : FallbackMessage;
        }

        public void ObserveUndo(IReadOnlyList<FrameRecord> remaining)
        {
            AtRisk = false;
            badRun = 0;
            ReturnTo = null;
            activeMessageStart = null;
            activeMessageUntil = null;
            if (lastGood != null && (remaining == null || !ContainsRecord(remaining, lastGood)))
                lastGood = null;
        }

        public void Reset()
        {
            history.Clear();
            badRun = 0;
            lastGood = null;
            lastMessageStart = null;
            activeMessageStart = null;
            activeMessageUntil = null;
            AtRisk = false;
            ReturnTo = null;
            LastEdgeRatio = null;
            LastDetailGood = false;
        }

        public static string DiagnosticLine(double seconds, string state, int? photoIndex,
            double? edgeRatio, int? pointsP50, string returnTo, string message) =>
            new JObject
            {
                ["event"] = "link_guard",
                ["t_s"] = seconds,
                ["state"] = state,
                ["photo_index"] = photoIndex,
                ["edge_ratio"] = edgeRatio,
                ["points_p50"] = pointsP50,
                ["return_to"] = returnTo,
                ["message"] = message,
            }.ToString(Formatting.None);

        void TryShowMessage(double now)
        {
            if (lastMessageStart.HasValue && now - lastMessageStart.Value < MessageCooldownS) return;
            lastMessageStart = now;
            activeMessageStart = now;
            activeMessageUntil = now + MessageDurationS;
        }

        double Median()
        {
            int count = history.Count;
            history.CopyTo(sortBuffer, 0);
            Array.Sort(sortBuffer, 0, count);
            int mid = count / 2;
            return (count & 1) == 1 ? sortBuffer[mid] : 0.5 * (sortBuffer[mid - 1] + sortBuffer[mid]);
        }

        static bool IsPivot(IReadOnlyList<FrameRecord> records)
        {
            if (records == null || records.Count < 3) return false;
            int n = records.Count;
            var a = records[n - 3];
            var b = records[n - 2];
            var c = records[n - 1];
            if (a.Segment != b.Segment || b.Segment != c.Segment) return false;
            if (Vector3.Distance(a.Position, c.Position) >= MaxPivotDistanceM) return false;
            double? turn1 = AngleDeg(a.Rotation, b.Rotation);
            double? turn2 = AngleDeg(b.Rotation, c.Rotation);
            return turn1.HasValue && turn2.HasValue && turn1.Value + turn2.Value >= MinPivotTurnDeg;
        }

        static double? AngleDeg(Quaternion a, Quaternion b)
        {
            if (a.LengthSquared() <= 1e-8f || b.LengthSquared() <= 1e-8f) return null;
            var q1 = Quaternion.Normalize(a);
            var q2 = Quaternion.Normalize(b);
            double dot = Math.Min(1.0, Math.Abs((double)Quaternion.Dot(q1, q2)));
            return 2.0 * Math.Acos(dot) * (180.0 / Math.PI);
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
