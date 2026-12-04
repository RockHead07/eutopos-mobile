# Desain UI/UX Layar Rekam Peta & Foto Uji (Eutopos Capture)

**Status**: Disetujui & dikunci Bagus (2026-11-28) untuk Layar Rekam Peta & Foto Uji. Catatan konsep Home Screen di Lampiran A berstatus draf (belum dikunci).
**Konteks**: Melanjutkan [2026-11-23-aplikasi-capture-matang-design.md](2026-11-23-aplikasi-capture-matang-design.md) dan hasil audit [2026-11-27-audit-capture-mobile.md](2026-11-27-audit-capture-mobile.md).
**Target kode**: `Assets/Eutopos/Capture/CaptureUi.cs`, `Assets/Eutopos/Capture/CaptureController.cs`, dan logika murni di `Assets/Eutopos/Scripts/Core/Capture/CapturePolicy.cs` (Unity 6000.3.14f1 Android, AR Foundation + ARCore).

---

## 1. Tujuan, Bukan Tujuan, dan Anti-Tujuan

**Tujuan**
1. Memaksimalkan viewfinder kamera AR (~75% layar) dengan menghilangkan kotak blok solid atas/bawah dan menggantinya dengan gradient scrim tipis serta floating pills.
2. Meningkatkan affordance tombol capture (double-ring shutter, segmented toggle `Manual | Auto`, dan progress ring pemicu jarak/sudut) agar langsung dipahami di lapangan.
3. Mengurangi salah sentuh saat operator berjalan dengan memindahkan aksi keluar (`×`) dan selesai (`Selesai` / `Unggah`) ke zona atas dengan dialog konfirmasi.
4. Menjaga seluruh guardrail stabilitas AR dari audit 27–28 November (konfirmasi `Lanjut segmen`, penyimpanan draf otomatis ke disk, dan dukungan dua tahap `Rekam peta → Foto uji`).

**Bukan tujuan (tahap ini)**
- Pratinjau galeri foto di dalam layar kamera (sengaja ditiadakan agar operator tidak keluar dari feed ARCore).
- Deteksi buram berbasis isi gambar atau deteksi dinding polos (belum ada sensornya di ponsel; jangan tampilkan pesan palsu).
- Mode Landscape (layar perekaman dikunci Portrait agar konsisten dengan rotasi intrinsik `FrameCapture`).
- Shader backdrop blur real-time di atas feed kamera (mahal untuk GPU Android dan berisiko menurunkan stabilitas ARCore).
- Redesign Home Screen (dicatat terpisah pada Lampiran A, menunggu keputusan terpisah).

**Anti-tujuan**
- Menekan `×` membuang foto yang sudah direkam (foto wajib tetap tersimpan sebagai draf di disk).
- Tombol `Selesai` langsung mengunggah peta tanpa melewati tahap `Foto uji`.
- Shutter layar maupun tombol Volume memotret saat `trackingGate.NeedsResume == true` atau tracking belum stabil 1 detik.
- Reticle tengah `[+]` menumpuk dan mengganggu pembacaan `FrustumLayer` 3D.

---

## 2. Ringkasan Perubahan (Before vs After)

