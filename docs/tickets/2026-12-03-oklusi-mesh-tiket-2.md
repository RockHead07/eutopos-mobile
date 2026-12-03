# Brief serah terima: oklusi mesh peta, tiket 2 (Tugas 3 sampai 5)

Ditulis 2026-12-03 untuk agen pelaksana. Kerangka CO-STAR.

---

## C. Context (konteks)

eutopos-mobile (Unity 6000.3.14f1, Built-in RP, OpenGL ES 3, AR Foundation dan ARCore 6.3.4) sudah punya oklusi
kedalaman ARCore (tiket 1). Di HP terbukti bekerja, tetapi kedalaman SPARK 30 Pro hanya 160x90, sehingga tepi pilar
kasar. Bagus memilih menambah **mesh penghalang dari peta**: server membuat mesh tanpa lantai (format `EOCC`) dan
menyajikannya di `/occluder.bin`; `/navgraph` mengumumkan `floor_z` dan `occluder`. Bagian server dikerjakan tiket
terpisah secara paralel; di tiket ini kontraknya diuji dengan data buatan, tanpa server.

Bagus juga meminta: panah duduk di lantai nyata dan tidak hilang karena lantai, dan oklusi harus bisa diuji otomatis.

Worktree: `D:/wt/mobile-oklusi`, cabang `feat/oklusi-kedalaman`. Lapisan kedalaman (Tugas 1) sudah dirapikan Claude;
Bagus memutuskan commit-nya sebelum tiket ini dijalankan. Mulai dari kondisi kerja itu.

Dokumen yang mengikat (di worktree):
- **Rencana:** `docs/plans/2026-12-03-oklusi-mesh-peta.md`, Global Constraints, Review Focus, **Tugas 3, 4, 5**.
- **Spesifikasi:** `docs/specs/2026-12-03-oklusi-mesh-peta-design.md` (bagian 3, 5.3, 5.4, 5.5, 5.6).
- Rujukan hanya baca: `Assets/Eutopos/Scripts/Core/FrameConvert.cs` (`GToB`), `VpsResponses.cs` (`NavGraphResult`),
  `Assets/Eutopos/Scripts/App/RouteView.cs`, `PoiPin.cs`, `OcclusionController.cs`, `AppController*.cs`, `VpsClient.cs`,
  `DebugPanel.cs`, `Assets/Eutopos/Resources/EutoposXRay.shader`, tes EditMode yang ada (gaya `PoiLabelTests`).

Spesifikasi menang atas rencana; rencana menang atas brief ini.

## O. Objective (tujuan)

Kerjakan Tugas 3, 4, dan 5 di rencana. Hasil akhir:
- Core: `OccluderData`, `OccluderInfo`, `ArrowHeight`, `OccluderCache`, field `FloorZ` dan `Occluder` di `NavGraphResult`,
  dengan tes EditMode.
- App: unduh dan cache `/occluder.bin` setelah `/navgraph`, `OccluderView` depth-only di `BuildingRoot`, panah di
  `ArrowHeight.FloorY(floor_z)` dengan shader `Eutopos/RouteArrow` (bias kedalaman 0,20 m), status HUD
  ` | penghalang <status>`, tombol debug `Lihat penghalang`.
- Uji render oklusi `OcclusionRenderTests` (lima kasus di Tugas 5) yang lulus.
- APK terbentuk; `ProjectSettings/`, `Assets/XR/`, `Packages/` bersih.

## S. Style (gaya kerja)

- TDD: tes ditulis dan dilihat gagal sebelum implementasi, untuk Core dan untuk uji render.
- Garis dasar sebelum mulai: tes EditMode penuh (harus 245 lulus) dan SHA-256 berkas yang akan diubah.
- Berkas teks CRLF (cek dengan Python), komentar bahasa Indonesia, identifier Inggris, tanpa paket baru, tanpa em dash.
- Shader baru di `Assets/Eutopos/Resources/` supaya ikut build. Tes render memakai `Shader.Find`; bila shader tidak
  ditemukan di batchmode, tes harus gagal dengan pesan jelas, bukan dilewati.
