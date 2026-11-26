using System.Numerics;
using NUnit.Framework;

namespace Eutopos.Core.Tests
{
    public class GuardAndSchedulerTests
    {
        static readonly Alignment Here = new Alignment(0f, Vector3.Zero);
        static Alignment Shifted(float metersX) => new Alignment(0f, new Vector3(-metersX, 0, 0));
        static readonly Vector3 Cam = new Vector3(1, 1.3f, 1);
        static readonly Vector3 CamFar = new Vector3(2.5f, 1.3f, 1);
        static readonly Vector3 CamFar2 = new Vector3(4.0f, 1.3f, 1);

        [Test]
        public void FirstCorrectionIsAcceptedAsProvisional()
        {
            var g = new JumpGuard();
            var r = g.Evaluate(0f, null, Shifted(50f), Cam, 0f, 80);
            Assert.That(r.Decision, Is.EqualTo(CorrectionDecision.Accepted));
            Assert.That(r.AnchorTrust, Is.EqualTo(AnchorTrust.Provisional));
            Assert.That(r.AnchorSupport, Is.EqualTo(1));
            Assert.That(g.Trust, Is.EqualTo(AnchorTrust.Provisional));
        }

        [Test]
        public void SmallJumpIsAccepted()
        {
            var g = new JumpGuard();
            g.Evaluate(0f, null, Here, Cam);
            var r = g.Evaluate(5f, Here, Shifted(0.5f), Cam);
            Assert.That(r.Decision, Is.EqualTo(CorrectionDecision.Accepted));
            Assert.That(r.JumpM, Is.EqualTo(0.5f).Within(1e-4f));
            Assert.That(r.Violation, Is.EqualTo(GuardViolation.None));
        }

        [Test]
        public void BigJumpBecomesACandidateThenIsConfirmedFromSeparatedViewpoint()
        {
            var g = new JumpGuard();
            g.Evaluate(0f, null, Here, Cam, 0f, 100);
            var c1 = g.Evaluate(5f, Here, Shifted(6f), Cam, 0f, 100);
            Assert.That(c1.Decision, Is.EqualTo(CorrectionDecision.Candidate));
            Assert.That(c1.Violation, Is.EqualTo(GuardViolation.Distance));
            Assert.That(c1.ChallengerSupport, Is.EqualTo(1));
            Assert.That(c1.RequiredSupport, Is.EqualTo(2));
            Assert.That(c1.ConsecutiveRejections, Is.EqualTo(1));
            Assert.That(g.HasCandidate, Is.True);

            // sudut pandang terpisah (>= 1 m) setuju dengan penantang -> memindahkan anchor
            var r = g.Evaluate(10f, Here, Shifted(6.4f), CamFar, 0f, 100);
            Assert.That(r.Decision, Is.EqualTo(CorrectionDecision.Confirmed));
            Assert.That(r.AnchorTrust, Is.EqualTo(AnchorTrust.Corroborated));
            Assert.That(r.AnchorSupport, Is.EqualTo(2));
            Assert.That(g.HasCandidate, Is.False);
        }

        [Test]
        public void TwoAgreeingChallengersFromSameViewpointDoNotMoveAnchor()
        {
            var g = new JumpGuard();
            g.Evaluate(0f, null, Here, Cam, 0f, 100);
            Assert.That(g.Evaluate(5f, Here, Shifted(6f), Cam, 0f, 100).Decision, Is.EqualTo(CorrectionDecision.Candidate));
            var r = g.Evaluate(10f, Here, Shifted(6.2f), Cam, 10f, 100);
            Assert.That(r.Decision, Is.EqualTo(CorrectionDecision.Candidate));
            Assert.That(r.ChallengerSupport, Is.EqualTo(1));
            Assert.That(r.ConsecutiveRejections, Is.EqualTo(2));
        }

        [Test]
        public void TwoAgreeingChallengersSeparatedByYawMoveAnchor()
        {
            var g = new JumpGuard();
            g.Evaluate(0f, null, Here, Cam, 0f, 100);
            Assert.That(g.Evaluate(5f, Here, Shifted(6f), Cam, 0f, 100).Decision, Is.EqualTo(CorrectionDecision.Candidate));
            // posisi sama, tetapi yaw kamera berbeda 35 derajat (>= 30 derajat)
            var r = g.Evaluate(10f, Here, Shifted(6.2f), Cam, 35f, 100);
            Assert.That(r.Decision, Is.EqualTo(CorrectionDecision.Confirmed));
            Assert.That(r.AnchorSupport, Is.EqualTo(2));
        }

