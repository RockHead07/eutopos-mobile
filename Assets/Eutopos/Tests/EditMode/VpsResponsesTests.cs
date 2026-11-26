using System.Globalization;
using System.Numerics;
using System.Threading;
using NUnit.Framework;

namespace Eutopos.Core.Tests
{
    public class VpsResponsesTests
    {
        const string Ok = @"{""status"":""ok"",""inliers"":120,""correspondences"":300,""intrinsics_source"":""client"",
          ""pose_model"":{""position"":[0,0,0],""rotation_xyzw"":[0,0,0,1]},
          ""pose_building"":{""position"":[1.5,2.0,1.3],""rotation_xyzw"":[0,0,0,1]},
          ""area_id"":""floor10"",""map_version"":4,""t_s"":{""total"":0.9}}";

        [Test]
        public void OkAnswerCarriesThePoseInTheBuildingFrame()
        {
            var r = VpsResponses.ClassifyLocalize(200, Ok, false);
            Assert.That(r.Status, Is.EqualTo(VpsStatus.Ok));
            Assert.That(r.PositionG, Is.EqualTo(new Vector3(1.5f, 2.0f, 1.3f)));
            Assert.That(r.RotationG, Is.EqualTo(Quaternion.Identity));
            Assert.That((r.Inliers, r.AreaId, r.MapVersion), Is.EqualTo((120, "floor10", (int?)4)));
            Assert.That(r.TimingsS["total"], Is.EqualTo(0.9f).Within(1e-6f));
        }

        [Test]
        public void OnlyAnswersThatRetryingCannotFixStopTheTimer()
        {
            // 401/403 dan 503 tidak pulih dengan mengulang tiap 5 detik (spesifikasi bagian 9).
            Assert.That(VpsResponses.StopsTimer(VpsStatus.Unauthorized), Is.True);
            Assert.That(VpsResponses.StopsTimer(VpsStatus.NoMap), Is.True);
            foreach (var s in new[] { VpsStatus.Ok, VpsStatus.Failed, VpsStatus.NotAligned, VpsStatus.NetworkError, VpsStatus.ServerError })
                Assert.That(VpsResponses.StopsTimer(s), Is.False, s.ToString());
        }

        [Test]
        public void FewInliersOrFailedStatusIsFailed()
        {
            Assert.That(VpsResponses.ClassifyLocalize(200, Ok.Replace("120", "49"), false).Status, Is.EqualTo(VpsStatus.Failed));
            Assert.That(VpsResponses.ClassifyLocalize(200, Ok.Replace(@"""ok""", @"""failed"""), false).Status, Is.EqualTo(VpsStatus.Failed));
        }

        [Test]
        public void MissingBuildingPoseMeansNotAligned()
        {
            var body = Ok.Replace(@"{""position"":[1.5,2.0,1.3],""rotation_xyzw"":[0,0,0,1]}", "null");
            Assert.That(VpsResponses.ClassifyLocalize(200, body, false).Status, Is.EqualTo(VpsStatus.NotAligned));
        }

        [TestCase(302)]
        [TestCase(401)]
        [TestCase(403)]
        public void AccessRedirectsAndRefusalsAreUnauthorized(long code)
        {
            var r = VpsResponses.ClassifyLocalize(code, "<html>login</html>", false);
            Assert.That(r.Status, Is.EqualTo(VpsStatus.Unauthorized));
        }

        [Test]
        public void OtherOutcomes()
        {
            Assert.That(VpsResponses.ClassifyLocalize(503, "{}", false).Status, Is.EqualTo(VpsStatus.NoMap));
            Assert.That(VpsResponses.ClassifyLocalize(0, null, true).Status, Is.EqualTo(VpsStatus.NetworkError));
            Assert.That(VpsResponses.ClassifyLocalize(500, "boom", false).Status, Is.EqualTo(VpsStatus.ServerError));
            Assert.That(VpsResponses.ClassifyLocalize(200, "<html>", false).Status, Is.EqualTo(VpsStatus.ServerError));
        }

        // Cloudflare menjawab 5xx dengan halaman HTML saat server di belakang terowongan mati (530 = Error 1033)
        [TestCase(502)]
        [TestCase(504)]
        [TestCase(522)]
        [TestCase(530)]
        public void UnreachableServerBehindCloudflareIsANetworkError(long code)
        {
            const string page = "<!doctype html>\n<html class=\"no-js\"><title>Cloudflare Tunnel error</title></html>";
            var l = VpsResponses.ClassifyLocalize(code, page, false);
            var g = VpsResponses.ParseNavGraph(code, page, false);
            Assert.That((l.Status, g.Status), Is.EqualTo((VpsStatus.NetworkError, VpsStatus.NetworkError)));
            StringAssert.DoesNotContain("<", l.Detail);
            StringAssert.DoesNotContain("<", g.Detail);
        }