- Perintah tes dan build ada di Global Constraints rencana `2026-12-03-oklusi-kedalaman.md`. Tes render butuh grafis:
  jangan tambahkan `-nographics`. Jangan membuka Unity Editor saat batchmode berjalan.

## T. Tone (nada)

Lugas dan jujur. Pisahkan "diuji otomatis", "dibuktikan lewat Play mode atau build", dan "belum dibuktikan (perlu HP
atau server)". Laporan bahasa Indonesia, istilah teknis Inggris.

## A. Audience (pembaca)

Claude memverifikasi ulang semua klaim (diff, tes, build), lalu Bagus menguji di lantai 10 (Tugas 6) dan memutuskan
commit.

## R. Response (format keluaran)

Tulis `D:/wt/mobile-oklusi/LAPORAN-OKLUSI-MESH.md` (jangan di-commit) berisi:
1. Garis dasar tes dan SHA-256 sebelum.
2. Per tugas: berkas dibuat atau diubah, tes gagal lalu lulus (kutip baris hasil), penyimpangan dan alasannya.
3. Uji render: per kasus, persentase piksel yang diukur dan ambangnya; bukti tiap tes pernah gagal sebelum shader atau
   logika yang benar dipakai.
4. Hasil Play mode Editor tanpa server: status yang muncul, ada atau tidak exception.
5. Tes EditMode penuh di akhir; bukti build (baris akhir log, ukuran APK); bukti shader `Eutopos/OccluderDepth` dan
   `Eutopos/RouteArrow` ikut build; `git diff --ignore-cr-at-eol ProjectSettings/ Assets/XR/ Packages/` kosong.
6. Pemeriksaan CRLF dan em dash per berkas; SHA-256 sesudah; `git status --short`.
7. Draf pesan commit (`feat(app): ...`, **tanpa atribusi AI apa pun**) dan daftar yang belum dibuktikan.

## Batas

- **Jangan commit, push, PR, atau merge.** Tetap di `D:/wt/mobile-oklusi`. Jangan menyentuh checkout atau worktree lain.
- **Jangan memasang APK ke HP**, jangan menjalankan `adb`, jangan memanggil server sungguhan.
- Jangan membaca, menyalin, atau mencetak `Assets/Eutopos/Resources/vps-token.local.json` atau rahasia lain.
- Berkas yang boleh dibuat atau diubah (beserta `.meta` dari Unity):
  - Core: `OccluderData.cs`, `OccluderCache.cs`, `VpsResponses.cs`; tes `OccluderDataTests.cs`, `OccluderCacheTests.cs`,
    `OcclusionRenderTests.cs`, tambahan di `VpsResponsesTests.cs`;
  - App: `OccluderView.cs`, `AppController.cs`, `AppController.Navigation.cs`, `RouteView.cs`, `DebugPanel.cs`,
    `VpsClient.cs`;
  - Shader: `Assets/Eutopos/Resources/EutoposOccluderDepth.shader`, `EutoposRouteArrow.shader`;
  - keluaran tidak di-commit: `Builds/`, `Logs/`, `TestResults-EditMode.xml`, `LAPORAN-OKLUSI-MESH.md`.
  Perlu berkas lain? Berhenti dan tulis alasannya.
- Jangan mengubah `Main.unity`, `ARCoreSettings.asset`, `ProjectSettings/*.asset`, `Packages/`, `PoiPin.cs`,
  `OcclusionController.cs`, atau tes lama. Perubahan `ProjectSettings/*.asset` yang hanya akhir baris dipulihkan dengan
  `git checkout`.
- Jangan mengubah berkas contoh bersama `Assets/Eutopos/Tests/EditMode/navgraph_response.json`: Claude menyalinnya dari
  server setelah tiket server selesai. Tes field baru memakai JSON sendiri di dalam tes.
- Jangan menghapus rencana, spesifikasi, laporan lama, atau brief ini.

## Kriteria selesai

- Tugas 3, 4, 5 selesai sesuai rencana; tes EditMode penuh lulus (245 + tes baru), termasuk lima uji render.
- APK terbentuk; pengaturan proyek bersih.
- Laporan lengkap sesuai bagian R.
