using System.Collections.Generic;
using System.Numerics;

namespace Eutopos.Core.Capture
{
    public readonly struct FeatureWindow
    {
        public readonly int Frames, PointsMin, PointsP50, PointsMax;
        public readonly double BelowFloorRatio, NearRatio;

        public FeatureWindow(int frames, int pointsMin, int pointsP50, int pointsMax, double belowFloorRatio, double nearRatio)
        {
            Frames = frames;
            PointsMin = pointsMin;
            PointsP50 = pointsP50;
            PointsMax = pointsMax;
            BelowFloorRatio = belowFloorRatio;
            NearRatio = nearRatio;
        }
    }

    public sealed class FeatureHealth
    {
        readonly List<(double Time, int Points, int Below, int Near)> samples = new(128);
        readonly List<int> counts = new(128);
        int lowWindows;
        double nextHintAt;

        public void AddFrame(double now, IReadOnlyList<Vector3> points, Vector3 cameraPosition)
        {
            int below = 0, near = 0;
            float belowFloor = cameraPosition.Y - 2f;
            for (int i = 0; i < points.Count; i++)
            {
                Vector3 point = points[i];
                if (point.Y < belowFloor) below++;
                if (Vector3.DistanceSquared(point, cameraPosition) <= 16f) near++;
            }
            samples.Add((now, points.Count, below, near));
        }

        public FeatureWindow Flush(double now)
        {
            long total = 0, below = 0, near = 0;
            counts.Clear();
            foreach (var sample in samples)
            {
                if (sample.Time < now - 1 || sample.Time > now) continue;
                counts.Add(sample.Points);
                total += sample.Points;
                below += sample.Below;
                near += sample.Near;
            }
            samples.Clear();
            if (counts.Count == 0) return default;
            counts.Sort();
            // P50 memakai nearest rank seperti statistik frame di CapturePerf.
            return new FeatureWindow(counts.Count, counts[0], counts[(counts.Count - 1) / 2], counts[counts.Count - 1],
                total == 0 ? 0 : (double)below / total, total == 0 ? 0 : (double)near / total);
        }

        public void ResetWindow()
        {
            samples.Clear();
            lowWindows = 0;
        }

        public bool ShouldShowHint(FeatureWindow window, int minPoints, double now)
        {
            lowWindows = IsLow(window, minPoints) ? System.Math.Min(lowWindows + 1, 2) : 0;
            if (lowWindows < 2 || now < nextHintAt) return false;
            nextHintAt = now + 10;
            return true;
        }

        public static bool IsLow(FeatureWindow w, int minPoints) =>
            minPoints > 0 && w.Frames > 0 && w.PointsP50 < minPoints;
    }
}