        [Test]
        public void AnchorFollowsSlowArcoreDriftInsteadOfAveragingTheWholeSession()
        {
            // 20 koreksi setuju di 0 m, lalu drift ARCore menggeser koreksi yang benar ke 1 m (masih di bawah 3 m).
            // Anchor yang dipakai harus mengikuti drift itu dalam beberapa koreksi, bukan tertahan rata-rata sesi.
            var g = new JumpGuard();
            g.Evaluate(0f, null, Here, Cam);
            for (int i = 1; i <= 20; i++) g.Evaluate(5f * i, Here, Here, Cam);
            GuardResult r = default;
            for (int i = 0; i < 4; i++) r = g.Evaluate(105f + 5f * i, Here, Shifted(1f), Cam);
            Assert.That(r.Decision, Is.EqualTo(CorrectionDecision.Accepted));
            Assert.That(r.AppliedAlignment.Translation.X, Is.EqualTo(-1f).Within(0.1f));
            Assert.That(r.AnchorSupport, Is.EqualTo(1), "dukungan tetap dihitung per sudut pandang terpisah");
        }

        [Test]
        public void CandidateIsDroppedWhenTheNextCorrectionAgreesWithAnchor()
        {
            var g = new JumpGuard();
            g.Evaluate(0f, null, Here, Cam);
            g.Evaluate(5f, Here, Shifted(6f), Cam);
            var r = g.Evaluate(10f, Here, Shifted(0.2f), Cam);
            Assert.That(r.Decision, Is.EqualTo(CorrectionDecision.Accepted));
            Assert.That(r.DroppedCandidate, Is.True);
            Assert.That(r.ConsecutiveRejections, Is.EqualTo(0));
            Assert.That(g.HasCandidate, Is.False);
        }

        [Test]
        public void SamePositionWithYawPlus40DegIsRejected()
        {
            var g = new JumpGuard();
            g.Evaluate(0f, null, Here, Cam, 0f, 100);
            // buat penyelarasan dengan yaw +40 derajat tetapi posisi kamera di B identik dengan anchor
            Vector3 camB = Here.UToB(Cam);
            var rotated = new Alignment(40f, Cam - Aligner4Dof.RotY(40f, camB));
            var r = g.Evaluate(5f, Here, rotated, Cam, 0f, 100);
            Assert.That(r.Decision, Is.EqualTo(CorrectionDecision.Candidate));
            Assert.That(r.JumpM, Is.LessThan(1e-3f));
            Assert.That(r.YawDiffDeg, Is.EqualTo(40f).Within(1e-3f));
            Assert.That(r.Violation, Is.EqualTo(GuardViolation.Yaw));
        }

        [Test]
        public void BigJump60SecondsAfterLastFixIsStillHeld()
        {
            var g = new JumpGuard();
            g.Evaluate(0f, null, Here, Cam, 0f, 100);
            var r = g.Evaluate(60f, Here, Shifted(5f), Cam, 0f, 100);
            Assert.That(r.Decision, Is.EqualTo(CorrectionDecision.Candidate));
            Assert.That(r.JumpM, Is.EqualTo(5f).Within(1e-3f));
            Assert.That(r.Violation, Is.EqualTo(GuardViolation.Distance));
        }

        [Test]
        public void AnchorTrustAdvancesAcrossSeparatedViewpointsAndRequiresMoreChallengers()
        {
            var g = new JumpGuard();
            var r1 = g.Evaluate(0f, null, Here, Cam, 0f, 100);
            Assert.That(r1.AnchorTrust, Is.EqualTo(AnchorTrust.Provisional));
            Assert.That(r1.AnchorSupport, Is.EqualTo(1));

            var r2 = g.Evaluate(5f, r1.AppliedAlignment, Here, CamFar, 0f, 100);
            Assert.That(r2.AnchorTrust, Is.EqualTo(AnchorTrust.Corroborated));
            Assert.That(r2.AnchorSupport, Is.EqualTo(2));

            // anchor sudah punya 2 dukungan -> penantang butuh 3 sudut pandang terpisah
            Assert.That(g.Evaluate(10f, r2.AppliedAlignment, Shifted(6f), Cam, 0f, 100).Decision, Is.EqualTo(CorrectionDecision.Candidate));
            var c2 = g.Evaluate(15f, r2.AppliedAlignment, Shifted(6f), CamFar, 0f, 100);
            Assert.That(c2.Decision, Is.EqualTo(CorrectionDecision.Candidate));
            Assert.That(c2.ChallengerSupport, Is.EqualTo(2));
            Assert.That(c2.RequiredSupport, Is.EqualTo(3));

            var c3 = g.Evaluate(20f, r2.AppliedAlignment, Shifted(6f), CamFar2, 0f, 100);
            Assert.That(c3.Decision, Is.EqualTo(CorrectionDecision.Confirmed));
            Assert.That(c3.AnchorTrust, Is.EqualTo(AnchorTrust.Trusted));
            Assert.That(c3.AnchorSupport, Is.EqualTo(3));
        }

