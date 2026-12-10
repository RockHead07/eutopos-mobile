# Uji Ketahanan Eutopos Capture: Macet FPS Mendadak yang Memutus Segmen, Rencana Implementasi

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Menemukan dengan bukti terukur kenapa aplikasi Capture mengalami macet frame mendadak (100 sampai 590 ms) di tengah scan sehingga tracking ARCore putus dan segmen baru terbuka. Juga memastikan apakah ini regresi dibanding "fase 1". Rencana ini **hanya mendiagnosis**. Perbaikan ditulis sebagai rencana terpisah setelah buktinya ada.

**Architecture:** Ada empat lapis bukti:
1. **Diagnostik v2 di aplikasi.** Waktu CPU dan GPU per frame, jeda frame kamera ARCore, baris peristiwa "macet" dan "tracking putus" beserta alasannya, dan thermal headroom.
2. **Saklar uji (`bench.json`)** untuk mematikan satu tersangka sekaligus tanpa mengubah format data scan.
3. **Pencatat dari laptop lewat adb**, yang berlaku untuk APK mana pun, termasuk build fase 1 yang belum punya diagnostik.
4. **Protokol run A/B oleh Bagus**, lalu skrip analisis dengan aturan keputusan yang dikunci.

**Tech Stack:** Unity 6000.3.14f1, AR Foundation (ARCore), C#, NUnit EditMode, Newtonsoft.Json, PowerShell dan adb, Python 3 untuk analisis.

**Spec:** temuan debug 10 Des 2026 di `D:/riset-multilantai/debug-capture-10des/` (diagnostik 7 sesi dan `frames.jsonl` job 33), ditambah laporan Bagus bahwa "di fase 1 capture mobile tidak pernah ada drop FPS mendadak yang memutus segmen".

## Latar (bukti yang sudah ada)

- **Job 33** (10 Des, 460 foto, 7 menit):
  - FPS dasar tetap 30 (p50 33,5 ms), heap stabil 23 sampai 29 MB, dan pekerjaan foto di thread utama median 23 ms.
  - Ada macet sesaat 100 sampai 587 ms. Yang terbesar (587 ms) terjadi **tepat saat tracking putus** (foto 221 ke 222, detik ke-211, jeda 8,2 s). Setelah itu macet berulang di detik 251 sampai 377.
- **Status thermal** (`PowerManager.getCurrentThermalStatus`, 3 = SEVERE) tercapai di semua sesi panjang: detik 100 (8 Des), 381, 176, dan **40** (10 Des). Sesi pendek tidak pernah. Macet hanya muncul setelah SEVERE.
- **Job 29 (8 Des pagi) sudah mengalami FPS turun dan tracking sering putus**, memakai build `feat/capture-app` (`b6b5442`) sebelum perubahan 8 Des. Jadi bila ini regresi, perubahannya ada di antara fase 1 dan `b6b5442`, atau penyebabnya lingkungan dan panas.
- **Tersangka di kode** (belum terbukti):
  - `ea4d0d5` (28 Nov): HUD baru dengan sprite glass dan animasi LitMotion;
  - `53c7af2` (28 Nov): gerbang resume tracking;
  - `504a35e` (8 Des): rotasi dan encode JPEG di thread latar (`Task.Run`, sekitar 65 ms CPU per foto), yang bisa berebut CPU dengan ARCore saat throttling;
  - `bf6f548` (8 Des): `File.AppendAllText` sinkron di thread utama untuk setiap foto;
  - konfigurasi kamera CPU resolusi terbesar sampai `MaxLongSide` (`FrameCapture.SelectCameraConfiguration`);
  - `PointLayer` membangun ulang mesh hingga 20.000 titik 5 kali per detik.

## Global Constraints

