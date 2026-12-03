# Brief serah terima: oklusi kedalaman, tiket 1 (Tugas 1 sampai 4)

Ditulis 2026-12-03 untuk agen pelaksana. Kerangka CO-STAR.

---

## C. Context (konteks)

eutopos-mobile adalah aplikasi navigasi indoor AR (Unity 6000.3.14f1, Built-in Render Pipeline, AR Foundation dan
ARCore 6.3.4). Uji 3 Des di lantai 10: rute benar memutari pilar, tetapi panah chevron dan pin POI "Lift" di balik pilar
tetap digambar di atas pilar karena aplikasi belum punya oklusi sama sekali. Bagus memilih oklusi kedalaman lingkungan
(`AROcclusionManager`) dengan keterbatasan tertulis: HP tanpa Depth API tidak mendapat oklusi dan berperilaku seperti
sekarang.

Worktree: `D:/wt/mobile-oklusi`, cabang `feat/oklusi-kedalaman` dari `main` `b6b5442`. Worktree ini baru, jadi impor
pertama Unity (folder `Library`) akan lama; itu wajar.

Dokumen yang mengikat (di worktree):
- **Rencana:** `docs/plans/2026-12-03-oklusi-kedalaman.md`, Global Constraints, Review Focus, **Tugas 1 sampai 4**.
- **Spesifikasi:** `docs/specs/2026-12-03-oklusi-kedalaman-design.md`.
- Rujukan hanya baca: `Assets/Eutopos/Scripts/App/AppController.cs`, `PoiPin.cs`, `RouteView.cs`, `DebugPanel.cs`,
  `Assets/Eutopos/Tests/EditMode/PoiLabelTests.cs` (gaya tes). Contoh pemakaian `AROcclusionManager` dan
  `descriptor.environmentDepthImageSupported` ada di cabang `spike/mesh-depth`, berkas
  `Assets/Eutopos/Spike/DepthCapture.cs` (baca lewat `git show spike/mesh-depth:Assets/Eutopos/Spike/DepthCapture.cs`).

Spesifikasi menang atas rencana; rencana menang atas brief ini bila ada beda rincian.

## O. Objective (tujuan)

Kerjakan Tugas 1 sampai 4 di rencana. Hasil akhir:
- `OcclusionPolicy` dan `FrameRate` di Core dengan tes EditMode yang lulus.
- `AROcclusionManager` di `Main Camera` pada `Main.unity`, `OcclusionController`, status HUD ` | oklusi <status>`,
  tombol debug `Oklusi nyala/mati`, event log `occlusion`, dan `fps` di event `pose`.
- Pin: label selalu terbaca dan salinan penanda x-ray (shader `Eutopos/XRayTint`).
- `Builds/eutopos-mobile.apk` terbentuk; `ProjectSettings/`, `Assets/XR/`, dan `Packages/` tidak berubah.

## S. Style (gaya kerja)

- TDD untuk logika Core: tulis tes, lihat gagal, implementasi, lihat lulus. Kode tampilan dan AR diverifikasi lewat
  kompilasi, Play mode Editor, dan build.
- Garis dasar sebelum mulai: jalankan tes EditMode penuh dan catat jumlah lulus. Catat SHA-256 berkas yang akan diubah
  (sebelum dan sesudah).
- Berkas teks CRLF (cek dengan Python: jumlah `\r\n` sama dengan jumlah `\n`). Komentar bahasa Indonesia, identifier
  Inggris. Tanpa paket baru. Tanpa em dash di semua yang kamu tulis.
- Perintah tes dan build ada di Global Constraints rencana. Jangan membuka proyek di Unity Editor saat batchmode jalan.

## T. Tone (nada)

Lugas dan jujur. Pisahkan "diuji otomatis", "dibuktikan lewat Play mode atau build", dan "belum dibuktikan (perlu HP)".
Laporan bahasa Indonesia, istilah teknis Inggris.

## A. Audience (pembaca)

