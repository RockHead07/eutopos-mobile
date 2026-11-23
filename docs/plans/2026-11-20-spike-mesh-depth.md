# Spike Mesh dari ARCore Depth Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Membuktikan apakah mesh lorong yang ringan dan dapat dikenali bisa dibuat dari peta kedalaman ARCore yang direkam bersama foto berpose, sebagai pengganti mesh dari video yang gagal di spike 5-8 Nov.

**Architecture:** APK spike yang sudah ada (`Assets/Eutopos/Spike/`) ditambah perekam kedalaman: tiap foto kunci menyimpan citra depth mentah (uint16 milimeter) dan confidence dari `AROcclusionManager`. Skrip offline di `eutopos-vps/spike/` mengubah depth dan pose ARCore ke kerangka tangan kanan, memfusikan TSDF, lalu mengukur mesh dengan uji sinar terhadap titik SfM. Ini spike throwaway: tidak menyentuh aplikasi navigasi, server production, atau pipeline peta.

**Tech Stack:** Unity 6000.3, AR Foundation dan ARCore 6.3.4 (`AROcclusionManager`, `XRCpuImage`), Python 3.12, numpy, pycolmap (ada lewat hloc), Open3D hanya di lingkungan spike PC lab (bukan dependensi repo).

**Spec:** tidak ada spesifikasi terpisah. Rencana ini berargumen dari `eutopos-vps/docs/editor-3d-feasibility-research.md` (opsi mesh B), `eutopos-vps/docs/mesh-spike-2026-11.md` (baseline dan pelajaran), dan rencana spike sesi 1 `docs/plans/2026-11-19-spike-capture-arcore.md`. Kriteria lulus dikunci di bagian "Kriteria" sebelum data dilihat.

## Pertanyaan yang dijawab

| # | Pertanyaan |
|---|---|
| D1 | Apakah ARCore benar-benar mengaktifkan environment depth di TECNO SPARK 30 Pro (kode KL7)? Resolusi depth berapa? |
| D2 | Apakah depth sinkron dan searah dengan foto (selisih waktu, orientasi)? |
| D3 | Apakah mesh hasil fusi TSDF dapat dikenali (lantai dan dinding) dan lebih benar dari baseline 2DGS (within10 0,1995, front_rate 0,683)? |
| D4 | Berapa ukuran mesh dan waktu prosesnya, dan apakah cukup ringan untuk dashboard? |

## Kriteria (dikunci sebelum data dilihat)

- **K1 lantai:** normal bidang lantai dominan mesh berselisih maksimal 2 derajat dari arah atas ARCore.
- **K2 kebenaran geometri:** uji sinar pada kamera uji (definisi di Task 3): `front_rate <= 0.25` (ambang yang sama dengan spike cangkang 8 Nov) dan `within10 >= 0.50`. Ambang `within10` adalah tebakan Claude; baseline 2DGS 0,1995.
- **K3 ringan:** paling banyak 300.000 segitiga setelah simplifikasi, GLB paling besar 10 MB.
- **K4 dapat dikenali:** Bagus menilai visual bahwa lantai, dinding kiri dan kanan, dan pintu atau pilar utama dapat dikenali. Penilaian ini dicatat apa adanya.
- Hasil negatif dilaporkan sama jelasnya dengan hasil positif. Bila kriteria terbukti salah rancang, catat sebagai penyimpangan, jangan diubah diam-diam.

## Global Constraints

- Tanpa em dash di kode, komentar, dokumen, dan laporan. Istilah teknis bahasa Inggris.
- Tanpa paket Unity baru dan tanpa dependensi Python baru di `pyproject.toml`/`uv.lock`. Open3D hanya diimpor di dalam fungsi yang membutuhkannya; modul tetap bisa diimpor dan dites tanpa Open3D.
- Aplikasi navigasi, scene `Main`, `AppController`, `VpsClient`, `FrameCapture.cs`, dan konfigurasi build navigasi tidak berubah.
- Commit hanya atas perintah Bagus; push hanya atas perintah terpisah; tanpa atribusi AI.
- Worktree: `D:/wt/spike-depth-mobile` dari `origin/main` eutopos-mobile dan `D:/wt/spike-depth-vps` dari `origin/main` eutopos-vps, cabang `spike/mesh-depth`.
- Data lapangan (foto, depth) tidak pernah masuk repo.
- Agen pelaksana tidak menyentuh PC lab, production, Cloudflare, atau rahasia, dan tidak memasang APK ke ponsel.

