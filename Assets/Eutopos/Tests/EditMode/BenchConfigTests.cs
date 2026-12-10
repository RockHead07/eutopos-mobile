using System;
using System.IO;
using Eutopos.Core.Capture;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Eutopos.Core.Tests
{
    public sealed class BenchConfigTests
    {
        [Test]
        public void BenchConfig_MissingFile_AllDefaults()
        {
            string missingPath = Path.Combine(Path.GetTempPath(), "eutopos-missing-" + Guid.NewGuid().ToString("N") + ".json");
            string warning = null;
            var cfg = BenchConfig.Load(missingPath, msg => warning = msg);

            Assert.That(cfg.HudLite, Is.False);
            Assert.That(cfg.PointsOverlay, Is.True);
            Assert.That(cfg.FrustumOverlay, Is.True);
            Assert.That(cfg.EncodeOnMain, Is.False);
            Assert.That(cfg.CameraMaxLongSide, Is.EqualTo(0));
            Assert.That(cfg.LoadedFromFile, Is.False);
            Assert.That(warning, Is.Null);
        }

        [Test]
        public void BenchConfig_ParsesAllKeys()
        {
            const string json = @"{
                ""hud_lite"": true,
                ""points_overlay"": false,
                ""frustum_overlay"": false,
                ""encode_on_main"": true,
                ""camera_max_long_side"": 1280
            }";
            string warning = null;
            var cfg = BenchConfig.Parse(json, msg => warning = msg);

            Assert.That(cfg.HudLite, Is.True);
            Assert.That(cfg.PointsOverlay, Is.False);
            Assert.That(cfg.FrustumOverlay, Is.False);
            Assert.That(cfg.EncodeOnMain, Is.True);
            Assert.That(cfg.CameraMaxLongSide, Is.EqualTo(1280));
            Assert.That(warning, Is.Null);

            var line = JObject.Parse(cfg.DiagnosticLine());
            Assert.That(line.Value<string>("event"), Is.EqualTo("bench"));
            Assert.That(line.Value<bool>("hud_lite"), Is.True);
            Assert.That(line.Value<bool>("points_overlay"), Is.False);
            Assert.That(line.Value<bool>("frustum_overlay"), Is.False);
            Assert.That(line.Value<bool>("encode_on_main"), Is.True);
            Assert.That(line.Value<int>("camera_max_long_side"), Is.EqualTo(1280));
        }

        [Test]
        public void BenchConfig_Malformed_FallsBackToDefaults()
        {
            string warning = null;
            var cfg = BenchConfig.Parse("{broken json", msg => warning = msg);

            Assert.That(cfg.HudLite, Is.False);
            Assert.That(cfg.PointsOverlay, Is.True);
            Assert.That(cfg.FrustumOverlay, Is.True);
            Assert.That(cfg.EncodeOnMain, Is.False);
            Assert.That(cfg.CameraMaxLongSide, Is.EqualTo(0));
            Assert.That(warning, Is.Not.Null.And.Not.Empty);
        }

        [Test]
        public void BenchConfig_UnknownKey_Ignored()
        {
            const string json = @"{""hud_lite"": true, ""mystery_toggle"": 99}";
            string warning = null;
            var cfg = BenchConfig.Parse(json, msg => warning = msg);

            Assert.That(cfg.HudLite, Is.True);
            Assert.That(cfg.PointsOverlay, Is.True);
            Assert.That(cfg.FrustumOverlay, Is.True);
            Assert.That(cfg.EncodeOnMain, Is.False);
            Assert.That(cfg.CameraMaxLongSide, Is.EqualTo(0));
            Assert.That(warning, Is.Not.Null.And.Not.Empty);
        }
    }
}
