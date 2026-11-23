using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Eutopos.Spike.Tests
{
    public sealed class DepthCaptureTests
    {
        const string Frame = "{\"file\":\"000007.jpg\",\"t_ns\":10000000,\"tracking\":\"Tracking\"}";

        [TestCase(12500000L, 2.5)]
        [TestCase(7750000L, -2.25)]
        public void DepthLineHasExactFieldsAndSignedTimeOffset(long depthNs, double offset)
        {
            var row = JObject.Parse(DepthFields.Line(Frame, "000007", 3, 2, depthNs, 10000000));
            var expected = new JObject
            {
                ["file"] = "depth/000007.u16",
                ["confidence"] = "depth/000007.c8",
                ["width"] = 3,
                ["height"] = 2,
                ["t_ns"] = depthNs,
                ["dt_ms"] = offset,
            };
            Assert.That(JToken.DeepEquals(row["depth"], expected), Is.True);
        }

        [Test]
        public void MissingDepthPreservesOriginalFrame()
        {
            var row = JObject.Parse(DepthFields.Line(Frame));
            Assert.That(row["depth"].Type, Is.EqualTo(JTokenType.Null));
            row.Remove("depth");
            Assert.That(JToken.DeepEquals(row, JObject.Parse(Frame)), Is.True);
        }

        [Test]
        public void DepthBytesPreserveLittleEndianAndSkipPlanePadding()
        {
            byte[] source = { 0x34, 0x12, 0xaa, 0x78, 0x56, 0xbb, 0xee, 0xee, 0xbc, 0x9a, 0xcc, 0xf0, 0xde };
            byte[] packed = DepthFields.PackPlane(source, 2, 2, 8, 3, 2);
            Assert.That(packed.Length, Is.EqualTo(2 * 2 * 2));
            Assert.That(packed, Is.EqualTo(new byte[] { 0x34, 0x12, 0x78, 0x56, 0xbc, 0x9a, 0xf0, 0xde }));
        }

        [Test]
        public void ConfidenceBytesSkipRowPadding()
        {
            byte[] packed = DepthFields.PackPlane(new byte[] { 0, 128, 99, 255, 1 }, 2, 2, 3, 1, 1);
            Assert.That(packed, Is.EqualTo(new byte[] { 0, 128, 255, 1 }));
        }
    }
}
