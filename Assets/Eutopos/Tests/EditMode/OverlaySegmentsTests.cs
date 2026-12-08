using Eutopos.Core.Capture;
using NUnit.Framework;

namespace Eutopos.Core.Tests
{
    public sealed class OverlaySegmentsTests
    {
        [Test]
        public void SameEpochAccumulatesSegments()
        {
            var overlay = new OverlaySegments();
            overlay.Start(0, 0);
            overlay.Observe(1, 0);
            overlay.Observe(2, 0);
            Assert.That(overlay.Shows(0) && overlay.Shows(1) && overlay.Shows(2), Is.True);
            Assert.That(overlay.Current, Is.EqualTo(2));
        }

        [Test]
        public void NewEpochShowsOnlyNewSegment()
        {
            var overlay = new OverlaySegments();
            overlay.Start(0, 0);
            overlay.Observe(1, 0);
            overlay.Observe(2, 1);
            Assert.That(overlay.Shows(0) || overlay.Shows(1), Is.False);
            Assert.That(overlay.Shows(2), Is.True);
            Assert.That(overlay.Current, Is.EqualTo(2));
        }

        [Test]
        public void StartShowsOnlyGivenSegment()
        {
            var overlay = new OverlaySegments();
            overlay.Start(2, 0);
            overlay.Observe(3, 0);
            overlay.Start(4, 0);
            Assert.That(overlay.Shows(2) || overlay.Shows(3), Is.False);
            Assert.That(overlay.Shows(4), Is.True);
        }

        [Test]
        public void ObserveReportsWhenOldSegmentsAreDropped()
        {
            var overlay = new OverlaySegments();
            overlay.Start(0, 0);
            Assert.That(overlay.Observe(0, 1), Is.False);
            Assert.That(overlay.Observe(1, 1), Is.False);
            Assert.That(overlay.Observe(1, 2), Is.True);
            Assert.That(overlay.Observe(2, 2), Is.False);
            Assert.That(overlay.Observe(3, 3), Is.True);
            Assert.That(overlay.Observe(3, 3), Is.False);
        }
    }
}
