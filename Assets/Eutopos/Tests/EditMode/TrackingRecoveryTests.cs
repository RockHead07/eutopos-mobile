using NUnit.Framework;

namespace Eutopos.Core.Tests
{
    public class TrackingRecoveryTests
    {
        [Test]
        public void InactiveBeforeFirstFix()
        {
            var r = new TrackingRecovery();
            var s1 = r.Update(0f, TrackingKind.Limited, false, false);
            var s2 = r.Update(5f, TrackingKind.Limited, false, false);
            var s3 = r.Update(10f, TrackingKind.Normal, false, false);
            Assert.That(s1.Phase, Is.EqualTo(RecoveryPhase.None));
            Assert.That(s2.Phase, Is.EqualTo(RecoveryPhase.None));
            Assert.That(s2.SceneOutOfPlace, Is.False);
            Assert.That(s3.ShouldRequestRealign, Is.False);
        }

        [Test]
        public void ShortLimitedTrackingUnderGracePeriodIsIgnored()
        {
            var r = new TrackingRecovery();
            r.OnFixAccepted();
            Assert.That(r.Update(10f, TrackingKind.Limited, false, false).SceneOutOfPlace, Is.False);
            Assert.That(r.Update(11.9f, TrackingKind.Limited, false, false).SceneOutOfPlace, Is.False);
            var recovered = r.Update(11.95f, TrackingKind.Normal, false, false);
            Assert.That(recovered.Phase, Is.EqualTo(RecoveryPhase.None));
            Assert.That(recovered.SceneOutOfPlace, Is.False);
            Assert.That(recovered.ShouldRequestRealign, Is.False);
        }

        [Test]
        public void LimitedTrackingPastGracePeriodTriggersRecoveryAfterStableTracking()
        {
            var r = new TrackingRecovery();
            r.OnFixAccepted();

            r.Update(10f, TrackingKind.Limited, false, false);
            var lost = r.Update(12.1f, TrackingKind.Limited, false, false);
            Assert.That(lost.Phase, Is.EqualTo(RecoveryPhase.WaitingForTracking));
            Assert.That(lost.SceneOutOfPlace, Is.True);
            Assert.That(lost.BecameOutOfPlace, Is.True);
            Assert.That(lost.ShouldRequestRealign, Is.False);

            // kembali normal: harus stabil 1 dtk dulu
            var n0 = r.Update(13f, TrackingKind.Normal, false, false);
            Assert.That(n0.Phase, Is.EqualTo(RecoveryPhase.WaitingForTracking));
            Assert.That(n0.ShouldRequestRealign, Is.False);

            var nMid = r.Update(13.8f, TrackingKind.Normal, false, false);
            Assert.That(nMid.Phase, Is.EqualTo(RecoveryPhase.WaitingForTracking));

            // wobble singkat mereset hitungan stabil 1 dtk
            r.Update(13.9f, TrackingKind.Limited, false, false);
            r.Update(14.0f, TrackingKind.Normal, false, false);
            Assert.That(r.Update(14.9f, TrackingKind.Normal, false, false).Phase, Is.EqualTo(RecoveryPhase.WaitingForTracking));

            // stabil >= 1 dtk -> Realigning dan langsung minta lokalisasi pertama
            var req1 = r.Update(15.0f, TrackingKind.Normal, false, false);
            Assert.That(req1.Phase, Is.EqualTo(RecoveryPhase.Realigning));
            Assert.That(req1.SceneOutOfPlace, Is.True);
            Assert.That(req1.ShouldRequestRealign, Is.True);

            // saat permintaan terbang, jangan kirim lagi
            r.OnAttemptStarted(15.0f);
            Assert.That(r.Update(16.0f, TrackingKind.Normal, true, false).ShouldRequestRealign, Is.False);

            // selesai sebelum interval 1.5 dtk -> tunggu
            Assert.That(r.Update(16.2f, TrackingKind.Normal, false, false).ShouldRequestRealign, Is.False);

            // setelah 1.5 dtk -> ulang otomatis
            var req2 = r.Update(16.5f, TrackingKind.Normal, false, false);
            Assert.That(req2.Phase, Is.EqualTo(RecoveryPhase.Realigning));
            Assert.That(req2.ShouldRequestRealign, Is.True);

            // diterima -> kembali None
            r.OnFixAccepted();
            var done = r.Update(17.0f, TrackingKind.Normal, false, false);
            Assert.That(done.Phase, Is.EqualTo(RecoveryPhase.None));
            Assert.That(done.SceneOutOfPlace, Is.False);
            Assert.That(done.ShouldRequestRealign, Is.False);
        }

        [Test]
        public void InterruptionImmediatelyMarksSceneOutOfPlace()
        {
            var r = new TrackingRecovery();
            r.OnFixAccepted();
            var s = r.Update(5f, TrackingKind.Interrupted, false, false);
            Assert.That(s.Phase, Is.EqualTo(RecoveryPhase.WaitingForTracking));
            Assert.That(s.BecameOutOfPlace, Is.True);
            Assert.That(s.ClearAnchor, Is.False);
        }

        [Test]
        public void WorldOriginResetClearsAnchorAndTriggersRecoveryWhenFixed()
        {
            var r = new TrackingRecovery();
            r.OnFixAccepted();
            var s = r.Update(5f, TrackingKind.WorldOriginReset, false, false);
            Assert.That(s.ClearAnchor, Is.True);
            Assert.That(s.Phase, Is.EqualTo(RecoveryPhase.WaitingForTracking));
            Assert.That(s.BecameOutOfPlace, Is.True);
            Assert.That(s.SceneOutOfPlace, Is.True);
        }

        [Test]
        public void LosingTrackingDuringRealigningReturnsToWaitingForTracking()
        {
            var r = new TrackingRecovery();
            r.OnFixAccepted();
            r.Update(1f, TrackingKind.Interrupted, false, false);
            r.Update(2f, TrackingKind.Normal, false, false);
            Assert.That(r.Update(3f, TrackingKind.Normal, false, false).Phase, Is.EqualTo(RecoveryPhase.Realigning));

            var dropped = r.Update(3.5f, TrackingKind.Limited, false, false);
            Assert.That(dropped.Phase, Is.EqualTo(RecoveryPhase.WaitingForTracking));
            Assert.That(dropped.ShouldRequestRealign, Is.False);
        }
    }
}