- **Cabang baru** `debug/capture-ketahanan` dari `fix/capture-segment-overlay` (`41df136`), di worktree `D:/wt/capture-ketahanan`. Tanpa push, tanpa PR. Commit lokal per task tanpa atribusi AI.
- **Format data scan tidak boleh berubah:** `frames.jsonl`, isi ZIP, dan protokol unggah tetap sama. Diagnostik hanya menambah baris atau kolom di `capture-diagnostics/*.jsonl`.
- **Saklar `bench.json` bawaannya mati.** Tanpa berkas itu, perilaku aplikasi sama persis dengan sekarang.
- **Diagnostik v2 tidak boleh menambah kerja berarti di thread utama.** Baris log dikumpulkan di memori dan ditulis paling sering 1 kali per detik, di luar thread utama.
- **Baseline "fase 1"** = commit `af24630` (27 Nov, sebelum HUD baru). Ini keputusan perencana dan bisa dikoreksi Bagus. Build baseline tidak diubah sama sekali.
- **Teks:** komentar bahasa Indonesia, identifier bahasa Inggris, teks UI bahasa Inggris, tanpa em dash. Berkas CRLF tetap CRLF. Jangan menyentuh `Assets/Eutopos/Resources/vps-token.local.json`.
- **Unity:**
  - editor `D:/Dev/Tools/Unity Editors/6000.3.14f1/Editor/Unity.exe`;
  - tes `-batchmode -nographics -runTests -testPlatform EditMode`;
  - build lewat `Eutopos.Capture.EditorTools.BuildCapture.Build`;
  - pulihkan `ProjectSettings` dan aset XR Simulation setelah build;
  - jangan menjalankan Unity bila proyek sedang dibuka proses lain.

## Review Focus

1. **Tanpa `bench.json`, perilaku harus identik** dengan `41df136`. Tes: `BenchConfig_MissingFile_AllDefaults` di Task 2.
2. **`bench.json` rusak atau berisi kunci tak dikenal.** Pakai bawaan, tulis satu peringatan, dan jangan crash. Tes: `BenchConfig_Malformed_FallsBackToDefaults` di Task 2.
3. **Diagnostik gagal menulis** (penyimpanan penuh). Scan tetap berjalan. Tes yang sudah ada di jalur `WriteDiagnostic` tetap lulus, ditambah `PerfLog_WriteFailure_DoesNotThrow` di Task 1.
4. **API yang tidak ada di HP** (`getThermalHeadroom` di bawah API 30, `FrameTimingManager` tidak didukung). Hasilnya nilai -1 atau `null`, bukan crash. Tes: `PerfWindow_MissingTimings_SerializesNull` di Task 1.
5. **Sampler laptop kehilangan koneksi adb di tengah run.** Sampler mencatat jeda dan lanjut, tidak berhenti diam-diam. Ditangani di Task 3.

---

### Task 1: Diagnostik v2

**Files:**
- Modify: `Assets/Eutopos/Scripts/Core/Capture/CapturePerf.cs` (fungsi murni)
- Modify: `Assets/Eutopos/Capture/CaptureController.cs` (pengumpulan per frame dan penulisan)
- Test: `Assets/Eutopos/Tests/EditMode/CapturePerfTests.cs`

**Interfaces:**
- Produces di `CapturePerf`:
  - `WindowLine(double seconds, int photos, int segment, bool tracking, int losses, FrameWindow window, int thermal, float thermalHeadroom) -> string`. `FrameWindow` berisi p50, p95, dan maksimum dari `frame_ms`, `cpu_main_ms`, `cpu_render_ms`, dan `gpu_ms` (masing-masing boleh `null`), serta `camera_gap_count_50ms` dan `camera_gap_max_ms`. Satu baris per **1 detik**, menggantikan baris 5 detik (kunci lama tetap ada).
  - `StallLine(double seconds, float frameMs, int photos, bool encodeInFlight, int pointCount, int frustumCount, bool tracking, int thermal) -> string`. Ditulis untuk setiap frame > 100 ms (`"event":"stall"`).
  - `TrackingLossLine(double seconds, string reason, int photos, int thermal, float lastFrameMs) -> string` (`"event":"tracking_lost"`). `reason` diambil dari `ARSession.notTrackingReason`.
  - `CameraGaps(long[] timestampsNs, double thresholdMs) -> (int count, double maxMs)`: jeda antar timestamp frame kamera ARCore.
