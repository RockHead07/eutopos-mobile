using System.IO;
using Eutopos.App;
using Eutopos.Core;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.XR.ARSubsystems;

namespace Eutopos.Spike.Tests
{
    public sealed class CaptureDiagnosticsTests
    {
        [Test]
        public void JumpStartsOneSegmentAndWaitsForAnOrdinarySample()
        {
            var continuity = new PoseContinuity();
            Assert.That(continuity.Observe(Vector3.zero, 1, true), Is.True);
            Assert.That(continuity.Observe(Vector3.right * 2.8f, 1.53, true), Is.False);
            Assert.That(continuity.Segment, Is.EqualTo(1));
            Assert.That(continuity.Observe(Vector3.right * 2.82f, 1.56, true), Is.True);
            Assert.That(continuity.Segment, Is.EqualTo(1));
        }

        [Test]
        public void TrackingLossSplitsOnlyOnceAndRecoveryNeedsASecondSample()
        {
            var continuity = new PoseContinuity();
            continuity.Observe(Vector3.zero, 1, true);
            Assert.That(continuity.Observe(Vector3.zero, 1.1, false), Is.False);
            Assert.That(continuity.Observe(Vector3.zero, 1.2, false), Is.False);
            Assert.That(continuity.Observe(Vector3.one, 1.3, true), Is.False);
            Assert.That(continuity.Observe(Vector3.one, 1.4, true), Is.True);
            Assert.That(continuity.Segment, Is.EqualTo(1));
        }

        [Test]
        public void OrdinaryStepsDoNotSplitOrWait()
        {
            var continuity = new PoseContinuity();
            continuity.Observe(Vector3.zero, 1, true);
            Assert.That(continuity.Observe(Vector3.right * 0.4f, 1.64, true), Is.True);
            Assert.That(continuity.Segment, Is.Zero);
        }

        [Test]
        public void OverlapNeedsDistributedTextureAndAllowsSmallTranslation()
        {
            var texture = new byte[64 * 64];
            new System.Random(17).NextBytes(texture);
            var shifted = new byte[texture.Length];
            for (int y = 0; y < 64; y++)
                for (int x = 4; x < 64; x++)
                    shifted[y * 64 + x] = texture[y * 64 + x - 4];

            Assert.That(FrameOverlap.Estimate(texture, shifted), Is.EqualTo(OverlapResult.Overlap));
            Assert.That(FrameOverlap.Estimate(texture, new byte[texture.Length]), Is.EqualTo(OverlapResult.WeakTexture));
            new System.Random(31).NextBytes(shifted);
            Assert.That(FrameOverlap.Estimate(texture, shifted), Is.EqualTo(OverlapResult.WeakOverlap));
        }

        [Test]
        public void FrameLineCarriesDiagnosticsWithExistingPositionAndK()
        {
            var frame = new CapturedFrame
            {
                CamPosU = new Vector3(1, 2, 3), CamRotU = Quaternion.identity,
                K = new Intrinsics(200, 201, 100, 101, 250, 300),
                TimestampNs = 123, CpuTimestampS = 0.1, PoseSampleRealtimeS = 5.2,
            };
            var result = JObject.Parse(Keyframes.FrameLine("000001.jpg", frame, TrackingState.Tracking, 2, false));
            Assert.That((int)result["pose_segment"], Is.EqualTo(2));
            Assert.That((bool)result["pose_trusted"], Is.False);
            Assert.That((double)result["cpu_image_timestamp_s"], Is.EqualTo(0.1));
            Assert.That((double)result["pose_sample_realtime_s"], Is.EqualTo(5.2));
            Assert.That((int)result["K"]["width"], Is.EqualTo(250));
            Assert.That((int)result["position"][1], Is.EqualTo(2));
        }

        [Test]
        public void QueryReplayStoresExactBytesAndPairsOutcomeWithRequest()
        {
            string folder = Path.Combine(Path.GetTempPath(), System.Guid.NewGuid().ToString("N"));
            try
            {
                var replay = new QueryReplay(folder, 1);
                var frame = new CapturedFrame { Jpeg = new byte[] { 1, 2, 3 }, K = new Intrinsics(201, 202, 40, 50, 80, 100) };
                var file = replay.Record(frame, "button", "P1");
                Assert.That(replay.Record(frame, "timer", null), Is.Null);
                replay.Complete(file, new LocalizeResult { Status = VpsStatus.Failed, Inliers = 29, MapVersion = 5 }, 1.25f,
                    "rejected", "few_inliers");
                Assert.That(File.ReadAllBytes(Path.Combine(folder, file)), Is.EqualTo(frame.Jpeg));
                var lines = File.ReadAllLines(Path.Combine(folder, "queries.jsonl"));
                var request = JObject.Parse(lines[0]);
                var response = JObject.Parse(lines[1]);
                Assert.That((string)request["point"], Is.EqualTo("P1"));
                Assert.That((string)request["multipart"]["fx"], Is.EqualTo("201"));
                Assert.That((string)response["file"], Is.EqualTo(file));
                Assert.That((int)response["inliers"], Is.EqualTo(29));
                Assert.That((int)response["map_version"], Is.EqualTo(5));
                Assert.That((string)response["decision"], Is.EqualTo("rejected"));
            }
            finally
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }
    }
}