## Review Focus

1. Ponsel melaporkan depth tidak didukung atau depth tidak pernah datang: APK tetap merekam foto berpose seperti spike sesi 1 dan menulis status depth yang jujur ke `configs.json` (Task 1).
2. Citra depth datang dengan timestamp berbeda dari foto: selisihnya disimpan per foto dan foto tetap disimpan walau depth tidak ada (Task 1).
3. Nilai depth 0 (tidak valid) dan confidence rendah: dibuang sebelum fusi, bukan dianggap jarak 0 m (Task 2).
4. Konversi kerangka Unity kidal ke tangan kanan salah tanda: self-test sintetis harus gagal bila satu sumbu terbalik (Task 2).
5. Kamera uji ikut dipakai untuk fusi: ditolak, kamera uji harus disisihkan sebelum fusi supaya uji sinar tidak bias (Task 3).

---

### Task 1: Perekam depth di APK spike

**Files:**
- Create: `Assets/Eutopos/Spike/DepthCapture.cs`
- Modify: `Assets/Eutopos/Spike/SpikeRecorder.cs`, `Assets/Eutopos/Spike/Editor/BuildSpike.cs` (scene spike mendapat `AROcclusionManager` di kamera), `Assets/Eutopos/Spike/SpikeRecorder.unity` (dibuat ulang lewat `CreateScene`)
- Test: `Assets/Eutopos/Spike/Tests/DepthCaptureTests.cs`

**Interfaces:**
- Consumes: `SpikeRecorder` dan `Keyframes` yang ada (keputusan foto kunci tidak berubah).
- Produces (format berkas, dipakai Task 2):
  - `configs.json` mendapat `depth`: `{"supported": "Supported"|"Unsupported"|"Unknown", "mode_requested": "Best", "temporal_smoothing": false}` dari `AROcclusionManager.descriptor.environmentDepthImageSupported`.
  - per foto kunci, bila depth ada: `depth/NNNNNN.u16` (uint16 little-endian, milimeter, baris atas ke bawah, orientasi sensor apa adanya tanpa diputar) dan `depth/NNNNNN.c8` (confidence uint8, 0 sampai 255).
  - baris `frames.jsonl` mendapat `depth`: `null` atau `{"file": "depth/NNNNNN.u16", "confidence": "depth/NNNNNN.c8", "width": int, "height": int, "t_ns": long, "dt_ms": float}` dengan `dt_ms` = selisih timestamp depth terhadap foto.
  - `meta.json` mendapat `screen_orientation` dan jumlah foto tanpa depth.
  - `static string DepthFields.Line(...)` atau fungsi murni setara yang menghasilkan objek `depth` di atas (dites EditMode).

- [ ] **Step 1: Tulis tes gagal** `DepthCaptureTests`: (a) objek `depth` berisi semua field dengan nama persis di atas; (b) `dt_ms` dihitung `(t_depth_ns - t_photo_ns) / 1e6`; (c) bila depth tidak ada, nilainya `null` dan baris `frames.jsonl` lama tetap sama selain field itu; (d) penulisan buffer uint16 menjaga byte order little-endian dan jumlah byte = `width * height * 2`.
- [ ] **Step 2: Jalankan** tes EditMode spike. Expected: gagal karena kelas belum ada.
- [ ] **Step 3: Implementasi.** Minta `requestedEnvironmentDepthMode = Best` dan `environmentDepthTemporalSmoothingRequested = false`. Saat foto kunci diambil (`OnCaptured`), panggil `TryAcquireEnvironmentDepthCpuImage` dan `TryAcquireEnvironmentDepthConfidenceCpuImage`, salin bidang 0 per baris dengan memperhatikan `rowStride` (format `DepthUint16`; bila format lain, tulis status di `meta.json` dan lewati depth, jangan konversi diam-diam). Selalu `Dispose` citra. Foto tetap disimpan walau depth gagal.
- [ ] **Step 4: Jalankan** tes EditMode spike. Expected: lulus. Build `Eutopos/Build Spike APK`. Expected: `Builds/eutopos-spike.apk` terbuat, package ID `.spike`, satu scene; package ID navigasi dikembalikan.
- [ ] **Step 5: Siapkan pesan commit** `feat(spike): rekam depth ARCore bersama foto kunci`. Jangan commit sebelum diperintah.