- `CaptureController`:
  - mengambil `FrameTimingManager.CaptureFrameTimings()` dan `GetLatestTimings` tiap frame;
  - mencatat `ARCameraFrameEventArgs.timestampNs`;
  - membaca `PowerManager.getThermalHeadroom(10)` (API 30 ke atas, selain itu -1);
  - menulis antrean baris lewat thread latar paling sering 1 kali per detik.

- [ ] **Step 1: Tulis tes yang gagal:**
  - `CameraGaps_CountsGapsAboveThreshold`: timestamp 0, 33, 66, 200, 233 ms dalam ns, ambang 50. Assert `(1, 134)`.
  - `StallLine_HasEventAndFields`: JSON berisi `event=stall` dan semua kunci di atas.
  - `TrackingLossLine_KeepsReason`: `reason="ExcessiveMotion"` tersimpan apa adanya.
  - `PerfWindow_MissingTimings_SerializesNull`: `gpu_ms` null diserialisasi sebagai `null`.
  - `PerfLog_WriteFailure_DoesNotThrow`: penulis dengan jalur yang tidak bisa ditulis tidak melempar.
- [ ] **Step 2: Jalankan, pastikan gagal.** EditMode dengan filter `CapturePerfTests`. Expected: FAIL (compile atau assert).
- [ ] **Step 3: Implementasi** sesuai Interfaces. Pemanggilan `File.AppendAllText` per foto di thread utama diganti antrean.
- [ ] **Step 4: Jalankan** suite EditMode penuh. Expected: semua lulus. Tes lama hanya disesuaikan bila format kunci lama benar-benar berubah, dan dicatat `Ruling:`.
- [ ] **Step 5: Commit** `feat(capture): diagnostik v2 untuk macet frame dan alasan tracking putus`.

### Task 2: Saklar uji `bench.json`

**Files:**
- Create: `Assets/Eutopos/Scripts/Core/Capture/BenchConfig.cs`
- Modify: `CaptureController.cs`, `CaptureUi.cs`, `FrameCapture.cs`, `PointLayer.cs` (titik baca saklar saja)
- Test: `Assets/Eutopos/Tests/EditMode/BenchConfigTests.cs`

**Interfaces:**
- Produces:
  - `BenchConfig.Parse(string json) -> BenchConfig`;
  - `BenchConfig.Load(string path) -> BenchConfig` (berkas tidak ada berarti bawaan).
- Kolom dan bawaannya:
  - `hud_lite` (false): tanpa animasi LitMotion dan tanpa sprite glass, panel polos;
  - `points_overlay` (true);
  - `frustum_overlay` (true);
  - `encode_on_main` (false): rotasi dan encode di thread utama seperti sebelum `504a35e`;
  - `camera_max_long_side` (0 = bawaan sekarang, atau misalnya 1280).
- Lokasi: `Application.persistentDataPath/bench.json`. Konfigurasi aktif ditulis sebagai baris pertama diagnostik (`"event":"bench"`).

- [ ] **Step 1: Tulis tes yang gagal:**
  - `BenchConfig_MissingFile_AllDefaults`;
  - `BenchConfig_ParsesAllKeys`;
  - `BenchConfig_Malformed_FallsBackToDefaults`;
  - `BenchConfig_UnknownKey_Ignored`.
- [ ] **Step 2:** Jalankan dan pastikan gagal.
- [ ] **Step 3: Implementasi.** Setiap saklar hanya memilih jalur yang sudah ada atau mematikan tampilan. Tidak ada logika baru di jalur data foto.
- [ ] **Step 4:** Suite EditMode penuh lulus.
- [ ] **Step 5: Commit** `feat(capture): saklar uji ketahanan lewat bench.json`.

### Task 3: Pencatat laptop dan dua APK

**Files:**
- Create: `tools/bench/sampler.ps1`, `tools/bench/README.md`

