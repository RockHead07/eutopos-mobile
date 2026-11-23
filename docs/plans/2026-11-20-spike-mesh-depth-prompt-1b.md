# Prompt agen: Spike mesh dari ARCore Depth, Task 1b dan Task 2b

Kerjakan **hanya Task 1b dan Task 2b** dari rencana
`D:/Dev/Projects/eutopos-mobile/docs/plans/2026-11-20-spike-mesh-depth.md` (belum ter-commit; baca dari path absolut
itu, hanya baca). Bila prompt ini dan rencana bertentangan, rencana menang; catat di laporan.

## C. Context
Task 1 dan 2 sudah dikerjakan dan **belum di-commit** di dua worktree cabang `spike/mesh-depth`:
`D:/wt/spike-depth-mobile` (eutopos-mobile) dan `D:/wt/spike-depth-vps` (eutopos-vps). Di worktree mobile juga ada
perubahan Claude yang belum di-commit: ikon scanner khusus APK spike (`Assets/Eutopos/Spike/Icon/scanner-icon.png` dan
`SetSpikeIcon` di `Assets/Eutopos/Spike/Editor/BuildSpike.cs`, yang mengganti ikon default dan ikon Android selama
build lalu mengembalikannya). Semua perubahan itu harus dipertahankan.

Uji meja 20 Nov membuktikan depth ARCore berjalan di TECNO SPARK 30 Pro (`Supported`, 31 dari 31 foto, `dt_ms` 0,
resolusi 160x90, sekitar 60% piksel bernilai, confidence median 0) dan konvensi orientasi serta pose di
`spike/depth_fusion.py` benar (konsistensi antar-frame 79% dalam 5 cm, varian lain 37 sampai 60%). Fusi dari 31 frame
foto kunci menghasilkan serpihan karena frame depth terlalu sedikit dan jarang. Task 1b menambah stream depth sekitar
6 sampai 7 sampel per detik dan sakelar smoothing; Task 2b membuat fusi bisa memakai stream itu, dengan batas jarak dan
ambang confidence sebagai parameter.

## O. Objective
- Task 1b (mobile): `DepthStream.cs`, sakelar Smoothing, `depth_stream.jsonl` dan berkas `depth_stream/` persis format
  rencana, tes EditMode, build APK spike.
- Task 2b (vps): `read_stream`, parameter `min_conf` dan `max_depth_m` di `fuse`, `consistency`, dan self-test persis
  rencana.

## S. Style
Throwaway tapi jujur: sederhana, tanpa abstraksi. TDD per task. Pakai ulang `DepthCapture`, `DepthFields.PackPlane`,
`Eutopos.Core.Intrinsics`, dan fungsi di `depth_fusion.py`; jangan menulis ulang konvensi koordinat. Ikuti `CLAUDE.md`
kedua repo.

## T. Tone
Lugas. Pisahkan "diuji unit" dari "dibuktikan di ponsel". Bahasa Indonesia, istilah teknis Inggris, tanpa em dash.

## A. Audience
Bagus yang mengulang uji meja dengan APK baru, dan Claude yang memverifikasi lalu membandingkan hasil fusinya.

## R. Response
Tambahkan bagian **"Task 1b dan 2b"** di akhir `LAPORAN-SPIKE-DEPTH.md` di tiap worktree (jangan hapus isi lama):
berkas yang diubah, tes gagal lalu lulus, hasil build APK (path, ukuran, package ID, jumlah scene, dan konfirmasi ikon
scanner ada di APK), output self-test, SHA-256 berkas yang berubah, draf pesan commit, dan daftar yang tidak terbukti.

## Batas
- Kerja **di worktree yang sama** (`D:/wt/spike-depth-mobile` dan `D:/wt/spike-depth-vps`). Jangan membuat worktree
  baru, jangan `git stash`, `git checkout --`, `git reset`, atau `git clean`; perubahan yang belum di-commit di sana
  harus tetap ada.
- Jangan commit, push, PR, atau merge.
- Berkas yang boleh diubah: Task 1b hanya di `Assets/Eutopos/Spike/` (tidak mengubah logika ikon di `BuildSpike.cs`);
  Task 2b hanya `spike/depth_fusion.py`. Perlu berkas lain? Berhenti dan tulis alasannya.
- Jangan mengubah `FrameCapture.cs`, scene `Main`, alur navigasi, `VpsClient`, konfigurasi build navigasi, atau
  `ProjectSettings/` (bila Unity menulis ulang `ProjectSettings/ProjectSettings.asset` hanya akhir barisnya, kembalikan
  berkas itu dengan `git checkout -- ProjectSettings/ProjectSettings.asset` setelah memastikan
  `git diff --ignore-cr-at-eol` kosong, dan catat di laporan).
- Tanpa paket Unity baru, tanpa dependensi Python baru.
- Jangan menyentuh PC lab, production, Cloudflare, atau rahasia. Jangan memasang APK ke ponsel.
- Bila Unity Editor atau build Android tidak bisa dijalankan, tulis "TIDAK dibuild" dan jangan mengklaim APK ada.
