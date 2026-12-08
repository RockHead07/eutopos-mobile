# Audit Eutopos Capture setelah pergeseran pose

Kasus lapangan memperlihatkan bingkai foto keluar dari area yang dipindai saat sesi manual sudah berisi sekitar 320 foto. Bingkai oranye menandai foto yang tersimpan pada segmen nonawal. Warna itu juga muncul setelah draf dibuka ulang. Screenshot tidak cukup untuk mengukur besarnya pergeseran atau menentukan apakah pose yang tersimpan ikut salah. Paket sesi tersebut belum tersedia untuk diperiksa.

## Temuan dan tindakan

| Bagian | Temuan | Hasil |
| --- | --- | --- |
| Rana manual, otomatis, dan foto uji | Gate stabilitas hanya mengendalikan pemicu otomatis. Replay lonjakan 2,5 m menunjukkan rana manual menerima foto 50 ms kemudian sementara gate masih menahan pemicu otomatis. | Kedua mode dan callback memakai gate yang sama. Kamera membatalkan foto yang menunggu saat pelacakan terputus. Callback juga memeriksa lonjakan terhadap pose terakhir jika foto tiba lebih dulu daripada `Update`. |
| Pemulihan pose | Stabil satu detik hanya berarti rangkaian pose terbaru stabil. Sambungan terhadap area sebelum lonjakan belum terukur. | Setelah gangguan aplikasi meminta konfirmasi `Lanjut segmen` setelah posisi stabil. Jeda sistem mempertahankan segmen saat tracking cepat kembali dekat pose sebelumnya. Lompatan atau tracking putus lebih lama menutup segmen. Membuka ulang draf pada sesi AR baru tetap membuat segmen terpisah. |
| HUD dan overlay | Overlay sebelumnya menggambar foto semua segmen bersama-sama. Angka meter menjumlahkan selisih posisi termasuk lompatan antarsegmen. | Overlay hanya menggambar segmen aktif. HUD menjumlahkan jarak antar foto dalam segmen yang sama. Foto dan pose segmen lama tetap disimpan di draf. |
| Draf dan pemulihan file | JPEG ditulis ke disk dan baris `frames.jsonl` di-flush segera. Beranda menampilkan `Sesi belum selesai`. Saat dibuka, draf membuang catatan dan JPEG yang tidak berpasangan atau tidak lengkap. | Keluar dari aplikasi bisa tetap menyisakan draf. Isi draf HP belum diperiksa. |