### Task 2: Konversi depth dan pose ke kerangka tangan kanan

**Files:**
- Create: `spike/depth_fusion.py` (eutopos-vps)
- Test: mode `--self-test` di berkas yang sama (pola `spike/compare_arcore_poses.py`)

**Interfaces:**
- Consumes: format Task 1.
- Produces:
  - `load_depth_m(path: Path, width: int, height: int, confidence: Path | None, min_conf: int) -> np.ndarray` (meter, float32, nilai 0 atau confidence < `min_conf` menjadi `nan`).
  - `depth_intrinsics(K: dict, depth_wh: tuple[int, int], orientation: str) -> np.ndarray` (3x3 untuk citra depth setelah diputar ke orientasi foto).
  - `orient_like_photo(depth: np.ndarray, orientation: str) -> np.ndarray` (putaran yang sama dengan `ImageOps.RotateClockwiseBottomUp` di `FrameCapture`; aturan persisnya diverifikasi di Task 3 langkah 1).
  - `world_from_camera(position: list[float], rotation_xyzw: list[float]) -> np.ndarray` (4x4, dunia tangan kanan Z atas `(x, z, y)` seperti `server/quick_align.unity_to_building`, kamera konvensi OpenCV x kanan, y bawah, z depan; matriks rotasi harus berdeterminan +1).
  - `fuse(frames: list[dict], session: Path, voxel_m: float, trunc_m: float, exclude: set[str]) -> "open3d.geometry.TriangleMesh"` (Open3D diimpor di dalam fungsi).

- [ ] **Step 1: Tulis self-test gagal:** kamera sintetis dengan pose Unity diketahui menghadap bidang pada jarak 2 m; depth sintetis di-unproject lewat `depth_intrinsics` dan `world_from_camera` harus jatuh di bidang itu dengan galat < 1 mm; versi dengan sumbu y kamera tidak dibalik harus gagal (memastikan tes bisa menangkap salah tanda); determinan rotasi +1; piksel depth 0 dan confidence rendah menjadi `nan`.
- [ ] **Step 2: Jalankan** `python spike/depth_fusion.py --self-test`. Expected: gagal karena fungsi belum ada.
- [ ] **Step 3: Implementasi** fungsi murni di atas dengan numpy. `fuse` memakai `ScalableTSDFVolume` Open3D bila tersedia, melewati foto di `exclude` dan foto tanpa depth.
- [ ] **Step 4: Jalankan** self-test dan `uv run ruff check spike/depth_fusion.py`. Expected: lulus dan bersih (bagian Open3D boleh dilewati dengan pesan jelas bila Open3D tidak terpasang).
- [ ] **Step 5: Siapkan pesan commit** `feat(spike): konversi depth ARCore dan fusi TSDF`. Jangan commit sebelum diperintah.

### Task 1b: Stream depth terpisah dari foto kunci dan pilihan smoothing (ditambahkan 2026-11-20)

Latar (uji meja 20 Nov, sesi `20261120-145206`): depth berjalan di ponsel (`Supported`, 31 dari 31 foto, `dt_ms` 0),
resolusi 160x90, sekitar 60% piksel bernilai, confidence median 0. Konvensi orientasi dan pose terbukti benar (uji
konsistensi antar-frame 79% dalam 5 cm, varian lain 37 sampai 60%). Fusi TSDF dari 31 frame foto kunci menghasilkan
serpihan: frame depth terlalu sedikit dan depth mentah jarang.

**Files:**
- Create: `Assets/Eutopos/Spike/DepthStream.cs`
- Modify: `Assets/Eutopos/Spike/SpikeRecorder.cs`, `Assets/Eutopos/Spike/DepthCapture.cs`
- Test: `Assets/Eutopos/Spike/Tests/DepthStreamTests.cs`

