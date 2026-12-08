using System.Collections.Generic;
using System.Linq;
using Eutopos.Core.Capture;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Eutopos.Core.Tests
{
    public sealed class CapturePerfTests
    {
        [Test]
        public void FrameStatsSummarizesPercentiles()
        {
            var samples = Enumerable.Range(1, 100).Reverse().Select(value => (float)value).ToList();
            Assert.That(CapturePerf.FrameStats(samples), Is.EqualTo((50f, 95f, 100f)));
        }

        [Test]
        public void FrameStatsEmptyIsNull()
        {
            Assert.That(CapturePerf.FrameStats(new List<float>()), Is.Null);
        }

        [Test]
        public void PerfLineHasAllFields()
        {
            var frame = JObject.Parse(CapturePerf.FrameLine(5, 10, 2, true, 1, (50f, 95f, 100f), 2L << 20, 4L << 20, 3, -1));
            Assert.That(frame.Properties().Select(p => p.Name), Is.EquivalentTo(new[]
            {
                "t_s", "photos", "segment", "tracking", "losses", "frame_ms_p50", "frame_ms_p95", "frame_ms_max",
                "mono_used_mb", "mono_heap_mb", "gc_count", "thermal"
            }));
            Assert.That(frame.Value<double>("mono_used_mb"), Is.EqualTo(2.0));
            Assert.That(frame.Value<int>("thermal"), Is.EqualTo(-1));
            var shot = JObject.Parse(CapturePerf.ShotLine(10, 1, 2, 3, 4, 11));
            Assert.That(shot.Properties().Select(p => p.Name), Is.EquivalentTo(new[]
            {
                "shot", "convert_ms", "rotate_ms", "encode_ms", "save_ms", "main_ms"
            }));
            Assert.That(shot.Value<double>("main_ms"), Is.EqualTo(11.0));
        }
    }
}