| Elemen | Desain Lama (`CaptureUi.cs`) | Desain Baru (Terkunci) | Alasan UX |
|---|---|---|---|
| Latar atas & bawah | Panel solid `Glass` menutupi sebagian besar kamera | Full-screen edge-to-edge camera + gradient scrim tipis & floating pills | Memaksimalkan visibilitas lingkungan & frustum 3D saat berjalan |
| Tombol Keluar | Tombol besar `Beranda` di kiri atas | Tombol ikon bulat `×` (`44 dp`) di kiri atas + dialog simpan draf & keluar | Mengurangi dominasi visual aksi keluar & mencegah keluar tak sengaja |
| Tombol Selesai / Unggah | Blok hijau besar di kanan bawah | Pill `Selesai` (`Rekam peta`) / `Unggah` (`Foto uji`) di kanan atas + dialog konfirmasi | Membutuhkan intentional reach agar tidak tersentuh jempol saat scanning |
| Tombol Capture | Lingkaran hijau dengan titik hitam kecil | Double-ring shutter adaptif (`76 dp`): Manual/Foto uji = jepret; Auto = Pause/Resume (`❚❚` / `▶`) + outer progress ring | Mengikuti mental model kamera standar & memudahkan jeda cepat saat Auto |
| Kontrol Mode | Tombol teks `Otomatis aktif / mati` di panel atas | Segmented pill `Manual \| Auto` tepat di atas shutter (disembunyikan di tahap `Foto uji`) | Menghilangkan ambiguitas state vs action |
| Pemulihan Tracking | Tombol `Lanjut segmen` di panel atas | Action banner **`Lanjut segmen`** di zona bawah (tepat di atas mode switcher) | Tetap dalam jangkauan jempol satu tangan saat operator berhenti di patokan |
| Batal Foto | Tombol teks `Batal foto` | Tombol bulat undo (`48 dp`, `↶`) dengan label `Hapus 1` di kiri bawah | Memperjelas bahwa tiap ketukan menghapus 1 foto terakhir (multi-undo berulang tetap didukung) |
| Visualisasi Titik | Tombol teks `Titik aktif / mati` di panel atas | Tombol bulat (`48 dp`, `⁙`) dengan label `Titik` di kanan bawah | Simetris dengan `Hapus 1`, mudah dijangkau, aman bila tersentuh |
| Info Storage | Selalu tampil (`65.02 GiB kosong`) | Progressive disclosure: hanya muncul saat `< 5 GiB` (kuning) atau `< 1 GiB` (merah) | Mengurangi beban visual saat memori masih lega |
| Reticle Tengah | Tidak ada | Tetap ditiadakan | Viewfinder bersih agar tidak bentrok visual dengan `FrustumLayer` 3D |

---

## 3. Struktur Layout (Wireframe Portrait)

### A. Tahap 1: Rekam Peta (`ScreenView.Record`)

```text
┌──────────────────────────────────────────┐
│ [×]   ● 142 foto · 38,4 m     [Selesai]  │  ← Zona Atas (Safe Area + gradient scrim atas)
│              00:06:12                    │     Pill telemetri (tabular-nums) + titik tracking
│   ( ! Penyimpanan tersisa 3,2 GiB )      │  ← Dinamis: HANYA tampil saat < 5 GiB / < 1 GiB
│                                          │
│                                          │
│             (Viewfinder Penuh)           │  ← ~75% layar: Kamera AR + FrustumLayer 3D
│         (tanpa reticle [+], bersih)      │     + PointLayer 3D (opsional via toggle Titik)
│                                          │
│                                          │
│       ( ! Terlalu cepat, pelankan )      │  ← Micro-toast kontekstual (info 2–3 dtk / warning persisten)
│ ┌──────────────────────────────────────┐ │
│ │ ! Pelacakan dijeda. Cek patokan.     │ │  ← Action Banner (HANYA saat trackingGate.NeedsResume)
│ │                    [ Lanjut segmen ] │ │     Jangkauan jempol, aktif setelah stabil 1 dtk
│ └──────────────────────────────────────┘ │
│            [ Manual ]   Auto             │  ← Segmented Pill Mode (16–20 dp di atas shutter)
│                                          │
│                   ╭───╮                  │  ← Zona Bawah (Thumb Zone, 3 kolom simetris)
│       ( ↶ )       │ ❚❚│       ( ⁙ )      │     Kiri  : Hapus 1 (48 dp)
│      Hapus 1      ╰───╯       Titik      │     Tengah: Shutter Double-Ring (76 dp + progress ring)
└──────────────────────────────────────────┘     Kanan : Toggle Point Cloud Titik (48 dp)
```

### B. Tahap 2: Foto Uji (`ScreenView.Test`)

