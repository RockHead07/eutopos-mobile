using System;
using System.Collections.Generic;
using System.Diagnostics;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Eutopos.Core.Capture
{
    public static class CapturePerf
    {
        const double BytesPerMiB = 1048576;

        // Urutkan buffer sampel milik pemanggil tanpa membuat salinan.
        public static (float P50, float P95, float Max)? FrameStats(List<float> samples)
        {
            if (samples.Count == 0) return null;
            samples.Sort();
            int p50 = (int)Math.Ceiling(samples.Count * 0.50) - 1;
            int p95 = (int)Math.Ceiling(samples.Count * 0.95) - 1;
            return (samples[p50], samples[p95], samples[samples.Count - 1]);
        }

        public static double ElapsedMs(long start) =>
            (Stopwatch.GetTimestamp() - start) * (1000.0 / Stopwatch.Frequency);

        public static string FrameLine(double seconds, int photos, int segment, bool tracking, int losses,
            (float P50, float P95, float Max) stats, long monoUsed, long monoHeap, int collections, int thermal) =>
            new JObject
            {
                ["t_s"] = seconds, ["photos"] = photos, ["segment"] = segment, ["tracking"] = tracking,
                ["losses"] = losses, ["frame_ms_p50"] = stats.P50, ["frame_ms_p95"] = stats.P95,
                ["frame_ms_max"] = stats.Max, ["mono_used_mb"] = monoUsed / BytesPerMiB,
                ["mono_heap_mb"] = monoHeap / BytesPerMiB, ["gc_count"] = collections, ["thermal"] = thermal
            }.ToString(Formatting.None);

        public static string ShotLine(int shot, double convert, double rotate, double encode, double save, double main) =>
            new JObject
            {
                ["shot"] = shot, ["convert_ms"] = convert, ["rotate_ms"] = rotate,
                ["encode_ms"] = encode, ["save_ms"] = save, ["main_ms"] = main
            }.ToString(Formatting.None);
    }
}
