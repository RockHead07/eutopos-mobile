using System;
using System.IO;
using System.IO.Compression;
using System.Numerics;
using Eutopos.Core.Capture;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Eutopos.Core.Tests
{
    public sealed class CameraPolicyTests
    {
        readonly CameraOption[] options =
        {
            new CameraOption(1280, 720, 60, "Unknown"),
            new CameraOption(1920, 1080, 30, "Unsupported"),
            new CameraOption(1920, 1080, 60, "Supported"),
            new CameraOption(2560, 1440, 24, "Unknown"),
            new CameraOption(2560, 1440, 30, "Supported"),
        };

        [Test]
        public void DefaultMaxResolutionBeyond1920BreaksTiesOnFps()
        {
            Assert.That(BenchConfig.Default.CameraPolicy, Is.EqualTo("max_res"));
            Assert.That(CameraPolicy.Choose(options, BenchConfig.Default), Is.EqualTo(4));
        }

        [TestCase("arcore_default", -1)]
        [TestCase("legacy_1920", 1)]
        [TestCase("prefer_fps", 2)]
        [TestCase("max_res", 4)]
        public void BenchPolicySelectsOriginalIndexOrLeavesArcoreUntouched(string policy, int index)
        {
            var bench = BenchConfig.Parse("{\"camera_policy\":\"" + policy + "\"}");
            Assert.That(CameraPolicy.Choose(options, bench), Is.EqualTo(index));
            Assert.That((string)JObject.Parse(bench.DiagnosticLine())["camera_policy"], Is.EqualTo(policy));
        }

        [TestCase("max_res", 1920, 2)]
        [TestCase("legacy_1920", 1280, 0)]
        [TestCase("prefer_fps", 1280, 0)]
        [TestCase("max_res", 640, -1)]
        public void ExplicitLimitFiltersCandidates(string policy, int cap, int expected)
        {
            var cfg = BenchConfig.Parse($"{{\"camera_policy\":\"{policy}\",\"camera_max_long_side\":{cap}}}");
            Assert.That(CameraPolicy.Choose(options, cfg), Is.EqualTo(expected));
        }

        [Test]
        public void PixelCountWinsAndUnknownFpsDoesNotBeatKnownFps()
        {
            var choices = new[] { new CameraOption(2200, 800, 60, "Unknown"),
                new CameraOption(1920, 1080, null, "Unknown"), new CameraOption(1920, 1080, 30, "Unknown") };
            Assert.That(CameraPolicy.Choose(choices, BenchConfig.Default), Is.EqualTo(2));
            Assert.That(CameraPolicy.Choose(Array.Empty<CameraOption>(), BenchConfig.Default), Is.EqualTo(-1));
        }

        [Test]
        public void SelectionSnapshotSurvivesReopeningAndIsEmbeddedInMapOnly()
        {
            var json = CameraPolicy.Describe(options, options[0], options[4], BenchConfig.Default);
            var row = JObject.Parse(json);
            Assert.That((string)row["event"], Is.EqualTo("camera_configs"));
            Assert.That(((JArray)row["available"]).Count, Is.EqualTo(5));
            Assert.That((int)row["default"]["width"], Is.EqualTo(1280));
            Assert.That((int)row["selected"]["height"], Is.EqualTo(1440));
            Assert.That((int)row["selected"]["framerate"], Is.EqualTo(30));
            Assert.That((string)row["selected"]["depth_sensor"], Is.EqualTo("Supported"));
            string root = Path.Combine(Path.GetTempPath(), "camera-test-" + Guid.NewGuid().ToString("N"));
            try
            {
                var s = CaptureSession.Create(root, "Map", "map", DateTime.UtcNow);
                CameraPolicy.Remember(s, json);
                s.Add("peta", new byte[] { 0xff, 0xd8, 0xff, 0xd9 }, new FrameRecord
                {
                    Rotation = Quaternion.Identity, Tracking = "Tracking",
                    K = new Intrinsics(1, 1, 1, 1, 2, 2),
                });
                s = CaptureSession.Open(s.Dir);
                CameraPolicy.Remember(s, "{}");
                Assert.That(CameraPolicy.ForPackage(s, "uji"), Is.EqualTo("{}"));
                string zip = FramePackage.PrepareForUpload(s, "peta", "{}", CameraPolicy.ForPackage(s, "peta"));
                using var archive = ZipFile.OpenRead(zip);
                using var reader = new StreamReader(archive.GetEntry("configs.json").Open());
                Assert.That(reader.ReadToEnd(), Is.EqualTo(json));
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        }

        [Test]
        public void RejectedSelectionRecordsActualCameraInsteadOfRequestedOne()
        {
            int reads = 0;
            string json = CameraPolicy.Apply(options, BenchConfig.Default, () => options[reads++],
                index => throw new InvalidOperationException());
            var row = JObject.Parse(json);
            Assert.That((string)row["error"], Is.EqualTo("InvalidOperationException"));
            Assert.That(reads, Is.EqualTo(2));
            Assert.That((int)row["selected"]["width"], Is.EqualTo(1920));
            Assert.That((int)row["default"]["width"], Is.EqualTo(1280));
        }

        [Test]
        public void SavedShotIncludesJpegByteCount()
        {
            var shot = JObject.Parse(CapturePerf.ShotLine(1, 1, 1, 1, 1, 1, 12345));
            Assert.That((int)shot["jpeg_bytes"], Is.EqualTo(12345));
        }
    }
}
