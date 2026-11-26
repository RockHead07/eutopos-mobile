using System.Numerics;
using NUnit.Framework;

namespace Eutopos.Core.Tests
{
    public class GuardMultiAndConfidenceTests
    {
        static readonly Alignment Here = new Alignment(0f, Vector3.Zero);
        static Alignment Shifted(float metersX) => new Alignment(0f, new Vector3(-metersX, 0f, 0f));
        static readonly Vector3 Cam = new Vector3(1f, 1.3f, 2f);
        static readonly Vector3 CamFar = new Vector3(2.5f, 1.3f, 2f);

        [Test]
        public void DiverseConsensusBecomesTrustedDirectlyWhenNoAnchorOrUntrusted()
        {
            var g = new JumpGuard();
            var r = g.EvaluateMulti(0f, null, Here, Cam, 0f, 150, framesAgreeing: 3, viewDiverse: true);
            Assert.That(r.Decision, Is.EqualTo(CorrectionDecision.Accepted));
            Assert.That(r.AnchorTrust, Is.EqualTo(AnchorTrust.Trusted));
            Assert.That(r.AnchorSupport, Is.EqualTo(3));

            // juga langsung menggantikan anchor Provisional atau Corroborated
            var g2 = new JumpGuard();
            var p1 = g2.Evaluate(0f, null, Here, Cam, 0f, 100);
            Assert.That(p1.AnchorTrust, Is.EqualTo(AnchorTrust.Provisional));
            var r2 = g2.EvaluateMulti(5f, p1.AppliedAlignment, Shifted(6f), Cam, 0f, 160, framesAgreeing: 2, viewDiverse: true);
            Assert.That(r2.Decision, Is.EqualTo(CorrectionDecision.Confirmed));
            Assert.That(r2.AnchorTrust, Is.EqualTo(AnchorTrust.Trusted));
            Assert.That(r2.AnchorSupport, Is.EqualTo(2));
        }

        [Test]
        public void DiverseConsensusAgainstTrustedAnchorMergesOrChallengesWithFramesAgreeingSupport()
        {
            var g = new JumpGuard();
            var init = g.EvaluateMulti(0f, null, Here, Cam, 0f, 150, framesAgreeing: 3, viewDiverse: true);
            Assert.That(init.AnchorTrust, Is.EqualTo(AnchorTrust.Trusted));

            // setuju -> digabung
            var merged = g.EvaluateMulti(5f, init.AppliedAlignment, Shifted(0.4f), CamFar, 0f, 150, framesAgreeing: 2, viewDiverse: true);
            Assert.That(merged.Decision, Is.EqualTo(CorrectionDecision.Accepted));
            Assert.That(merged.AnchorTrust, Is.EqualTo(AnchorTrust.Trusted));

            // tidak setuju dengan 2 frame -> penantang dukungan 2 (< required 4) -> ditahan
            var ch = g.EvaluateMulti(10f, merged.AppliedAlignment, Shifted(8f), Cam, 0f, 150, framesAgreeing: 2, viewDiverse: true);
            Assert.That(ch.Decision, Is.EqualTo(CorrectionDecision.Candidate));
            Assert.That(ch.ChallengerSupport, Is.EqualTo(2));
            Assert.That(ch.RequiredSupport, Is.GreaterThan(2));

            // tidak setuju dengan 4 frame -> dukungan melampaui anchor -> menggantikan anchor
            var replace = g.EvaluateMulti(15f, merged.AppliedAlignment, Shifted(8f), CamFar, 40f, 180, framesAgreeing: 4, viewDiverse: true);
            Assert.That(replace.Decision, Is.EqualTo(CorrectionDecision.Confirmed));
            Assert.That(replace.AnchorTrust, Is.EqualTo(AnchorTrust.Trusted));
        }

        [Test]
        public void NonDiverseConsensusIsTreatedAsSingleFrameSupportOne()
        {
            var g = new JumpGuard();
            var r = g.EvaluateMulti(0f, null, Here, Cam, 0f, 150, framesAgreeing: 4, viewDiverse: false);
            Assert.That(r.Decision, Is.EqualTo(CorrectionDecision.Accepted));
            Assert.That(r.AnchorTrust, Is.EqualTo(AnchorTrust.Provisional));
            Assert.That(r.AnchorSupport, Is.EqualTo(1));
        }

        [Test]
        public void TryComputePriorOnlyWhenCorroboratedOrTrustedAndUsesBuildingHorizontalG()
        {
            var g = new JumpGuard();
            Assert.That(g.TryComputePrior(null, Cam, out _, out _, out _), Is.False);

            // Provisional -> belum kirim prior
            var r1 = g.Evaluate(0f, null, Here, Cam, 0f, 100);
            Assert.That(g.TryComputePrior(r1.AppliedAlignment, Cam, out _, out _, out _), Is.False);

            // Corroborated -> kirim prior di kerangka G horizontal (X, Y_G = Z_B) dengan radius 20 m
            var r2 = g.Evaluate(5f, r1.AppliedAlignment, Here, CamFar, 0f, 100);
            Assert.That(r2.AnchorTrust, Is.EqualTo(AnchorTrust.Corroborated));
            Assert.That(g.TryComputePrior(r2.AppliedAlignment, Cam, out float px, out float py, out float rad), Is.True);
            Assert.That(px, Is.EqualTo(1f).Within(1e-4f));
            Assert.That(py, Is.EqualTo(2f).Within(1e-4f));
            Assert.That(rad, Is.EqualTo(20f).Within(1e-4f));
        }

        [Test]
        public void AmbiguousOrOutsidePriorOnlyAcceptedIfAgreeingAndNeverChallenges()
        {
            var g = new JumpGuard();
            var r0 = g.Evaluate(0f, null, Here, Cam, 0f, 100);

            // ambiguous + tidak setuju -> langsung Rejected, tidak jadi penantang
            var rej1 = g.Evaluate(5f, r0.AppliedAlignment, Shifted(6f), Cam, 0f, 150, ambiguous: true, outsidePrior: false);
            Assert.That(rej1.Decision, Is.EqualTo(CorrectionDecision.Rejected));
            Assert.That(rej1.RejectReason, Is.EqualTo("ambiguous"));
            Assert.That(g.HasCandidate, Is.False);

            // outside_prior + tidak setuju -> langsung Rejected, tidak jadi penantang
            var rej2 = g.Evaluate(10f, r0.AppliedAlignment, Shifted(6f), CamFar, 0f, 150, ambiguous: false, outsidePrior: true);
            Assert.That(rej2.Decision, Is.EqualTo(CorrectionDecision.Rejected));
            Assert.That(rej2.RejectReason, Is.EqualTo("outside_prior"));
            Assert.That(g.HasCandidate, Is.False);

            // ambiguous atau outside_prior TETAPI setuju dengan anchor -> tetap diterima
            var ok = g.Evaluate(15f, r0.AppliedAlignment, Shifted(0.4f), CamFar, 0f, 120, ambiguous: true, outsidePrior: true);
            Assert.That(ok.Decision, Is.EqualTo(CorrectionDecision.Accepted));
        }
    }
}