Memakai struktur yang sama persis dengan 3 penyesuaian:
1. **Pill telemetri**: menampilkan titik tracking + `{N} / 5 foto uji` (baris 2: durasi `HH:MM:SS`).
2. **Tombol kanan atas**: label **`Unggah`** (disabled saat `count < 5`, aktif mulai `>= 5`).
3. **Zona bawah**: segmented pill `Manual | Auto` **disembunyikan** (foto uji wajib manual). Shutter selalu memakai tampilan Manual (jepret 1 foto). Jika operator memotret terlalu dekat dengan foto uji sebelumnya (`< 1 m`), tampilkan micro-toast `Terlalu dekat dengan foto uji lain (min 1 m)`.

---

## 4. Spesifikasi Komponen, State, dan Aturan Interaksi

### A. Zona Atas (Floating Header & Telemetry)
- **Scrim atas**: gradasi vertikal gelap transparan dari tepi atas (`rgba(0, 0, 0, 0.55)` ke `rgba(0, 0, 0, 0)`), menghormati `Screen.safeArea` atas.
- **Tombol Keluar (`×`), kiri atas**:
  - Lingkaran `44 × 44 dp`, latar `rgba(32, 34, 37, 0.78)`, border `1 dp` `rgba(255, 255, 255, 0.14)`.
  - Jika `count == 0` (pada sesi baru yang belum punya foto peta maupun uji): langsung kembali ke Beranda.
  - Jika sudah ada foto (`> 0`): wajib menampilkan dialog konfirmasi:
    - Judul/isi: `Keluar ke Beranda? {N} foto tersimpan sebagai draf dan bisa dilanjutkan nanti.`
    - Aksi: **`Lanjut Rekam`** (batal keluar) | **`Simpan Draf & Keluar`** (kembali ke Beranda tanpa menghapus berkas apa pun).
- **Pill Telemetri, tengah atas**:
  - Kapsul gelap semi-transparan `rgba(32, 34, 37, 0.78)`, border `1 dp` `rgba(255, 255, 255, 0.14)`.
  - Baris 1: indikator status tracking (`8 dp` dot atau slot ikon status) + angka utama (`{N} foto · {X.X} m` pada `Rekam peta`, atau `{N} / 5 foto uji` pada `Foto uji`).
  - Pemetaan warna indikator tracking dari state nyata (`CaptureController` + `CaptureTrackingGate` + `PoseContinuity`):
    - **Hijau (`#88D89E`)**: `tracking && trackingGate.CanCapture && speed <= 0.7 m/s`.
    - **Kuning (`#E9B958`)**: `tracking` tetapi belum stabil 1 detik (`!IsStable`), atau `speed > 0.7 m/s`, atau menunggu konfirmasi `Lanjut segmen` (`NeedsResume && IsStable`).
    - **Merah (`#F28B76`)**: `!tracking` atau gangguan/lonjakan saat belum kembali stabil.
  - Baris 2: durasi sesi (`HH:MM:SS`), warna teks sekunder `rgba(237, 242, 235, 0.72)`.
  - Wajib memakai **tabular numerals** (angka lebar tetap) agar kapsul tidak bergetar setiap detik.
- **Tombol `Selesai` / `Unggah`, kanan atas**:
  - Pill tinggi `40–44 dp`, latar aksen `#82AB8E` (atau `#88D89E` saat ditekan), teks gelap `#141916` semibold.
  - State disabled (opacity `40%`):
    - Tahap `Rekam peta`: disabled saat `mapCount < 1` atau `taking`.
    - Tahap `Foto uji`: disabled saat `testCount < 5` (`CapturePolicy.MinTestPhotos`) atau `taking`.
  - Dialog konfirmasi saat `Selesai` (`Rekam peta`) ditekan:
    - Standar (`mapCount >= 10`): `Lanjut ke pengambilan foto uji? Total {N} foto peta ({X.X} m).` (`Lanjut Rekam` | `Ambil Foto Uji`).
    - **Soft warning (`1 <= mapCount < 10`)**: `Jumlah foto peta baru {N} ({X.X} m). Peta dengan sedikit foto berisiko gagal direkonstruksi. Tetap lanjut ke foto uji?` (`Lanjut Rekam` | `Tetap Lanjut`).
  - Dialog konfirmasi saat `Unggah` (`Foto uji`) ditekan:
    - `Selesaikan sesi dan mulai unggah? {M} foto peta dan {T} foto uji siap dikemas.` (`Lanjut Foto Uji` | `Mulai Unggah`).
