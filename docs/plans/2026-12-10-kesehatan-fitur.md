# Tiket Codex: Monitor kesehatan fitur ARCore di Eutopos Capture

Ditulis 2026-12-10 untuk Codex, kerangka CO-STAR. **Baca dulu** `D:/riset-multilantai/HANDOFF-CODEX-2026-12-10.md`
seluruhnya (aturan keras ada di bagian 2, cara membuktikan di bagian 9). Tiket ini adalah item 7.1 di sana.

---

## C. Context (konteks)

Di kampus, ARCore sering melakukan koreksi pose besar (0,8 sampai 1,3 m, tinggi kamera berubah 28 cm) dalam beberapa
meter jalan, pada suhu normal. Dugaan kuat: area miskin fitur (dinding polos) dan lantai marmer mengilap yang
pantulannya terbaca sebagai titik palsu "di bawah lantai". Dugaan ini **belum bisa dibuktikan**, karena log diagnostik
tidak mencatat jumlah titik fitur ARCore.

Data pendukung: `D:/riset-multilantai/bench-runs/anchor-20261210-082621/` (`diag.jsonl` berisi baris `correction` dan
`anchors`; `frames.jsonl` mentah; `frames-anchored.jsonl`).

Kode yang relevan (di `D:/wt/capture-anchor`, cabang `spike/capture-anchor` `f498421`):
- `Assets/Eutopos/Capture/PointLayer.cs` membaca `ARPointCloud.positions` dan `identifiers` lewat
  `ARPointCloudManager.trackablesChanged` (overlay titik, bisa dimatikan lewat `bench.json` `points_overlay`).
- `Assets/Eutopos/Capture/CaptureController.cs`: `ObservePose`, `SamplePerformance`, `WriteDiagnostic` (penulis log
  latar), `SetNotice(message, seconds, warning)`.
- `Assets/Eutopos/Scripts/Core/Capture/CapturePerf.cs`: pembentuk baris log (`WindowLine`, `StallLine`,
  `TrackingLossLine`, `CorrectionLine`, `AnchorsLine`, `AnchorUpdateLine`), dites di `CapturePerfTests.cs`.
- `Assets/Eutopos/Scripts/Core/Capture/BenchConfig.cs`: saklar `bench.json`, dites di `BenchConfigTests.cs`.

## O. Objective (tujuan)

1. **Worktree:**
   `git -C D:/Dev/Projects/eutopos-mobile worktree add -b feat/capture-kesehatan-fitur D:/wt/capture-fitur spike/capture-anchor`.
   Salin tiket ini ke `docs/plans/2026-12-10-kesehatan-fitur.md`, commit tersendiri.
   Alasan basis spike: uji rumah butuh anchor dan monitor fitur dalam satu APK. **Kode monitor fitur tidak boleh
   menyentuh berkas anchor** (`AnchorFrames.cs`, `AnchorTracker.cs`), supaya nanti bisa di-cherry-pick ke
   `debug/capture-ketahanan` tanpa anchor.

2. **Task 1, statistik fitur murni (TDD):** kelas `FeatureHealth` di
   `Assets/Eutopos/Scripts/Core/Capture/FeatureHealth.cs` (tanpa UnityEngine, `System.Numerics`), tes di
   `Assets/Eutopos/Tests/EditMode/FeatureHealthTests.cs`.
   - `void AddFrame(double now, IReadOnlyList<Vector3> points, Vector3 cameraPosition)`: satu sampel per frame dari
     titik ARCore **frame saat ini** (bukan akumulasi overlay).
   - `FeatureWindow Flush(double now)`: ringkasan jendela 1 detik lalu mengosongkan jendela. `FeatureWindow` berisi:
     `Frames`, `PointsMin`, `PointsP50`, `PointsMax`, `BelowFloorRatio`, `NearRatio`.
     - `BelowFloorRatio`: proporsi titik dengan `y < cameraY - 2.0` (titik "di bawah lantai", indikasi pantulan).
     - `NearRatio`: proporsi titik dalam jarak 4 m dari kamera (fitur dekat memberi paralaks).
     - Jendela kosong: semua nol, `Frames = 0`.
   - `bool IsLow(FeatureWindow w, int minPoints)`: benar bila `w.Frames > 0` dan `w.PointsP50 < minPoints`.
     `minPoints <= 0` berarti selalu salah (fitur peringatan mati).
   - Tes wajib: p50 dan min/max dari jendela berisi frame dengan 0, 10, 50 titik; `BelowFloorRatio` untuk kamera di
     y = 1,4 dengan titik di y = -1,0 dan y = 0,5; `NearRatio`; jendela kosong; `IsLow` dengan `minPoints = 0`.