        [Test]
        public void HtmlBodiesNeverReachTheDetailShownOnScreen()
        {
            var r = VpsResponses.ClassifyLocalize(500, "<html><body>Internal Server Error</body></html>", false);
            Assert.That(r.Status, Is.EqualTo(VpsStatus.ServerError));
            StringAssert.DoesNotContain("<", r.Detail);
            StringAssert.Contains("500", r.Detail);
        }

        // jawaban 200 yang rusak tidak boleh melempar: pelempar mematikan coroutine dan scheduler macet
        [TestCase(@"{""status"":""ok"",""inliers"":120,""t_s"":{""total"":null},""pose_building"":null}")]
        [TestCase(@"{""status"":""ok"",""inliers"":120,""t_s"":{""total"":{}},""pose_building"":null}")]
        [TestCase(@"{""status"":""ok"",""inliers"":120,""pose_building"":{""rotation_xyzw"":[0,0,0,1]}}")]
        [TestCase(@"{""status"":""ok"",""inliers"":120,""pose_building"":{""position"":[1,2],""rotation_xyzw"":[0,0,0,1]}}")]
        [TestCase(@"{""status"":""ok"",""inliers"":""many""}")]
        [TestCase(@"{""status"":""ok"",""inliers"":120,""area_id"":{}}")]
        [TestCase(@"[]")]
        [TestCase(null)]
        public void MalformedOkBodyIsAServerError(string body)
        {
            Assert.That(VpsResponses.ClassifyLocalize(200, body, false).Status, Is.EqualTo(VpsStatus.ServerError));
        }

        const string Walk = @"{""frame"":""building"",""units"":""m"",""cell_m"":1.0,""origin"":[0,0],""width"":2,""height"":1,""bits"":""Aw=="",""targets"":[{""id"":""R1"",""name"":""Lab"",""x"":1.5,""y"":0.5}]}";

        [TestCase(@"{""area_id"":""a"",""walkable"":[]}")]
        [TestCase(@"{""area_id"":""a"",""walkable"":{""frame"":""x""}}")]
        [TestCase(@"{""area_id"":""a"",""walkable"":{""frame"":""building"",""units"":""m"",""cell_m"":1.0,""origin"":[0,0],""width"":40,""height"":1,""bits"":""Aw=="",""targets"":[]}}")]
        [TestCase(null)]
        public void MalformedNavGraphBodyIsAServerError(string body)
        {
            Assert.That(VpsResponses.ParseNavGraph(200, body, false).Status, Is.EqualTo(VpsStatus.ServerError));
        }

        [Test]
        public void NavGraphOutcomes()
        {
            var ok = VpsResponses.ParseNavGraph(200, @"{""area_id"":""floor10"",""map_version"":4,""revision"":""r1"",""walkable"":" + Walk + "}", false);
            Assert.That(ok.Status, Is.EqualTo(VpsStatus.Ok));
            Assert.That(ok.Nav.Targets[0].Name, Is.EqualTo("Lab"));
            Assert.That((ok.Revision, ok.AreaId, ok.MapVersion), Is.EqualTo(("r1", "floor10", (int?)4)));
            Assert.That(VpsResponses.ParseNavGraph(404, "{}", false).Status, Is.EqualTo(VpsStatus.NotFound));
            // server lama atau area tanpa terbitan walkable: tidak ada walkable, target nonaktif
            var old = VpsResponses.ParseNavGraph(200, @"{""area_id"":""a"",""map_version"":1,""graph"":{""frame"":""building""}}", false);
            Assert.That(old.Status, Is.EqualTo(VpsStatus.NotFound));
            var broken = VpsResponses.ParseNavGraph(200, @"{""area_id"":""a"",""map_version"":1,""walkable"":{""frame"":""x""}}", false);
            Assert.That(broken.Status, Is.EqualTo(VpsStatus.ServerError));
            StringAssert.Contains("frame", broken.Detail);
        }

