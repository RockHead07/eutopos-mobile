using NUnit.Framework;

namespace Eutopos.Core.Tests
{
    public class OcclusionPolicyTests
    {
        [Test]
        public void StartsChecking()
        {
            var policy = new OcclusionPolicy();
            Assert.That(policy.State, Is.EqualTo(OcclusionState.Checking));
            Assert.That(policy.ManagerEnabled, Is.True);
        }

        [Test]
        public void UnknownStaysChecking()
        {
            var policy = new OcclusionPolicy();
            Assert.That(policy.Update(DepthSupport.Unknown), Is.False);
            Assert.That(policy.State, Is.EqualTo(OcclusionState.Checking));
            Assert.That(policy.ManagerEnabled, Is.True);
        }

        [Test]
        public void SupportedBecomesActive()
        {
            var policy = new OcclusionPolicy();
            Assert.That(policy.Update(DepthSupport.Supported), Is.True);
            Assert.That(policy.State, Is.EqualTo(OcclusionState.Active));
        }

        [Test]
        public void UnsupportedDisablesManager()
        {
            var policy = new OcclusionPolicy();
            Assert.That(policy.Update(DepthSupport.Unsupported), Is.True);
            Assert.That(policy.State, Is.EqualTo(OcclusionState.Unsupported));
            Assert.That(policy.ManagerEnabled, Is.False);
        }

        [Test]
        public void FinalStateDoesNotFlap()
        {
            var active = new OcclusionPolicy();
            active.Update(DepthSupport.Supported);
            Assert.That(active.Update(DepthSupport.Unsupported), Is.False);
            Assert.That(active.State, Is.EqualTo(OcclusionState.Active));

            var unsupported = new OcclusionPolicy();
            unsupported.Update(DepthSupport.Unsupported);
            Assert.That(unsupported.Update(DepthSupport.Supported), Is.False);
            Assert.That(unsupported.State, Is.EqualTo(OcclusionState.Unsupported));
        }

        [TestCase(OcclusionState.Checking, "memeriksa")]
        [TestCase(OcclusionState.Active, "aktif")]
        [TestCase(OcclusionState.Unsupported, "tidak didukung")]
        public void StatusTextIsExact(OcclusionState state, string expected)
        {
            Assert.That(OcclusionPolicy.StatusText(state), Is.EqualTo(expected));
        }

        [Test]
        public void NullDescriptorCountsAsUnknown()
        {
            Assert.That(OcclusionPolicy.FromDescriptor(false, 2), Is.EqualTo(DepthSupport.Unknown));
        }

        [TestCase(0, DepthSupport.Unknown)]
        [TestCase(1, DepthSupport.Unsupported)]
        [TestCase(2, DepthSupport.Supported)]
        [TestCase(7, DepthSupport.Unknown)]
        public void MapsSupportedValue(int value, DepthSupport expected)
        {
            Assert.That(OcclusionPolicy.FromDescriptor(true, value), Is.EqualTo(expected));
        }

        [Test]
        public void UserSwitchTurnsManagerOff()
        {
            var policy = new OcclusionPolicy();
            policy.Update(DepthSupport.Supported);
            policy.UserEnabled = false;
            Assert.That(policy.ManagerEnabled, Is.False);
            Assert.That(policy.Text, Is.EqualTo("dimatikan"));

            policy.UserEnabled = true;
            Assert.That(policy.ManagerEnabled, Is.True);
            Assert.That(policy.Text, Is.EqualTo("aktif"));
        }

        [Test]
        public void UserSwitchDoesNotMaskUnsupported()
        {
            var policy = new OcclusionPolicy();
            policy.Update(DepthSupport.Unsupported);
            policy.UserEnabled = false;
            Assert.That(policy.Text, Is.EqualTo("tidak didukung"));
        }

        [TestCase(60, 2f, 30f)]
        [TestCase(10, 0f, 0f)]
        [TestCase(-1, 1f, 0f)]
        public void FrameRateCompute(int frames, float seconds, float expected)
        {
            Assert.That(FrameRate.Compute(frames, seconds), Is.EqualTo(expected).Within(1e-4f));
        }
    }
}
