using System;
using System.Globalization;
using System.IO;
using Eutopos.Core;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace Eutopos.Spike
{
    public sealed class DepthStream : IDisposable
    {
        public const int IntervalMs = 150;
        public const int MaxSamples = 3000;
        const string Folder = "depth_stream";

        StreamWriter writer;
        string sessionFolder;
        double? lastAttemptMs;

        public int Samples { get; private set; }
        public JObject Skipped { get; } = new JObject();
        public JObject IntrinsicsMismatch { get; private set; }

        public void Start(string folder)
        {
            sessionFolder = folder;
            Samples = 0;
            lastAttemptMs = null;
            Skipped.RemoveAll();
            IntrinsicsMismatch = null;
            try
            {
                writer = new StreamWriter(Path.Combine(folder, "depth_stream.jsonl")) { AutoFlush = true };
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Skip("open_error");
                Debug.LogWarning("Depth stream unavailable: " + e.Message);
            }
        }

        public static string SkipReason(TrackingState tracking, double nowMs,
            double? previousMs, int samples)
        {
            if (samples >= MaxSamples) return "limit";
            if (tracking != TrackingState.Tracking) return "not_tracking";
            if (previousMs.HasValue && nowMs - previousMs.Value < IntervalMs) return "interval";
            return null;
        }

        public bool ShouldAttempt(TrackingState tracking, double nowMs, int samples)
        {
            string reason = SkipReason(tracking, nowMs, lastAttemptMs, samples);
            if (reason == null)
            {
                lastAttemptMs = nowMs;
                return true;
            }
            Skip(reason);
            return false;
        }

        void Skip(string reason) => Skipped[reason] = (Skipped[reason]?.Value<int>() ?? 0) + 1;

        internal void Capture(ARCameraManager camera, DepthCapture depth, TrackingState tracking,
            double nowMs, Vector3 position, Quaternion rotation, JObject configuration)
        {
            if (writer == null || !ShouldAttempt(tracking, nowMs, Samples)) return;
            if (!camera.TryGetIntrinsics(out var intr))
            {
                Skip("intrinsics_unavailable");
                return;
            }

            var source = new Intrinsics(intr.focalLength.x, intr.focalLength.y,
                intr.principalPoint.x, intr.principalPoint.y, intr.resolution.x, intr.resolution.y);
            if (configuration != null &&
                (source.Width != configuration.Value<int>("width") ||
                 source.Height != configuration.Value<int>("height")))
            {
                IntrinsicsMismatch = new JObject
                {
                    ["intrinsics_width"] = source.Width,
                    ["intrinsics_height"] = source.Height,
                    ["configuration_width"] = configuration.Value<int>("width"),
                    ["configuration_height"] = configuration.Value<int>("height"),
                };
            }

            if (!depth.TryRead(out var sample, out var status, out _))
            {
                Skip(status);
                return;
            }

            try
            {
                string stem = (Samples + 1).ToString("D6", CultureInfo.InvariantCulture);
                string line = Line(stem, sample.Width, sample.Height, sample.TimestampNs,
                    position, rotation, tracking, source);
                DepthCapture.WritePair(sessionFolder, Folder, stem, sample.Pixels, sample.Confidence);
                writer.WriteLine(line);
                Samples++;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Skip("write_error");
                try { Dispose(); }
                catch (Exception closeError) when (closeError is IOException)
                { Debug.LogWarning("Depth stream close: " + closeError.Message); }
                Debug.LogWarning("Depth stream: " + e.Message);
            }
        }

        public static string Line(string stem, int width, int height, long timestampNs,
            Vector3 position, Quaternion rotation, TrackingState tracking, Intrinsics source)
        {
            var k = source.RotatedClockwise();
            return new JObject
            {
                ["file"] = $"{Folder}/{stem}.u16",
                ["confidence"] = $"{Folder}/{stem}.c8",
                ["width"] = width,
                ["height"] = height,
                ["t_ns"] = timestampNs,
                ["position"] = new JArray(position.x, position.y, position.z),
                ["rotation_xyzw"] = new JArray(rotation.x, rotation.y, rotation.z, rotation.w),
                ["tracking"] = tracking.ToString(),
                ["K"] = new JObject
                {
                    ["fx"] = k.Fx, ["fy"] = k.Fy, ["cx"] = k.Cx, ["cy"] = k.Cy,
                    ["width"] = k.Width, ["height"] = k.Height,
                },
            }.ToString(Formatting.None);
        }

        public void Dispose()
        {
            var output = writer;
            writer = null;
            output?.Dispose();
        }
    }
}