Claude memverifikasi ulang setiap klaim secara mandiri (diff, tes, build), lalu Bagus menguji di HP (Tugas 5) dan
memutuskan commit.

## R. Response (format keluaran)

Tulis `D:/wt/mobile-oklusi/LAPORAN-OKLUSI.md` (jangan di-commit) berisi:
1. Garis dasar tes dan SHA-256 sebelum.
2. Per tugas: berkas dibuat atau diubah, tes gagal lalu lulus (kutip baris hasil), penyimpangan dari rencana dan alasannya.
   Sebutkan nilai int enum `Supported` yang kamu temukan di paket (Tugas 1 Step 1).
3. Bukti diff `Main.unity` hanya berisi komponen baru (`git diff --stat` dan ringkasan blok yang ditambah).
4. Hasil Play mode Editor: status yang muncul, ada atau tidak exception.
5. Hasil tes EditMode penuh di akhir; bukti build (baris akhir log, ukuran APK); bukti shader `Eutopos/XRayTint` ikut
   build; `git diff --ignore-cr-at-eol ProjectSettings/ Assets/XR/ Packages/` kosong.
6. Pemeriksaan CRLF dan em dash per berkas yang kamu tulis; SHA-256 sesudah; `git status --short`.
7. Draf pesan commit (bahasa Indonesia, gaya `feat(app): ...`, **tanpa atribusi AI apa pun**) dan daftar yang belum
   dibuktikan.

## Batas

- **Jangan commit, push, PR, atau merge.** Tetap di `D:/wt/mobile-oklusi`. Jangan berpindah cabang atau menyentuh
  checkout lain (termasuk `D:/Dev/Projects/eutopos-mobile` dan worktree lain); membaca cabang lain lewat `git show` boleh.
- **Jangan memasang APK ke HP** dan jangan menjalankan `adb`. Uji HP adalah Tugas 5 bersama Bagus.
- Jangan membaca, menyalin, atau mencetak `Assets/Eutopos/Resources/vps-token.local.json` atau rahasia lain. Build boleh
  memuat berkas itu sebagaimana build yang ada.
- Berkas yang boleh dibuat atau diubah (beserta `.meta` yang dibuat Unity):
  - `Assets/Eutopos/Scripts/Core/OcclusionPolicy.cs`, `Assets/Eutopos/Tests/EditMode/OcclusionPolicyTests.cs`;
  - `Assets/Eutopos/Scripts/App/OcclusionController.cs`, `AppController.cs`, `DebugPanel.cs`, `PoiPin.cs`;
  - `Assets/Eutopos/Resources/EutoposXRay.shader`;
  - `Assets/Eutopos/Scenes/Main.unity` (hanya komponen `AROcclusionManager` di `Main Camera`);
  - `Builds/`, `Logs/`, `TestResults-EditMode.xml`, `LAPORAN-OKLUSI.md` (keluaran, tidak di-commit).
  Perlu berkas lain? Berhenti dan tulis alasannya di laporan.
- Jangan mengubah `ARCoreSettings.asset` (Depth harus tetap Optional), `ProjectSettings/*.asset`, `Packages/`, atau
  `RouteView.cs`. Perubahan `ProjectSettings/*.asset` yang hanya akhir baris dipulihkan dengan `git checkout`.
- Jangan melonggarkan, menghapus, atau mengubah tes lama.
- Metode Editor sekali pakai untuk menambah komponen ke scene (bila dipakai) dihapus lagi sebelum laporan.
- Jangan menghapus rencana, spesifikasi, atau brief ini.

## Kriteria selesai

- Tugas 1 sampai 4 selesai sesuai rencana; tes EditMode penuh lulus dan jumlahnya = garis dasar + tes baru.
- APK terbentuk; diff `Main.unity` hanya komponen baru; `ProjectSettings/`, `Assets/XR/`, `Packages/` bersih.
- Laporan lengkap sesuai bagian R.
