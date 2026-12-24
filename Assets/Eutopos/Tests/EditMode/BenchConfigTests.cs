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
            Assert.That(cfg.FeatureHintMinPoints, Is.Zero);
            Assert.That(cfg.LinkGuard, Is.True);
            Assert.That(cfg.SwingGuide, Is.True);
            Assert.That(cfg.TestGuide, Is.True);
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

        [TestCase("{\"feature_hint_min_points\":18}", 18)]
        [TestCase("{}", 0)]
        [TestCase("{\"feature_hint_min_points\":-3}", 0)]
        [TestCase("{\"hud_lite\":true,\"feature_hint_min_points\":\"18\"}", 0)]
        [TestCase("{\"feature_hint_min_points\":1.5}", 0)]
        [TestCase("{\"feature_hint_min_points\":999999999999999999999999}", 0)]
        public void FeatureHintMinPointsRequiresAnInteger(string json, int expected)
        {
            var config = BenchConfig.Parse(json);
            Assert.That(config.FeatureHintMinPoints, Is.EqualTo(expected));
            Assert.That(JObject.Parse(config.DiagnosticLine()).Value<int>("feature_hint_min_points"), Is.EqualTo(expected));
            if (json.Contains("hud_lite")) Assert.That(config.HudLite, Is.True);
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

        [Test]
        public void BenchConfig_LinkGuardToggle()
        {
            var disabled = BenchConfig.Parse("{\"link_guard\":false}");
            Assert.That(disabled.LinkGuard, Is.False);
            Assert.That(JObject.Parse(disabled.DiagnosticLine()).Value<bool>("link_guard"), Is.False);

            string warn = null;
            var invalid = BenchConfig.Parse("{\"link_guard\":\"no\"}", msg => warn = msg);
            Assert.That(invalid.LinkGuard, Is.True);
            Assert.That(warn, Is.Not.Null.And.Not.Empty);
        }

        [Test]
        public void BenchConfig_SwingGuideToggle()
        {
            var disabled = BenchConfig.Parse("{\"swing_guide\":false}");
            Assert.That(disabled.SwingGuide, Is.False);
            Assert.That(JObject.Parse(disabled.DiagnosticLine()).Value<bool>("swing_guide"), Is.False);

            string warn = null;
            var invalid = BenchConfig.Parse("{\"swing_guide\":1}", msg => warn = msg);
            Assert.That(invalid.SwingGuide, Is.True);
            Assert.That(warn, Is.Not.Null.And.Not.Empty);
        }

        [Test]
        public void BenchConfig_TestGuideToggle()
        {
            var disabled = BenchConfig.Parse("{\"test_guide\":false}");
            Assert.That(disabled.TestGuide, Is.False);
            Assert.That(JObject.Parse(disabled.DiagnosticLine()).Value<bool>("test_guide"), Is.False);

            string warn = null;
            var invalid = BenchConfig.Parse("{\"test_guide\":\"yes\"}", msg => warn = msg);
            Assert.That(invalid.TestGuide, Is.True);
            Assert.That(warn, Is.Not.Null.And.Not.Empty);
        }
    }
}