        [Test]
        public void NumbersUseADotEvenOnAnIndonesianPhone()
        {
            var old = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = new CultureInfo("id-ID");
                Assert.That(VpsResponses.Number(1234.5f), Is.EqualTo("1234.5"));
            }
            finally { Thread.CurrentThread.CurrentCulture = old; }
        }

        [Test]
        public void LocalizeParsesOptionalR8AndR9FieldsAndDefaultsWhenAbsent()
        {
            var legacy = VpsResponses.ClassifyLocalize(200, Ok, false);
            Assert.That(legacy.InlierRatio, Is.Null);
            Assert.That(legacy.Ambiguous, Is.False);
            Assert.That(legacy.PriorUsed, Is.False);
            Assert.That(legacy.OutsidePrior, Is.False);
            Assert.That(legacy.DeepSearch, Is.False);

            const string enriched = @"{""contract_version"":1,""status"":""ok"",""inliers"":120,""correspondences"":300,
              ""inlier_ratio"":0.4,""reprojection_error_px_median"":1.35,""retrieval_top1"":0.84,
              ""ambiguous"":true,""prior_used"":true,""outside_prior"":true,""deep_search"":false,
              ""intrinsics_source"":""client"",
              ""pose_building"":{""position"":[1.5,2.0,1.3],""rotation_xyzw"":[0,0,0,1]},
              ""area_id"":""floor10"",""map_version"":4,""t_s"":{""total"":0.9}}";
            var r = VpsResponses.ClassifyLocalize(200, enriched, false);
            Assert.That(r.Status, Is.EqualTo(VpsStatus.Ok));
            Assert.That(r.InlierRatio, Is.EqualTo(0.4f).Within(1e-4f));
            Assert.That(r.ReprojectionErrorPxMedian, Is.EqualTo(1.35f).Within(1e-4f));
            Assert.That(r.RetrievalTop1, Is.EqualTo(0.84f).Within(1e-4f));
            Assert.That(r.Ambiguous, Is.True);
            Assert.That(r.PriorUsed, Is.True);
            Assert.That(r.OutsidePrior, Is.True);
            Assert.That(r.DeepSearch, Is.False);
        }

        [Test]
        public void ParseLocalizeMultiParsesConsensusNoConsensusLegacyAndErrors()
        {
            const string okMulti = @"{""contract_version"":1,""status"":""ok"",""reason"":null,
              ""alignment"":{""yaw_deg"":20.0,""translation"":[1.0,0.0,3.0]},
              ""frames_agreeing"":3,""frames_total"":4,""view_spread_deg"":35.0,""view_diverse"":true,
              ""inliers"":160,""correspondences"":200,""inlier_ratio"":0.8,""ambiguous"":false,
              ""area_id"":""floor10"",""map_version"":4,""t_s"":{""total"":0.42}}";
            var ok = VpsResponses.ParseLocalizeMulti(200, okMulti, false);
            Assert.That(ok.Status, Is.EqualTo(VpsStatus.Ok));
            Assert.That(ok.Alignment.HasValue, Is.True);
            Assert.That(ok.Alignment.Value.YawDeg, Is.EqualTo(20f).Within(1e-4f));
            Assert.That(ok.Alignment.Value.Translation, Is.EqualTo(new Vector3(1f, 0f, 3f)));
            Assert.That(ok.FramesAgreeing, Is.EqualTo(3));
            Assert.That(ok.FramesTotal, Is.EqualTo(4));
            Assert.That(ok.ViewSpreadDeg, Is.EqualTo(35f).Within(1e-4f));
            Assert.That(ok.ViewDiverse, Is.True);
            Assert.That(ok.Inliers, Is.EqualTo(160));

            // Server lama tanpa view_diverse -> dianggap view_diverse = false
            const string noDiverseField = @"{""contract_version"":1,""status"":""ok"",
              ""alignment"":{""yaw_deg"":10.0,""translation"":[0.0,0.0,0.0]},
              ""frames_agreeing"":2,""frames_total"":4,""inliers"":100,""t_s"":{""total"":0.3}}";
            var legacy = VpsResponses.ParseLocalizeMulti(200, noDiverseField, false);
            Assert.That(legacy.Status, Is.EqualTo(VpsStatus.Ok));
            Assert.That(legacy.ViewDiverse, Is.False);
            Assert.That(legacy.ViewSpreadDeg, Is.Null);

            const string noConsensus = @"{""contract_version"":1,""status"":""not_found"",""reason"":""no_consensus"",
              ""alignment"":null,""frames_agreeing"":0,""frames_total"":4,""view_spread_deg"":null,""view_diverse"":false,
              ""inliers"":160,""t_s"":{""total"":0.42}}";
            var nc = VpsResponses.ParseLocalizeMulti(200, noConsensus, false);
            Assert.That(nc.Status, Is.EqualTo(VpsStatus.NotFound));
            Assert.That(nc.Reason, Is.EqualTo("no_consensus"));
            Assert.That(nc.Alignment, Is.Null);
            Assert.That(nc.FramesAgreeing, Is.EqualTo(0));

            // 409 = peta belum diselaraskan; 401/503/network pakai pemetaan umum
            Assert.That(VpsResponses.ParseLocalizeMulti(409, "not aligned", false).Status, Is.EqualTo(VpsStatus.NotAligned));
            Assert.That(VpsResponses.ParseLocalizeMulti(401, "", false).Status, Is.EqualTo(VpsStatus.Unauthorized));
            Assert.That(VpsResponses.ParseLocalizeMulti(503, "", false).Status, Is.EqualTo(VpsStatus.NoMap));
            Assert.That(VpsResponses.ParseLocalizeMulti(0, null, true).Status, Is.EqualTo(VpsStatus.NetworkError));
            Assert.That(VpsResponses.ParseLocalizeMulti(200, "not json", false).Status, Is.EqualTo(VpsStatus.ServerError));
        }
    }
}
