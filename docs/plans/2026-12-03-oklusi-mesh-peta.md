# Oklusi mesh peta Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Pilar dan tembok menutup panah dan pin secara tajam di semua HP lewat mesh peta tak terlihat, panah duduk di lantai nyata tanpa hilang karena lantai, dan semuanya diuji otomatis serta di lapangan.

**Architecture:** Server membuat mesh penghalang `EOCC` (lantai dibuang, disederhanakan) dari mesh area aktif dan menyajikannya di `/occluder.bin`, lalu `/navgraph` mengumumkan `floor_z` dan `occluder`. HP mengunduh dan meng-cache mesh itu, menggambarnya depth-only di `BuildingRoot`, menaruh panah di `floor_z + 0,03`, dan memberi panah bias kedalaman 0,20 m supaya lantai dari kedalaman HP tidak menutupnya. Lapisan kedalaman HP yang sudah ada tetap.

**Tech Stack:** Server Python 3.12, FastAPI, numpy, pytest, ruff. HP Unity 6000.3.14f1 Built-in RP, OpenGL ES 3, AR Foundation/ARCore 6.3.4, NUnit EditMode.

**Spec:** `docs/specs/2026-12-03-oklusi-mesh-peta-design.md` (di worktree mobile). Spec sebelumnya: `docs/specs/2026-12-03-oklusi-kedalaman-design.md`.

Worktree: server `D:/wt/vps-occluder` (cabang `feat/occluder-mesh` dari `origin/main` `4b3ded0`); HP `D:/wt/mobile-oklusi` (cabang `feat/oklusi-kedalaman`, lapisan kedalaman belum di-commit, ada diagnosis sementara).

## Global Constraints

- Tanpa dependensi baru: server tanpa paket Python baru; HP tanpa paket Unity baru. `ARCoreSettings` tetap Depth Optional.
- Pemetaan GLB `(x, y, z)` ke G `(x, -z, y)` (sama dengan `web/lib/navbake/glb.ts`); G ke B `(gx, gz, gy)` (`FrameConvert.GToB`), urutan simpul dibalik saat G ke B.
- Aturan penghalang `occ1`: buang segitiga yang semua simpulnya `z < floor_z + 0.15`; buang segitiga yang centroid-nya di dalam kotak ignore (inklusif, yaw di sumbu z, seperti `dropIgnored`); vertex clustering grid `0.05`, lalu `0.08`, lalu `0.10` m sampai `<= 80_000` segitiga dan `<= 2_500_000` byte gzip.
- Format `EOCC` v1 little-endian: `b"EOCC"`, `uint32 1`, `uint32 vertexCount`, `uint32 indexCount`, `float32 floorZ`, `float32[3V]` posisi G, `uint32[I]` indeks.
- `/occluder.bin` dan `/navgraph` tanpa identitas pengguna; field baru `/navgraph` hanya tambahan: `floor_z` (float atau null), `occluder` (`{sha256, triangles, bytes}` atau null).
- Panah: tinggi `floor_z + 0.03` di B (0.03 bila null); bias kedalaman `0.20` m ke arah kamera. Pin x-ray alpha `0.45`.
- Shader HP: `Eutopos/OccluderDepth` (`ColorMask 0`, `ZWrite On`, `ZTest LEqual`, `Cull Off`, `Queue Geometry-10`), `Eutopos/RouteArrow` (unlit `_Color` alpha, `_DepthBiasM` default 0.20). Shader di `Assets/Eutopos/Resources/`.
- Status HUD: ` | penghalang <memuat|siap|tidak ada|gagal>` setelah bagian oklusi.
- Server: `uv run pytest`, `uv run ruff check .`, `uv run ruff format --check .`. HP tes dan build: perintah di rencana `2026-12-03-oklusi-kedalaman.md` (Global Constraints), dengan path proyek yang sama.
- Berkas CRLF, komentar bahasa Indonesia, identifier Inggris, tanpa em dash. Tanpa commit, push, merge kecuali Bagus memerintahkan.

## Review Focus