        [Test]
        public void AgreeingFixesRefineAnchorWithInlierWeightedAndCircularMean()
        {
            var g = new JumpGuard();
            var a1 = new Alignment(175f, new Vector3(0f, 0f, 0f));
            var a2 = new Alignment(-175f, new Vector3(0.4f, 0f, 0f));
            g.Evaluate(0f, null, a1, Cam, 0f, 100);
            var r = g.Evaluate(5f, a1, a2, CamFar, 0f, 300);
            Assert.That(r.Decision, Is.EqualTo(CorrectionDecision.Accepted));
            // bobot lama 100 meluruh jadi 50 (RecencyDecay 0,5), baru 300 -> translasi X = 0.4 * 300 / 350
            Assert.That(r.AppliedAlignment.Translation.X, Is.EqualTo(0.4f * 300f / 350f).Within(1e-3f));
            // rata-rata sirkular 175 (w=50) dan -175 (w=300) melewati batas +-180 -> sekitar -176.42 derajat
            Assert.That(FrameConvert.YawDiffDeg(r.AppliedAlignment.YawDeg, -176.42f), Is.LessThan(0.1f));
        }

        [Test]
        public void ManualResetClearsAnchorAndChallengers()
        {
            var g = new JumpGuard();
            g.Evaluate(0f, null, Here, Cam, 0f, 100);
            g.Evaluate(5f, Here, Shifted(6f), Cam, 0f, 100);
            Assert.That(g.HasAnchor, Is.True);
            Assert.That(g.HasCandidate, Is.True);

            g.Reset();
            Assert.That(g.HasAnchor, Is.False);
            Assert.That(g.HasCandidate, Is.False);
            Assert.That(g.Trust, Is.EqualTo(AnchorTrust.None));

            var r = g.Evaluate(10f, null, Shifted(20f), Cam, 0f, 100);
            Assert.That(r.Decision, Is.EqualTo(CorrectionDecision.Accepted));
            Assert.That(r.AnchorTrust, Is.EqualTo(AnchorTrust.Provisional));
        }

        [Test]
        public void TimerNeverFiresWhileARequestIsInFlightOrTrackingIsLost()
        {
            var s = new CorrectionScheduler { Navigating = true, Tracking = true };
            Assert.That(s.ShouldFireTimer(0f), Is.True);
            Assert.That(s.TryStart(0f), Is.True);
            Assert.That(s.ShouldFireTimer(100f), Is.False);   // masih berjalan
            Assert.That(s.TryStart(100f), Is.False);          // tombol juga ditolak
            s.Finish();
            Assert.That(s.ShouldFireTimer(3f), Is.False);     // belum 5 detik sejak mulai
            Assert.That(s.ShouldFireTimer(5f), Is.True);
            s.Tracking = false;
            Assert.That(s.ShouldFireTimer(50f), Is.False);
            Assert.That(s.TryStart(50f), Is.False);
        }

        [Test]
        public void TimerIsSilentWhenNotNavigatingButTheButtonWorks()
        {
            var s = new CorrectionScheduler { Navigating = false, Tracking = true };
            Assert.That(s.ShouldFireTimer(100f), Is.False);
            Assert.That(s.TryStart(100f), Is.True);
        }

        [Test]
        public void HaltedTimerComesBackAfterResumeWithoutLeavingNavigation()
        {
            // 401/503 di tengah navigasi: timer diam, tombol tetap jalan; koreksi berhasil menyalakan timer lagi.
            var s = new CorrectionScheduler { Navigating = true, Tracking = true };
            s.Halt();
            Assert.That(s.ShouldFireTimer(100f), Is.False);
            Assert.That(s.TryStart(100f), Is.True);
            s.Finish();
            s.Resume();
            Assert.That(s.Navigating, Is.True);
            Assert.That(s.ShouldFireTimer(105f), Is.True);
        }
    }
}