- **Badge Peringatan Penyimpanan (Dinamis)**:
  - Tersembunyi selama ruang kosong `>= 5 GiB`.
  - Muncul tepat di bawah pill telemetri jika `< 5 GiB` (kuning `#E9B958`) atau `< 1 GiB` (merah `#F28B76`, sekaligus memblokir pengambilan foto sesuai `CapturePolicy.MinFreeBytes`).

### B. Zona Tengah (Viewfinder & Feedback Jepretan)
- Bersih tanpa reticle `[+]`; fokus penuh pada feed kamera AR, `FrustumLayer` 3D (hanya segmen aktif sesuai audit 27 Nov), dan `PointLayer` 3D bila toggle `Titik` aktif.
- **Feedback tiap jepretan berhasil** (`ReceivePhoto` sukses menulis JPEG + baris `frames.jsonl`):
  - Kilatan bingkai tipis halus di tepi layar (`~100 ms`).
  - Denyut singkat (scale pop halus) pada angka jumlah foto di pill telemetri.
  - Haptic feedback ringan (getar singkat non-intrusif di Android).

### C. Zona Bawah (Thumb Zone Controls)
- **Scrim bawah**: gradasi gelap transparan dari tepi bawah (`rgba(0, 0, 0, 0.65)` ke `rgba(0, 0, 0, 0)`), menghormati bottom `Screen.safeArea` / gesture bar.
- **Micro-Toast Kontekstual** (di atas action banner / mode switcher):
  - Pesan info (`1 foto dihapus`) hilang otomatis setelah `2–3 detik`.
  - Pesan peringatan kondisi aktif (`Terlalu cepat, pelankan`, `Pelacakan belum siap`, `Terlalu dekat dengan foto uji lain (min 1 m)`, `Ruang penyimpanan kurang dari 1 GB`) tampil sesuai `CapturePolicy.Reason(decision)`.
- **Action Banner `Lanjut segmen`** (tepat di atas mode switcher, di dalam zona jangkauan jempol):
  - Hanya tampil saat `trackingGate.NeedsResume == true`.
  - Isi: pesan singkat `Rekaman dijeda. Cek posisi di patokan terakhir sebelum lanjut.` + tombol **`Lanjut segmen`**.
  - Tombol `Lanjut segmen` disabled dengan teks/petunjuk menunggu selama `!trackingGate.IsStable` (< 1 detik stabil), dan langsung aktif (aksen hijau) begitu `trackingGate.IsStable == true`.
- **Segmented Pill Mode (`Manual | Auto`)** (16–20 dp di atas shutter; hanya tampil di tahap `Rekam peta`):
  - Pill latar `rgba(32, 34, 37, 0.78)`, border `1 dp` `rgba(255, 255, 255, 0.14)`.
  - Tab aktif: latar `#82AB8E`, teks `#141916` semibold. Tab tidak aktif: transparan, teks `rgba(237, 242, 235, 0.72)`.
  - Perpindahan ke `Auto` langsung memulai mode Auto aktif (selama `trackingGate.CanCapture`); perpindahan ke `Manual` mematikan pemicu otomatis.