1. Mesh aktif berganti (rebuild mesh atau bake ulang dengan `floor_z` lain): penghalang lama tidak boleh tersaji. Dipaku oleh `test_occluder_cache_key_changes_with_mesh_and_floor` (Task 2).
2. HP dengan cache penghalang lama dan sha baru dari `/navgraph`: unduh ulang, bukan pakai cache lama. Dipaku oleh tes `CachePathDependsOnSha` dan `StaleCacheIsNotUsed` (Task 4).
3. Berkas `EOCC` rusak atau terpotong (unduhan putus): HP menolak dengan status `gagal`, rute tetap jalan. Dipaku oleh tes pengurai di Task 3 dan uji Play mode di Task 4.
4. Area tanpa mesh atau tanpa bake: `/navgraph` tetap sukses dengan `occluder: null`, `/occluder.bin` 404, HP status `tidak ada`. Dipaku oleh `test_navgraph_without_mesh_has_null_occluder` (Task 2).
5. Panah di lantai terbuka saat kedalaman HP berisik: tetap tampil. Dipaku oleh tes render `NoisyFloorDoesNotHideArrows` (Task 5).

---

### Task 0: Pemeriksaan kerangka (Claude, baca saja)

**Files:** tidak ada (hasil dicatat ke spec bagian 5.1 sebagai "Hasil Task 0").

- [ ] **Step 1: Versi.** Lewat SSH baca-saja ke PC lab: versi aktif lokalisasi (`map_version` di `/navgraph`), version id pemilik `mesh.glb` yang dikembalikan `active_mesh` untuk area aktif, dan `Alignment` berstatus applied untuk keduanya. Expected: keduanya berbagi kerangka G (penyelarasan applied). Bila tidak, berhenti dan bawa ke Bagus.
- [ ] **Step 2: Lantai.** Dari log sesi HP terbaru (`adb`, folder log aplikasi), median `pose.b_pos[1]` saat tracking. Bandingkan dengan `nav_bake.floor_z` area aktif. Expected: tinggi kamera di atas `floor_z` sekitar 1,1 sampai 1,5 m. Catat selisihnya.

### Task 1: Rapikan lapisan kedalaman (HP)

**Files:**
- Modify: `Assets/Eutopos/Scripts/App/AppController.cs` (hapus baris ketiga status `DiagText`)
- Modify: `Assets/Eutopos/Scripts/App/OcclusionController.cs` (hapus `DiagText`, log `occlusion_diag`, langganan `frameReceived`; pertahankan `ToggleDepthView`)
- Modify: `Assets/Eutopos/Scripts/App/PoiPin.cs` (alpha x-ray 0.45)
- Keep: `Assets/Eutopos/Resources/EutoposDepthDebug.shader`, tombol `Lihat depth`

- [ ] **Step 1:** Terapkan perubahan di atas; komentar "DIAGNOSIS SEMENTARA" pada bagian yang dipertahankan diganti menjadi komentar biasa.
- [ ] **Step 2:** Tes EditMode penuh. Expected: 245 lulus.
- [ ] **Step 3:** Build APK. Expected: `Build Finished, Result: Success`; `git diff --ignore-cr-at-eol ProjectSettings/ Assets/XR/ Packages/` kosong.
- [ ] **Step 4:** Commit atas perintah Bagus: `feat(app): oklusi kedalaman ARCore untuk panah dan pin` (spec, rencana, tiket kedalaman ikut).

### Task 2: Mesh penghalang di server

**Files (worktree `D:/wt/vps-occluder`):**
- Create: `server/occluder.py`
- Modify: `server/navgraph.py` (field `floor_z`, `occluder`, rute `/occluder.bin`)
- Modify: `tests/fixtures/navgraph_response.json` (dibuat ulang dari jawaban server: tes kontrak tanpa mesh dan bake, jadi `floor_z` dan `occluder` null), `docs/contract.md` (dokumentasi dua field baru)
- Test: `tests/test_occluder.py`, tambahan di `tests/test_navgraph.py`

