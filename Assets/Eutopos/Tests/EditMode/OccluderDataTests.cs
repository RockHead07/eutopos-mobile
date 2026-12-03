using System;
using System.IO;
using System.Text;
using NUnit.Framework;

namespace Eutopos.Core.Tests
{
    public class OccluderDataTests
    {
        static byte[] BuildEocc(string magic, uint version, float floorZ, float[] positionsG, uint[] indices)
        {
            using (var ms = new MemoryStream())
            using (var bw = new BinaryWriter(ms, Encoding.ASCII))
            {
                bw.Write(Encoding.ASCII.GetBytes(magic));
                bw.Write(version);
                bw.Write((uint)(positionsG.Length / 3));
                bw.Write((uint)indices.Length);
                bw.Write(floorZ);
                foreach (float v in positionsG) bw.Write(v);
                foreach (uint idx in indices) bw.Write(idx);
                return ms.ToArray();
            }
        }

        [Test]
        public void ParsesValidFile()
        {
            var data = BuildEocc(
                "EOCC",
                1u,
                -0.2435f,
                new[] { 1f, 2f, 3f, 4f, 5f, 6f, 7f, 8f, 9f },
                new[] { 0u, 1u, 2u });

            var occ = OccluderData.Parse(data);

            Assert.That(occ.FloorZ, Is.EqualTo(-0.2435f).Within(1e-6f));
            // Posisi G (1, 2, 3) dipetakan ke B (1, 3, 2) lewat FrameConvert.GToB.
            Assert.That(occ.PositionsB, Is.EqualTo(new[] { 1f, 3f, 2f, 4f, 6f, 5f, 7f, 9f, 8f }));
            // Urutan simpul segitiga dibalik dari (0, 1, 2) menjadi (0, 2, 1) karena pencerminan sumbu.
            Assert.That(occ.Indices, Is.EqualTo(new[] { 0, 2, 1 }));
        }

        [Test]
        public void RejectsBadMagic()
        {
            var data = BuildEocc("NOPE", 1u, 0f, new[] { 0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f }, new[] { 0u, 1u, 2u });
            Assert.Throws<FormatException>(() => OccluderData.Parse(data));
        }

        [Test]
        public void RejectsWrongVersion()
        {
            var data = BuildEocc("EOCC", 2u, 0f, new[] { 0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f }, new[] { 0u, 1u, 2u });
            Assert.Throws<FormatException>(() => OccluderData.Parse(data));
        }

        [Test]
        public void RejectsTruncated()
        {
            var full = BuildEocc("EOCC", 1u, 0f, new[] { 0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f }, new[] { 0u, 1u, 2u });
            var cut = new byte[full.Length - 4];
            Array.Copy(full, cut, cut.Length);
            Assert.Throws<FormatException>(() => OccluderData.Parse(cut));
            Assert.Throws<FormatException>(() => OccluderData.Parse(new byte[10]));
            Assert.Throws<FormatException>(() => OccluderData.Parse(null));
        }

        [Test]
        public void RejectsIndexOutOfRange()
        {
            var data = BuildEocc("EOCC", 1u, 0f, new[] { 0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f }, new[] { 0u, 1u, 3u });
            Assert.Throws<FormatException>(() => OccluderData.Parse(data));
        }

        [Test]
        public void ArrowFloorYUsesFloorZ()
        {
            Assert.That(ArrowHeight.FloorY(-0.2435f), Is.EqualTo(-0.2135f).Within(1e-6f));
            Assert.That(ArrowHeight.FloorY(null), Is.EqualTo(0.03f).Within(1e-6f));
        }
    }
}