3. **Task 2, pencatatan dan sambungan aplikasi:**
   - Baca titik frame saat ini dari `ARPointCloudManager` **terlepas dari** saklar `points_overlay` (overlay boleh mati,
     pencatatan tetap jalan). Kerja per frame harus ringan: tanpa alokasi per titik di thread utama yang berarti;
     pakai buffer yang dipakai ulang.
   - Baris baru `features` tiap 1 detik lewat penulis log latar yang sudah ada:
     `t_s`, `frames`, `points_min`, `points_p50`, `points_max`, `below_floor_ratio`, `near_ratio`, `camera_y`,
     `tracking`, `not_tracking_reason`, `photos`, `segment`. Pembentuk baris di `CapturePerf`, dites.
   - Baris `correction` yang sudah ada ditambah `points_p50_before` (p50 jendela terakhir sebelum kejadian) dan
     `camera_y_before`/`camera_y_after`. Tes diperbarui tanpa melemahkan tes lama.
   - `bench.json` kunci baru `feature_hint_min_points` (int, default **0 = mati**). Tes `BenchConfig` untuk nilai sah,
     tidak ada, negatif (diperlakukan 0), dan bukan angka.
   - Bila `feature_hint_min_points > 0` dan `IsLow` benar **dua jendela berturut-turut** saat layar kamera aktif:
     `SetNotice("Few details here. Point the camera at doors, signs or the ceiling edge.", 3)`. Paling sering sekali
     per 10 detik. Tidak menghentikan pemotretan, tidak mengubah segmen.

4. **Task 3, analisis (TDD):** `tools/bench/feature_analyze.py` + `tools/bench/test_feature_analyze.py` (pytest, data
   sintetis). Masukan: satu atau beberapa folder run (`diag.jsonl`, opsional `frames.jsonl`). Keluaran JSON + teks:
   - per run: durasi, jumlah `correction`, p50 `points_p50` seluruh run, p50 `below_floor_ratio`;
   - untuk tiap `correction`: `points_p50` dan `below_floor_ratio` di 5 jendela sebelum kejadian vs median run;
   - **aturan terkunci H1 (fitur menipis memicu koreksi):** didukung bila, dari semua koreksi di semua run yang
     diberikan, minimal 70% punya rata-rata `points_p50` 5 jendela sebelumnya **di bawah** median run-nya, dan ada
     minimal 4 koreksi. Kurang dari 4 koreksi = `TIDAK-MEYAKINKAN`.
   - **aturan terkunci H2 (pantulan):** didukung bila rata-rata `below_floor_ratio` 5 jendela sebelum koreksi >= 2x
     median run, untuk minimal 70% koreksi, dengan minimal 4 koreksi.
   - **usulan ambang:** persentil ke-10 `points_p50` dari jendela run berlabel "bertekstur" (label dari argumen
     `--label textured|plain` per folder). Dicetak sebagai usulan, tidak ditulis ke mana pun.
   - Jalankan juga pada run `anchor-20261210-082621` (tanpa baris `features`): skrip harus melapor "tidak ada data
     fitur", bukan gagal.

