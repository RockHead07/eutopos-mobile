using System.Collections.Generic;
using System.IO;
using System.Linq;
using Eutopos.Core.Capture;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Eutopos.Core.Tests
{
    public sealed class CapturePerfTests
    {
        [Test]
        public void FrameStatsSummarizesPercentiles()
        {
            var samples = Enumerable.Range(1, 100).Reverse().Select(value => (float)value).ToList();
            Assert.That(CapturePerf.FrameStats(samples), Is.EqualTo((50f, 95f, 100f)));
        }

        [Test]
        public void FrameStatsEmptyIsNull()
        {
            Assert.That(CapturePerf.FrameStats(new List<float>()), Is.Null);
        }

        [Test]
        public void PerfLineHasAllFields()
        {
            var frame = JObject.Parse(CapturePerf.FrameLine(5, 10, 2, true, 1, (50f, 95f, 100f), 2L << 20, 4L << 20, 3, -1));
            Assert.That(frame.Properties().Select(p => p.Name), Is.EquivalentTo(new[]
            {
                "t_s", "photos", "segment", "tracking", "losses", "frame_ms_p50", "frame_ms_p95", "frame_ms_max",
                "mono_used_mb", "mono_heap_mb", "gc_count", "thermal"
            }));
            Assert.That(frame.Value<double>("mono_used_mb"), Is.EqualTo(2.0));
            Assert.That(frame.Value<int>("thermal"), Is.EqualTo(-1));
            var shot = JObject.Parse(CapturePerf.ShotLine(10, 1, 2, 3, 4, 11));
            Assert.That(shot.Properties().Select(p => p.Name), Is.EquivalentTo(new[]
            {
                "shot", "convert_ms", "rotate_ms", "encode_ms", "save_ms", "main_ms"
            }));
            Assert.That(shot.Value<double>("main_ms"), Is.EqualTo(11.0));
        }

        [Test]
        public void CameraGaps_CountsGapsAboveThreshold()
        {
            long[] timestampsNs = { 0L, 33_000_000L, 66_000_000L, 200_000_000L, 233_000_000L };
            var result = CapturePerf.CameraGaps(timestampsNs, 50.0);
            Assert.That(result.Count, Is.EqualTo(1));
            Assert.That(result.MaxMs, Is.EqualTo(134.0).Within(1e-6));
        }

        [Test]
        public void StallLine_HasEventAndFields()
        {
            var json = JObject.Parse(CapturePerf.StallLine(
                seconds: 12.5,
                frameMs: 245.5f,
                photos: 42,
                encodeInFlight: true,
                pointCount: 1200,
                frustumCount: 40,
                tracking: true,
                thermal: 3));
            Assert.That(json.Value<string>("event"), Is.EqualTo("stall"));
            Assert.That(json.Properties().Select(p => p.Name), Is.EquivalentTo(new[]
            {
                "event", "t_s", "frame_ms", "photos", "encode_in_flight",
                "point_count", "frustum_count", "tracking", "thermal"
            }));
            Assert.That(json.Value<double>("t_s"), Is.EqualTo(12.5));
            Assert.That(json.Value<float>("frame_ms"), Is.EqualTo(245.5f));
            Assert.That(json.Value<int>("photos"), Is.EqualTo(42));
            Assert.That(json.Value<bool>("encode_in_flight"), Is.True);
            Assert.That(json.Value<int>("point_count"), Is.EqualTo(1200));
            Assert.That(json.Value<int>("frustum_count"), Is.EqualTo(40));
            Assert.That(json.Value<bool>("tracking"), Is.True);
            Assert.That(json.Value<int>("thermal"), Is.EqualTo(3));
        }

        [Test]
        public void TrackingLossLine_KeepsReason()
        {
            var json = JObject.Parse(CapturePerf.TrackingLossLine(
                seconds: 211.2,
                reason: "ExcessiveMotion",
                photos: 221,
                thermal: 3,
                lastFrameMs: 587.0f));
            Assert.That(json.Value<string>("event"), Is.EqualTo("tracking_lost"));
            Assert.That(json.Value<string>("reason"), Is.EqualTo("ExcessiveMotion"));
            Assert.That(json.Value<int>("photos"), Is.EqualTo(221));
            Assert.That(json.Value<int>("thermal"), Is.EqualTo(3));
            Assert.That(json.Value<float>("last_frame_ms"), Is.EqualTo(587.0f));
        }

        [Test]
        public void PerfWindow_MissingTimings_SerializesNull()
        {
            var window = new FrameWindow
            {
                FrameMs = (33.3f, 34.0f, 35.1f),
                CpuMainMs = (10.0f, 12.0f, 15.0f),
                CpuRenderMs = (5.0f, 6.0f, 7.0f),
                GpuMs = null,
                CameraGapCount50Ms = 1,
                CameraGapMaxMs = 134.0,
            };
            var json = JObject.Parse(CapturePerf.WindowLine(
                seconds: 1.0,
                photos: 5,
                segment: 0,
                tracking: true,
                losses: 0,
                window: window,
                thermal: 2,
                thermalHeadroom: -1f));
            Assert.That(json["gpu_ms_p50"]?.Type, Is.EqualTo(JTokenType.Null));
            Assert.That(json["gpu_ms_p95"]?.Type, Is.EqualTo(JTokenType.Null));
            Assert.That(json["gpu_ms_max"]?.Type, Is.EqualTo(JTokenType.Null));
            Assert.That(json.Value<float>("cpu_main_ms_p50"), Is.EqualTo(10.0f));
            Assert.That(json.Value<float>("cpu_render_ms_p95"), Is.EqualTo(6.0f));
            Assert.That(json.Value<int>("camera_gap_count_50ms"), Is.EqualTo(1));
            Assert.That(json.Value<double>("camera_gap_max_ms"), Is.EqualTo(134.0));
            Assert.That(json.Value<float>("thermal_headroom"), Is.EqualTo(-1f));
        }

        [Test]
        public void PerfLog_WriteFailure_DoesNotThrow()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "eutopos-perflog-" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                // Arahkan jalur tulis ke direktori yang sudah ada agar File.AppendAllText gagal.
                string warning = null;
                var writer = new PerfLogWriter(tempDir, msg => warning = msg);
                Assert.DoesNotThrow(() =>
                {
                    writer.Enqueue("{\"event\":\"stall\"}");
                    writer.FlushBlocking();
                    writer.Enqueue("{\"event\":\"stall\"}");
                    writer.FlushBlocking();
                });
                Assert.That(writer.Failed, Is.True);
                Assert.That(warning, Is.Not.Null.And.Not.Empty);
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        [Test]
        public void FeatureResetLineMarksStartOfNewHistory()
        {
            string raw = CapturePerf.FeatureResetLine(121.5);
            var json = JObject.Parse(raw);
            Assert.That(json.Properties().Select(p => p.Name), Is.EquivalentTo(new[] { "event", "t_s" }));
            Assert.That(json.Value<string>("event"), Is.EqualTo("feature_reset"));
            Assert.That(json.Value<double>("t_s"), Is.EqualTo(121.5));
        }

        [Test]
        public void FeaturesLine_HasEventAndFields()
        {
            var raw = CapturePerf.FeaturesLine(15.25, new FeatureWindow(30, 4, 12, 21, 0.25, 0.75),
                1.4f, false, "InsufficientFeatures", 29, 2);
            TestContext.Out.WriteLine("EXAMPLE_FEATURES=" + raw);
            var json = JObject.Parse(raw);
            Assert.That(json.Properties().Select(p => p.Name), Is.EquivalentTo(new[]
            {
                "event", "t_s", "frames", "points_min", "points_p50", "points_max", "below_floor_ratio",
                "near_ratio", "camera_y", "tracking", "not_tracking_reason", "photos", "segment"
            }));
            Assert.That(json.Value<string>("event"), Is.EqualTo("features"));
            Assert.That(json.Value<double>("t_s"), Is.EqualTo(15.25));
            Assert.That(json.Value<int>("frames"), Is.EqualTo(30));
            Assert.That(json.Value<int>("points_min"), Is.EqualTo(4));
            Assert.That(json.Value<int>("points_p50"), Is.EqualTo(12));
            Assert.That(json.Value<int>("points_max"), Is.EqualTo(21));
            Assert.That(json.Value<double>("below_floor_ratio"), Is.EqualTo(0.25));
            Assert.That(json.Value<double>("near_ratio"), Is.EqualTo(0.75));
            Assert.That(json.Value<float>("camera_y"), Is.EqualTo(1.4f).Within(1e-4f));
            Assert.That(json.Value<bool>("tracking"), Is.False);
            Assert.That(json.Value<string>("not_tracking_reason"), Is.EqualTo("InsufficientFeatures"));
            Assert.That(json.Value<int>("photos"), Is.EqualTo(29));
            Assert.That(json.Value<int>("segment"), Is.EqualTo(2));
        }

        [Test]
        public void CorrectionLine_NoPriorMeasurementIsNull()
        {
            var json = JObject.Parse(CapturePerf.CorrectionLine(1, 2, 3, 4, 5, 0, null, null, 1.2f));
            Assert.That(json["points_p50_before"]?.Type, Is.EqualTo(JTokenType.Null));
            Assert.That(json["camera_y_before"]?.Type, Is.EqualTo(JTokenType.Null));
            Assert.That(json.Value<float>("camera_y_after"), Is.EqualTo(1.2f).Within(1e-4f));
        }

        [Test]
        public void CorrectionLine_HasEventAndFields()
        {
            string raw = CapturePerf.CorrectionLine(
                seconds: 151.25,
                jumpM: 1.42f,
                yawDeg: 8.5f,
                photos: 140,
                segment: 1,
                thermal: 2,
                pointsP50Before: 12,
                cameraYBefore: 1.4f,
                cameraYAfter: 1.68f);
            TestContext.Out.WriteLine("EXAMPLE_CORRECTION=" + raw);
            var json = JObject.Parse(raw);
            Assert.That(json.Value<string>("event"), Is.EqualTo("correction"));
            Assert.That(json.Properties().Select(p => p.Name), Is.EquivalentTo(new[]
            {
                "event", "t_s", "jump_m", "yaw_deg", "photos", "segment", "thermal",
                "points_p50_before", "camera_y_before", "camera_y_after"
            }));
            Assert.That(json.Value<double>("t_s"), Is.EqualTo(151.25));
            Assert.That(json.Value<float>("jump_m"), Is.EqualTo(1.42f).Within(1e-4f));
            Assert.That(json.Value<float>("yaw_deg"), Is.EqualTo(8.5f).Within(1e-4f));
            Assert.That(json.Value<int>("photos"), Is.EqualTo(140));
            Assert.That(json.Value<int>("segment"), Is.EqualTo(1));
            Assert.That(json.Value<int>("thermal"), Is.EqualTo(2));
            Assert.That(json.Value<int>("points_p50_before"), Is.EqualTo(12));
            Assert.That(json.Value<float>("camera_y_before"), Is.EqualTo(1.4f).Within(1e-4f));
            Assert.That(json.Value<float>("camera_y_after"), Is.EqualTo(1.68f).Within(1e-4f));
        }

        [Test]
        public void AnchorsLine_HasEventAndFields()
        {
            string raw = CapturePerf.AnchorsLine(
                seconds: 152.0,
                count: 12,
                tracking: 11,
                dispMedianM: 0.42f,
                dispMaxM: 0.95f,
                dispMaxDeg: 4.1f);
            TestContext.Out.WriteLine("EXAMPLE_ANCHORS=" + raw);
            var json = JObject.Parse(raw);
            Assert.That(json.Value<string>("event"), Is.EqualTo("anchors"));
            Assert.That(json.Properties().Select(p => p.Name), Is.EquivalentTo(new[]
            {
                "event", "t_s", "count", "tracking", "disp_median_m", "disp_max_m", "disp_max_deg"
            }));
            Assert.That(json.Value<double>("t_s"), Is.EqualTo(152.0));
            Assert.That(json.Value<int>("count"), Is.EqualTo(12));
            Assert.That(json.Value<int>("tracking"), Is.EqualTo(11));
            Assert.That(json.Value<float>("disp_median_m"), Is.EqualTo(0.42f).Within(1e-4f));
            Assert.That(json.Value<float>("disp_max_m"), Is.EqualTo(0.95f).Within(1e-4f));
            Assert.That(json.Value<float>("disp_max_deg"), Is.EqualTo(4.1f).Within(1e-4f));
        }

        [Test]
        public void AnchorUpdateLine_HasEventAndFields()
        {
            string raw = CapturePerf.AnchorUpdateLine(
                seconds: 151.3,
                moved: 6,
                maxM: 0.88f);
            TestContext.Out.WriteLine("EXAMPLE_ANCHOR_UPDATE=" + raw);
            var json = JObject.Parse(raw);
            Assert.That(json.Value<string>("event"), Is.EqualTo("anchor_update"));
            Assert.That(json.Properties().Select(p => p.Name), Is.EquivalentTo(new[]
            {
                "event", "t_s", "moved", "max_m"
            }));
            Assert.That(json.Value<double>("t_s"), Is.EqualTo(151.3));
            Assert.That(json.Value<int>("moved"), Is.EqualTo(6));
            Assert.That(json.Value<float>("max_m"), Is.EqualTo(0.88f).Within(1e-4f));
        }
    }
}