**Interfaces:**
- Produces:
  - `RULES = "occ1"`, `FLOOR_CLEAR_M = 0.15`, `CELL_STEPS_M = (0.05, 0.08, 0.10)`, `MAX_TRIANGLES = 80_000`, `MAX_GZIP_BYTES = 2_500_000`.
  - `glb_to_g(positions: np.ndarray) -> np.ndarray` (float32 `(N, 3)`).
  - `@dataclass(frozen=True) class Occluder: positions: np.ndarray; indices: np.ndarray; floor_z: float; cell_m: float`.
  - `build_occluder(positions_g: np.ndarray, faces: np.ndarray, floor_z: float, ignores: list[dict]) -> Occluder` (`ignores` = baris objek navigasi `{cx, cy, cz, sx, sy, sz, yaw_deg}` dengan `shape == "box"` dan `role == "ignore"`).
  - `encode_eocc(occ: Occluder) -> bytes`, `decode_eocc(data: bytes) -> Occluder` (ValueError untuk magic, versi, panjang, indeks salah).
  - `occluder_for_area(request, s, area_id) -> tuple[bytes, str] | None` (biner dan sha256; cache memori `functools.lru_cache(maxsize=2)` dengan kunci `(jalur mesh, mesh sha256, floor_z, RULES)`, karena `/maps` read-only di container; None bila tidak ada mesh atau `NavBake`).
  - `GET /occluder.bin` dan field `/navgraph` sesuai Global Constraints.

- [ ] **Step 1: Tes gagal** di `tests/test_occluder.py`:

```python
test_glb_to_g_maps_axes: glb (1,2,3) -> G (1,-3,2)
test_floor_triangles_removed: lantai datar di floor_z dan benjolan 0.10 m -> 0 segitiga
test_pillar_sides_kept: kotak pilar 0.6x0.6x2.5 di atas lantai -> segitiga sisi tetap, semua z max >= floor_z + 0.15
test_ignore_box_drops_by_centroid: pilar di dalam kotak ignore (yaw 30) -> 0 segitiga; di luar -> tetap
test_budget_escalates_cell: mesh rapat 200k segitiga -> hasil <= 80_000 dan cell_m in (0.08, 0.10) atau 0.05 bila cukup
test_degenerate_removed: segitiga luas nol tidak ada di hasil
test_eocc_roundtrip: decode_eocc(encode_eocc(occ)) sama (posisi, indeks, floor_z)
test_eocc_rejects_bad: magic salah, versi 2, panjang terpotong, indeks >= vertexCount -> ValueError
test_occluder_cache_key_changes_with_mesh_and_floor: sha mesh lain atau floor_z lain -> biner dibangun ulang, bukan dari cache
```

- [ ] **Step 2:** `uv run pytest tests/test_occluder.py -q`. Expected: gagal karena `server.occluder` belum ada.
- [ ] **Step 3: Implementasikan `server/occluder.py`.** Baca mesh lewat `mesh_io.read_textured_glb` (posisi dunia), gabung semua primitive, `glb_to_g`. Vertex clustering: kuantisasi posisi ke grid `cell_m`, rata-rata posisi per sel, petakan indeks, buang segitiga yang dua indeksnya sama dan duplikat. `floor_z` dari `NavBake` area, objek ignore dari tabel objek navigasi area. Cache memori seperti `_mesh_gzip_bytes` di `nav_api.py`.
- [ ] **Step 4: Tes `/navgraph` dan `/occluder.bin`** di `tests/test_navgraph.py`: `test_navgraph_announces_floor_and_occluder` (field ada, sha cocok dengan isi `/occluder.bin`), `test_occluder_bin_gzip_and_etag` (gzip bila diminta, `ETag`, 304), `test_navgraph_without_mesh_has_null_occluder` (`occluder` null, `/occluder.bin` 404), `test_navgraph_old_fields_unchanged` (field lama sama persis). Pakai fixture yang sudah ada untuk area dengan mesh (`tests/test_nav_api.py` sebagai contoh).
- [ ] **Step 5:** `uv run pytest -q`, `uv run ruff check .`, `uv run ruff format --check .`. Expected: semua lulus.
- [ ] **Step 5b:** Salin `tests/fixtures/navgraph_response.json` yang baru byte demi byte ke `Assets/Eutopos/Tests/EditMode/navgraph_response.json` di worktree HP (Claude, setelah tiket server diverifikasi), lalu jalankan tes EditMode di sana.
- [ ] **Step 6:** Ukur pada `D:/Dev/Projects/pa-academic/notes/penghalang-diag-v3/` (`mesh.glb` dan `bake_meta.json.floor_z`, tanpa ignore): jumlah segitiga, `cell_m`, ukuran gzip. Expected: dalam batas. Catat di laporan.

