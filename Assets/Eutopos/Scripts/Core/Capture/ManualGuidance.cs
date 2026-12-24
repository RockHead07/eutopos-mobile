using System;
using System.Numerics;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Eutopos.Core.Capture
{
    // Saran pilot untuk pemeta. Tidak memutuskan apakah rana boleh dipakai.
    public sealed class ManualGuidance
    {
        const double SampleS = 0.1, MaxGapS = 0.3, WarningS = 0.35;
        const double FastTurnDps = 30;
        int? previousMedian;
        bool detailDrop;
        double? sampleAt;
        Quaternion sample;
        double warnUntil;
        public double? TurnDps { get; private set; }

        public void ObserveDetails(int? median)
        {
            // Nol sudah ditangani CaptureDriftGuard. Tanpa sampel, mulai pembandingan ulang.
            detailDrop = median > 0 && previousMedian >= 4L * median;
            previousMedian = median;
        }

        public void ObserveTurn(Quaternion rotation, double now)
        {
            if (sampleAt.HasValue)
            {
                double dt = now - sampleAt.Value;
                if (dt < SampleS) return;
                TurnDps = null;
                if (dt <= MaxGapS)
                {
                    double dot = Math.Abs(Quaternion.Dot(sample, rotation));
                    TurnDps = 2 * Math.Acos(Math.Min(1, dot)) * 180 / Math.PI / dt;
                    if (TurnDps >= FastTurnDps) warnUntil = now + WarningS;
                }
            }
            sampleAt = now;
            sample = rotation;
        }

        public string Hint(bool manualMap, double now, double featureHintUntil = 0)
        {
            if (!manualMap || now < featureHintUntil) return null;
            return now < warnUntil ? "Hold steady before taking a photo." : null;
        }

        public void Reset()
        {
            previousMedian = null;
            detailDrop = false;
            sampleAt = null;
            TurnDps = null;
            warnUntil = 0;
        }

        // Sampel Laplacian kanal hijau sebelum JPEG. Dipengaruhi tekstur dan cahaya juga.
        public static double? EdgeEnergy(byte[] rgba, int width, int height)
        {
            if (width < 3 || height < 3 || rgba == null || (long)width * height > rgba.Length / 4)
                return null;
            long sum = 0;
            int count = 0, stride = width * 4;
            for (int y = 1; y < height - 1; y += 8)
            {
                for (int x = 1; x < width - 1; x += 8)
                {
                    int i = y * stride + x * 4 + 1;
                    int lap = rgba[i - 4] + rgba[i + 4] + rgba[i - stride] + rgba[i + stride] - 4 * rgba[i];
                    sum += lap * lap;
                    count++;
                }
            }
            return (double)sum / count;
        }

        public static string ShotLine(double seconds, long timestampNs, int index, int segment, bool manual,
            bool afRequested, bool afEnabled, double? exposureS, double? energy, double? turnDps, int? pointsP50) =>
            new JObject
            {
                ["event"] = "map_quality", ["t_s"] = seconds, ["t_ns"] = timestampNs,
                ["photo_index"] = index, ["segment"] = segment, ["manual"] = manual,
                ["af_requested"] = afRequested, ["af_enabled"] = afEnabled,
                ["exposure_s"] = exposureS, ["edge_energy"] = energy,
                ["turn_dps"] = turnDps, ["points_p50"] = pointsP50
            }.ToString(Formatting.None);
    }
}
