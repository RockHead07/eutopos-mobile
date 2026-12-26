using System;
using System.Collections.Generic;
using System.Numerics;
using Eutopos.Core.Capture;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Eutopos.Core.Tests
{
    public sealed class SwingGuideTests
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

        [Test]
        public void RequestsAtEightMetersNotBeforeAndRespectsDetailAndAtRisk()
        {
            var swing = new SwingGuide();
            var records = new List<FrameRecord>();

            // Jalan searah +Z sampai 7.99 m -> belum diminta.
            for (int i = 0; i < 8; i++)
            {
                records.Add(Photo(i + 1, 0, i, 0));
                swing.ObservePhoto(records, detailGood: true, atRisk: false);
            }
            records.Add(Photo(9, 0, 7.99f, 0));
            swing.ObservePhoto(records, detailGood: true, atRisk: false);
            Assert.That(swing.Active, Is.False);

            // Tepat 8.00 m tetapi detailGood = false -> tidak diminta.
            records.Add(Photo(10, 0, 8.0f, 0));
            swing.ObservePhoto(records, detailGood: false, atRisk: false);
            Assert.That(swing.Active, Is.False);

            // atRisk = true -> tidak diminta.
            records.Add(Photo(11, 0, 8.5f, 0));
            swing.ObservePhoto(records, detailGood: true, atRisk: true);
            Assert.That(swing.Active, Is.False);

            // detailGood = true dan !atRisk -> diminta, arah maju sudah terekam jadi sasaran arah balik (180).
            records.Add(Photo(12, 0, 9.0f, 0));
            swing.ObservePhoto(records, detailGood: true, atRisk: false);
            Assert.That(swing.Active, Is.True);
            Assert.That(swing.LastEvent, Is.EqualTo("request"));
            Assert.That(swing.NeedForward, Is.False);
            Assert.That(swing.NeedBack, Is.True);
            Assert.That(WalkCoverage.AngleDiff(swing.TargetHeadingDeg, 180.0), Is.LessThan(0.5));
        }

        [Test]
        public void TargetOrderForwardBeforeBackAndCompletesOnTwoWayWithinRadiusAndAngle()
        {
            var swing = new SwingGuide();
            var records = new List<FrameRecord>();
            // Jalan sepanjang +Z sambil menghadap ke samping (90 deg) -> kedua arah belum terekam.
            for (int i = 0; i <= 8; i++)
            {
                records.Add(Photo(i + 1, 0, i, 90));
                swing.ObservePhoto(records, detailGood: true, atRisk: false);
            }
            Assert.That(swing.Active, Is.True);
            Assert.That(swing.NeedForward, Is.True);
            Assert.That(swing.NeedBack, Is.True);
            Assert.That(WalkCoverage.AngleDiff(swing.TargetHeadingDeg, 0.0), Is.LessThan(0.5));

            // 30.1 deg tidak memenuhi arah maju.
            records.Add(Photo(10, 0, 8, 30.1f));
            swing.ObservePhoto(records, detailGood: true, atRisk: false);
            Assert.That(swing.NeedForward, Is.True);

            // Tepat 30.0 deg dalam radius 2.0 m memenuhi arah maju -> sasaran pindah ke balik (180).
            records.Add(Photo(11, 2.0f, 8, 30.0f));
            swing.ObservePhoto(records, detailGood: true, atRisk: false);
            Assert.That(swing.Active, Is.True);
            Assert.That(swing.NeedForward, Is.False);
            Assert.That(swing.NeedBack, Is.True);
            Assert.That(WalkCoverage.AngleDiff(swing.TargetHeadingDeg, 180.0), Is.LessThan(0.5));

            // Dalam radius 2.0 m menghadap 150.01 deg (<= 30 deg dari 180, menghindari pembulatan float 150f -> 149.999996) -> selesai, since=0.
            records.Add(Photo(12, 0, 8, 150.01f));
            swing.ObservePhoto(records, detailGood: true, atRisk: false);
            Assert.That(swing.Active, Is.False);
            Assert.That(swing.LastEvent, Is.EqualTo("done"));
            Assert.That(swing.SinceM, Is.EqualTo(0.0));
        }

        [Test]
        public void CancelsAboveTwoMetersAndWaitsFourMetersBeforeReasking()
        {
            var swing = new SwingGuide();
            var records = new List<FrameRecord>();
            for (int i = 0; i <= 8; i++)
            {
                records.Add(Photo(i + 1, 0, i, 0));
                swing.ObservePhoto(records, detailGood: true, atRisk: false);
            }
            Assert.That(swing.Active, Is.True);

            // Tepat 2.0 m dari titik permintaan (z=8 -> z=10) belum batal.
            records.Add(Photo(10, 0, 10.0f, 0));
            swing.ObservePhoto(records, detailGood: true, atRisk: false);
            Assert.That(swing.Active, Is.True);

            // 2.01 m (z=10.01) batal dengan reason "distance".
            records.Add(Photo(11, 0, 10.01f, 0));
            swing.ObservePhoto(records, detailGood: true, atRisk: false);
            Assert.That(swing.Active, Is.False);
            Assert.That(swing.LastEvent, Is.EqualTo("cancel"));
            Assert.That(swing.LastReason, Is.EqualTo("distance"));

            // Tambah 3.99 m (total = 14.00 m) -> belum boleh meminta lagi.
            records.Add(Photo(12, 0, 14.00f, 0));
            swing.ObservePhoto(records, detailGood: true, atRisk: false);
            Assert.That(swing.Active, Is.False);

            // Tambah 4.00 m sejak batal (total = 14.01 m) -> diminta lagi.
            records.Add(Photo(13, 0, 14.01f, 0));
            swing.ObservePhoto(records, detailGood: true, atRisk: false);
            Assert.That(swing.Active, Is.True);
            Assert.That(swing.LastEvent, Is.EqualTo("request"));
        }

        [Test]
        public void HeadingLookbackRequiresOnePointFiveMetersAndNewSegmentResets()
        {
            var swing = new SwingGuide();
            var records = new List<FrameRecord>();
            // Bolak-balik dalam 1.49 m hingga total >= 8 m -> tidak ada foto sebelumnya >= 1.5 m -> tidak diminta.
            for (int i = 0; i < 10; i++)
            {
                float z = (i % 2 == 0) ? 0f : 1.49f;
                records.Add(Photo(i + 1, 0, z, 0));
                swing.ObservePhoto(records, detailGood: true, atRisk: false);
            }
            Assert.That(swing.SinceM, Is.GreaterThanOrEqualTo(8.0));
            Assert.That(swing.Active, Is.False);

            // Foto di z=1.50 m dari z=0 -> arah jalan terbaca -> diminta.
            records.Add(Photo(11, 0, 1.50f, 0));
            swing.ObservePhoto(records, detailGood: true, atRisk: false);
            Assert.That(swing.Active, Is.True);

            // Segmen baru membatalkan permintaan aktif dan mengulang jarak.
            records.Add(Photo(12, 0, 2.0f, 0, seg: 1));
            swing.ObservePhoto(records, detailGood: true, atRisk: false);
            Assert.That(swing.Active, Is.False);
            Assert.That(swing.LastEvent, Is.EqualTo("cancel"));
            Assert.That(swing.LastReason, Is.EqualTo("segment"));
            Assert.That(swing.SinceM, Is.EqualTo(0.0));
        }

        [Test]
        public void UndoCancelsWhenTriggerDeletedAndPreservesWhenOtherPhotoDeleted()
        {
            var swing = new SwingGuide();
            var records = new List<FrameRecord>();
            for (int i = 0; i <= 8; i++)
            {
                records.Add(Photo(i + 1, 0, i, 0));
                swing.ObservePhoto(records, detailGood: true, atRisk: false);
            }
            Assert.That(swing.Active, Is.True);

            // Tambah 1 foto lain lalu undo foto lain itu -> permintaan tetap aktif.
            records.Add(Photo(10, 0, 9.0f, 0));
            swing.ObservePhoto(records, detailGood: true, atRisk: false);
            Assert.That(swing.Active, Is.True);
            records.RemoveAt(records.Count - 1);
            swing.ObserveUndo(records);
            Assert.That(swing.Active, Is.True);
            Assert.That(swing.TotalM, Is.EqualTo(8.0).Within(0.01));

            // Undo foto pemicu (#9) -> batal dengan reason "undo", tidak memicu permintaan baru.
            records.RemoveAt(records.Count - 1);
            swing.ObserveUndo(records);
            Assert.That(swing.Active, Is.False);
            Assert.That(swing.LastEvent, Is.EqualTo("cancel"));
            Assert.That(swing.LastReason, Is.EqualTo("undo"));
            Assert.That(swing.TotalM, Is.EqualTo(7.0).Within(0.01));
            Assert.That(swing.SinceM, Is.EqualTo(7.0).Within(0.01));
        }

        [Test]
        public void DirectionArrowRespectsTwentyAndOneFiftyDegreeThresholds()
        {
            var arrow = new DirectionArrow();

            // <= 20 derajat tersembunyi.
            Assert.That(arrow.Update(20.0, 0.0), Is.EqualTo(ArrowSide.None));
            Assert.That(arrow.Update(-20.0, 0.0), Is.EqualTo(ArrowSide.None));

            // > 20 derajat positif ke kanan, negatif ke kiri.
            Assert.That(arrow.Update(20.1, 0.0), Is.EqualTo(ArrowSide.Right));
            Assert.That(arrow.Update(-20.1, 0.0), Is.EqualTo(ArrowSide.Left));

            // Di atas 150 derajat mempertahankan sisi sebelumnya agar tidak bolak-balik.
            Assert.That(arrow.Update(140.0, 0.0), Is.EqualTo(ArrowSide.Right));
            Assert.That(arrow.Update(-150.1, 0.0), Is.EqualTo(ArrowSide.Right));
            Assert.That(arrow.Update(180.0, 0.0), Is.EqualTo(ArrowSide.Right));

            // Tepat 150 derajat boleh pindah sisi.
            Assert.That(arrow.Update(-150.0, 0.0), Is.EqualTo(ArrowSide.Left));

            // Reset menghilangkan memori sisi sebelumnya.
            arrow.Reset();
            Assert.That(arrow.Update(null, 0.0), Is.EqualTo(ArrowSide.None));
        }

        [Test]
        public void MapHintPriorityAndFourToggleCombinations()
        {
            var drift = new CaptureDriftGuard();
            var manual = new ManualGuidance();
            var link = new LinkGuard();
            var swing = new SwingGuide();
            var records = new List<FrameRecord>();

            // Seed 10 foto sehat lalu picu swing di 8 m.
            for (int i = 0; i < 10; i++)
            {
                records.Add(Photo(i + 1, 0, i, 0));
                link.ObservePhoto(records, 100, 80, i);
                swing.ObservePhoto(records, link.LastDetailGood, link.AtRisk);
            }
            Assert.That(swing.Active, Is.True);

            // Picu LinkGuard juga di t=12..13.
            records.Add(Photo(11, 0, 9.02f, 8)); link.ObservePhoto(records, 50, 50, 11);
            records.Add(Photo(12, 0, 9.04f, 16)); link.ObservePhoto(records, 10, 10, 12);
            records.Add(Photo(13, 0, 9.06f, 24)); link.ObservePhoto(records, 10, 10, 13);
            Assert.That(link.AtRisk, Is.True);

            drift.Observe(new FeatureWindow(3, 0, 0, 30, 0, 0));
            drift.Observe(new FeatureWindow(3, 0, 0, 30, 0, 0));

            // 1. Auto held mengalahkan LinkGuard & Swing.
            var rAuto = CaptureHudPolicy.EvaluateMapHint(true, false, link, true, swing, true, 0, drift, true, manual, 13.5, 0);
            Assert.That(rAuto.Source, Is.EqualTo(MapHintSource.AutoHeld));
            Assert.That(rAuto.IsWarning, Is.True);

            // 2. Kombinasi (link=true, swing=true) di Manual: LinkGuard menang atas Swing.
            var rTT = CaptureHudPolicy.EvaluateMapHint(true, false, link, true, swing, true, 0, drift, false, manual, 13.5, 0);
            Assert.That(rTT.Source, Is.EqualTo(MapHintSource.LinkGuard));
            Assert.That(rTT.IsWarning, Is.True);

            // 3. Kombinasi (link=false, swing=true) di Manual: Swing menang atas Few details, bukan warna peringatan.
            var rFT = CaptureHudPolicy.EvaluateMapHint(true, false, link, false, swing, true, 0, drift, false, manual, 13.5, 0);
            Assert.That(rFT.Source, Is.EqualTo(MapHintSource.Swing));
            Assert.That(rFT.IsWarning, Is.False);
            Assert.That(rFT.Message, Is.EqualTo("Now face back along your route. Keep stepping and tap as you turn."));

            // Kamera sudah <= 20 deg dari sasaran balik (180): beda pesan Manual vs Auto.
            var rAlignedManual = CaptureHudPolicy.EvaluateMapHint(true, false, link, false, swing, true, 165, drift, false, manual, 13.5, 0);
            Assert.That(rAlignedManual.Message, Is.EqualTo("Good. Take a photo here."));
            drift.Reset();
            var rAlignedAuto = CaptureHudPolicy.EvaluateMapHint(true, false, link, false, swing, true, 165, drift, true, manual, 13.5, 0);
            Assert.That(rAlignedAuto.Message, Is.EqualTo("Good. Hold steady."));

            // 4. Kombinasi (link=true, swing=false): LinkGuard tetap tampil, Swing mati.
            var rTF = CaptureHudPolicy.EvaluateMapHint(true, false, link, true, swing, false, 0, drift, false, manual, 13.5, 0);
            Assert.That(rTF.Source, Is.EqualTo(MapHintSource.LinkGuard));

            // 5. Kombinasi (link=false, swing=false): keduanya mati -> jatuh ke null / Hold steady.
            var rFF = CaptureHudPolicy.EvaluateMapHint(true, false, link, false, swing, false, 0, drift, false, manual, 13.5, 0);
            Assert.That(rFF.Message, Is.Null);
        }

        [Test]
        public void FinishRecordDialogAddsSingularPluralOrNoStretchText()
        {
            string none = CaptureHudPolicy.FinishRecordDialogMessage(12, 20f, out bool w0, 0, 5.2);
            Assert.That(w0, Is.False);
            Assert.That(none, Does.Not.Contain("stretch"));

            string one = CaptureHudPolicy.FinishRecordDialogMessage(12, 20f, out bool w1, 1, 54.0);
            Assert.That(w1, Is.False);
            Assert.That(one, Does.Contain("1 stretch lacks photos facing both ways along the route (longest 54.0 m). Visitors may not be recognized there."));

            string many = CaptureHudPolicy.FinishRecordDialogMessage(4, 20f, out bool w3, 3, 18.2);
            Assert.That(w3, Is.True);
            Assert.That(many, Does.Contain("3 stretches lack photos facing both ways along the route (longest 18.2 m). Visitors may not be recognized there."));
        }

        [Test]
        public void SwingDiagnosticLineHasRequiredFields()
        {
            var j = JObject.Parse(SwingGuide.DiagnosticLine(15.2, "cancel", "distance", 42, 8.35, false, true));
            Assert.That((string)j["event"], Is.EqualTo("swing"));
            Assert.That((double)j["t_s"], Is.EqualTo(15.2));
            Assert.That((string)j["state"], Is.EqualTo("cancel"));
            Assert.That((string)j["reason"], Is.EqualTo("distance"));
            Assert.That((int)j["photo_index"], Is.EqualTo(42));
            Assert.That((double)j["since_m"], Is.EqualTo(8.35));
            Assert.That((bool)j["need_forward"], Is.False);
            Assert.That((bool)j["need_back"], Is.True);
        }
    }
}
