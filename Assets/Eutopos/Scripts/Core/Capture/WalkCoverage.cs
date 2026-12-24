using System;
using System.Collections.Generic;
using System.Numerics;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Eutopos.Core.Capture
{
    public readonly struct RouteSample
    {
        public readonly FrameRecord Photo;
        public readonly double X;
        public readonly double Z;
        public readonly double ForwardDeg;
        public readonly double? HeadingDeg;

        public RouteSample(FrameRecord photo, double x, double z, double forwardDeg, double? headingDeg)
        {
            Photo = photo;
            X = x;
            Z = z;
            ForwardDeg = forwardDeg;
            HeadingDeg = headingDeg;
        }
    }

    public sealed class RoutePath
    {
        public int Segment { get; }
        public int PhotosTotal { get; }
        public IReadOnlyList<RouteSample> Samples { get; }
        public bool HasAnyHeading { get; }

        public RoutePath(int segment, int photosTotal, IReadOnlyList<RouteSample> samples, bool hasAnyHeading)
        {
            Segment = segment;
            PhotosTotal = photosTotal;
            Samples = samples;
            HasAnyHeading = hasAnyHeading;
        }
    }

    public sealed class GapSpan
    {
        public double LengthM { get; }
        public FrameRecord MidPhoto { get; }
        public double HeadingDeg { get; }

        public GapSpan(double lengthM, FrameRecord midPhoto, double headingDeg)
        {
            LengthM = lengthM;
            MidPhoto = midPhoto;
            HeadingDeg = headingDeg;
        }
    }

    public sealed class CoverageResult
    {
        public int Segment { get; }
        public int Photos { get; }
        public int PhotosTotal { get; }
        public double PathM { get; }
        public double LongestGapM { get; }
        public int GapsOver12M { get; }
        public int? TestPhotos { get; }
        public int? TestPhotosOnPath { get; }
        public IReadOnlyList<GapSpan> LongGaps { get; }

        public CoverageResult(int segment, int photos, int photosTotal, double pathM, double longestGapM,
            int gapsOver12M, int? testPhotos, int? testPhotosOnPath, IReadOnlyList<GapSpan> longGaps)
        {
            Segment = segment;
            Photos = photos;
            PhotosTotal = photosTotal;
            PathM = pathM;
            LongestGapM = longestGapM;
            GapsOver12M = gapsOver12M;
            TestPhotos = testPhotos;
            TestPhotosOnPath = testPhotosOnPath;
            LongGaps = longGaps;
        }

        public string DiagnosticLine(double seconds) =>
            new JObject
            {
                ["event"] = "coverage_summary",
                ["t_s"] = seconds,
                ["segment"] = Segment,
                ["photos"] = Photos,
                ["photos_total"] = PhotosTotal,
                ["path_m"] = PathM,
                ["longest_gap_m"] = LongestGapM,
                ["gaps_over_12m"] = GapsOver12M,
                ["test_photos"] = TestPhotos,
                ["test_photos_on_path"] = TestPhotosOnPath,
            }.ToString(Formatting.None);
    }

    // Port rumus walk_view.analyse (koordinat Unity Y-up, bidang datar X-Z, presisi double).
    public static class WalkCoverage
    {
        public const double MinPathM = 2.0;
        public const double HeadingLookM = 1.5;
        public const double MinHeadingSpanM = 1.0;
        public const double TwoWayRadiusM = 2.0;
        public const double MaxViewAngleDeg = 30.0;
        public const double GapLimitM = 12.0;

        public static double ForwardDeg(Quaternion q)
        {
            double x = q.X, y = q.Y, z = q.Z, w = q.W;
            return Math.Atan2(2.0 * (x * z + w * y), 1.0 - 2.0 * (x * x + y * y)) * (180.0 / Math.PI);
        }

        public static double SignedAngleDiff(double targetDeg, double currentDeg)
        {
            double d = (targetDeg - currentDeg + 180.0) % 360.0;
            if (d < 0.0) d += 360.0;
            return d - 180.0;
        }

        public static double AngleDiff(double a, double b) => Math.Abs(SignedAngleDiff(a, b));

        public static double HorizDist(double x1, double z1, double x2, double z2)
        {
            double dx = x2 - x1, dz = z2 - z1;
            return Math.Sqrt(dx * dx + dz * dz);
        }

        public static bool IsValidPose(FrameRecord frame)
        {
            if (frame == null) return false;
            var p = frame.Position;
            var q = frame.Rotation;
            if (!float.IsFinite(p.X) || !float.IsFinite(p.Y) || !float.IsFinite(p.Z)) return false;
            if (!float.IsFinite(q.X) || !float.IsFinite(q.Y) || !float.IsFinite(q.Z) || !float.IsFinite(q.W))
                return false;
            double normSq = (double)q.X * q.X + (double)q.Y * q.Y + (double)q.Z * q.Z + (double)q.W * q.W;
            return normSq > 0.0;
        }

        public static bool IsTwoWay(IReadOnlyList<FrameRecord> records, int segment, double x, double z, double headingDeg)
        {
            if (records == null) return false;
            const double rSq = TwoWayRadiusM * TwoWayRadiusM;
            bool hasFwd = false, hasBack = false;
            for (int i = 0; i < records.Count; i++)
            {
                var r = records[i];
                if (r == null || r.Segment != segment || !IsValidPose(r)) continue;
                double dx = r.Position.X - x;
                double dz = r.Position.Z - z;
                if (dx * dx + dz * dz > rSq) continue;
                double fwd = ForwardDeg(r.Rotation);
                if (!hasFwd && AngleDiff(fwd, headingDeg) <= MaxViewAngleDeg) hasFwd = true;
                if (!hasBack && AngleDiff(fwd, headingDeg + 180.0) <= MaxViewAngleDeg) hasBack = true;
                if (hasFwd && hasBack) return true;
            }
            return false;
        }

        // Hitung segmen dominan dan arah jalan per foto (melihat 1,5 m ke dua sisi) untuk WalkCoverage dan TestGuide.
        public static RoutePath BuildPath(IReadOnlyList<FrameRecord> frames)
        {
            if (frames == null || frames.Count == 0) return null;

            var counts = new Dictionary<int, int>();
            int totalValid = 0;
            for (int i = 0; i < frames.Count; i++)
            {
                var f = frames[i];
                if (!IsValidPose(f)) continue;
                totalValid++;
                counts[f.Segment] = counts.TryGetValue(f.Segment, out int c) ? c + 1 : 1;
            }
            if (totalValid == 0) return null;

            // Segmen dengan foto terbanyak; bila seri, pilih nomor segmen terkecil.
            int dominantSeg = 0;
            int dominantCount = -1;
            foreach (var kv in counts)
            {
                if (kv.Value > dominantCount || (kv.Value == dominantCount && kv.Key < dominantSeg))
                {
                    dominantCount = kv.Value;
                    dominantSeg = kv.Key;
                }
            }

            var segFrames = new FrameRecord[dominantCount];
            var xs = new double[dominantCount];
            var zs = new double[dominantCount];
            var fwds = new double[dominantCount];
            int n = 0;
            for (int i = 0; i < frames.Count; i++)
            {
                var f = frames[i];
                if (!IsValidPose(f) || f.Segment != dominantSeg) continue;
                segFrames[n] = f;
                xs[n] = f.Position.X;
                zs[n] = f.Position.Z;
                fwds[n] = ForwardDeg(f.Rotation);
                n++;
            }

            var samples = new RouteSample[n];
            bool hasAnyHeading = false;
            for (int i = 0; i < n; i++)
            {
                double ux = xs[i], uz = zs[i];
                for (int j = i - 1; j >= 0; j--)
                {
                    if (HorizDist(xs[j], zs[j], xs[i], zs[i]) >= HeadingLookM)
                    {
                        ux = xs[j];
                        uz = zs[j];
                        break;
                    }
                }
                double vx = xs[i], vz = zs[i];
                for (int j = i + 1; j < n; j++)
                {
                    if (HorizDist(xs[j], zs[j], xs[i], zs[i]) >= HeadingLookM)
                    {
                        vx = xs[j];
                        vz = zs[j];
                        break;
                    }
                }
                double? h = HorizDist(ux, uz, vx, vz) >= MinHeadingSpanM
                    ? Math.Atan2(vx - ux, vz - uz) * (180.0 / Math.PI)
                    : (double?)null;
                if (h.HasValue) hasAnyHeading = true;
                samples[i] = new RouteSample(segFrames[i], xs[i], zs[i], fwds[i], h);
            }

            return new RoutePath(dominantSeg, totalValid, samples, hasAnyHeading);
        }

        public static CoverageResult Analyse(IReadOnlyList<FrameRecord> frames, IReadOnlyList<FrameRecord> testFrames)
        {
            var route = BuildPath(frames);
            if (route == null) return null;

            int dominantSeg = route.Segment;
            int totalValid = route.PhotosTotal;
            var samples = route.Samples;
            int n = samples.Count;
            var segFrames = new FrameRecord[n];
            var xs = new double[n];
            var zs = new double[n];
            var fwds = new double[n];
            var cumDists = new double[n];
            var headings = new double?[n];
            for (int i = 0; i < n; i++)
            {
                segFrames[i] = samples[i].Photo;
                xs[i] = samples[i].X;
                zs[i] = samples[i].Z;
                fwds[i] = samples[i].ForwardDeg;
                headings[i] = samples[i].HeadingDeg;
            }

            const double rSq = TwoWayRadiusM * TwoWayRadiusM;
            double tr = 0.0;
            double pathM = 0.0;
            double maxGap = 0.0;
            int gapsOver12 = 0;
            int gapStartIdx = 0;
            var longGaps = new List<GapSpan>();

            for (int i = 0; i < n; i++)
            {
                if (i > 0)
                {
                    double step = HorizDist(xs[i - 1], zs[i - 1], xs[i], zs[i]);
                    tr += step;
                    pathM += step;
                }
                cumDists[i] = pathM;

                if (!headings[i].HasValue) continue;
                double h = headings[i].Value;

                bool hasFwd = false, hasBack = false;
                for (int j = 0; j < n; j++)
                {
                    double dx = xs[j] - xs[i];
                    double dz = zs[j] - zs[i];
                    if (dx * dx + dz * dz > rSq) continue;
                    if (!hasFwd && AngleDiff(fwds[j], h) <= MaxViewAngleDeg) hasFwd = true;
                    if (!hasBack && AngleDiff(fwds[j], h + 180.0) <= MaxViewAngleDeg) hasBack = true;
                    if (hasFwd && hasBack) break;
                }
                if (hasFwd && hasBack)
                {
                    RecordGap(tr, gapStartIdx, i, segFrames, cumDists, headings, ref maxGap, ref gapsOver12, longGaps);
                    tr = 0.0;
                    gapStartIdx = i;
                }
            }
            RecordGap(tr, gapStartIdx, n - 1, segFrames, cumDists, headings, ref maxGap, ref gapsOver12, longGaps);

            if (pathM < MinPathM) return null;

            int? testPhotos = null;
            int? testOnPath = null;
            if (testFrames != null && testFrames.Count > 0)
            {
                int validTestCount = 0;
                int onPathCount = 0;
                for (int i = 0; i < testFrames.Count; i++)
                {
                    var t = testFrames[i];
                    if (!IsValidPose(t)) continue;
                    validTestCount++;
                    if (t.Segment != dominantSeg) continue;
                    double tx = t.Position.X, tz = t.Position.Z;
                    int nearest = 0;
                    double bestDist = HorizDist(xs[0], zs[0], tx, tz);
                    for (int j = 1; j < n; j++)
                    {
                        double d = HorizDist(xs[j], zs[j], tx, tz);
                        if (d < bestDist)
                        {
                            bestDist = d;
                            nearest = j;
                        }
                    }
                    if (headings[nearest].HasValue && bestDist <= TwoWayRadiusM)
                    {
                        double h = headings[nearest].Value;
                        double tfwd = ForwardDeg(t.Rotation);
                        if (Math.Min(AngleDiff(tfwd, h), AngleDiff(tfwd, h + 180.0)) <= MaxViewAngleDeg)
                            onPathCount++;
                    }
                }
                if (validTestCount > 0)
                {
                    testPhotos = validTestCount;
                    testOnPath = onPathCount;
                }
            }

            return new CoverageResult(
                dominantSeg,
                n,
                totalValid,
                Math.Round(pathM, 1),
                Math.Round(maxGap, 1),
                gapsOver12,
                testPhotos,
                testOnPath,
                longGaps);
        }

        static void RecordGap(double lengthM, int startIdx, int endIdx, FrameRecord[] segFrames,
            double[] cumDists, double?[] headings, ref double maxGap, ref int gapsOver12, List<GapSpan> longGaps)
        {
            if (lengthM > maxGap) maxGap = lengthM;
            // Bandingkan batas 12 m sebelum pembulatan.
            if (lengthM <= GapLimitM) return;
            gapsOver12++;

            double midTarget = 0.5 * (cumDists[startIdx] + cumDists[endIdx]);
            int bestIdx = -1;
            double bestDiff = double.PositiveInfinity;
            for (int i = startIdx; i <= endIdx; i++)
            {
                if (!headings[i].HasValue) continue;
                double diff = Math.Abs(cumDists[i] - midTarget);
                if (diff < bestDiff)
                {
                    bestDiff = diff;
                    bestIdx = i;
                }
            }
            if (bestIdx >= 0)
                longGaps.Add(new GapSpan(lengthM, segFrames[bestIdx], headings[bestIdx].Value));
        }
    }
}
