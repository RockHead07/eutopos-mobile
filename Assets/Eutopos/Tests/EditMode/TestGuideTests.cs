using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Eutopos.Core.Capture;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Eutopos.Core.Tests
{
    public sealed class TestGuideTests
    {
        static Quaternion Yaw(float deg) =>
            Quaternion.CreateFromAxisAngle(Vector3.UnitY, deg * (float)Math.PI / 180f);

        static FrameRecord Photo(int idx, float x, float z, float yawDeg, int seg = 0) => new FrameRecord
        {
            File = $"{idx:D6}.jpg",
            Position = new Vector3(x, 1.3f, z),
            Rotation = Yaw(yawDeg),
            Segment = seg,
        };

        static List<FrameRecord> StraightCorridor(int lengthM = 12, int seg = 0) =>
            Enumerable.Range(0, lengthM + 1).Select(i => Photo(i + 1, 0, i, 0, seg)).ToList();

        [Test]
        public void SwingHintHidesBeyondTwoMetersAndReappearsOnReturn()
        {
            var swing = new SwingGuide();
            var drift = new CaptureDriftGuard();
            var manual = new ManualGuidance();
            var link = new LinkGuard();
            var records = new List<FrameRecord>();
            for (int i = 0; i <= 8; i++)
            {
                records.Add(Photo(i + 1, 0, i, 0));
                swing.ObservePhoto(records, detailGood: true, atRisk: false);
            }
            Assert.That(swing.Active, Is.True);

            // Kamera tepat 2.0 m dari titik permintaan (0, 8) masih dalam jangkauan.
            Assert.That(swing.IsCameraInRange(new Vector3(0, 1.3f, 10.0f)), Is.True);
            var inRange = CaptureHudPolicy.EvaluateMapHint(
                true, false, link, false, swing, true, 0, drift, false, manual, 10, 0,
                swingInRange: swing.IsCameraInRange(new Vector3(0, 1.3f, 10.0f)));
            Assert.That(inRange.Source, Is.EqualTo(MapHintSource.Swing));

            // Kamera di 2.01 m menyembunyikan pesan ayunan; pesan di bawahnya boleh tampil.
            Assert.That(swing.IsCameraInRange(new Vector3(0, 1.3f, 10.01f)), Is.False);
            drift.Observe(new FeatureWindow(3, 0, 0, 30, 0, 0));
            var outRange = CaptureHudPolicy.EvaluateMapHint(
                true, false, link, false, swing, true, 0, drift, false, manual, 10, 0,
                swingInRange: swing.IsCameraInRange(new Vector3(0, 1.3f, 10.01f)));
            Assert.That(outRange.Source, Is.EqualTo(MapHintSource.Drift));

            // Kamera kembali <= 2 m sebelum ada foto yang membatalkan -> pesan ayunan muncul lagi.
            var returned = CaptureHudPolicy.EvaluateMapHint(
                true, false, link, false, swing, true, 0, drift, false, manual, 10, 0,
                swingInRange: swing.IsCameraInRange(new Vector3(0, 1.3f, 9.5f)));
            Assert.That(returned.Source, Is.EqualTo(MapHintSource.Swing));
        }

        [Test]
        public void InactiveOnDifferentSegmentOrPathWithoutHeading()
        {
            var guide = new TestGuide(StraightCorridor(10, seg: 0));
            Assert.That(guide.IsActive(0), Is.True);
            Assert.That(guide.IsActive(1), Is.False);
            Assert.That(guide.EvaluateCamera(new Vector3(0, 1.3f, 5), 0, currentSegment: 1).Message, Is.Null);

            // Jalur tanpa arah (semua foto berjarak < 1 m).
            var shortGuide = new TestGuide(new[] { Photo(1, 0, 0, 0), Photo(2, 0, 0.5f, 0) });
            Assert.That(shortGuide.IsActive(0), Is.False);
        }

        [Test]
        public void ExactThresholdsForOnPathPairingAndPlaceSpacing()
        {
            var guide = new TestGuide(StraightCorridor(14));
            var tests = new List<FrameRecord>
            {
                Photo(1, 2.01f, 2, 0),    // > 2 m dari jalur -> tidak searah
                Photo(2, 2.0f, 2, 30.1f), // > 30 deg -> tidak searah
                Photo(3, 0.0f, 2, 29.0f), // pada jalur & <= 30 deg -> searah #1 (belum berpasangan)
                Photo(4, 0.0f, 4.01f, 180f), // > 2 m dari #3 (2.01 m) -> searah #2 (tidak berpasangan dengan #3)
                Photo(5, 0.0f, 2, -29.0f), // selisih dari #3 (29 deg) = 58 < 120 -> searah #3, tidak berpasangan
                Photo(6, 0.0f, 2, 150.01f), // selisih dari #3 = 121.01 >= 120 -> searah #4, berpasangan dengan #3! Tempat #1 di (0, 2).
                Photo(7, 0.0f, 3.99f, 0f), // < 2 m dari tempat #1 (1.99 m) -> searah #5, dilewati untuk tempat
                Photo(8, 0.0f, 4.0f, 0f),  // tepat 2.0 m dari tempat #1 -> searah #6, berpasangan dengan #4 (jarak 0.01 <= 2, selisih 180 >= 120)!
            };
            guide.Rebuild(tests);
            Assert.That(guide.PhotoCount, Is.EqualTo(8));
            Assert.That(guide.OnPathCount, Is.EqualTo(6));
            Assert.That(guide.PlaceCount, Is.EqualTo(2));

            // Undo foto terakhir (#8) membatalkan tempat #2.
            tests.RemoveAt(tests.Count - 1);
            guide.Rebuild(tests);
            Assert.That(guide.PlaceCount, Is.EqualTo(1));

            // Uji batas persis 119.9 deg vs 120.1 deg pada jalur sedikit membelok ke kiri (heading -5 lalu -10 deg).
            var bentMap = new List<FrameRecord>
            {
                Photo(1, 0f, 0f, 0), Photo(2, 0f, 2f, 0), Photo(3, 0f, 4f, 0),
                Photo(4, -0.35f, 6f, 0), Photo(5, -0.70f, 8f, 0), Photo(6, -1.05f, 10f, 0),
            };
            var bentGuide = new TestGuide(bentMap);
            bentGuide.Rebuild(new[] { Photo(1, 0f, 4f, 24.0f), Photo(2, -0.35f, 5.5f, 143.9f) });
            Assert.That(bentGuide.OnPathCount, Is.EqualTo(2));
            Assert.That(bentGuide.PlaceCount, Is.EqualTo(0));
            bentGuide.Rebuild(new[] { Photo(1, 0f, 4f, 24.0f), Photo(2, -0.35f, 5.5f, 144.1f) });
            Assert.That(bentGuide.OnPathCount, Is.EqualTo(2));
            Assert.That(bentGuide.PlaceCount, Is.EqualTo(1));
        }

        [Test]
        public void RoundTripCorridorPicksOppositeToUnpairedPhoto()
        {
            // Jalur pergi-pulang: pergi +Z di x=0 (arah 0 deg), pulang -Z di x=0.5 (arah 180 deg).
            var map = new List<FrameRecord>();
            for (int i = 0; i <= 8; i++) map.Add(Photo(map.Count + 1, 0f, i, 0));
            for (int i = 8; i >= 0; i--) map.Add(Photo(map.Count + 1, 0.5f, i, 180));

            var guide = new TestGuide(map);
            // Foto uji #1 menghadap 0 deg di x=0.5, z=4 (foto peta terdekat dari leg pulang yang arahnya 180 deg).
            guide.Rebuild(new[] { Photo(1, 0.5f, 4f, 0f) });
            Assert.That(guide.OnPathCount, Is.EqualTo(1));

            // Sasaran harus berlawanan dengan foto #1 (yakni 180 deg), bukan 0 deg.
            var hint = guide.EvaluateCamera(new Vector3(0.5f, 1.3f, 4f), cameraHeadingDeg: 0.0, currentSegment: 0);
            Assert.That(hint.Message, Is.EqualTo("Now turn around and take another."));
            Assert.That(hint.TargetHeadingDeg.HasValue, Is.True);
            Assert.That(WalkCoverage.AngleDiff(hint.TargetHeadingDeg.Value, 180.0), Is.LessThan(0.5));
        }

        [Test]
        public void AllTableCRowsAndTwentyDegreeAlignment()
        {
            var guide = new TestGuide(StraightCorridor(20));

            // Baris 1: > 2 m dari jalur.
            var r1 = guide.EvaluateCamera(new Vector3(2.01f, 1.3f, 5f), 0, 0);
            Assert.That(r1.Message, Is.EqualTo("Walk along your scanned route."));
            Assert.That(r1.TargetHeadingDeg, Is.Null);

            // Baris 4: belum ada foto searah di dekat sini -> pilih arah terdekat kamera (kamera 40 deg -> sasaran 0 deg).
            var r4 = guide.EvaluateCamera(new Vector3(0, 1.3f, 5f), 40.0, 0);
            Assert.That(r4.Message, Is.EqualTo("Face along your route and take a photo."));
            Assert.That(WalkCoverage.AngleDiff(r4.TargetHeadingDeg.Value, 0.0), Is.LessThan(0.5));

            // Baris 4 dengan kamera 140 deg -> arah terdekat 180 deg.
            var r4Back = guide.EvaluateCamera(new Vector3(0, 1.3f, 5f), 140.0, 0);
            Assert.That(WalkCoverage.AngleDiff(r4Back.TargetHeadingDeg.Value, 180.0), Is.LessThan(0.5));

            // Baris 4 kamera <= 20 deg dari sasaran -> Good. Take a photo here.
            Assert.That(guide.EvaluateCamera(new Vector3(0, 1.3f, 5f), 20.0, 0).Message,
                Is.EqualTo("Good. Take a photo here."));
            Assert.That(guide.EvaluateCamera(new Vector3(0, 1.3f, 5f), 20.1, 0).Message,
                Is.EqualTo("Face along your route and take a photo."));

            // Baris 3: ada 1 foto searah di z=5 menghadap 0 deg -> minta balik ke 180 deg.
            var tests = new List<FrameRecord> { Photo(1, 0, 5, 0) };
            guide.Rebuild(tests);
            var r3 = guide.EvaluateCamera(new Vector3(0, 1.3f, 5f), 10.0, 0);
            Assert.That(r3.Message, Is.EqualTo("Now turn around and take another."));
            Assert.That(WalkCoverage.AngleDiff(r3.TargetHeadingDeg.Value, 180.0), Is.LessThan(0.5));
            Assert.That(guide.EvaluateCamera(new Vector3(0, 1.3f, 5f), 160.0, 0).Message,
                Is.EqualTo("Good. Take a photo here."));

            // Baris 2 (tempat 1 < 3): selesai tempat pertama di z=5.
            tests.Add(Photo(2, 0, 5, 180));
            guide.Rebuild(tests);
            var r2Low = guide.EvaluateCamera(new Vector3(0, 1.3f, 6.99f), 0, 0);
            Assert.That(r2Low.Message, Is.EqualTo("Place 1 of 3 done. Walk on to the next one."));
            Assert.That(r2Low.TargetHeadingDeg, Is.Null);

            // Baris 2 (tempat 3 >= 3): selesaikan tempat 2 di z=10 dan tempat 3 di z=15.
            tests.Add(Photo(3, 0, 10, 0));
            tests.Add(Photo(4, 0, 10, 180));
            tests.Add(Photo(5, 0, 15, 0));
            tests.Add(Photo(6, 0, 15, 180));
            guide.Rebuild(tests);
            Assert.That(guide.PlaceCount, Is.EqualTo(3));
            var r2Done = guide.EvaluateCamera(new Vector3(0, 1.3f, 15f), 0, 0);
            Assert.That(r2Done.Message, Is.EqualTo("3 places done. You can finish now."));
            Assert.That(r2Done.TargetHeadingDeg, Is.Null);
        }

        [Test]
        public void TestShotAllowsWithinOneMeterAtSixtyDegreesSameSegmentOnly()
        {
            var prev = new[] { Photo(1, 0, 0, 0, seg: 0) };

            // < 1 m dan 59.9 deg -> ditolak.
            Assert.That(CapturePolicy.TestShot(true, 0f, new Vector3(0.5f, 1.3f, 0), Yaw(59.9f), 0, prev),
                Is.EqualTo(ShotDecision.TooCloseToTest));

            // < 1 m dan >= 60 deg di segmen sama -> diterima (termasuk tanda kuaternion terbalik).
            Assert.That(CapturePolicy.TestShot(true, 0f, new Vector3(0.5f, 1.3f, 0), Yaw(60.01f), 0, prev),
                Is.EqualTo(ShotDecision.Capture));
            Assert.That(CapturePolicy.TestShot(true, 0f, new Vector3(0.5f, 1.3f, 0), -Yaw(60.01f), 0, prev),
                Is.EqualTo(ShotDecision.Capture));

            // Pitch 65 deg (rotasi 3D penuh) di posisi sama -> diterima.
            var pitch = Quaternion.CreateFromAxisAngle(Vector3.UnitX, 65f * (float)Math.PI / 180f);
            Assert.That(CapturePolicy.TestShot(true, 0f, new Vector3(0, 1.3f, 0), pitch, 0, prev),
                Is.EqualTo(ShotDecision.Capture));

            // Segmen berbeda pada jarak < 1 m tetap ditolak walau selisih arah 180 deg.
            Assert.That(CapturePolicy.TestShot(true, 0f, new Vector3(0.5f, 1.3f, 0), Yaw(180f), 1, prev),
                Is.EqualTo(ShotDecision.TooCloseToTest));

            // Jarak >= 1 m selalu diterima.
            Assert.That(CapturePolicy.TestShot(true, 0f, new Vector3(1.0f, 1.3f, 0), Yaw(0f), 1, prev),
                Is.EqualTo(ShotDecision.Capture));
        }

        [Test]
        public void TelemetryUploadDialogAndDiagnosticLineMatchSpec()
        {
            // Telemetri aktif tunggal & jamak vs tidak aktif.
            Assert.That(CaptureHudPolicy.TelemetryLine(true, 1, 0, testPlaces: 0),
                Is.EqualTo("1 test photo · 0 / 3 places"));
            Assert.That(CaptureHudPolicy.TelemetryLine(true, 4, 0, testPlaces: 2),
                Is.EqualTo("4 test photos · 2 / 3 places"));
            Assert.That(CaptureHudPolicy.TelemetryLine(true, 4, 0, testPlaces: null),
                Is.EqualTo("4 / 5 test photos"));

            // Dialog sebelum unggah: aktif & tempat < 3 -> peringatan.
            string warnBody = CaptureHudPolicy.FinishTestDialogMessage(20, 5, true, 1,
                out string warnTitle, out string warnConfirm, out bool warnAccent);
            Assert.That(warnTitle, Is.EqualTo("Test photos may be too easy"));
            Assert.That(warnConfirm, Is.EqualTo("Upload Anyway"));
            Assert.That(warnAccent, Is.True);
            Assert.That(warnBody, Does.Contain("Only 1 of 3 places were photographed in both walking directions, so the test result may be too optimistic."));

            // Aktif & tempat >= 3 atau tidak aktif -> dialog tidak berubah.
            string okBody = CaptureHudPolicy.FinishTestDialogMessage(20, 6, true, 3,
                out string okTitle, out string okConfirm, out bool okAccent);
            Assert.That(okTitle, Is.EqualTo("Start Upload?"));
            Assert.That(okConfirm, Is.EqualTo("Start Upload"));
            Assert.That(okAccent, Is.False);
            Assert.That(okBody, Does.Not.Contain("optimistic"));

            string offBody = CaptureHudPolicy.FinishTestDialogMessage(20, 5, false, 0,
                out string offTitle, out string offConfirm, out bool offAccent);
            Assert.That(offTitle, Is.EqualTo("Start Upload?"));
            Assert.That(offConfirm, Is.EqualTo("Start Upload"));
            Assert.That(offAccent, Is.False);
            Assert.That(offBody, Does.Not.Contain("optimistic"));

            // Log test_place.
            var j = JObject.Parse(TestGuide.DiagnosticLine(22.5, 4, 3, 1));
            Assert.That((string)j["event"], Is.EqualTo("test_place"));
            Assert.That((double)j["t_s"], Is.EqualTo(22.5));
            Assert.That((int)j["photo_count"], Is.EqualTo(4));
            Assert.That((int)j["on_path_count"], Is.EqualTo(3));
            Assert.That((int)j["places"], Is.EqualTo(1));
        }
    }
}
