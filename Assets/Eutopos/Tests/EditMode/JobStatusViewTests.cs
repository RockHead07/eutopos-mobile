using Eutopos.Core.Capture;
using NUnit.Framework;

namespace Eutopos.Core.Tests
{
    public sealed class JobStatusViewTests
    {
        [TestCase("uploading", null, null, JobView.Uploading, "Uploading")]
        [TestCase("queued", null, null, JobView.Queued, "Queued")]
        [TestCase("running", "build", null, JobView.Processing, "Processing (build)")]
        [TestCase("done", null, "publish", JobView.ReadyToTest, "Ready to test")]
        [TestCase("deleting", null, null, JobView.Deleting, "Deleting")]
        public void MapsJobStatus(string status, string stage, string gate, JobView expected, string label)
        {
            var result = JobStatusView.Map(new JobSnapshot { Status = status, Stage = stage, GateDecision = gate });
            Assert.That(result.view, Is.EqualTo(expected));
            Assert.That(result.text, Is.EqualTo(label));
        }

        [Test]
        public void HoldShowsBothReasons()
        {
            var result = JobStatusView.Map(new JobSnapshot
            {
                Status = "done", GateDecision = "hold", GateReasons = new[] { "Too few photos", "Disconnected map" },
            });
            Assert.That(result.view, Is.EqualTo(JobView.Held));
            Assert.That(result.text, Is.EqualTo("Held: Too few photos; Disconnected map"));
        }

        [Test]
        public void FailureShowsOnlyFirstLine()
        {
            var result = JobStatusView.Map(new JobSnapshot { Status = "failed", Error = "Corrupt photo\r\ntechnical line" });
            Assert.That(result.view, Is.EqualTo(JobView.Failed));
            Assert.That(result.text, Is.EqualTo("Failed: Corrupt photo"));
        }

        [Test]
        public void StalledAddsMarker()
        {
            var result = JobStatusView.Map(new JobSnapshot { Status = "running", Stage = "build", Stalled = true });
            Assert.That(result.text, Is.EqualTo("Processing (build) (stalled)"));
        }
    }
}
