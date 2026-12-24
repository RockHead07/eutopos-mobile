using System.Numerics;
using Eutopos.Core.Capture;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Eutopos.Core.Tests
{
    public sealed class ManualGuidanceTests
    {
        readonly Quaternion turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 4f * (float)System.Math.PI / 180f);

        [Test]
        public void DetailDropNoLongerShowsLosingDetailHint()
        {
            var g = new ManualGuidance();
            g.ObserveDetails(32);
            g.ObserveDetails(9);
            Assert.That(g.Hint(true, 1), Is.Null);
            g.ObserveDetails(32);
            g.ObserveDetails(8);
            Assert.That(g.Hint(true, 2), Is.Null);
            Assert.That(g.Hint(false, 2), Is.Null);
            Assert.That(CapturePolicy.Manual(true, 0, 1, 2L << 30), Is.EqualTo(ShotDecision.Capture));
        }

        [TestCase(null)]
        [TestCase(0)]
        public void MissingAndZeroBreakComparison(int? value)
        {
            var g = new ManualGuidance();
            g.ObserveDetails(48);
            g.ObserveDetails(value);
            Assert.That(g.Hint(true, 2), Is.Null);
            g.ObserveDetails(3);
            Assert.That(g.Hint(true, 3), Is.Null);
        }

        [Test]
        public void FastTurnWarnsBrieflyWithoutAffectingAuto()
        {
            var g = new ManualGuidance();
            g.ObserveTurn(Quaternion.Identity, 0);
            g.ObserveTurn(turn, 0.1);
            Assert.That(g.TurnDps, Is.EqualTo(40).Within(0.1));
            Assert.That(g.Hint(true, 0.4), Does.Contain("steady"));
            Assert.That(g.Hint(false, 0.4), Is.Null);
            Assert.That(g.Hint(true, 0.46), Is.Null);
        }

        [Test]
        public void OppositeSignAndStaleRotationDoNotWarn()
        {
            var g = new ManualGuidance();
            g.ObserveTurn(turn, 0);
            g.ObserveTurn(-turn, 0.12);
            Assert.That(g.Hint(true, 0.12), Is.Null);
            g.ObserveTurn(Quaternion.Identity, 1);
            Assert.That(g.Hint(true, 1), Is.Null);
            Assert.That(g.TurnDps, Is.Null);
        }

        [Test]
        public void BenchHintTakesPriorityUntilExpiry()
        {
            var g = new ManualGuidance();
            g.ObserveTurn(Quaternion.Identity, 2.8);
            g.ObserveTurn(turn, 2.9);
            Assert.That(g.Hint(true, 2.95, featureHintUntil: 3), Is.Null);
            Assert.That(g.Hint(true, 3.0, featureHintUntil: 3), Does.Contain("steady"));
        }

        [Test]
        public void ResetForgetsBothHistories()
        {
            var g = new ManualGuidance();
            g.ObserveDetails(100);
            g.ObserveDetails(20);
            g.ObserveTurn(Quaternion.Identity, 0);
            g.ObserveTurn(turn, 0.1);
            g.Reset();
            Assert.That(g.Hint(true, 0.15), Is.Null);
            g.ObserveTurn(Quaternion.Identity, 0.21);
            g.ObserveDetails(2);
            Assert.That(g.TurnDps, Is.Null);
            Assert.That(g.Hint(true, 0.21), Is.Null);
        }

        [Test]
        public void GreenChannelSeparatesSharpEdgesFromSoftTransitions()
        {
            var pixels = new byte[32 * 24 * 4];
            Assert.That(ManualGuidance.EdgeEnergy(pixels, 32, 24), Is.Zero);
            for (int i = 0; i < pixels.Length; i += 4)
            {
                pixels[i] = 255;
                pixels[i + 1] = (byte)((i / 4 % 32) * 8);
            }
            double soft = ManualGuidance.EdgeEnergy(pixels, 32, 24).Value;
            for (int i = 0; i < pixels.Length; i += 4)
                pixels[i + 1] = (byte)((i / 4 % 2) * 255);
            Assert.That(ManualGuidance.EdgeEnergy(pixels, 32, 24), Is.GreaterThan(soft));
            Assert.That(ManualGuidance.EdgeEnergy(pixels, 1, 1), Is.Null);
        }

        [Test]
        public void ShotDiagnosticsKeepUnknownExposureSeparateFromFocusMode()
        {
            var j = JObject.Parse(ManualGuidance.ShotLine(2.5, 123L, 3, 2, true, true, false, null, 24.5, null, 8));
            Assert.That((string)j["event"], Is.EqualTo("map_quality"));
            Assert.That((long)j["t_ns"], Is.EqualTo(123));
            Assert.That((int)j["photo_index"], Is.EqualTo(3));
            Assert.That((int)j["segment"], Is.EqualTo(2));
            Assert.That((bool)j["manual"], Is.True);
            Assert.That((bool)j["af_requested"], Is.True);
            Assert.That((bool)j["af_enabled"], Is.False);
            Assert.That(j["exposure_s"].Type, Is.EqualTo(JTokenType.Null));
            Assert.That(j["turn_dps"].Type, Is.EqualTo(JTokenType.Null));
            Assert.That((double)j["edge_energy"], Is.EqualTo(24.5));
            Assert.That((int)j["points_p50"], Is.EqualTo(8));
            Assert.That(j["shot"], Is.Null);
        }
    }
}