**Interfaces:**
- `sampler.ps1 -Package com.rockhead07.eutopos.capture -Out <csv> [-IntervalS 2]` menulis CSV dengan kolom:
  - `t_s`;
  - `thermal_status` dan suhu dari `dumpsys thermalservice`;
  - frekuensi CPU per cluster dari `/sys/devices/system/cpu/cpu*/cpufreq/scaling_cur_freq`;
  - jeda frame layer Unity dari `dumpsys SurfaceFlinger --latency <layer>` (nama layer dicari otomatis);
  - `adb_ok`.
- Bila adb putus, baris tetap ditulis dengan `adb_ok=0`, lalu sampler mencoba lagi.
- Mendukung adb lewat Wi-Fi (`adb connect`). Caranya dijelaskan di README.

- [ ] **Step 1:** Tulis sampler dan uji 2 menit dengan HP terhubung USB. Lampirkan potongan CSV.
- [ ] **Step 2:** Build **APK-HEAD** dari cabang ini, lalu **APK-FASE1** dari `af24630` di worktree terpisah tanpa perubahan apa pun. Catat ukuran dan SHA-256 keduanya.
- [ ] **Step 3: Commit** sampler dan README: `chore(capture): pencatat uji ketahanan lewat adb`.

### Task 4: Protokol run (dikerjakan Bagus) dan analisis dengan keputusan terkunci

**Files:**
- Create: `tools/bench/analyze.py`
- Create: `tools/bench/PROTOKOL.md` (dibaca Bagus)

**Protokol** (rute loop yang sama, sekitar 5 menit, auto shutter, di dekat laptop dengan adb Wi-Fi atau kabel panjang):

| Run | APK | `bench.json` | Kondisi |
|---|---|---|---|
| R1 | FASE1 | tidak berlaku | dingin |
| R2 | HEAD | tidak ada | dingin |
| R3 | HEAD | `hud_lite`, `points_overlay=false`, `frustum_overlay=false` | dingin |
| R4 | HEAD | `encode_on_main=true` | dingin |
| R5 | HEAD | `camera_max_long_side=1280` | dingin |
| R6 | HEAD | tidak ada | panas (langsung setelah R2) |

- "Dingin": `thermal_status` 0 menurut sampler sebelum mulai, HP tidak dicas, casing dilepas.
- Sesi uji tidak perlu diunggah. Ambil `capture-diagnostics` lewat adb setelah tiap run.

**`analyze.py`:** per run, keluarkan:
- detik pertama `thermal_status` >= 3;
- macet > 100 ms per menit;
- jumlah dan alasan tracking putus;
- jeda frame kamera > 50 ms per menit;
- median dan p95 `cpu_main`, `cpu_render`, dan `gpu`;
- untuk setiap macet, apakah ada encode yang berjalan.

**Aturan keputusan (dikunci sekarang):**
- **Regresi terbukti** bila R1 punya <= 1/3 macet per menit dibanding R2, dan tracking putus R1 <= R2, pada kondisi dingin yang sama.
- **Tersangka utama** = saklar yang menurunkan macet per menit >= 50% dibanding R2 (R3, R4, atau R5).
- **Panas sebagai pemicu** terbukti bila R6 punya >= 2x macet per menit dibanding R2.
- Bila tidak ada yang memenuhi, laporkan apa adanya. Jangan menambah run atau saklar tanpa persetujuan.

- [ ] **Step 1:** Tulis `analyze.py` dengan tes kecil memakai data sintetis (pytest di laptop): satu run dengan 3 macet dalam 60 s harus memberi 3,0 per menit.
- [ ] **Step 2:** Tulis `PROTOKOL.md` (singkat, bahasa Indonesia, langkah per run).
- [ ] **Step 3:** Commit `chore(capture): analisis dan protokol uji ketahanan`. Lalu **berhenti**, karena run R1 sampai R6 dikerjakan Bagus di lapangan.
- [ ] **Step 4: Setelah data ada:** jalankan `analyze.py`, tulis laporan `D:/riset-multilantai/laporan/13-uji-ketahanan-capture.md`, dan salin CSV dan JSON kecil ke `D:/riset-multilantai/laporan/13-hasil/`.
