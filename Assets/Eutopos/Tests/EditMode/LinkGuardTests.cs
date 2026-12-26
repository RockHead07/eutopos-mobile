using System;
using System.Collections.Generic;
using System.Numerics;
using Eutopos.Core.Capture;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Eutopos.Core.Tests
{
    public sealed class LinkGuardTests
    {
        const string ReturnMsg = "Blank view. Return to the white frame, then continue.";
        const string FallbackMsg = "Blank view. Aim at a sign or doorway.";

        static Quaternion Yaw(float deg) =>
            Quaternion.CreateFromAxisAngle(Vector3.UnitY, deg * (float)Math.PI / 180f);

        static FrameRecord Photo(int index, float x, float yawDeg, int segment = 0) => new FrameRecord
        {
            File = $"{index:D6}.jpg",
            Position = Vector3.UnitX * x,
            Rotation = Yaw(yawDeg),
            Segment = segment,
        };

        static void SeedHistory(LinkGuard guard, List<FrameRecord> records, int count = 10, double energy = 100, int points = 80)
        {
            for (int i = 0; i < count; i++)
            {
                var p = Photo(records.Count + 1, i * 0.5f, 0f);
                records.Add(p);
                guard.ObservePhoto(records, energy, points, i);
            }
        }

        [Test]
        public void EntersAfterTwoBadPivotPhotosAndSetsReturnToLastGood()
        {
            var guard = new LinkGuard();
            var records = new List<FrameRecord>();
            SeedHistory(guard, records, count: 10, energy: 100, points: 80);
            var lastGood = records[records.Count - 1];

            // Foto buruk 1: jarak < 0.15 m dari 2 foto sebelumnya? Pastikan tiga foto terakhir di posisi berdekatan.
            records.Add(Photo(11, 5.0f, 0f));
            guard.ObservePhoto(records, 100, 80, 10);
            lastGood = records[records.Count - 1];

            records.Add(Photo(12, 5.05f, 8f));
            guard.ObservePhoto(records, 50, 50, 11); // medioker, bukan good dan bukan bad

            records.Add(Photo(13, 5.10f, 16f)); // jarak dari #11 = 0.10 < 0.15, putar 8+8=16 >= 15, rasio 0.34 < 0.35
            guard.ObservePhoto(records, 34, 50, 12);
            Assert.That(guard.AtRisk, Is.False);

            records.Add(Photo(14, 5.12f, 24f)); // jarak dari #12 = 0.07 < 0.15, putar 8+8=16 >= 15, rasio 0.34 < 0.35
            guard.ObservePhoto(records, 34, 50, 13);
            Assert.That(guard.AtRisk, Is.True);
            Assert.That(guard.ReturnTo, Is.SameAs(lastGood));
            Assert.That(guard.Message(13), Is.EqualTo(ReturnMsg));
        }

        [Test]
        public void ThresholdBoundariesForDistanceRotationRatioAndPoints()
        {
            // Jarak tepat 0.15 m bukan pivot; 0.149 m adalah pivot.
            var g1 = new LinkGuard();
            var r1 = new List<FrameRecord>();
            SeedHistory(g1, r1);
            r1.Add(Photo(11, 5.0f, 0f)); g1.ObservePhoto(r1, 100, 80, 10);
            r1.Add(Photo(12, 5.075f, 8f)); g1.ObservePhoto(r1, 10, 10, 11);
            r1.Add(Photo(13, 5.15f, 16f)); g1.ObservePhoto(r1, 10, 10, 12); // jarak tepat 0.15 -> bukan pivot
            r1.Add(Photo(14, 5.225f, 24f)); g1.ObservePhoto(r1, 10, 10, 13); // jarak tepat 0.15 -> bukan pivot
            Assert.That(g1.AtRisk, Is.False);

            // Putaran total 14.9 deg bukan pivot; 15.0 deg adalah pivot.
            var g2 = new LinkGuard();
            var r2 = new List<FrameRecord>();
            SeedHistory(g2, r2);
            r2.Add(Photo(11, 5.0f, 0f)); g2.ObservePhoto(r2, 100, 80, 10);
            r2.Add(Photo(12, 5.02f, 7.4f)); g2.ObservePhoto(r2, 10, 10, 11);
            r2.Add(Photo(13, 5.04f, 14.9f)); g2.ObservePhoto(r2, 10, 10, 12); // 14.9 < 15
            r2.Add(Photo(14, 5.06f, 22.3f)); g2.ObservePhoto(r2, 10, 10, 13); // 14.9 < 15
            Assert.That(g2.AtRisk, Is.False);

            // Rasio tepat 0.35 dan pointsP50 tepat 30 bukan foto buruk.
            var g3 = new LinkGuard();
            var r3 = new List<FrameRecord>();
            SeedHistory(g3, r3, count: 10, energy: 100, points: 80);
            r3.Add(Photo(11, 5.0f, 0f)); g3.ObservePhoto(r3, 100, 80, 10);
            r3.Add(Photo(12, 5.02f, 8f)); g3.ObservePhoto(r3, 100, 80, 11);
            r3.Add(Photo(13, 5.04f, 16f)); g3.ObservePhoto(r3, 35, 30, 12);
            r3.Add(Photo(14, 5.06f, 24f)); g3.ObservePhoto(r3, 35, 30, 13);
            Assert.That(g3.AtRisk, Is.False);

            // pointsP50 = 29 memicu walau rasio sehat; keluar butuh rasio >= 0.6 DAN points >= 60 (atau null).
            r3.Add(Photo(15, 5.08f, 32f)); g3.ObservePhoto(r3, 90, 29, 14);
            r3.Add(Photo(16, 5.10f, 40f)); g3.ObservePhoto(r3, 90, 29, 15);
            Assert.That(g3.AtRisk, Is.True);

            // Rasio 0.599 belum keluar; points 59 belum keluar.
            r3.Add(Photo(17, 6.0f, 40f)); g3.ObservePhoto(r3, 59.9, 80, 16);
            Assert.That(g3.AtRisk, Is.True);
            r3.Add(Photo(18, 6.5f, 40f)); g3.ObservePhoto(r3, 80, 59, 17);
            Assert.That(g3.AtRisk, Is.True);

            // Rasio >= 0.6 dan points >= 60 keluar.
            r3.Add(Photo(19, 7.0f, 40f)); g3.ObservePhoto(r3, 60, 60, 18);
            Assert.That(g3.AtRisk, Is.False);
            Assert.That(g3.ReturnTo, Is.Null);
        }

        [Test]
        public void MixedSegmentsDoNotCountAsPivot()
        {
            var guard = new LinkGuard();
            var records = new List<FrameRecord>();
            SeedHistory(guard, records);
            records.Add(Photo(11, 5.0f, 0f, segment: 0)); guard.ObservePhoto(records, 100, 80, 10);
            records.Add(Photo(12, 5.02f, 8f, segment: 0)); guard.ObservePhoto(records, 10, 10, 11);
            records.Add(Photo(13, 5.04f, 16f, segment: 1)); guard.ObservePhoto(records, 10, 10, 12);
            records.Add(Photo(14, 5.06f, 24f, segment: 1)); guard.ObservePhoto(records, 10, 10, 13);
            Assert.That(guard.AtRisk, Is.False);
        }

        [Test]
        public void FewerThanTenHistorySamplesYieldsRatioOne()
        {
            var guard = new LinkGuard();
            var records = new List<FrameRecord>();
            for (int i = 0; i < 6; i++)
            {
                records.Add(Photo(i + 1, 0f, i * 10f));
                guard.ObservePhoto(records, i < 4 ? 100 : 1, 80, i);
            }
            Assert.That(guard.AtRisk, Is.False);
            Assert.That(guard.LastEdgeRatio, Is.EqualTo(1.0));
        }

        [Test]
        public void NullSignalsAreIgnoredAndBothNullLeavesStateUnchanged()
        {
            var guard = new LinkGuard();
            var records = new List<FrameRecord>();
            SeedHistory(guard, records);

            records.Add(Photo(11, 5.0f, 0f)); guard.ObservePhoto(records, 100, 80, 10);
            records.Add(Photo(12, 5.02f, 8f)); guard.ObservePhoto(records, 50, 50, 11);
            records.Add(Photo(13, 5.04f, 16f)); guard.ObservePhoto(records, 10, null, 12); // bad #1 (edge only)
            records.Add(Photo(14, 5.05f, 24f)); guard.ObservePhoto(records, null, null, 13); // kedua null -> tidak berubah
            records.Add(Photo(15, 5.06f, 32f)); guard.ObservePhoto(records, null, 20, 14); // bad #2 (points only) -> masuk AtRisk!
            Assert.That(guard.AtRisk, Is.True);

            // Kedua null saat AtRisk tidak keluar.
            records.Add(Photo(16, 6.0f, 32f)); guard.ObservePhoto(records, null, null, 15);
            Assert.That(guard.AtRisk, Is.True);

            // edge >= 0.6 dengan points null keluar.
            records.Add(Photo(17, 6.5f, 32f)); guard.ObservePhoto(records, 80, null, 16);
            Assert.That(guard.AtRisk, Is.False);
        }

        [Test]
        public void MessageShowsForEightSecondsAndRespectsFifteenSecondCooldown()
        {
            var guard = new LinkGuard();
            var records = new List<FrameRecord>();
            SeedHistory(guard, records);
            records.Add(Photo(11, 5.0f, 0f)); guard.ObservePhoto(records, 100, 80, 10);
            records.Add(Photo(12, 5.02f, 8f)); guard.ObservePhoto(records, 50, 50, 11);
            records.Add(Photo(13, 5.04f, 16f)); guard.ObservePhoto(records, 10, 10, 12);
            records.Add(Photo(14, 5.06f, 24f)); guard.ObservePhoto(records, 10, 10, 13);

            Assert.That(guard.AtRisk, Is.True);
            Assert.That(guard.Message(13), Is.EqualTo(ReturnMsg));
            Assert.That(guard.Message(20.99), Is.EqualTo(ReturnMsg));
            Assert.That(guard.Message(21.0), Is.Null);

            // Masih AtRisk: foto buruk baru sebelum 15 detik sejak t=13 tidak memunculkan pesan lagi.
            records.Add(Photo(15, 5.07f, 32f)); guard.ObservePhoto(records, 10, 10, 27.99);
            Assert.That(guard.Message(27.99), Is.Null);

            // Tepat 15 detik sejak t=13 (t=28) -> pesan muncul lagi selama 8 detik.
            records.Add(Photo(16, 5.08f, 40f)); guard.ObservePhoto(records, 10, 10, 28.0);
            Assert.That(guard.Message(28.0), Is.EqualTo(ReturnMsg));
            Assert.That(guard.Message(35.99), Is.EqualTo(ReturnMsg));
            Assert.That(guard.Message(36.0), Is.Null);

            // Keluar di t=30, masuk kembali di t=35 (< 15 detik sejak t=28) -> tetap AtRisk tanpa pesan.
            records.Add(Photo(17, 6.0f, 40f)); guard.ObservePhoto(records, 100, 80, 30);
            Assert.That(guard.AtRisk, Is.False);
            records.Add(Photo(18, 6.02f, 48f)); guard.ObservePhoto(records, 50, 50, 31);
            records.Add(Photo(19, 6.04f, 56f)); guard.ObservePhoto(records, 10, 10, 32);
            records.Add(Photo(20, 6.06f, 64f)); guard.ObservePhoto(records, 10, 10, 35);
            Assert.That(guard.AtRisk, Is.True);
            Assert.That(guard.Message(35), Is.Null);
        }

        [Test]
        public void FallbackMessageWhenReturnToIsNull()
        {
            var guard = new LinkGuard();
            var records = new List<FrameRecord>();
            // Tanpa foto sehat sebelumnya, picu lewat pointsP50 < 30.
            records.Add(Photo(1, 0f, 0f)); guard.ObservePhoto(records, null, 40, 0);
            records.Add(Photo(2, 0.02f, 8f)); guard.ObservePhoto(records, null, 40, 1);
            records.Add(Photo(3, 0.04f, 16f)); guard.ObservePhoto(records, null, 20, 2);
            records.Add(Photo(4, 0.06f, 24f)); guard.ObservePhoto(records, null, 20, 3);
            Assert.That(guard.AtRisk, Is.True);
            Assert.That(guard.ReturnTo, Is.Null);
            Assert.That(guard.Message(3), Is.EqualTo(FallbackMsg));
        }

        [Test]
        public void UndoEndsAtRiskAndClearsDeletedReturnTo()
        {
            var guard = new LinkGuard();
            var records = new List<FrameRecord>();
            SeedHistory(guard, records);
            records.Add(Photo(11, 5.0f, 0f)); guard.ObservePhoto(records, 100, 80, 10);
            var good = records[records.Count - 1];
            records.Add(Photo(12, 5.02f, 8f)); guard.ObservePhoto(records, 50, 50, 11);
            records.Add(Photo(13, 5.04f, 16f)); guard.ObservePhoto(records, 10, 10, 12);
            records.Add(Photo(14, 5.06f, 24f)); guard.ObservePhoto(records, 10, 10, 13);
            Assert.That(guard.AtRisk, Is.True);
            Assert.That(guard.ReturnTo, Is.SameAs(good));

            records.RemoveAt(records.Count - 1);
            guard.ObserveUndo(records);
            Assert.That(guard.AtRisk, Is.False);
            Assert.That(guard.ReturnTo, Is.Null);

            // Hapus sampai foto good ikut terhapus, lalu picu ulang: ReturnTo tidak boleh menunjuk foto terhapus.
            records.Remove(good);
            guard.ObserveUndo(records);
            records.Add(Photo(15, 5.08f, 32f)); guard.ObservePhoto(records, 10, 10, 30);
            records.Add(Photo(16, 5.10f, 40f)); guard.ObservePhoto(records, 10, 10, 31);
            Assert.That(guard.ReturnTo, Is.Not.SameAs(good));
        }

        [Test]
        public void DiagnosticLineHasRequiredFields()
        {
            var line = JObject.Parse(LinkGuard.DiagnosticLine(12.5, "enter", 14, 0.25, 18, "000011.jpg", ReturnMsg));
            Assert.That((string)line["event"], Is.EqualTo("link_guard"));
            Assert.That((double)line["t_s"], Is.EqualTo(12.5));
            Assert.That((string)line["state"], Is.EqualTo("enter"));
            Assert.That((int)line["photo_index"], Is.EqualTo(14));
            Assert.That((double)line["edge_ratio"], Is.EqualTo(0.25));
            Assert.That((int)line["points_p50"], Is.EqualTo(18));
            Assert.That((string)line["return_to"], Is.EqualTo("000011.jpg"));
            Assert.That((string)line["message"], Is.EqualTo(ReturnMsg));
        }

        [Test]
        public void MapHintPriorityOrderSuppressesMovementPivotAndLosingDetail()
        {
            var drift = new CaptureDriftGuard();
            var manual = new ManualGuidance();
            var link = new LinkGuard();
            var records = new List<FrameRecord>();
            SeedHistory(link, records);
            records.Add(Photo(11, 5.0f, 0f)); link.ObservePhoto(records, 100, 80, 10);
            records.Add(Photo(12, 5.02f, 8f)); link.ObservePhoto(records, 50, 50, 11);
            records.Add(Photo(13, 5.04f, 16f)); link.ObservePhoto(records, 10, 10, 12);
            records.Add(Photo(14, 5.06f, 24f)); link.ObservePhoto(records, 10, 10, 13);

            // ManualGuidance: detailDrop + fast turn
            manual.ObserveDetails(40);
            manual.ObserveDetails(5);
            manual.ObserveTurn(Quaternion.Identity, 13.0);
            manual.ObserveTurn(Yaw(4f), 13.11);

            // 1. Auto held paling atas di Auto
            drift.Observe(new FeatureWindow(3, 0, 0, 30, 0, 0));
            drift.Observe(new FeatureWindow(3, 0, 0, 30, 0, 0));
            Assert.That(CaptureHudPolicy.MapHint(true, false, link, true, drift, true, manual, 13.2, 0),
                Does.Contain("Auto held"));

            // 2. Di Manual, LinkGuard mengalahkan Few details
            Assert.That(CaptureHudPolicy.MapHint(true, false, link, true, drift, false, manual, 13.2, 0),
                Is.EqualTo(ReturnMsg));

            // 3. Bila saklar link_guard mati (false), jatuh ke Few details
            Assert.That(CaptureHudPolicy.MapHint(true, false, link, false, drift, false, manual, 13.2, 0),
                Does.Contain("Few details"));

            // 4. Bila drift sehat dan link_guard mati/tidak aktif, jatuh ke Hold steady (bukan Losing detail)
            drift.Reset();
            Assert.That(CaptureHudPolicy.MapHint(true, false, link, false, drift, false, manual, 13.2, 0),
                Is.EqualTo("Hold steady before taking a photo."));

            // 5. Setelah Hold steady kadaluarsa, detailDrop tidak memunculkan "Losing detail"
            Assert.That(CaptureHudPolicy.MapHint(true, false, link, false, drift, false, manual, 14.0, 0),
                Is.Null);

            // 6. Tracking tidak stabil atau needsResume tetap null
            Assert.That(CaptureHudPolicy.MapHint(false, false, link, true, drift, true, manual, 13.2, 0), Is.Null);
            Assert.That(CaptureHudPolicy.MapHint(true, true, link, true, drift, true, manual, 13.2, 0), Is.Null);
        }
    }
}
