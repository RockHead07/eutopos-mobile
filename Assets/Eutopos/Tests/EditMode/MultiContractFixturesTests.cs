using System.IO;
using NUnit.Framework;

namespace Eutopos.Core.Tests
{
    /// <summary>
    /// Jawaban /localize-multi yang sebenarnya, disalin byte demi byte dari eutopos-vps tests/fixtures/
    /// (localize_multi_ok.json, localize_multi_no_consensus.json). Ubah di server, lalu salin ulang.
    /// </summary>
    public class MultiContractFixturesTests
    {
        static string Read(string name) =>
            File.ReadAllText(Path.Combine(UnityEngine.Application.dataPath, "Eutopos/Tests/EditMode/" + name));

        [Test]
        public void MultiOkFixtureParsesConsensusAndViewDiversity()
        {
            var r = VpsResponses.ParseLocalizeMulti(200, Read("localize_multi_ok.json"), false);
            Assert.That(r.Status, Is.EqualTo(VpsStatus.Ok));
            Assert.That(r.Alignment, Is.Not.Null);
            Assert.That(r.Alignment.Value.YawDeg, Is.EqualTo(20f).Within(1e-4f));
            Assert.That(r.Alignment.Value.Translation.X, Is.EqualTo(1f).Within(1e-4f));
            Assert.That(r.Alignment.Value.Translation.Z, Is.EqualTo(3f).Within(1e-4f));
            Assert.That((r.FramesAgreeing, r.FramesTotal), Is.EqualTo((3, 4)));
            Assert.That(r.ViewSpreadDeg, Is.EqualTo(35f).Within(1e-4f));
            Assert.That(r.ViewDiverse, Is.True);
        }

        [Test]
        public void MultiNoConsensusFixtureIsNotOkAndHasNoAlignment()
        {
            var r = VpsResponses.ParseLocalizeMulti(200, Read("localize_multi_no_consensus.json"), false);
            Assert.That(r.Status, Is.Not.EqualTo(VpsStatus.Ok));
            Assert.That(r.Reason, Is.EqualTo("no_consensus"));
            Assert.That(r.Alignment, Is.Null);
            Assert.That(r.ViewDiverse, Is.False);
        }
    }
}
