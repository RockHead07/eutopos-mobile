# Tiket agy: Spike anchor ARCore di Eutopos Capture (pose foto lama ikut terkoreksi)

Ditulis 2026-12-10 untuk Antigravity (agy), kerangka CO-STAR. Ini **spike**: buang-pakai, tidak di-merge. Yang
mengikat adalah tiket ini. Data pendukung ada di `D:/riset-multilantai/debug-capture-10des/` (sesi
`20261210-070009` dan `20261210-070344`).

---

## C. Context (konteks)

Di dua sesi hall lantai 10 (10 Des), segmen baru terbuka **tanpa macet frame dan tanpa tracking putus**. Kedua
kejadian muncul saat Bagus berjalan balik, sekitar 6 m dari foto yang diambil lebih dari 60 detik sebelumnya. Dugaan
kuat: ARCore mengenali area lama lalu **mengoreksi posenya mendadak** (loncat >= 0,5 m dalam satu frame), sehingga
`PoseContinuity` menandai `position_jump`. Foto lama tetap memegang pose mentah sebelum koreksi, jadi bingkai abu-abu
melayang dan pose yang dikirim ke server meleset. Besar koreksinya **belum pernah diukur**.

Pemecahan segmen **harus tetap ada**: `spike/posed_sfm.py::arcore_jumps` di server sengaja melewati pasangan foto
beda segmen. Yang diuji spike ini adalah pertanyaan lain: **apakah anchor ARCore (AR Foundation 6.3.4) ikut
bergeser saat koreksi, sehingga pose foto lama bisa dihitung ulang ke posisi yang benar**, dan berapa biayanya
untuk HP yang sedang panas.

Dokumentasi AR Foundation menyatakan anchor diperbarui saat perangkat memperbaiki pemahamannya tentang lingkungan
(`ARAnchorManager.trackablesChanged`, daftar `updated`). Spike ini membuktikan itu terjadi di TECNO KL7 kita.

**Keadaan awal:**
- Cabang `debug/capture-ketahanan` (`7c04dc6`, worktree `D:/wt/capture-ketahanan`) berisi diagnostik v2,
  `bench.json`, dan alat bench. **Jangan diubah**: run R1 sampai R6 masih memakainya.
- Scene `Assets/Eutopos/Capture/Capture.unity` belum punya `ARAnchorManager`.
- `FramePackage` hanya mengemas berkas yang disebut namanya (`frames.jsonl`, foto). Berkas tambahan di folder sesi
  tidak ikut ZIP, tetapi **wajib dibuktikan dengan tes**.
- Checkout utama `D:/Dev/Projects/eutopos-mobile` kotor milik pekerjaan lain. **Jangan disentuh.**

## O. Objective (tujuan)

1. **Worktree:**
   `git -C D:/Dev/Projects/eutopos-mobile worktree add -b spike/capture-anchor D:/wt/capture-anchor debug/capture-ketahanan`.
   Salin tiket ini ke `docs/plans/2026-12-10-spike-anchor-capture.md`, commit tersendiri.

2. **Task 1, matematika murni (TDD):** kelas `AnchorFrames` di
   `Assets/Eutopos/Scripts/Core/Capture/AnchorFrames.cs` (tanpa UnityEngine, `System.Numerics`), tes di
   `Assets/Eutopos/Tests/EditMode/AnchorFramesTests.cs`:
   - `static string ChooseAnchor(Vector3 photoPosition, IReadOnlyList<(string Id, Vector3 Position)> anchors, float radiusM)`:
     id anchor terdekat dalam radius (jarak horizontal dan vertikal penuh), atau `null`.
   - `static (Vector3 Position, Quaternion Rotation) ToLocal((Vector3, Quaternion) anchor, (Vector3, Quaternion) photo)`
     dan `static (Vector3, Quaternion) Resolve((Vector3, Quaternion) anchorNow, (Vector3, Quaternion) local)`.
   - `static (float Meters, float Degrees) Displacement((Vector3, Quaternion) created, (Vector3, Quaternion) now)`.
   - Tes wajib:
     - `ToLocal` lalu `Resolve` dengan anchor tak berubah mengembalikan pose foto (toleransi 1e-4);
     - anchor bergeser (1, 0, 0) dan berputar yaw 10 derajat: foto 2 m di depan anchor ikut berputar mengelilingi
       anchor (nilai dihitung manual di tes);
     - `ChooseAnchor` memilih yang terdekat, dan `null` bila semua di luar radius;
     - `Displacement` untuk yaw 90 derajat memberi 90 (toleransi 0,01).