- **Baris Aksi Utama (3 Kolom Simetris)**:
  1. **Kiri, `Hapus 1` (`48 × 48 dp` + label di bawah)**:
     - Ikon panah undo (`↶`), label `Hapus 1`.
     - Disabled saat `count == 0` atau `taking`.
     - Memanggil `session.UndoLast(CurrentRole)` (mendukung multi-undo berulang), me-rebuild `FrustumLayer`, mundurkan perhitungan `DistanceM()` otomatis, dan menampilkan micro-toast `1 foto dihapus`.
  2. **Tengah, Tombol Shutter Utama (`76 × 76 dp`)**:
     - **Mode Manual & Tahap Foto Uji**: double-ring (cincin luar tipis + lingkaran penuh di dalam). Tekan → animasi scale `0.92` + jepret 1 foto (`RequestShot(manual: true)`).
     - **Mode Auto, Aktif Merekam**: cincin luar berupa **radial progress ring** yang terisi secara real-time berdasarkan:
       $$\text{progress} = \operatorname{clamp}_{[0,1]}\!\left(\max\!\left(\frac{\text{jarak dari foto terakhir}}{0{,}4\text{ m}},\; \frac{\text{sudut dari foto terakhir}}{10^\circ}\right)\right)$$
       Bagian tengah menampilkan ikon **Pause (`❚❚`)**. Mengetuk shutter menjeda pemicu otomatis tanpa mengakhiri sesi dan tanpa keluar dari tab `Auto`.
     - **Mode Auto, Dijeda (Standby)**: progress ring kosong/redup, bagian tengah menampilkan ikon **Play (`▶`)**. Mengetuk shutter melanjutkan pemicu otomatis.
     - **Saat terkunci (`taking` atau `!trackingGate.CanCapture`)**: tombol redup dan tidak dapat ditekan.
  3. **Kanan, `Titik` (`48 × 48 dp` + label di bawah)**:
     - Ikon sebaran titik (`⁙`), label `Titik`.
     - State aktif (`pointDisplay == true`): latar/border `#82AB8E` dengan kontras jelas. State nonaktif: latar gelap semi-transparan `rgba(32, 34, 37, 0.78)`.

### D. Guardrail Hardware & Orientasi
- **Tombol fisik Volume Up / Volume Down**:
  - Memicu jepretan foto (`RequestShot(manual: true)`) untuk mengurangi guncangan tangan.
  - **Hanya aktif** pada mode **Manual** (`ScreenView.Record && !auto`) dan tahap **Foto uji** (`ScreenView.Test`).
  - **Ikut terkunci** saat `trackingGate.NeedsResume == true`, `!trackingGate.CanCapture`, `taking`, `paused`, atau dialog konfirmasi sedang terbuka.
- **Orientasi**: kunci Portrait (`ScreenOrientation.Portrait`) saat masuk layar kamera.

---

## 5. Palet Warna & Ikon (Selaras Design System Eutopos)

Seluruh overlay kamera memakai turunan palet **Dark Mode netral Eutopos** agar menyatu dengan dashboard web dan layar Capture lainnya:

| Token | Nilai | Penggunaan |
|---|---|---|
| Surface Overlay | `rgba(32, 34, 37, 0.78)` (`#202225`) | Pill telemetri, tombol bulat `×`/`Hapus 1`/`Titik`, segmented pill, action banner |
| Surface Border | `rgba(255, 255, 255, 0.14)` | Border `1 dp` pada seluruh pill/tombol agar tetap kontras di depan jendela silau |
| Primary Accent | `#82AB8E` (aktif/pressed `#88D89E`) | Tombol `Selesai`/`Unggah`, tab aktif, progress ring, toggle `Titik` aktif |
| On-Primary Ink | `#141916` | Teks & ikon di atas warna aksen hijau |
| Text Primary | `#EDF2EB` | Angka foto, jarak, label tombol utama |
| Text Secondary | `rgba(237, 242, 235, 0.72)` | Durasi `HH:MM:SS`, label tab nonaktif |
| Status OK | `#88D89E` | Titik indikator tracking stabil |
| Status Warning | `#E9B958` | Tracking belum stabil / gerak terlalu cepat / storage `< 5 GiB` / banner `Lanjut segmen` |
| Status Error | `#F28B76` | Tracking hilang / storage `< 1 GiB` |

**Catatan Tipografi & Ikon UI (`CLAUDE.md`)**
- Ganti `LegacyRuntime.ttf` di HUD kamera ke **TextMeshPro + Plus Jakarta Sans** (atau font tabular-nums yang terbundel di proyek) agar angka telemetri rapi tanpa jitter dan simbol tidak buram di DPI tinggi.
- Sesuai `CLAUDE.md`, logika status tetap dipegang kode Capture (`CaptureTrackingGate` + `CaptureController`); indikator status tracking pada pill telemetri disiapkan sebagai slot terpisah (bawaan dot 8 dp berwarna + status teks) sehingga kelak dapat diisi aset animasi **Rive** (`searching` / `stable` / `interrupted`) tanpa mengubah logika rana.

