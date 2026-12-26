using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Eutopos.Core.Capture
{
    public struct FrameWindow
    {
        public (float P50, float P95, float Max)? FrameMs;
        public (float P50, float P95, float Max)? CpuMainMs;
        public (float P50, float P95, float Max)? CpuRenderMs;
        public (float P50, float P95, float Max)? GpuMs;
        public int CameraGapCount50Ms;
        public double CameraGapMaxMs;
    }

    public static class CapturePerf
    {
        const double BytesPerMiB = 1048576;
        const double NsPerMs = 1_000_000.0;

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

        // Hitung jeda antar timestamp frame kamera ARCore yang melebihi ambang (ms).
        public static (int Count, double MaxMs) CameraGaps(IReadOnlyList<long> timestampsNs, double thresholdMs)
        {
            if (timestampsNs == null || timestampsNs.Count < 2) return (0, 0.0);
            int count = 0;
            double maxMs = 0.0;
            for (int i = 1; i < timestampsNs.Count; i++)
            {
                long deltaNs = timestampsNs[i] - timestampsNs[i - 1];
                if (deltaNs <= 0) continue;
                double deltaMs = deltaNs / NsPerMs;
                if (deltaMs > maxMs) maxMs = deltaMs;
                if (deltaMs > thresholdMs) count++;
            }
            return (count, maxMs);
        }

        public static string FrameLine(double seconds, int photos, int segment, bool tracking, int losses,
            (float P50, float P95, float Max) stats, long monoUsed, long monoHeap, int collections, int thermal) =>
            new JObject
            {
                ["t_s"] = seconds, ["photos"] = photos, ["segment"] = segment, ["tracking"] = tracking,
                ["losses"] = losses, ["frame_ms_p50"] = stats.P50, ["frame_ms_p95"] = stats.P95,
                ["frame_ms_max"] = stats.Max, ["mono_used_mb"] = monoUsed / BytesPerMiB,
                ["mono_heap_mb"] = monoHeap / BytesPerMiB, ["gc_count"] = collections, ["thermal"] = thermal
            }.ToString(Formatting.None);

        public static string WindowLine(double seconds, int photos, int segment, bool tracking, int losses,
            FrameWindow window, int thermal, float thermalHeadroom,
            long monoUsed = 0, long monoHeap = 0, int collections = 0)
        {
            var obj = new JObject
            {
                ["t_s"] = seconds,
                ["photos"] = photos,
                ["segment"] = segment,
                ["tracking"] = tracking,
                ["losses"] = losses,
            };
            WriteStats(obj, "frame_ms", window.FrameMs);
            WriteStats(obj, "cpu_main_ms", window.CpuMainMs);
            WriteStats(obj, "cpu_render_ms", window.CpuRenderMs);
            WriteStats(obj, "gpu_ms", window.GpuMs);
            obj["camera_gap_count_50ms"] = window.CameraGapCount50Ms;
            obj["camera_gap_max_ms"] = window.CameraGapMaxMs;
            obj["mono_used_mb"] = monoUsed / BytesPerMiB;
            obj["mono_heap_mb"] = monoHeap / BytesPerMiB;
            obj["gc_count"] = collections;
            obj["thermal"] = thermal;
            obj["thermal_headroom"] = thermalHeadroom;
            return obj.ToString(Formatting.None);
        }

        public static string StallLine(double seconds, float frameMs, int photos, bool encodeInFlight,
            int pointCount, int frustumCount, bool tracking, int thermal) =>
            new JObject
            {
                ["event"] = "stall",
                ["t_s"] = seconds,
                ["frame_ms"] = frameMs,
                ["photos"] = photos,
                ["encode_in_flight"] = encodeInFlight,
                ["point_count"] = pointCount,
                ["frustum_count"] = frustumCount,
                ["tracking"] = tracking,
                ["thermal"] = thermal,
            }.ToString(Formatting.None);

        public static string TrackingLossLine(double seconds, string reason, int photos, int thermal, float lastFrameMs) =>
            new JObject
            {
                ["event"] = "tracking_lost",
                ["t_s"] = seconds,
                ["reason"] = reason ?? "",
                ["photos"] = photos,
                ["thermal"] = thermal,
                ["last_frame_ms"] = lastFrameMs,
            }.ToString(Formatting.None);

        public static string FeatureResetLine(double seconds) =>
            new JObject { ["event"] = "feature_reset", ["t_s"] = seconds }.ToString(Formatting.None);

        public static string FeaturesLine(double seconds, FeatureWindow window, float cameraY, bool tracking,
            string notTrackingReason, int photos, int segment) =>
            new JObject
            {
                ["event"] = "features",
                ["t_s"] = seconds,
                ["frames"] = window.Frames,
                ["points_min"] = window.PointsMin,
                ["points_p50"] = window.PointsP50,
                ["points_max"] = window.PointsMax,
                ["below_floor_ratio"] = window.BelowFloorRatio,
                ["near_ratio"] = window.NearRatio,
                ["camera_y"] = cameraY,
                ["tracking"] = tracking,
                ["not_tracking_reason"] = notTrackingReason,
                ["photos"] = photos,
                ["segment"] = segment,
            }.ToString(Formatting.None);

        public static string CorrectionLine(double seconds, float jumpM, float yawDeg, int photos, int segment, int thermal,
            int? pointsP50Before, float? cameraYBefore, float cameraYAfter) =>
            new JObject
            {
                ["event"] = "correction",
                ["t_s"] = seconds,
                ["jump_m"] = jumpM,
                ["yaw_deg"] = yawDeg,
                ["photos"] = photos,
                ["segment"] = segment,
                ["thermal"] = thermal,
                ["points_p50_before"] = pointsP50Before.HasValue ? (JToken)pointsP50Before.Value : JValue.CreateNull(),
                ["camera_y_before"] = cameraYBefore.HasValue ? (JToken)cameraYBefore.Value : JValue.CreateNull(),
                ["camera_y_after"] = cameraYAfter,
            }.ToString(Formatting.None);

        public static string AnchorsLine(double seconds, int count, int tracking, float dispMedianM, float dispMaxM, float dispMaxDeg) =>
            new JObject
            {
                ["event"] = "anchors",
                ["t_s"] = seconds,
                ["count"] = count,
                ["tracking"] = tracking,
                ["disp_median_m"] = dispMedianM,
                ["disp_max_m"] = dispMaxM,
                ["disp_max_deg"] = dispMaxDeg,
            }.ToString(Formatting.None);

        public static string AnchorUpdateLine(double seconds, int moved, float maxM) =>
            new JObject
            {
                ["event"] = "anchor_update",
                ["t_s"] = seconds,
                ["moved"] = moved,
                ["max_m"] = maxM,
            }.ToString(Formatting.None);

        public static string ShotLine(int shot, double convert, double rotate, double encode, double save,
            double main, int? jpegBytes = null)
        {
            var row = new JObject
            {
                ["shot"] = shot, ["convert_ms"] = convert, ["rotate_ms"] = rotate,
                ["encode_ms"] = encode, ["save_ms"] = save, ["main_ms"] = main
            };
            if (jpegBytes.HasValue) row["jpeg_bytes"] = jpegBytes.Value;
            return row.ToString(Formatting.None);
        }

        static void WriteStats(JObject obj, string prefix, (float P50, float P95, float Max)? stats)
        {
            obj[prefix + "_p50"] = stats.HasValue ? (JToken)stats.Value.P50 : JValue.CreateNull();
            obj[prefix + "_p95"] = stats.HasValue ? (JToken)stats.Value.P95 : JValue.CreateNull();
            obj[prefix + "_max"] = stats.HasValue ? (JToken)stats.Value.Max : JValue.CreateNull();
        }
    }

    // Penulis antrean log diagnostik di luar thread utama agar tidak menghambat frame.
    public sealed class PerfLogWriter
    {
        readonly string path;
        readonly Action<string> onWarning;
        readonly ConcurrentQueue<string> queue = new ConcurrentQueue<string>();
        readonly object writeLock = new object();
        volatile bool failed;
        int flushing;

        public PerfLogWriter(string path, Action<string> onWarning = null)
        {
            this.path = path;
            this.onWarning = onWarning;
        }

        public string FilePath => path;
        public bool Failed => failed;

        public void Enqueue(string line)
        {
            if (failed || string.IsNullOrEmpty(line)) return;
            queue.Enqueue(line);
        }

        public Task FlushAsync()
        {
            if (failed || queue.IsEmpty) return Task.CompletedTask;
            if (Interlocked.CompareExchange(ref flushing, 1, 0) != 0) return Task.CompletedTask;
            return Task.Run(() =>
            {
                while (true)
                {
                    try { DrainAndWrite(); }
                    finally { Volatile.Write(ref flushing, 0); }
                    if (failed || queue.IsEmpty) break;
                    if (Interlocked.CompareExchange(ref flushing, 1, 0) != 0) break;
                }
            });
        }

        public void FlushBlocking()
        {
            if (failed || queue.IsEmpty) return;
            DrainAndWrite();
        }

        void DrainAndWrite()
        {
            lock (writeLock)
            {
                if (failed || queue.IsEmpty) return;
                var sb = new StringBuilder();
                while (queue.TryDequeue(out string line))
                {
                    sb.Append(line);
                    sb.Append('\n');
                }
                if (sb.Length == 0) return;
                try
                {
                    string dir = Path.GetDirectoryName(path);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    File.AppendAllText(path, sb.ToString());
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException ||
                    e is ArgumentException || e is SecurityException || e is NotSupportedException)
                {
                    failed = true;
                    while (queue.TryDequeue(out _)) { }
                    onWarning?.Invoke("Capture diagnostics could not be written.");
                }
            }
        }
    }
}