Pembaruan pose dunia ARCore terdokumentasi. Overlay berbasis frustum memberi umpan balik visual dan belum mengukur batas area fisik. [Dokumentasi pose ARCore](https://developers.google.com/ar/reference/java/com/google/ar/core/Pose)

## Gap aktif

**Instruksi handoff.** Setelah perbaikan memenuhi bukti penutupan, catat hasilnya di **Pengujian** atau di tiket terkait, lalu **hapus seluruh entri yang selesai dari daftar ini sebelum lanjut**. Pertahankan entri yang buktinya masih kurang. Kalau semua entri sudah terhapus, tulis `Tidak ada gap aktif` di bawah instruksi ini.

- **FPS turun dan tracking putus setelah sekitar 400 foto.** Pada uji lapangan lantai 9 tanggal 8 Desember di HP TECNO KL7 mode Auto (14 menit, 706 foto, 7 segmen, 10 kali tracking putus), aplikasi mulai patah-patah setelah sekitar 400 foto lalu tracking sering putus. Catatan kinerja per sesi (`capture-diagnostics`), pemakaian ulang buffer dengan rotasi tanpa alokasi, serta rotasi dan encode `EncodeArrayToJPG` di thread latar sudah masuk. Hapus setelah uji lapangan 700 foto atau lebih menunjukkan catatan kinerja dengan `main_ms` per foto dan `mono_heap_mb` stabil, serta tracking putus berkurang.
- **Pemulihan setelah notifikasi, tracking putus, dan draf di HP.** Pada uji lapangan, pengguna melaporkan piramida hilang saat notifikasi baterai rendah muncul, sementara hitungan foto tetap ada. Jalur jeda sebelumnya langsung membuka segmen kosong. Hapus setelah APK diuji di HP dan terbukti notifikasi singkat mempertahankan piramida saat pose pulih, kedua mode rana berhenti saat gangguan, tracking yang benar-benar putus menghasilkan segmen baru, dan draf tetap terbuka setelah keluar. Perbaikan overlay redup untuk segmen yang masih satu kerangka sudah masuk dan menunggu uji HP.
- **Drift perlahan dan arah kamera.** Replay pergeseran 2,5 m selama lima detik tidak membuka segmen baru. Hapus setelah pengujian kembali ke patokan fisik yang sama mengukur galat posisi dan arah, lalu hasilnya memenuhi batas yang ditetapkan untuk pilot.
- **Batas area dan cakupan.** Pilihan area menentukan tujuan unggah. Overlay belum mengetahui posisi absolut atau permukaan yang terlewat. Hapus setelah uji lapangan membuktikan cara pemeta mengenali batas dan memeriksa cakupan di ruas uji.
- **Waktu pose dan ketajaman JPEG.** Pose, gambar CPU, dan timestamp event diambil lewat jalur yang perlu diperiksa di perangkat. Hapus setelah uji saat diam, berjalan, dan berputar menunjukkan pose cocok dengan gambar serta JPEG yang dipakai cukup tajam untuk rekonstruksi.
- **Diagnostik lonjakan.** Paket menyimpan nomor segmen dan jumlah kehilangan tracking. Hapus setelah hasil ekspor memungkinkan lonjakan dibedakan dari pembukaan ulang draf dan pergeseran dapat ditelusuri ke waktu atau foto yang terkait.
- **Jarak foto uji lintas segmen.** Pemeriksaan jarak masih membandingkan koordinat antarkerangka yang mungkin berubah. Hapus setelah tes membuktikan penilaian jarak memakai koordinat yang sebanding dan tetap menolak foto uji yang terlalu berdekatan.
- **Alignment otomatis paket multi-segmen.** Penaksir pada checkout server Capture masih mencocokkan semua pose berdasar nama foto. Hapus setelah tes membuktikan paket campuran memakai segmen yang valid atau alignment ditahan secara aman.
- **Mesh hasil scan terarah.** Pilot belum membuktikan paket dengan pola tiga pass cocok untuk editor. Hapus setelah satu ruas menunjukkan lantai tersambung, bukaan pintu terbaca, dan klik POI dari dua sudut mengenai permukaan yang tepat dengan skala yang diperiksa terhadap ukuran fisik.

## Pengujian

- Unity 6000.3.14f1 Android, suite EditMode sebelum perubahan meluluskan 178 tes.
- Replay RED memperlihatkan gate lama membuka capture otomatis tanpa konfirmasi dan menghitung 11 m untuk dua potongan 1 m yang dipisahkan lonjakan 9 m.
- Suite EditMode setelah perubahan meluluskan 184 tes, tanpa kegagalan atau tes dilewati. Enam kasus tambahan mencakup kehilangan tracking, lonjakan sebelum callback kamera disimpan, konfirmasi operator, perpindahan layar, penutupan segmen, dan jarak HUD.
- Build Android selesai dengan exit 0. APK `Builds/eutopos-capture.apk` berukuran 32.549.177 byte, ID `com.rockhead07.eutopos.capture`, satu scene, dan CRC arsip lulus. SHA-256 `db818aded9acdb92193584d60dc2aa0bb931d36f49dc57ca5db569a7a168b792`.
- HP belum terhubung saat verifikasi. Build belum dipasang, pemulihan sesi lama dan UI belum dibuktikan pada perangkat, dan unggahan ke server belum diuji pada putaran ini.
- Pada 28 November, replay callback jeda lama membuka segmen baru meski pose sebelum dan sesudah identik. Setelah perbaikan, 188 tes EditMode lulus. Empat kasus tambahan memeriksa pose dekat, pose yang meloncat, dan batas toleransi tracking satu detik setelah kembali. Tampilan saat notifikasi baterai rendah masih menunggu uji HP.
- Build Android 28 November berhasil. APK `Builds/eutopos-capture.apk` berukuran 32.733.006 byte dan masih memakai ID `com.rockhead07.eutopos.capture` serta ikon lensa. SHA-256 `41015140689af3b86c3a19d1560994974129e8fe4155b29b55d1c1692a9150ba`. HP belum terhubung saat verifikasi build ini.

- Pada 8 Desember, 227 tes EditMode lulus sebelum perubahan overlay segmen. RED Task A mencatat 7 kegagalan karena `FrameEpoch` belum tersedia. RED Task B mencatat 5 kegagalan karena kebijakan overlay dan pesan belum tersedia. Suite akhir meluluskan 239 tes, 0 gagal, 0 dilewati. Pengujian otomatis mencakup pemulihan dekat dan jauh, lonjakan, jeda, pergantian epoch, serta teks pemberitahuan. Warna overlay dan perilaku HUD setelah tracking pulih masih menunggu uji HP.

- Build Android untuk overlay segmen selesai dengan exit 0. APK `Builds/eutopos-capture.apk` berukuran 35.494.904 byte. SHA-256 `87d041d20ed599dc54d54710d6c37a7b04f99962b2c9335f70de844dd9ef6939`. APK belum dipasang pada HP.

- Pada 8 Desember (kinerja foto Capture), garis dasar EditMode meluluskan 239 tes. Setelah Task A (catatan kinerja per sesi), Task B (buffer dipakai ulang dan rotasi tanpa alokasi), dan Task C (rotasi serta encode JPEG di thread latar tanpa `Texture2D`), seluruh suite EditMode meluluskan 246 tes, 0 gagal, 0 dilewati. Tujuh kasus tambahan mencakup statistik persentil dan format baris diagnostik (`CapturePerfTests`), rotasi ke buffer tanpa alokasi (`FrameConvertTests`), serta kesamaan orientasi hasil `EncodeArrayToJPG` di thread latar terhadap jalur `Texture2D` (`CaptureJpegTests`). Build Android selesai dengan exit 0. APK `Builds/eutopos-capture.apk` berukuran 35.470.678 byte, SHA-256 `0be404a0c9ad50e3e437d30b2a5dbc72fc19cb6a99ba1a48278037836dabde27`. APK belum dipasang pada HP; perilaku FPS, GC, panas, dan tracking putus masih menunggu uji lapangan.

## Pemeriksaan di perangkat

1. Cari draf di **Sesi belum selesai**. Untuk uji regresi, gunakan sesi baru di satu ruas pendek dengan patokan fisik yang jelas.
2. Ambil beberapa foto, jeda aplikasi tanpa memindahkan HP, lalu kembali. Saat tracking pulih, pastikan piramida lama kembali dan hitungan foto tetap sama sampai tombol **Lanjut segmen** ditekan. Ulangi dengan notifikasi baterai rendah bila muncul.
3. Uji juga gangguan tracking yang bertahan atau lompatan pose yang terdeteksi. Setelah lanjut, periksa `frames.jsonl` untuk memastikan foto sebelum gangguan masih ada dan foto baru memiliki nomor segmen berbeda.
4. Bandingkan posisi fisik dan pose saat kembali ke patokan. Ini menguji drift yang dapat lolos dari detektor lonjakan. Evaluasi mesh dan VPS dilakukan terpisah terhadap data hasil uji tersebut.