**Interfaces:**
- Consumes: `DepthCapture` dan `DepthFields.PackPlane` dari Task 1; tipe `Eutopos.Core.Intrinsics` (`RotatedClockwise()`).
- Produces (dipakai Task 2b):
  - `depth_stream.jsonl`, satu baris per sampel: `file` (`depth_stream/NNNNNN.u16`), `confidence`
    (`depth_stream/NNNNNN.c8`), `width`, `height`, `t_ns`, `position` [3], `rotation_xyzw` [4] (pose kamera Unity pada
    event frame yang sama), `tracking`, dan `K` (`fx`, `fy`, `cx`, `cy`, `width`, `height`) dihitung
    `new Intrinsics(intr.focalLength.x, intr.focalLength.y, intr.principalPoint.x, intr.principalPoint.y,
    intr.resolution.x, intr.resolution.y).RotatedClockwise()`, format yang sama dengan K di `frames.jsonl`.
  - konstanta `DepthStream.IntervalMs = 150` dan `DepthStream.MaxSamples = 3000`.
  - `configs.json` `depth.temporal_smoothing` berisi nilai yang benar-benar dipakai sesi itu.
  - `meta.json` mendapat `depth_stream_samples` dan `depth_stream_skipped` (jumlah per alasan).

- [ ] **Step 1: Tulis tes gagal** `DepthStreamTests`: penjadwal sampel hanya mengambil bila sedang `Tracking` dan
  sudah lewat minimal `IntervalMs` sejak sampel terakhir; berhenti menambah setelah `MaxSamples` dan menghitung alasan
  `limit`; baris `depth_stream.jsonl` memuat semua field dengan nama persis di atas; K hasil `RotatedClockwise` sama
  dengan cara `FrameCapture` untuk resolusi yang sama.
- [ ] **Step 2: Jalankan** tes EditMode spike. Expected: gagal karena kelas belum ada.
- [ ] **Step 3: Implementasi.** Sampel diambil di handler `frameReceived` saat merekam, terpisah dari foto kunci
  (foto kunci dan depth per foto kunci tetap seperti Task 1). Sakelar uGUI "Smoothing" sebelum Mulai mengatur
  `environmentDepthTemporalSmoothingRequested`; sakelar terkunci selama merekam. Bila resolusi intrinsik berbeda dari
  konfigurasi kamera terpilih, catat di `meta.json`, jangan diskalakan diam-diam.
- [ ] **Step 4: Jalankan** tes EditMode spike, lalu build `Eutopos/Build Spike APK`. Expected: tes lulus; APK dengan
  package ID `.spike`, satu scene, ikon scanner; package ID dan ikon navigasi dikembalikan.
- [ ] **Step 5: Siapkan pesan commit** `feat(spike): stream depth dan pilihan smoothing`. Jangan commit sebelum
  diperintah.

### Task 2b: Fusi dari stream depth dengan batas jarak dan ambang confidence

**Files:**
- Modify: `spike/depth_fusion.py` (eutopos-vps)

**Interfaces:**
- Consumes: format Task 1b.
- Produces:
  - `read_stream(session: Path) -> list[dict]`: mengubah baris `depth_stream.jsonl` ke bentuk yang dipakai `fuse`
    (`file` unik per sampel, `depth` berisi `file`, `confidence`, `width`, `height`, serta `position`,
    `rotation_xyzw`, `K`).
  - `fuse(frames, session, voxel_m, trunc_m, exclude, min_conf: int = 1, max_depth_m: float = 4.5)`: depth di atas
    `max_depth_m` menjadi tidak valid; ambang confidence menjadi parameter (bawaan modul sekarang 128 membuang hampir
    semua depth mentah, median confidence uji meja 0).
  - `consistency(frames, session, min_conf, max_depth_m, radius_m=0.05) -> float`: proporsi titik dari tiap frame
    sampel (tiap frame ketiga) yang berjarak maksimal `radius_m` dari titik frame lain yang berselisih minimal 2
    indeks; dipakai sebagai pemeriksaan konvensi di data nyata.

- [ ] **Step 1: Tulis self-test gagal:** `read_stream` pada `depth_stream.jsonl` sintetis menghasilkan dict yang
  diterima `fuse`; `max_depth_m` membuang piksel lebih jauh; `consistency` pada dua frame sintetis yang melihat bidang
  yang sama dari pose berbeda bernilai mendekati 1, dan turun tajam bila sumbu y kamera dibalik.
