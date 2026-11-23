using System.Linq;
using Eutopos.Core;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.XR.ARSubsystems;

namespace Eutopos.Spike.Tests
{
    public sealed class DepthStreamTests
    {
        [Test]
        public void SamplingRequiresTrackingAndAtLeast150Milliseconds()
        {
            Assert.That(DepthStream.SkipReason(TrackingState.Limited, 500, null, 0), Is.EqualTo("not_tracking"));
            Assert.That(DepthStream.SkipReason(TrackingState.Tracking, 0, null, 0), Is.Null);
            Assert.That(DepthStream.SkipReason(TrackingState.Tracking, 249, 100, 1), Is.EqualTo("interval"));
            Assert.That(DepthStream.SkipReason(TrackingState.Tracking, 250, 100, 1), Is.Null);
        }

        [Test]
        public void LimitCountsSkippedFramesWithoutAddingSamples()
        {
            Assert.That(DepthStream.SkipReason(TrackingState.Tracking, 500, 0, 2999), Is.Null);
            using var stream = new DepthStream();
            Assert.That(stream.ShouldAttempt(TrackingState.Tracking, 500, 3000), Is.False);
            Assert.That(stream.ShouldAttempt(TrackingState.Limited, 650, 3000), Is.False);
            Assert.That(stream.Skipped.Value<int>("limit"), Is.EqualTo(2));
            Assert.That(stream.Samples, Is.Zero);
        }

        [Test]
        public void StreamRowUsesExactFieldsAndTheSameRotatedIntrinsicsAsPhotoCapture()
        {
            var intr = new Intrinsics(921, 932, 623, 351, 1280, 720);
            var expected = intr.ScaledTo(1280, 720).RotatedClockwise();
            string line = DepthStream.Line(
                "000007", 160, 90, 9876543210L, new Vector3(1, 2, 3),
                new Quaternion(0, 0.6f, 0, 0.8f), TrackingState.Tracking, intr);
            var row = JObject.Parse(line);
            Assert.That(row.Properties().Select(p => p.Name), Is.EquivalentTo(
                new[] { "file", "confidence", "width", "height", "t_ns", "position", "rotation_xyzw", "tracking", "K" }));
            Assert.That(row.Value<string>("file"), Is.EqualTo("depth_stream/000007.u16"));
            Assert.That(row.Value<string>("confidence"), Is.EqualTo("depth_stream/000007.c8"));
            Assert.That(row.Value<int>("width"), Is.EqualTo(160));
            Assert.That(row.Value<int>("height"), Is.EqualTo(90));
            Assert.That(row.Value<long>("t_ns"), Is.EqualTo(9876543210L));
            Assert.That(row["position"].ToObject<float[]>(), Is.EqualTo(new[] { 1f, 2f, 3f }));
            Assert.That(row["rotation_xyzw"].ToObject<float[]>(), Is.EqualTo(new[] { 0f, 0.6f, 0f, 0.8f }));
            Assert.That(row.Value<string>("tracking"), Is.EqualTo("Tracking"));
            var k = (JObject)row["K"];
            Assert.That(k.Properties().Select(p => p.Name), Is.EquivalentTo(
                new[] { "fx", "fy", "cx", "cy", "width", "height" }));
            Assert.That(k.Value<float>("fx"), Is.EqualTo(expected.Fx));
            Assert.That(k.Value<float>("fy"), Is.EqualTo(expected.Fy));
            Assert.That(k.Value<float>("cx"), Is.EqualTo(expected.Cx));
            Assert.That(k.Value<float>("cy"), Is.EqualTo(expected.Cy));
            Assert.That(k.Value<int>("width"), Is.EqualTo(expected.Width));
            Assert.That(k.Value<int>("height"), Is.EqualTo(expected.Height));
        }
    }
}