### Task 3: Pengurai penghalang dan data navgraph (HP, Core)

**Files:**
- Create: `Assets/Eutopos/Scripts/Core/OccluderData.cs`
- Modify: `Assets/Eutopos/Scripts/Core/VpsResponses.cs` (`NavGraphResult.FloorZ`, `NavGraphResult.Occluder`)
- Test: `Assets/Eutopos/Tests/EditMode/OccluderDataTests.cs`, tambahan di `VpsResponsesTests.cs`

**Interfaces:**
- Consumes: format `EOCC` (Global Constraints), field `/navgraph` dari Task 2.
- Produces (namespace `Eutopos.Core`):
  - `public sealed class OccluderInfo { public string Sha256; public int Triangles; public long Bytes; }`
  - `NavGraphResult.FloorZ` (`float?`), `NavGraphResult.Occluder` (`OccluderInfo`, null bila tidak ada).
  - `public sealed class OccluderData { public float[] PositionsB; public int[] Indices; public float FloorZ; public static OccluderData Parse(byte[] data); }` (posisi sudah di B dengan `GToB`, urutan tiap segitiga dibalik; `FormatException` untuk data rusak).
  - `public static class ArrowHeight { public static float FloorY(float? floorZ) => (floorZ ?? 0f) + 0.03f; }`

- [ ] **Step 1: Tes gagal:** `ParsesValidFile` (posisi G (1,2,3) menjadi B (1,3,2); segitiga (0,1,2) menjadi (0,2,1); floorZ terbaca), `RejectsBadMagic`, `RejectsTruncated`, `RejectsIndexOutOfRange`, `RejectsWrongVersion`, `ArrowFloorYUsesFloorZ` (`-0.2435f` menjadi `-0.2135f`, null menjadi `0.03f`), `NavGraphReadsFloorAndOccluder`, `NavGraphWithoutNewFieldsStillParses` (respons lama tanpa field baru: `FloorZ` null, `Occluder` null).
- [ ] **Step 2:** Tes EditMode. Expected: kompilasi gagal karena tipe belum ada.
- [ ] **Step 3:** Implementasi.
- [ ] **Step 4:** Tes EditMode penuh. Expected: lulus.

### Task 4: Memuat dan menggambar penghalang, panah di lantai (HP, App)

**Files:**
- Create: `Assets/Eutopos/Scripts/App/OccluderView.cs`, `Assets/Eutopos/Resources/EutoposOccluderDepth.shader`, `Assets/Eutopos/Resources/EutoposRouteArrow.shader`
- Create: `Assets/Eutopos/Scripts/Core/OccluderCache.cs`, test `Assets/Eutopos/Tests/EditMode/OccluderCacheTests.cs`
- Modify: `AppController.Navigation.cs` (unduh setelah navgraph sukses), `AppController.cs` (status), `RouteView.cs` (tinggi dari `ArrowHeight.FloorY`, shader `Eutopos/RouteArrow`), `DebugPanel.cs` (tombol `Lihat penghalang`), `VpsClient.cs` (unduh `/occluder.bin` dengan `If-None-Match`)

**Interfaces:**
- Consumes: Task 3 (`OccluderData`, `OccluderInfo`, `ArrowHeight`), `/occluder.bin` dari Task 2.
- Produces:
  - `public static class OccluderCache { public static string PathFor(string dir, string sha256); public static bool IsUsable(string path, string expectedSha256); }` (Core, sha256 berkas dibandingkan dengan `expectedSha256`).
  - `public sealed class OccluderView : MonoBehaviour { public string StatusText { get; } public void Load(OccluderData data); public void Clear(); public bool ShowDebug { get; set; } }` (anak `BuildingRoot`; `StatusText` salah satu `memuat`, `siap`, `tidak ada`, `gagal`).
  - `RouteView.SetFloorY(float y)`.

