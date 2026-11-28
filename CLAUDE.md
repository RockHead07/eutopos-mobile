# Panduan handoff eutopos-mobile

Untuk pekerjaan Eutopos Capture, buka bagian [Gap aktif di audit Capture](docs/2026-11-27-audit-capture-mobile.md#gap-aktif) sebelum melanjutkan pekerjaan. Setelah sebuah gap memenuhi bukti penutupan, catat hasil verifikasinya dan hapus entri yang selesai dari daftar tersebut.

## Ikon launcher Eutopos Capture

Gunakan [gambar lensa dari Bagus](Assets/Eutopos/Capture/LauncherIcon.png) sebagai ikon launcher Android khusus Eutopos Capture. Build Capture memasang ikon ini sementara dan memulihkan pengaturan ikon proyek sesudah build.

## Ikon UI

Saat menambah ikon UI di `eutopos-mobile`, pertimbangkan Rive terlebih dahulu, terutama untuk ikon animasi yang mengikuti status aplikasi. Calon uji pertama adalah ikon tracking pada HUD Capture dengan keadaan mencari, stabil, dan terputus. Biarkan kode Capture menentukan status dan kapan rana boleh dipakai, lalu gunakan Rive untuk menampilkannya.

Rive CLI sudah terpasang di Windows dan lolos uji contoh. Integrasi aset `.riv` dan runtime Rive untuk Unity menunggu pekerjaan ikon yang membutuhkannya. [Panduan Rive CLI](https://rive.app/docs/cli/getting-started) · [Rive untuk Unity](https://rive.app/game-ui)
