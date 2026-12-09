# Piramida Foto Lama Tetap Tampil Setelah Koreksi ARCore, Rencana Implementasi

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Bingkai (piramida) foto yang sudah diambil tetap terlihat, sebagai abu-abu, setelah tracking pulih jauh dari posisi terakhir atau setelah pose ARCore melompat karena koreksi. Bingkai hanya disembunyikan saat sesi AR benar-benar baru (draf dibuka ulang).

**Architecture:**
- **Sekarang:**
  - `PoseContinuity` menaikkan `FrameEpoch` saat tracking pulih ≥ 0,5 m dari pose tepercaya terakhir, atau saat lompatan ≥ 0,5 m pada ≥ 1,4 m/s.
  - `OverlaySegments.Observe` lalu menghapus semua segmen lama dari tampilan, dan segmen itu tidak pernah kembali.
- **Sesudah rencana ini:**
  - Epoch baru tidak lagi menghapus apa pun. Segmen lama tetap tampil (abu-abu, sudah begitu di `FrustumLayer`).
  - `Observe` melaporkan perubahan epoch, supaya HUD bisa memberi tahu bahwa posisi dikoreksi.
  - `Start` (sesi baru atau draf dibuka ulang) tetap mengosongkan tampilan.
  - `PoseContinuity` tidak diubah, karena `FrameEpoch` dan `Segment` tetap dipakai untuk data dan diagnostik.

**Tech Stack:** Unity 6000.3.14f1, C#, NUnit EditMode.

**Spec:** tidak ada dokumen spec. Acuannya keluhan uji lapangan 9 Des dan bagian Latar di bawah.

## Latar

- **Keluhan lapangan 9 Des:** piramida lama hilang walau baru bergeser sedikit, dan tidak muncul lagi saat kembali ke posisi awal.
- **Penyebab di kode** ada dua:
  1. Tracking pulih ≥ 0,5 m dari pose terakhir. Ini terjadi kalau pemindai terus berjalan saat tracking sempat hilang.
  2. Lompatan pose ARCore. ARCore mengoreksi drift-nya ketika mengenali tempat yang pernah dilewati, misalnya saat kembali ke awal.

  Keduanya menaikkan epoch, lalu `OverlaySegments` membuang semua segmen lama.
- **Data riset multi-lantai (8 Des)** menunjukkan semua segmen ARCore dalam satu sesi berada di satu kerangka yang sama. Beda tinggi di batas segmen ≤ 0,11 m pada dua scan. Pipeline server pun memakai semua segmen dalam satu kerangka. Jadi menyembunyikan segmen lama hampir selalu tidak perlu.
- **Kekhawatiran audit 27 Nov** (bingkai lama tergambar di luar area) tetap dihormati dengan dua cara:
  - bingkai lama tampil abu-abu dan HUD menyebutnya posisi perkiraan;
  - sesi AR baru tetap mengosongkan tampilan.

## Global Constraints

- `FrameEpoch`, `Segment`, isi `frames.jsonl`, dan perilaku penyimpanan foto **tidak berubah**. Rencana ini hanya mengubah tampilan dan pesan HUD.
- Teks UI bahasa Inggris (sama dengan HUD sekarang). Komentar bahasa Indonesia, identifier bahasa Inggris, tanpa em dash, berkas CRLF tetap CRLF.
- Tanpa dependensi baru. Jangan menyentuh `Assets/Eutopos/Resources/vps-token.local.json`.

## Keputusan perencana (untuk ditinjau Bagus)

- **Segmen dari epoch lama tetap memakai warna abu-abu yang sama** dengan segmen lama dalam epoch yang sama. Tidak ada warna ketiga, supaya HUD tetap sederhana.
- **Pesan HUD saat epoch berubah:** `"Position corrected. Gray frames are earlier photos at approximate positions."`

## Review Focus

1. **Draf dibuka ulang.** Bingkai lama tetap disembunyikan dan pesannya tetap pesan "Draft reopened" yang sekarang. Tes: `StartShowsOnlyGivenSegment` (tes lama, tidak berubah) dan kasus `reopened` di `SegmentNoticeMatchesEachCase`.
2. **Epoch berubah berkali-kali dalam satu sesi.** Semua segmen sejak `Start` tetap tampil. Tes: `NewEpochKeepsEarlierSegments` di Task 1.
3. **Rebuild bingkai saat epoch berubah.** `CaptureController` tetap memanggil `RebuildFrustums` ketika `Observe` melaporkan perubahan epoch, supaya warna segmen aktif ikut berganti. Ditinjau di Task 2.
4. **`hiddenPhotos` di HUD sekarang selalu 0 dalam satu sesi**, karena tidak ada yang disembunyikan lagi. Cabang pesan `"New segment. N earlier photos are saved..."` menjadi kode mati untuk alur ini. Biarkan ada (masih dipakai bila suatu saat ada penyembunyian), dan jangan hapus tes lamanya.
5. **Ukuran mesh bingkai bertambah** karena segmen lama tidak lagi dibuang. Dalam satu sesi ini sama saja dengan kasus tanpa tracking putus, jadi tidak ada batas baru.

---

### Task 1: `OverlaySegments` tidak membuang segmen lama saat epoch berubah