- [ ] **Step 2: Jalankan** `python spike/depth_fusion.py --self-test`. Expected: gagal.
- [ ] **Step 3: Implementasi** dengan memakai ulang fungsi yang ada.
- [ ] **Step 4: Jalankan** self-test dan ruff. Expected: lulus dan bersih.
- [ ] **Step 5: Siapkan pesan commit** `feat(spike): fusi dari stream depth`. Jangan commit sebelum diperintah.

Sesudah Task 1b dan 2b: Bagus mengulang uji meja dua kali (smoothing mati dan hidup, gerakan sama), lalu Claude
membandingkan kepadatan depth, `consistency`, dan mesh keduanya sebelum turun ke lorong.

### Task 3: Uji sinar dan laporan (Claude, data nyata, atas izin Bagus untuk PC lab)

**Files:**
- Modify: `spike/depth_fusion.py` (subperintah `evaluate`)

**Interfaces:**
- Consumes: Task 2; model SfM peta dari sesi yang sama (dibangun lewat jalur paket foto #110) dan Sim3 `arcore_pose` dari `server/quick_align.from_arcore`.
- Produces: `report.json` berisi D1 sampai D4 dan K1 sampai K4.

- [ ] **Step 1: Cek orientasi (D2) sebelum fusi:** proyeksikan depth tiga foto ke fotonya dan simpan gambar overlay; tepi pintu dan pilar harus berimpit. Bila tidak, perbaiki aturan `orient_like_photo` dan catat sebagai penyimpangan.
- [ ] **Step 2: Sisihkan kamera uji** (tiap foto ke-10) dari fusi, lalu fusi dengan `voxel_m = 0.02`, `trunc_m = 0.08`, dan `min_conf` yang dicatat.
- [ ] **Step 3: Uji sinar.** Titik SfM dengan track minimal 3 dan galat reproyeksi maksimal 1,5 px dipindah ke kerangka ARCore lewat Sim3 `arcore_pose`. Untuk tiap kamera uji dan tiap titik yang terlihat: `d_sfm` = jarak kamera ke titik, `d_hit` = jarak tumbukan pertama sinar ke arah titik itu dengan mesh. `within10` = proporsi `|d_hit - d_sfm| <= 0.10 * d_sfm`; `front_rate` = proporsi `d_hit < 0.90 * d_sfm`. Definisi ini rekonstruksi Claude dari uraian `docs/mesh-spike-2026-11.md`; bila skrip asli spike 8 Nov ditemukan di PC lab, pakai skrip itu dan catat.
- [ ] **Step 4: Ukur K1, K3, D4**, simplifikasi bila perlu, ekspor GLB, kirim gambar dan GLB ke Bagus untuk K4.
- [ ] **Step 5: Tulis laporan** di `docs/mesh-depth-spike-2026-11.md` (eutopos-vps) dengan angka mentah, termasuk hasil negatif, lalu siapkan pesan commit. Jangan commit sebelum diperintah.

## Lapangan (Bagus, digabung dengan spike sesi 2)

1. Pasang APK baru, buka sekali, catat status depth yang tampil.
2. Rekam lorong lantai 10 yang memuat tikungan yang dulu memutus peta dan lorong lurus minimal 20 m. Jalan pelan; bila sempat, rekam lorong dua arah.
3. Rekam video 1080p di jalur yang sama dan ukur satu jarak dengan meteran atau hitung ubin (bahan spike sesi 2).
4. Tarik data lewat `adb pull`; jangan dimasukkan ke repo.

## Keputusan setelah spike

| Hasil | Keputusan |
|---|---|
| D1 depth tidak didukung | Mesh dari depth ditunda; editor memakai cangkang 2.5D |
| K1 sampai K4 lulus | Rancang mesh depth sebagai fitur aplikasi capture dan latar editor 3D |
| K1 lulus, K2 gagal di dinding polos | Pakai lantai dari depth dan dinding dari cangkang 2.5D |
| Semua gagal | Editor tetap cangkang 2.5D; catat sebagai hasil negatif untuk PA |