5. **Task 4, protokol rumah dan APK:**
   - `tools/bench/PROTOKOL-RUMAH.md` untuk Bagus: 4 run di rute rumah yang sama (pergi-pulang 6 sampai 10 m,
     membelakangi dinding yang sama, tetap memotret setelah pesan segmen):
     F1 bertekstur kamera datar, F2 polos kamera datar, F3 polos kamera didongakkan 15 sampai 20 derajat,
     F4 bertekstur kamera didongakkan. HP dingin dan tidak dicas di antara run. Perintah `adb pull` per run ke
     `D:/riset-multilantai/bench-runs/rumah-<tanggal>-F<n>/`, plus baris catatan di `bench-runs/CATATAN.md`
     (tanggal, kondisi, jarak, apa yang terlihat di layar). Data rumah = data pribadi: tidak dicommit, tidak diunggah.
   - Build APK ke `D:/wt/capture-fitur/Builds/eutopos-capture-fitur.apk` dengan `enableFrameTimingStats` sama seperti
     APK-ANCHOR. Catat ukuran, SHA-256, commit sumber. Lalu **berhenti**.

## S. Style (gaya kerja)

- **Superpowers wajib:** `executing-plans` (ledger
  `D:/wt/capture-fitur/.superpowers/sdd/2026-12-10-kesehatan-fitur/progress.md`, baris pertama
  `# SDD ledger - plan: docs/plans/2026-12-10-kesehatan-fitur.md`), `test-driven-development` untuk Task 1, pembentuk
  baris dan `BenchConfig` di Task 2, dan Task 3; `verification-before-completion`. Bila skill tidak tersedia sebagai
  alat, baca SKILL.md di `C:/Users/UNKNOWN/.claude/plugins/cache/claude-plugins-official/superpowers/7.0.2/skills/`.
  Penyimpangan: `Ruling: <temuan> - <keputusan> - <biaya bila salah>`.
- **Tinjauan akhir** oleh peninjau terpisah (`requesting-code-review/code-reviewer.md`), fokus: tanpa `bench.json`
  perilaku perekaman sama persis (hanya log bertambah), tidak ada kerja berat per frame di thread utama, petunjuk tidak
  pernah menahan pemotretan, berkas anchor tidak tersentuh.
- **Batas keras:** semua aturan bagian 2 handoff. Khusus tiket ini: `PoseContinuity`, `frames.jsonl`, isi ZIP, dan
  berkas anchor tidak berubah. Suite EditMode penuh (garis dasar 267) dan pytest `tools/bench/` wajib lulus. Commit lokal
  per task tanpa atribusi AI. Tanpa push, tanpa PR. Perintah Unity/adb/build diberi batas waktu.
- **Teks:** komentar bahasa Indonesia, identifier dan teks UI bahasa Inggris, tanpa em dash, CRLF tetap CRLF.

## T. Tone (nada)

Faktual. Pisahkan "dikompilasi", "diuji EditMode/pytest", dan "dibuktikan di HP". Tidak ada yang terbukti di HP sampai
Bagus menjalankan F1 sampai F4. Jangan menetapkan ambang dari tebakan.

## A. Audience (pembaca)

- Bagus: memasang APK dan menjalankan F1 sampai F4 di rumah.
- Claude (atau Codex sesi berikut): memverifikasi diff, tes, SHA APK, lalu menjalankan `feature_analyze.py` pada data
  rumah dan memutuskan H1, H2, dan ambang.

## R. Response (format laporan)

Ke `D:/wt/capture-fitur/LAPORAN-KESEHATAN-FITUR.md` (untracked), bahasa Indonesia, tanpa em dash:
1. Commit dan isi ledger.
2. RED lalu GREEN per langkah tes, dengan baris akhir keluaran nyata.
3. Suite EditMode penuh dan pytest vs garis dasar.
4. APK: jalur, ukuran, SHA-256, commit sumber.
5. Contoh baris `features` dan `correction` baru dari tes, dan keluaran `feature_analyze.py` pada run
   `anchor-20261210-082621`.
6. Temuan tinjauan akhir, semua `Ruling:`, hal yang tidak dijalankan, dan pertanyaan untuk Bagus.
