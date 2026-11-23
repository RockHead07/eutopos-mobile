using System;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace Eutopos.Spike
{
    public static class DepthFields
    {
        public static string Line(string photoLine, string stem = null, int width = 0,
            int height = 0, long depthNs = 0, long photoNs = 0)
        {
            var row = JObject.Parse(photoLine);
            row["depth"] = stem == null ? JValue.CreateNull() : new JObject
            {
                ["file"] = $"depth/{stem}.u16",
                ["confidence"] = $"depth/{stem}.c8",
                ["width"] = width,
                ["height"] = height,
                ["t_ns"] = depthNs,
                ["dt_ms"] = (depthNs - photoNs) / 1e6,
            };
            return row.ToString(Formatting.None);
        }

        // Android targets little-endian ARM64. Preserve raw byte order and strip sensor padding.
        public static byte[] PackPlane(byte[] source, int width, int height, int rowStride,
            int pixelStride, int sampleBytes)
        {
            if (width <= 0 || height <= 0 || sampleBytes <= 0 || pixelStride < sampleBytes)
                throw new ArgumentException("Invalid depth plane dimensions or strides");
            int rowBytes = checked((width - 1) * pixelStride + sampleBytes);
            if (rowStride < rowBytes ||
                source.Length < checked((height - 1) * rowStride + rowBytes))
                throw new ArgumentException("Truncated depth plane");

            var packed = new byte[checked(width * height * sampleBytes)];
            for (int y = 0; y < height; y++)
            {
                if (pixelStride == sampleBytes)
                    Buffer.BlockCopy(source, y * rowStride, packed, y * width * sampleBytes, rowBytes);
                else
                    for (int x = 0; x < width; x++)
                        Buffer.BlockCopy(source, y * rowStride + x * pixelStride, packed,
                            (y * width + x) * sampleBytes, sampleBytes);
            }
            return packed;
        }
    }

    sealed class DepthCapture
    {
        readonly AROcclusionManager manager;

        public DepthCapture(AROcclusionManager manager)
        {
            this.manager = manager;
            if (manager == null) return;
            manager.requestedEnvironmentDepthMode = EnvironmentDepthMode.Best;
            manager.environmentDepthTemporalSmoothingRequested = false;
            manager.requestedOcclusionPreferenceMode = OcclusionPreferenceMode.NoOcclusion;
        }

        public Supported Support => manager?.descriptor?.environmentDepthImageSupported
            ?? Supported.Unknown;

        public bool SmoothingEnabled => manager != null && manager.environmentDepthTemporalSmoothingEnabled;

        public void RequestSmoothing(bool enabled)
        {
            if (manager != null) manager.environmentDepthTemporalSmoothingRequested = enabled;
        }

        public JObject Configuration(bool smoothingObserved) => new JObject
        {
            ["supported"] = Support.ToString(),
            ["mode_requested"] = EnvironmentDepthMode.Best.ToString(),
            ["temporal_smoothing"] = smoothingObserved,
        };

        public string Capture(string photoLine, string session, string stem, long photoNs,
            out string status, out string unexpectedFormat)
        {
            if (!TryRead(out var sample, out status, out unexpectedFormat))
                return DepthFields.Line(photoLine);
            try
            {
                string line = DepthFields.Line(photoLine, stem, sample.Width, sample.Height,
                    sample.TimestampNs, photoNs);
                WritePair(session, "depth", stem, sample.Pixels, sample.Confidence);
                return line;
            }
            catch (Exception e)
            {
                status = "capture_error";
                Debug.LogWarning("Depth spike: " + e.Message);
                return DepthFields.Line(photoLine);
            }
        }

        internal readonly struct Sample
        {
            public readonly int Width, Height;
            public readonly long TimestampNs;
            public readonly byte[] Pixels, Confidence;

            public Sample(int width, int height, long timestampNs, byte[] pixels, byte[] confidence)
            {
                Width = width;
                Height = height;
                TimestampNs = timestampNs;
                Pixels = pixels;
                Confidence = confidence;
            }
        }

        internal bool TryRead(out Sample sample, out string status, out string unexpectedFormat)
        {
            sample = default;
            unexpectedFormat = null;
            try
            {
                if (Support != Supported.Unsupported && manager != null &&
                    manager.TryAcquireEnvironmentDepthCpuImage(out var depth))
                {
                    using (depth)
                    {
                        if (depth.format != XRCpuImage.Format.DepthUint16)
                        {
                            unexpectedFormat = depth.format.ToString();
                            status = "unsupported_depth_format";
                        }
                        else if (manager.TryAcquireEnvironmentDepthConfidenceCpuImage(out var quality))
                        {
                            using (quality)
                            {
                                if (quality.format != XRCpuImage.Format.OneComponent8)
                                {
                                    unexpectedFormat = quality.format.ToString();
                                    status = "unsupported_confidence_format";
                                }
                                else if (quality.width != depth.width || quality.height != depth.height)
                                    status = "confidence_size_mismatch";
                                else
                                {
                                    var pixels = Pack(depth, 2);
                                    var confidence = Pack(quality, 1);
                                    long stamp = checked((long)Math.Round(depth.timestamp * 1e9));
                                    sample = new Sample(depth.width, depth.height, stamp, pixels, confidence);
                                    status = "captured";
                                    return true;
                                }
                            }
                        }
                        else status = "confidence_unavailable";
                    }
                }
                else status = Support == Supported.Unsupported ? "unsupported" : "depth_unavailable";
            }
            catch (Exception e)
            {
                status = "capture_error";
                Debug.LogWarning("Depth spike: " + e.Message);
            }
            return false;
        }

        static byte[] Pack(XRCpuImage image, int sampleBytes)
        {
            var plane = image.GetPlane(0);
            return DepthFields.PackPlane(plane.data.ToArray(), image.width, image.height,
                plane.rowStride, plane.pixelStride, sampleBytes);
        }

        internal static void WritePair(string session, string folder, string stem,
            byte[] pixels, byte[] confidence)
        {
            string directory = Path.Combine(session, folder);
            Directory.CreateDirectory(directory);
            string depthPath = Path.Combine(directory, stem + ".u16");
            string confidencePath = Path.Combine(directory, stem + ".c8");
            try
            {
                File.WriteAllBytes(depthPath, pixels);
                File.WriteAllBytes(confidencePath, confidence);
            }
            catch
            {
                File.Delete(depthPath);
                File.Delete(confidencePath);
                throw;
            }
        }
    }
}
