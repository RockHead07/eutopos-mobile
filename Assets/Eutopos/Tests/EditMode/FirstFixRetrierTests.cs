using NUnit.Framework;

namespace Eutopos.Core.Tests
{
    public class FirstFixRetrierTests
    {
        [Test]
        public void StartsAutomaticallyOnlyWhenTrackingAndConfigReady()
        {
            var r = new FirstFixRetrier();
            Assert.That(r.ShouldStart(0f, tracking: false, configReady: true, inFlight: false, halted: false), Is.False);
            Assert.That(r.ShouldStart(0f, tracking: true, configReady: false, inFlight: false, halted: false), Is.False);
            Assert.That(r.ShouldStart(0f, tracking: true, configReady: true, inFlight: true, halted: false), Is.False);
            Assert.That(r.ShouldStart(0f, tracking: true, configReady: true, inFlight: false, halted: true), Is.False);
            Assert.That(r.ShouldStart(0f, tracking: true, configReady: true, inFlight: false, halted: false), Is.True);
        }

        [Test]
        public void NotFoundRetriesSilentlyAfterOneSecondUpToFiveRetries()
        {
            var r = new FirstFixRetrier();
            float t = 10f;
            for (int i = 1; i <= 5; i++)
            {
                Assert.That(r.ShouldStart(t, true, true, false, false), Is.True, $"attempt {i}");
                r.OnStarted();
                var o = r.OnResult(t, VpsStatus.Failed);
                Assert.That(o.Silent, Is.True, $"retry {i} should be silent");
                Assert.That(o.Stop, Is.False);
                Assert.That(o.NextDelayS, Is.EqualTo(1f).Within(1e-4f));
                Assert.That(r.ShouldStart(t + 0.5f, true, true, false, false), Is.False);
                t += 1f;
            }

            // percobaan keenam (setelah 5 retry) gagal -> berhenti dan lapor sekali
            Assert.That(r.ShouldStart(t, true, true, false, false), Is.True);
            r.OnStarted();
            var finalOut = r.OnResult(t, VpsStatus.Failed);
            Assert.That(finalOut.Silent, Is.False);
            Assert.That(finalOut.Stop, Is.True);
            Assert.That(r.Exhausted, Is.True);
            Assert.That(r.ShouldStart(t + 100f, true, true, false, false), Is.False);
        }

        [Test]
        public void NetworkAndServerErrorsBackOffTwoFourEightSeconds()
        {
            var r = new FirstFixRetrier();

            var o1 = r.OnResult(10f, VpsStatus.NetworkError);
            Assert.That(o1.Stop, Is.False);
            Assert.That(o1.NextDelayS, Is.EqualTo(2f).Within(1e-4f));
            Assert.That(r.ShouldStart(11.9f, true, true, false, false), Is.False);
            Assert.That(r.ShouldStart(12.0f, true, true, false, false), Is.True);

            var o2 = r.OnResult(12f, VpsStatus.ServerError);
            Assert.That(o2.Stop, Is.False);
            Assert.That(o2.NextDelayS, Is.EqualTo(4f).Within(1e-4f));
            Assert.That(r.ShouldStart(15.9f, true, true, false, false), Is.False);
            Assert.That(r.ShouldStart(16.0f, true, true, false, false), Is.True);

            var o3 = r.OnResult(16f, VpsStatus.NetworkError);
            Assert.That(o3.Stop, Is.False);
            Assert.That(o3.NextDelayS, Is.EqualTo(8f).Within(1e-4f));
            Assert.That(r.ShouldStart(23.9f, true, true, false, false), Is.False);
            Assert.That(r.ShouldStart(24.0f, true, true, false, false), Is.True);

            // tetap menahan di 8 detik (tidak spam)
            var o4 = r.OnResult(24f, VpsStatus.NetworkError);
            Assert.That(o4.NextDelayS, Is.EqualTo(8f).Within(1e-4f));
            Assert.That(o4.Silent, Is.False);
        }

        [TestCase(VpsStatus.Unauthorized)]
        [TestCase(VpsStatus.NoMap)]
        public void StopsTimerErrorsStopImmediatelyAndShowMessage(VpsStatus status)
        {
            var r = new FirstFixRetrier();
            var o = r.OnResult(10f, status);
            Assert.That(o.Stop, Is.True);
            Assert.That(o.Silent, Is.False);
            Assert.That(r.Exhausted, Is.True);
            Assert.That(r.ShouldStart(100f, true, true, false, false), Is.False);
        }

        [Test]
        public void AcceptedFixCompletesAndStopsAutoFirstFix()
        {
            var r = new FirstFixRetrier();
            r.OnFixAccepted();
            Assert.That(r.Completed, Is.True);
            Assert.That(r.ShouldStart(10f, true, true, false, false), Is.False);

            r.Reset();
            Assert.That(r.Completed, Is.False);
            Assert.That(r.ShouldStart(10f, true, true, false, false), Is.True);
        }
    }
}
