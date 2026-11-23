# Prompt agen: Spike mesh dari ARCore Depth, Task 1 dan Task 2

Kerjakan **hanya Task 1 dan Task 2** dari rencana
`D:/Dev/Projects/eutopos-mobile/docs/plans/2026-11-20-spike-mesh-depth.md` (belum ter-commit; baca dari path absolut
itu, hanya baca). Task 3 dan bagian lapangan bukan tugasmu. Bila prompt ini dan rencana bertentangan, rencana menang;
catat di laporan.

## C. Context
`eutopos-mobile` (Unity 6000.3, AR Foundation dan ARCore 6.3.4) punya APK spike perekam foto kunci berpose di
`Assets/Eutopos/Spike/` (`SpikeRecorder.cs`, `Keyframes.cs`, `Editor/BuildSpike.cs`, tes di `Spike/Tests/`), sudah
di-merge ke `main` (PR eutopos-mobile#6). Ponsel uji: TECNO SPARK 30 Pro (kode KL7), tercantum "Supports Depth API" di
daftar resmi ARCore, belum dibuktikan di perangkat. Paket AR Foundation terpasang menyediakan
`AROcclusionManager.requestedEnvironmentDepthMode`, `environmentDepthTemporalSmoothingRequested`,
`TryAcquireEnvironmentDepthCpuImage`, `TryAcquireEnvironmentDepthConfidenceCpuImage`, dan format `XRCpuImage`
`DepthUint16`. `eutopos-vps/spike/compare_arcore_poses.py` dan `eutopos-vps/server/quick_align.py` (fungsi
`unity_to_building`) adalah rujukan konvensi koordinat. Spike mesh dari video 5-8 Nov gagal
(`eutopos-vps/docs/mesh-spike-2026-11.md`); spike ini menguji apakah depth ARCore memperbaikinya.

## O. Objective
- Task 1 (eutopos-mobile): perekam depth di APK spike persis format rencana (`depth/NNNNNN.u16`, `.c8`, field `depth`
  di `frames.jsonl`, status depth di `configs.json`, `screen_orientation` di `meta.json`), tes EditMode, dan build APK
  spike.
- Task 2 (eutopos-vps): `spike/depth_fusion.py` dengan fungsi dan tanda tangan persis rencana, `--self-test` sintetis
  yang juga membuktikan tes bisa gagal bila satu sumbu terbalik, Open3D hanya diimpor di dalam `fuse`.

## S. Style
Throwaway tapi jujur: sederhana, tanpa abstraksi. TDD per task. Baca dan ikuti `CLAUDE.md` kedua repo. Pakai ulang kode
spike yang ada; jangan menulis ulang `Keyframes` atau aturan foto kunci.

## T. Tone
Lugas. Pisahkan "diuji unit" dari "dibuktikan di ponsel". Bahasa Indonesia, istilah teknis Inggris, tanpa em dash.

## A. Audience
Bagus yang membawa APK ke lorong, dan Claude yang memverifikasi kode lalu menjalankan Task 3 di PC lab.

## R. Response
Tulis `LAPORAN-SPIKE-DEPTH.md` di root tiap worktree (jangan di-commit): berkas yang dibuat atau diubah, tes dan
output-nya (gagal lalu lulus), hasil build APK (path, ukuran, package ID, jumlah scene), output `--self-test`,
SHA-256 berkas yang berubah, draf pesan commit, dan daftar yang tidak terbukti (semua perilaku di ponsel termasuk di
sini).

## Batas
- Jangan commit, push, PR, atau merge. Worktree: `git fetch && git worktree add -b spike/mesh-depth <path> origin/main`
  dengan `<path>` = `D:/wt/spike-depth-mobile` (eutopos-mobile) dan `D:/wt/spike-depth-vps` (eutopos-vps). Jangan
  berpindah cabang atau mengubah berkas di checkout utama.
- Berkas yang boleh diubah: Task 1 hanya di `Assets/Eutopos/Spike/` (termasuk scene spike yang dibuat ulang lewat
  `CreateScene`); Task 2 hanya `spike/depth_fusion.py`. Perlu berkas lain? Berhenti dan tulis alasannya.
- Jangan mengubah `FrameCapture.cs`, scene `Main`, alur navigasi, `VpsClient`, atau konfigurasi build navigasi.
- Tanpa paket Unity baru, tanpa dependensi Python baru di `pyproject.toml` atau `uv.lock`.
- Jangan menyentuh PC lab, production, Cloudflare, atau rahasia. Jangan memasang APK ke ponsel.
- Bila Unity Editor atau build Android tidak bisa dijalankan, tulis "TIDAK dibuild" dan jangan mengklaim APK ada.