---

## 6. Kriteria Penerimaan & Rencana Uji

1. **EditMode Tests (logika murni di `Assets/Eutopos/Scripts/Core/Capture/`)**:
   - Rumus progress ring Auto: `0` saat diam di posisi foto terakhir, `0,5` saat geser `0,2 m` atau putar `5°`, `1,0` saat `>= 0,4 m` atau `>= 10°`, reset setelah foto tersimpan.
   - Gate tombol Volume fisik: hanya diizinkan di mode Manual & tahap Foto uji, ditolak saat mode Auto, ditolak saat `NeedsResume == true` atau `!IsStable`, dan ditolak saat dialog terbuka.
   - Logika ambang peringatan storage (`>= 5 GiB` sembunyi, `< 5 GiB` warning, `< 1 GiB` error) dan soft warning dialog `Selesai` (`1..9` foto vs `>= 10` foto).
   - Seluruh 188+ tes EditMode lama tetap lulus (termasuk multi-undo, rollback jarak, dan seluruh kasus `CaptureTrackingGate`).
2. **Uji di Perangkat Android (HP fisik)**:
   - Jalankan seluruh daftar pada [Pemeriksaan di perangkat](2026-11-27-audit-capture-mobile.md#pemeriksaan-di-perangkat), plus verifikasi:
     - Keluar via `×` menyimpan draf (muncul di `Sesi belum selesai` dan bisa dibuka kembali).
     - `Selesai` dengan `< 10` foto menampilkan soft warning lalu masuk tahap `Foto uji`; di `Foto uji` toggle `Manual | Auto` hilang dan toast `< 1 m` muncul saat memotret di titik yang sama.
     - Mode Auto progress ring terisi mulus mengikuti gerak/putar dan tombol shutter bisa Pause (`❚❚`) / Resume (`▶`) tanpa mengakhiri sesi.
     - Tombol Volume memotret di Manual & Foto uji, dan tidak memicu jepretan saat Auto atau saat banner `Lanjut segmen` tampil.
     - Tidak ada penurunan stabilitas ARCore tracking dibanding build sebelumnya.

---

## Lampiran A. Catatan Konsep Home Screen Production (Draf, Belum Dikunci)

Disimpan sebagai bahan lanjutan setelah redesign Layar Rekam Peta selesai (belum disetujui 100%):
- **Pemisahan Auth Gate dari Home Screen**: fase pra-login memakai layar `Hubungkan Server` (Scan QR dari `/tokens` web atau tempel token), fase production memakai layar `Masuk` + pilih organisasi. Sesi login/token habis tidak boleh menghapus draf lokal.
- **Home 2 Tab (`Area` & `Unggahan`) + Header Pemilih Gedung & Avatar**:
  - Tab `Area`: daftar area resmi di gedung terpilih dari server (dengan cache offline), 1 kartu = 1 aksi primer (`Uji di tempat` untuk kandidat `Siap diuji`, `Lihat alasan` untuk `Ditahan`, `Rekam ulang` untuk `Terbit`) + menu `⋮`, banner kondisional draf lokal paling atas, dan sticky CTA `+ Rekam peta baru`.
  - Tab `Unggahan`: memisahkan antrean/draf lokal di perangkat ini dari riwayat server, lengkap dengan pembersihan berkas lokal untuk sesi yang sudah terkirim.
  - Sheet `Akun / Perangkat` dari avatar kanan atas memuat info token/akun, organisasi, tema (`Terang / Gelap / Sistem`), bahasa (`ID / EN`), dan manajemen penyimpanan lokal.
- **Prasyarat sistem untuk fase Home production**: penyimpanan token terenkripsi (`Android Keystore / EncryptedSharedPreferences`), abstraksi `IAuthSession`, 1 endpoint agregat Home per gedung (menghindari N+1 request), idempotency key (`client_session_id`), dan upload background via Android `WorkManager` / Foreground Service.