3. **Task 2, pelacak anchor di aplikasi:** `Assets/Eutopos/Capture/AnchorTracker.cs` (MonoBehaviour):
   - `ARAnchorManager` ditambahkan saat runtime ke GameObject `XROrigin` di scene Capture, bila belum ada.
   - Setiap foto **peta** yang tersimpan: cari anchor dalam radius **2,0 m** dari pose foto. Bila tidak ada, buat
     anchor baru dengan `TryAddAnchorAsync` di pose kamera foto. Simpan per foto: `anchor_id` dan pose lokal.
     Foto uji (test) tidak diberi anchor.
   - Batas **60 anchor**. Setelah itu pakai anchor terdekat berapa pun jaraknya, dan catat `anchor_cap` sekali.
   - Pembuatan anchor gagal: foto tetap tersimpan tanpa anchor (dicatat `anchor_fail`). Pemotretan **tidak boleh**
     tertahan oleh anchor.
   - Bingkai overlay digambar di pose hasil `Resolve`. Bangun ulang paling sering 2 kali per detik saat ada anchor
     `updated`. Pewarnaan segmen tidak diubah.
   - Saat Done, Exit, dan `OnApplicationPause(true)`: tulis `capture/<sesi>/frames-anchored.jsonl` (sejajar
     `session.json`, **bukan** di folder `peta/`). Skema per baris sama dengan `frames.jsonl`, `position` dan
     `rotation` hasil `Resolve`, ditambah `position_raw`, `rotation_raw`, `anchor_id` (null bila tanpa anchor).
   - **`frames.jsonl` dan isi ZIP unggahan tidak boleh berubah.** Tes EditMode: paket dari folder sesi yang berisi
     `frames-anchored.jsonl` tidak memuat berkas itu.

4. **Task 3, diagnostik koreksi** (lewat penulis log latar yang sudah ada, satu baris JSON per kejadian):
   - `correction` saat `continuity.Event == "position_jump"`: `t_s`, `jump_m`, `yaw_deg` (antara pose sebelum dan
     sesudah), `photos`, `segment`, `thermal`.
   - `anchors` tiap 1 detik: `count`, `tracking` (anchor dengan TrackingState.Tracking), `disp_median_m`,
     `disp_max_m`, `disp_max_deg` sejak dibuat.
   - `anchor_update` saat ada anchor yang bergeser lebih dari 0,05 m dalam satu pembaruan: `t_s`, `moved`,
     `max_m`.
   - Fungsi pembentuk baris diletakkan di `CapturePerf` dan dites seperti baris v2 lainnya.

5. **Task 4, analisis dan protokol (TDD untuk analisis):**
   - `tools/bench/anchor_analyze.py` + `tools/bench/test_anchor_analyze.py` (pytest, data sintetis). Masukan: folder
     sesi (`peta/frames.jsonl`, `frames-anchored.jsonl`) dan berkas diagnostik. Keluaran JSON + ringkasan teks.
   - **Metrik dan aturan terkunci** (jangan diubah setelah melihat data lapangan):
     - **M1, anchor ikut koreksi:** untuk tiap `correction`, perubahan `disp_max_m` dalam rentang -1 s sampai +3 s
       >= 0,3 x `jump_m`. Lulus bila berlaku untuk minimal separuh kejadian dan minimal ada 1 kejadian.
     - **M2, pergi-pulang lebih rapat:** foto dibagi jadi kaki pergi dan pulang di titik terjauh dari foto pertama.
       Untuk tiap foto pulang, jarak horizontal ke foto pergi terdekat. Bandingkan median mentah vs teranchor. Lulus
       bila median teranchor <= 50% median mentah. **Tidak meyakinkan** bila median mentah < 0,3 m (tidak ada drift
       untuk diperbaiki).
     - **M3, biaya:** macet > 100 ms per menit dan detik pertama thermal >= 3 pada run spike, dibanding run A0
       (APK-HEAD tanpa anchor) di rute yang sama. Lulus bila macet per menit <= 1,5 x A0 dan tidak ada tracking putus
       tambahan.
     - **Putusan:** `GO` bila M1, M2, M3 lulus. `TIDAK-MEYAKINKAN` bila M2 tidak meyakinkan atau tidak ada kejadian
       koreksi. Selain itu `NO-GO`.
   - `tools/bench/PROTOKOL-ANCHOR.md` untuk Bagus:
     - rute hall yang sama dengan 10 Des: jalan lurus kira-kira 15 m, berbalik, pulang di garis yang sama, mode
       Auto, **tetap memotret setelah pesan segmen muncul** sampai kembali ke titik awal;
     - run A0 (APK-HEAD dari `debug/capture-ketahanan`, tanpa `bench.json`) sekali, run A1 dan A2 (APK-ANCHOR) dua
       kali, HP didinginkan di antara run (`thermal_status` 0, tidak dicas, casing dilepas);
     - perintah `adb pull` untuk `peta/frames.jsonl`, `frames-anchored.jsonl`, `session.json`, diagnostik, dan
       sampler.

