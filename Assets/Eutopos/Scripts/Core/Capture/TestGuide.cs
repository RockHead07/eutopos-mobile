using System;
using System.Collections.Generic;
using System.Numerics;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Eutopos.Core.Capture
{
    public readonly struct TestHint
    {
        public readonly string Message;
        public readonly double? TargetHeadingDeg;

        public TestHint(string message, double? targetHeadingDeg)
        {
            Message = message;
            TargetHeadingDeg = targetHeadingDeg;
        }
    }

    // Panduan foto uji searah jalan dan penghitung tempat dua arah berbasis jalur WalkCoverage.
    public sealed class TestGuide
    {
        public const int TargetPlaces = 3;
        const double RouteRadiusM = 2.0;
        const double MaxViewAngleDeg = 30.0;
        const double PairRadiusM = 2.0;
        const double PlaceSpacingM = 2.0;
        const double MinOppositeDeg = 120.0;

        readonly RoutePath route;
        readonly List<(double X, double Z, double FwdDeg)> unpaired = new List<(double, double, double)>();
        readonly List<(double X, double Z)> places = new List<(double, double)>();

        public int DominantSegment => route?.Segment ?? -1;
        public int PhotoCount { get; private set; }
        public int OnPathCount { get; private set; }
        public int PlaceCount => places.Count;

        public TestGuide(IReadOnlyList<FrameRecord> mapFrames)
        {
            route = WalkCoverage.BuildPath(mapFrames);
        }

        public bool IsActive(int currentSegment) =>
            route != null && route.HasAnyHeading && route.Segment == currentSegment;

        public void Rebuild(IReadOnlyList<FrameRecord> testFrames)
        {
            unpaired.Clear();
            places.Clear();
            PhotoCount = testFrames?.Count ?? 0;
            OnPathCount = 0;
            if (route == null || !route.HasAnyHeading || testFrames == null || testFrames.Count == 0) return;

            for (int i = 0; i < testFrames.Count; i++)
            {
                var t = testFrames[i];
                if (!WalkCoverage.IsValidPose(t) || t.Segment != route.Segment) continue;
                double tx = t.Position.X, tz = t.Position.Z;
                if (!TryNearestHeading(tx, tz, out double h, out double dist) || dist > RouteRadiusM) continue;
                double tfwd = WalkCoverage.ForwardDeg(t.Rotation);
                if (WalkCoverage.AngleDiff(tfwd, h) > MaxViewAngleDeg &&
                    WalkCoverage.AngleDiff(tfwd, h + 180.0) > MaxViewAngleDeg)
                    continue;

                OnPathCount++;
                if (IsNearCompletedPlace(tx, tz)) continue;

                int match = -1;
                for (int j = 0; j < unpaired.Count; j++)
                {
                    var u = unpaired[j];
                    if (WalkCoverage.HorizDist(tx, tz, u.X, u.Z) <= PairRadiusM &&
                        WalkCoverage.AngleDiff(tfwd, u.FwdDeg) >= MinOppositeDeg)
                    {
                        match = j;
                        break;
                    }
                }
                if (match >= 0)
                {
                    var u = unpaired[match];
                    places.Add((0.5 * (tx + u.X), 0.5 * (tz + u.Z)));
                    unpaired.RemoveAt(match);
                }
                else
                {
                    unpaired.Add((tx, tz, tfwd));
                }
            }
        }

        public TestHint EvaluateCamera(Vector3 cameraPos, double cameraHeadingDeg, int currentSegment)
        {
            if (!IsActive(currentSegment)) return default;

            double cx = cameraPos.X, cz = cameraPos.Z;
            if (!TryNearestHeading(cx, cz, out double h, out double dist) || dist > RouteRadiusM)
                return new TestHint("Walk along your scanned route.", null);

            if (IsNearCompletedPlace(cx, cz))
            {
                string msg = places.Count < TargetPlaces
                    ? $"Place {places.Count} of {TargetPlaces} done. Walk on to the next one."
                    : $"{TargetPlaces} places done. You can finish now.";
                return new TestHint(msg, null);
            }

            double hBack = NormalizeDeg(h + 180.0);

            // Urutan 3: <= 2 m dari foto searah yang belum berpasangan -> pilih arah yang paling berlawanan dengannya.
            int nearUnpaired = -1;
            double bestUnpairedDist = double.PositiveInfinity;
            for (int i = 0; i < unpaired.Count; i++)
            {
                double d = WalkCoverage.HorizDist(cx, cz, unpaired[i].X, unpaired[i].Z);
                if (d <= PairRadiusM && d < bestUnpairedDist)
                {
                    bestUnpairedDist = d;
                    nearUnpaired = i;
                }
            }
            if (nearUnpaired >= 0)
            {
                double uFwd = unpaired[nearUnpaired].FwdDeg;
                double target = WalkCoverage.AngleDiff(uFwd, h) >= WalkCoverage.AngleDiff(uFwd, hBack) ? h : hBack;
                string msg = WalkCoverage.AngleDiff(target, cameraHeadingDeg) <= DirectionArrow.HideAngleDeg
                    ? "Good. Take a photo here."
                    : "Now turn around and take another.";
                return new TestHint(msg, target);
            }

            // Urutan 4: pilih arah jalan atau balik yang paling dekat dengan arah kamera.
            double closest = WalkCoverage.AngleDiff(cameraHeadingDeg, h) <= WalkCoverage.AngleDiff(cameraHeadingDeg, hBack)
                ? h
                : hBack;
            string prompt = WalkCoverage.AngleDiff(closest, cameraHeadingDeg) <= DirectionArrow.HideAngleDeg
                ? "Good. Take a photo here."
                : "Face along your route and take a photo.";
            return new TestHint(prompt, closest);
        }

        public static string DiagnosticLine(double seconds, int photoCount, int onPathCount, int places) =>
            new JObject
            {
                ["event"] = "test_place",
                ["t_s"] = seconds,
                ["photo_count"] = photoCount,
                ["on_path_count"] = onPathCount,
                ["places"] = places,
            }.ToString(Formatting.None);

        bool TryNearestHeading(double x, double z, out double headingDeg, out double distanceM)
        {
            var samples = route.Samples;
            int bestIdx = 0;
            double bestDist = WalkCoverage.HorizDist(samples[0].X, samples[0].Z, x, z);
            for (int i = 1; i < samples.Count; i++)
            {
                double d = WalkCoverage.HorizDist(samples[i].X, samples[i].Z, x, z);
                if (d < bestDist)
                {
                    bestDist = d;
                    bestIdx = i;
                }
            }
            distanceM = bestDist;
            if (samples[bestIdx].HeadingDeg.HasValue)
            {
                headingDeg = samples[bestIdx].HeadingDeg.Value;
                return true;
            }
            headingDeg = 0.0;
            return false;
        }

        bool IsNearCompletedPlace(double x, double z)
        {
            for (int i = 0; i < places.Count; i++)
            {
                if (WalkCoverage.HorizDist(x, z, places[i].X, places[i].Z) < PlaceSpacingM)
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
    }
}