**Files:**
- Modify: `Assets/Eutopos/Scripts/Core/Capture/OverlaySegments.cs`
- Test: `Assets/Eutopos/Tests/EditMode/OverlaySegmentsTests.cs`

**Interfaces:**
- Produces: `bool Observe(int segment, int frameEpoch)` sekarang berarti "epoch berubah" (true sekali, saat epoch baru pertama teramati). Ia tidak lagi berarti "segmen lama dibuang". `Start` dan `Shows` tetap sama. Segmen dari epoch mana pun yang teramati sejak `Start` tetap tampil.

- [ ] **Step 1: Ubah tes yang mengunci perilaku lama**, lalu catat di ledger sebagai `Ruling:`, karena perilakunya sengaja diganti:
  - `NewEpochShowsOnlyNewSegment` diganti `NewEpochKeepsEarlierSegments`: `Start(0,0)`, `Observe(1,0)`, `Observe(2,1)`. Assert `Shows(0)`, `Shows(1)`, `Shows(2)` semuanya true, dan `Current == 2`.
  - `ObserveReportsWhenOldSegmentsAreDropped` diganti `ObserveReportsEpochChangeOnce`: urutan panggilan sama dengan tes lama. Assert `Observe(0,1)` true (epoch berubah dari 0 ke 1), `Observe(1,1)` false, `Observe(1,2)` true, `Observe(2,2)` false, `Observe(3,3)` true, `Observe(3,3)` false.
  - `SameEpochAccumulatesSegments` dan `StartShowsOnlyGivenSegment` **tidak diubah**.
- [ ] **Step 2: Jalankan, pastikan gagal.** EditMode, filter `OverlaySegmentsTests` (perintah Unity di tiket). Expected: 2 tes baru FAIL.
- [ ] **Step 3: Implementasi.** Saat epoch berbeda: catat epoch baru, tambahkan segmen ke himpunan, setel `Current`, kembalikan true. Himpunan tidak dikosongkan.
- [ ] **Step 4: Jalankan.** Expected: 4 tes `OverlaySegmentsTests` PASS.
- [ ] **Step 5: Commit.** `git commit -m "fix(capture): bingkai foto lama tetap tampil setelah posisi dikoreksi ARCore"`.

### Task 2: Pesan HUD dan pemanggil di `CaptureController`

**Files:**
- Modify: `Assets/Eutopos/Scripts/Core/Capture/CaptureHudPolicy.cs` (`SegmentNotice`)
- Modify: `Assets/Eutopos/Capture/CaptureController.cs` (`ObservePose`, sekitar baris 478 sampai 513)
- Test: `Assets/Eutopos/Tests/EditMode/CaptureHudPolicyTests.cs`

**Interfaces:**
- Consumes: arti baru `Observe` dari Task 1.
- Produces: `SegmentNotice(bool previousKept, int hiddenPhotos, bool reopened, bool positionCorrected = false)`. Bila `positionCorrected && previousKept && !reopened`, hasilnya `"Position corrected. Gray frames are earlier photos at approximate positions."`. Semua kasus lama mengembalikan teks yang sama persis seperti sekarang.

- [ ] **Step 1: Tulis tes yang gagal** di `SegmentNoticeMatchesEachCase`. Tambahkan assert untuk `SegmentNotice(true, 0, false, true)` dengan teks di atas. Empat assert lama tidak diubah.
- [ ] **Step 2: Jalankan, pastikan gagal.** Expected: FAIL.
- [ ] **Step 3: Implementasi.**
  - Di `CaptureHudPolicy`: tambah parameter dan cabangnya. Cabang `reopened` tetap diperiksa lebih dulu.
  - Di `CaptureController.ObservePose`:
    - ganti nama variabel `oldSegmentsDropped` menjadi `epochChanged`;
    - simpan bendera `positionCorrectedPending` yang disetel saat `epochChanged`;
    - teruskan bendera itu ke `SegmentNotice` saat pesan dibuat, lalu reset;
    - pemanggilan `RebuildFrustums` dan `UpdateHud` tetap terjadi saat `eventDetected || epochChanged`.
- [ ] **Step 4: Jalankan seluruh suite EditMode.** Expected: semua lulus. Jumlahnya garis dasar ditambah tes baru, dan tidak ada tes lama yang gagal.
- [ ] **Step 5: Commit.** `git commit -m "feat(capture): pesan HUD saat posisi dikoreksi, bingkai lama tetap abu-abu"`.

### Task 3: Build APK dan uji HP (oleh Bagus)

**Files:** tidak ada perubahan kode.

- [ ] **Step 1:** Build APK seperti biasa. Pulihkan `ProjectSettings` dan aset XR Simulation bila build mengubahnya. Catat ukuran dan SHA-256.
- [ ] **Step 2: Uji HP oleh Bagus**, empat kasus:
  1. Tutup kamera sampai tracking hilang, jalan sekitar 2 m, buka kembali. Bingkai lama harus tetap ada (abu-abu).
  2. Jalan memutar lalu kembali ke titik awal. Bingkai lama harus tetap ada. Pesan "Position corrected" boleh muncul.
  3. Tutup aplikasi lalu buka draf lagi. Bingkai lama harus disembunyikan dengan pesan "Draft reopened".
  4. Scan normal tanpa gangguan. Tampilan harus sama seperti sebelumnya.