6. **Build APK-ANCHOR** dari cabang ini, ke `D:/wt/capture-anchor/Builds/eutopos-capture-anchor.apk`, dengan
   `enableFrameTimingStats` sama seperti APK-HEAD. Catat ukuran dan SHA-256. Lalu **berhenti**: run lapangan oleh
   Bagus.

## S. Style (gaya kerja)

- **Metode superpowers (wajib):**
  - `superpowers:executing-plans` dengan ledger
    `D:/wt/capture-anchor/.superpowers/sdd/2026-12-10-spike-anchor-capture/progress.md`
    (baris pertama `# SDD ledger - plan: docs/plans/2026-12-10-spike-anchor-capture.md`);
  - `superpowers:test-driven-development` untuk Task 1, tes paket di Task 2, pembentuk baris di Task 3, dan
    analisis di Task 4. Bagian MonoBehaviour yang butuh ARCore asli cukup dibuktikan lewat kompilasi dan suite
    EditMode penuh;
  - `superpowers:verification-before-completion` sebelum mengklaim selesai.

  Bila skill tidak tersedia sebagai alat, baca berkasnya di
  `C:/Users/UNKNOWN/.claude/plugins/cache/claude-plugins-official/superpowers/7.0.2/skills/`.
  Penyimpangan dicatat sebagai `Ruling: <temuan> - <keputusan> - <biaya bila salah>`.
  **Tinjauan akhir:** peninjau terpisah membaca seluruh diff dengan `requesting-code-review/code-reviewer.md`, dengan
  fokus: pemotretan tidak pernah menunggu anchor, `frames.jsonl` dan ZIP tidak berubah, anchor dibuang saat sesi
  ditutup, tidak ada `await` jaringan atau anchor di thread utama yang bisa membekukan UI.
- **Batas keras:**
  - Format `frames.jsonl` dan isi ZIP unggahan **tidak boleh berubah**.
  - Jangan ubah `PoseContinuity` dan aturan segmen. Spike ini hanya menambah anchor, overlay, dan log.
  - Jangan menyentuh `vps-token.local.json` (salinan gitignored boleh dibuat seperti di tiket 13 tanpa membaca
    isinya).
  - Sebelum menjalankan Unity, pastikan tidak ada Unity lain yang membuka proyek yang sama. Jangan mematikan proses
    apa pun.
  - Setelah build, pulihkan `ProjectSettings` dan aset XR Simulation.
  - Setiap perintah yang bisa menggantung (Unity batch, adb, build) diberi batas waktu. Bila lewat batas, catat dan
    lanjut ke langkah lain atau berhenti dengan laporan. Jangan menunggu tanpa batas.
  - Commit lokal per task tanpa atribusi AI. Tanpa push, tanpa PR.
- **Teks:** komentar bahasa Indonesia, identifier bahasa Inggris, teks UI bahasa Inggris, tanpa em dash. Berkas CRLF
  tetap CRLF (periksa dengan Python, bukan `sed`).

## T. Tone (nada)

Faktual. Pisahkan "diuji EditMode" dari "dibuktikan di HP". Belum ada yang terbukti di HP sampai Bagus menjalankan
protokol. Jangan menyimpulkan GO atau NO-GO sebelum data lapangan ada.

## A. Audience (pembaca)

- Bagus: menjalankan A0, A1, A2 dengan `PROTOKOL-ANCHOR.md`.
- Claude: memverifikasi diff, tes, ZIP tidak berubah, SHA APK, lalu menghitung ulang M1 sampai M3 dari data mentah.

## R. Response (format laporan sementara)

Ke `D:/wt/capture-anchor/LAPORAN-SPIKE-ANCHOR.md` (untracked), bahasa Indonesia, tanpa em dash:

1. Daftar commit dan isi ledger.
2. RED lalu GREEN per langkah tes, dengan baris akhir keluaran nyata.
3. Suite EditMode penuh dan pytest: lulus, gagal, garis dasar (258).
4. APK-ANCHOR: jalur, ukuran, SHA-256, commit sumber.
5. Contoh baris `correction`, `anchors`, `anchor_update` dari tes.
6. Temuan tinjauan akhir, semua `Ruling:`, dan hal yang tidak dijalankan.