- [ ] **Step 1: Tes gagal** `OccluderCacheTests`: `CachePathDependsOnSha`, `StaleCacheIsNotUsed` (berkas dengan sha berbeda: `IsUsable` false), `MissingFileIsNotUsable`.
- [ ] **Step 2:** Tes EditMode. Expected: gagal karena tipe belum ada. Lalu implementasi `OccluderCache`, tes lulus.
- [ ] **Step 3:** Shader `Eutopos/OccluderDepth` dan `Eutopos/RouteArrow` sesuai Global Constraints. Bias kedalaman `RouteArrow`: hitung posisi clip normal untuk xy dan w; hitung posisi view yang digeser `_DepthBiasM` ke arah kamera, proyeksikan, lalu `clip.z = (biased.z / biased.w) * clip.w`.
- [ ] **Step 4:** `OccluderView`, unduhan dan cache, `RouteView` memakai `RouteArrow` dan `SetFloorY(ArrowHeight.FloorY(result.FloorZ))`, status HUD, tombol `Lihat penghalang` (material oranye transparan menggantikan depth-only selama aktif). Unduhan gagal atau data rusak: status `gagal`, rute tetap jalan.
- [ ] **Step 5:** Tes EditMode penuh dan Play mode Editor 10 detik tanpa server. Expected: lulus; tanpa exception; status `penghalang tidak ada` atau `gagal`.

### Task 5: Uji render oklusi (HP, EditMode)

**Files:**
- Create: `Assets/Eutopos/Tests/EditMode/OcclusionRenderTests.cs` (di assembly `Eutopos.Core.Tests` yang sudah ada: tes hanya memakai API mesin Unity dan `Shader.Find`, tanpa referensi `Eutopos.App`)

**Interfaces:**
- Consumes: shader Task 4 dan x-ray pin (`Eutopos/XRayTint`), lewat `Shader.Find`.

Scene dibangun di kode: kamera perspektif 60 derajat di (0, 1.4, 0) menghadap +Z, latar hitam, `RenderTexture` 256x256 dengan depth 24. Penghalang kotak 0,6x2,5x0,6 m di z = 3 dengan `OccluderDepth`. Panah: quad datar biru di lantai y = 0.03 dengan `RouteArrow`. Hitung piksel biru di wilayah layar panah.

- [ ] **Step 1: Tulis tes:**

```text
ArrowBehindOccluderIsHidden: panah di z = 4.5 tepat di balik kotak -> piksel biru di wilayah itu < 2%
ArrowInFrontOfOccluderIsVisible: panah di z = 2 -> > 60%
NoisyFloorDoesNotHideArrows: bidang lantai penulis kedalaman (ColorMask 0) dengan tinggi acak berbiji tetap +-0.05 m di sekitar y = 0, panah y = 0.03 di z = 2..6 -> > 60% piksel panah terlihat
PersonBoxHidesArrow: kotak penulis kedalaman 0,5x1,7x0,3 m di z = 2 di antara kamera dan panah z = 3 -> < 2%
PinBehindOccluderShowsXRay: penanda pin (warna oranye 0.878,0.478,0.18) dengan salinan XRayTint di balik kotak -> piksel di wilayah pin berwarna campuran x-ray, tidak ada piksel warna asli penuh
```

- [ ] **Step 2:** Jalankan tes EditMode (batchmode dengan grafis, tanpa `-nographics`). Expected: tes lulus terhadap shader Task 4; bila sebuah tes lulus sebelum shader dipakai (misalnya panah memakai `Sprites/Default`), catat di laporan, karena berarti tes itu tidak menguji bias.
- [ ] **Step 3:** Tes EditMode penuh. Expected: semua lulus.

### Task 6: Build dan protokol lapangan

- [ ] **Step 1 (pelaksana):** Build APK; kebersihan `ProjectSettings/`, `Assets/XR/`, `Packages/`; laporan.
- [ ] **Step 2 (Claude):** Verifikasi mandiri diff, tes server dan HP, build. Deploy server hanya atas izin Bagus (main lewat PR).
- [ ] **Step 3 (Bagus):** Lantai 10, tiga titik: pilar dekat Lift, Lift Dosen, lantai terbuka panjang. Per titik: screenshot penghalang nyala, screenshot `Lihat penghalang`, lulus/gagal: panah di balik pilar tertutup dengan tepi rapi, panah lantai tidak hilang, pin x-ray terlihat. FPS: rute yang sama dengan oklusi kedalaman nyala dan mati, lalu ekspor log.
- [ ] **Step 4 (Claude):** Tulis hasil ke spec bagian 7, keterbatasan teramati ke bagian 6.
