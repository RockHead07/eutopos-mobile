using System;
using System.Numerics;

namespace Eutopos.Core
{
    public readonly struct PoseSample
    {
        public readonly long TimestampNs;
        public readonly Vector3 PositionU;
        public readonly Quaternion RotationU;
        public readonly Vector3 ForwardU;

        public PoseSample(long timestampNs, Vector3 positionU, Quaternion rotationU, Vector3 forwardU)
        {
            TimestampNs = timestampNs;
            PositionU = positionU;
            RotationU = rotationU;
            ForwardU = forwardU;
        }
    }

    /// <summary>Buffer ring kecil untuk mencocokkan pose kamera terdekat dengan timestamp frame citra (R4).</summary>
    public sealed class PoseRingBuffer
    {
        public const int DefaultCapacity = 16;

        readonly PoseSample[] items;
        int head, count;

        public PoseRingBuffer(int capacity = DefaultCapacity)
        {
            if (capacity < 1) throw new ArgumentException("kapasitas harus positif");
            items = new PoseSample[capacity];
        }

        public void Add(PoseSample sample)
        {
            items[head] = sample;
            head = (head + 1) % items.Length;
            if (count < items.Length) count++;
        }

        public bool TryMatch(long targetTimestampNs, out PoseSample best, out float offsetMs)
        {
            best = default;
            offsetMs = 0f;
            if (count == 0) return false;
            long bestAbs = long.MaxValue;
            long bestDiff = 0;
            for (int i = 0; i < count; i++)
            {
                var s = items[i];
                long diff = s.TimestampNs - targetTimestampNs;
                long abs = diff < 0 ? -diff : diff;
                if (abs < bestAbs)
                {
                    bestAbs = abs;
                    bestDiff = diff;
                    best = s;
                }
            }
            offsetMs = (float)(bestDiff / 1e6);
            return true;
        }
    }

    /// <summary>
    /// Pemilih frame dalam jendela pendek 3-5 frame: buang frame tidak tracking atau gerak terlalu cepat,
    /// lalu pilih yang paling tajam tanpa ambang blur keras (R4).
    /// </summary>
    public sealed class FrameSelector
    {
        public const int DefaultWindowFrames = 4;
        public const float DefaultMaxAngularSpeedDegPerSec = 30f;
        public const float DefaultMaxLinearSpeedMPerSec = 0.8f;

        public int WindowFrames = DefaultWindowFrames;
        public float MaxAngularSpeedDegPerSec = DefaultMaxAngularSpeedDegPerSec;
        public float MaxLinearSpeedMPerSec = DefaultMaxLinearSpeedMPerSec;

        public int SeenFrames { get; private set; }
        public int KeptFrames { get; private set; }
        public bool HasBest { get; private set; }
        public double BestSharpness { get; private set; }
        public bool IsWindowComplete => SeenFrames >= WindowFrames;

        public void BeginWindow()
        {
            SeenFrames = 0;
            KeptFrames = 0;
            HasBest = false;
            BestSharpness = -1.0;
        }

        public bool Consider(bool tracking, bool hasSpeed, float linearMps, float angularDps, double sharpness)
        {
            SeenFrames++;
            if (!tracking) return false;
            if (hasSpeed && (linearMps > MaxLinearSpeedMPerSec || angularDps > MaxAngularSpeedDegPerSec))
                return false;
            KeptFrames++;
            if (!HasBest || sharpness > BestSharpness)
            {
                HasBest = true;
                BestSharpness = sharpness;
                return true;
            }
            return false;
        }

        public static bool ComputeSpeeds(
            PoseSample prev, PoseSample curr, out float linearMps, out float angularDps)
        {
            linearMps = 0f;
            angularDps = 0f;
            double dtS = (curr.TimestampNs - prev.TimestampNs) / 1e9;
            if (dtS <= 1e-6) return false;
            linearMps = Vector3.Distance(prev.PositionU, curr.PositionU) / (float)dtS;
            var q0 = Quaternion.Normalize(prev.RotationU);
            var q1 = Quaternion.Normalize(curr.RotationU);
            float dot = Math.Min(1f, Math.Abs(Quaternion.Dot(q0, q1)));
            float angleDeg = (float)(2.0 * Math.Acos(dot) * 180.0 / Math.PI);
            angularDps = angleDeg / (float)dtS;
            return true;
        }
    }
}
