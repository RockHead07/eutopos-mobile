using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Eutopos.Core.Capture;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Eutopos.Core.Tests
{
    public sealed class WalkCoverageTests
    {
        static JObject LoadFixture() =>
            JObject.Parse(File.ReadAllText(Path.Combine(
                UnityEngine.Application.dataPath, "Eutopos/Tests/EditMode/walk_view_cases.json")));

        static FrameRecord ParseFrame(JToken t)
        {
            var p = t["position"];
            var q = t["rotation_xyzw"];
            return new FrameRecord
            {
                File = (string)t["file"] ?? "",
                Segment = (int?)t["segment"] ?? 0,
                Position = new Vector3((float)p[0], (float)p[1], (float)p[2]),
                Rotation = new Quaternion((float)q[0], (float)q[1], (float)q[2], (float)q[3]),
            };
        }

        static Quaternion Yaw(float deg) =>
            Quaternion.CreateFromAxisAngle(Vector3.UnitY, deg * (float)Math.PI / 180f);

        static FrameRecord Photo(int idx, float x, float z, float yawDeg, int seg = 0) => new FrameRecord
        {
            File = $"{idx:D6}.jpg",
            Position = new Vector3(x, 1.3f, z),
            Rotation = Yaw(yawDeg),
            Segment = seg,
        };

        static IEnumerable<TestCaseData> ServerCases() =>
            LoadFixture()["cases"].Select(c => new TestCaseData(c).SetName("WalkView_" + (string)c["name"]));

        [TestCaseSource(nameof(ServerCases))]
        public void MatchesServerFixture(JToken c)
        {
            var frames = c["frames"].Select(ParseFrame).ToList();
            var testFrames = c["test_frames"].Type == JTokenType.Null
                ? null
                : c["test_frames"].Select(ParseFrame).ToList();

            var actual = WalkCoverage.Analyse(frames, testFrames);
            var expected = c["expected"];
            if (expected.Type == JTokenType.Null)
            {
                Assert.That(actual, Is.Null);
                return;
            }

            Assert.That(actual, Is.Not.Null);
            Assert.That(actual.Segment, Is.EqualTo((int)expected["segment"]));
            Assert.That(actual.Photos, Is.EqualTo((int)expected["photos"]));
            Assert.That(actual.PhotosTotal, Is.EqualTo((int)expected["photos_total"]));
            Assert.That(actual.PathM, Is.EqualTo((double)expected["path_m"]).Within(0.06));
            Assert.That(actual.LongestGapM, Is.EqualTo((double)expected["longest_gap_m"]).Within(0.06));
            Assert.That(actual.GapsOver12M, Is.EqualTo((int)expected["gaps_over_12m"]));
            Assert.That(actual.TestPhotos, Is.EqualTo((int?)expected["test_photos"]));
            Assert.That(actual.TestPhotosOnPath, Is.EqualTo((int?)expected["test_photos_on_path"]));
        }

        [Test]
        public void ExactBoundariesAndMidPhotoSelection()
        {
            // Jalur 1.99 m -> null; 2.0 m -> hasil.
            Assert.That(WalkCoverage.Analyse(new[] { Photo(1, 0, 0, 0), Photo(2, 0, 1.99f, 0) }, null), Is.Null);
            var exact2 = WalkCoverage.Analyse(new[] { Photo(1, 0, 0, 0), Photo(2, 0, 2.0f, 0) }, null);
            Assert.That(exact2, Is.Not.Null);
            Assert.That(exact2.PathM, Is.EqualTo(2.0).Within(0.06));

            // Batas 12 m sebelum pembulatan: 12.04 m -> 1 bentang, 12.00 m -> 0 bentang.
            var g1204 = WalkCoverage.Analyse(new[] { Photo(1, 0, 0, 0), Photo(2, 0, 6.02f, 0), Photo(3, 0, 12.04f, 0) }, null);
            Assert.That(g1204.LongestGapM, Is.EqualTo(12.0).Within(0.06));
            Assert.That(g1204.GapsOver12M, Is.EqualTo(1));
            Assert.That(g1204.LongGaps.Count, Is.EqualTo(1));
            Assert.That(g1204.LongGaps[0].MidPhoto.File, Is.EqualTo("000002.jpg"));
            Assert.That(g1204.LongGaps[0].HeadingDeg, Is.EqualTo(0.0).Within(0.5));

            var g1200 = WalkCoverage.Analyse(new[] { Photo(1, 0, 0, 0), Photo(2, 0, 6.0f, 0), Photo(3, 0, 12.0f, 0) }, null);
            Assert.That(g1200.GapsOver12M, Is.EqualTo(0));
            Assert.That(g1200.LongGaps.Count, Is.EqualTo(0));

            // Foto tengah bentang pada jalur 16 m memilih foto di z=8 m.
            var corridor = Enumerable.Range(0, 17).Select(i => Photo(i + 1, 0, i, 0)).ToList();
            var cov = WalkCoverage.Analyse(corridor, null);
            Assert.That(cov.LongGaps.Count, Is.EqualTo(1));
            Assert.That(cov.LongGaps[0].MidPhoto.File, Is.EqualTo("000009.jpg"));
            Assert.That(cov.LongGaps[0].LengthM, Is.EqualTo(16.0).Within(0.01));

            // DiagnosticLine memuat semua bidang server + t_s.
            var line = JObject.Parse(cov.DiagnosticLine(42.5));
            Assert.That((string)line["event"], Is.EqualTo("coverage_summary"));
            Assert.That((double)line["t_s"], Is.EqualTo(42.5));
            Assert.That((int)line["segment"], Is.EqualTo(0));
            Assert.That((int)line["photos"], Is.EqualTo(17));
            Assert.That((int)line["photos_total"], Is.EqualTo(17));
            Assert.That((double)line["path_m"], Is.EqualTo(16.0).Within(0.06));
            Assert.That((double)line["longest_gap_m"], Is.EqualTo(16.0).Within(0.06));
            Assert.That((int)line["gaps_over_12m"], Is.EqualTo(1));
            Assert.That(line["test_photos"].Type, Is.EqualTo(JTokenType.Null));
            Assert.That(line["test_photos_on_path"].Type, Is.EqualTo(JTokenType.Null));
        }
    }
}
