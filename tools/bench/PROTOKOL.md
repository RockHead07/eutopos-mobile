# Protokol Uji Ketahanan Lapangan (R1 sampai R6)

Panduan singkat untuk Bagus menjalankan 6 run A/B di HP TECNO KL7 untuk mendiagnosis penyebab macet frame mendadak yang memutus segmen.

## Persiapan Umum

- **Rute:** pilih satu rute loop dalam ruangan yang sama untuk semua 6 run, durasi sekitar **5 menit**, mode **Auto shutter**.
- **Kondisi "dingin"** (wajib untuk R1, R2, R3, R4, R5):
  - `thermal_status` harus **0** menurut `sampler.ps1` sebelum mulai;
  - HP **tidak dicas**;
  - **casing dilepas**.
- **Koneksi `adb`:** gunakan `adb` Wi-Fi (`adb tcpip 5555` lalu `adb connect <IP_HP>:5555`) atau kabel USB panjang agar `sampler.ps1` berjalan terus di laptop. Lihat `tools/bench/README.md`.
- **Folder simpan data di laptop:** buat satu folder misalnya `D:\riset-multilantai\bench-runs\`.
- **Sesi uji tidak perlu diunggah.** Setelah 5 menit, tekan Exit (atau tutup sesi) dan tarik berkas diagnostik dari HP lewat `adb`.

## Kedua APK

- **APK-FASE1:** `Builds\eutopos-capture-fase1.apk` (dari `fd6b71f`, baseline fase 1 tanpa perubahan)
- **APK-HEAD:** `Builds\eutopos-capture-head.apk` (dari cabang `debug/capture-ketahanan`, dengan diagnostik v2 dan saklar `bench.json`)

Jalur data aplikasi di HP Android:
- `/sdcard/Android/data/com.rockhead07.eutopos.capture/files/bench.json`
- `/sdcard/Android/data/com.rockhead07.eutopos.capture/files/capture-diagnostics/`
- `/sdcard/Android/data/com.rockhead07.eutopos.capture/files/capture/`

---

## Ringkasan 6 Run

| Run | APK | `bench.json` | Kondisi |
|---|---|---|---|
| R1 | FASE1 | tidak berlaku | dingin |
| R2 | HEAD | tidak ada (hapus dulu) | dingin |
| R3 | HEAD | `{"hud_lite":true,"points_overlay":false,"frustum_overlay":false}` | dingin |
| R4 | HEAD | `{"encode_on_main":true}` | dingin |
| R5 | HEAD | `{"camera_max_long_side":1280}` | dingin |
| R6 | HEAD | tidak ada (hapus dulu) | **panas (langsung setelah R2)** |

Catatan urutan praktis: jalankan **R2 dulu lalu langsung R6** saat HP masih panas, baru dinginkan HP lagi untuk R3, R4, R5 (atau R1 -> dinginkan -> R2 -> langsung R6 -> dinginkan -> R3 -> dinginkan -> R4 -> dinginkan -> R5).

## Aturan Wajib Sebelum Setiap Ganti APK (FASE1 <-> HEAD)

Agar APK versi lebih lama tidak pernah membaca folder draf sesi yang ditulis APK versi lebih baru:
1. Catat nama folder sesi yang sudah ada di HP **sebelum protokol dimulai** (`adb shell ls -t /sdcard/Android/data/com.rockhead07.eutopos.capture/files/capture/`). **Jangan pernah menghapus sesi lama milik pekerjaan lain yang bukan dibuat untuk protokol ini** (jangan memakai `rm -rf capture/*`).
2. Setiap kali selesai satu run dan sebelum mengganti APK (`adb install`):
   - tarik dulu berkas diagnostik (`capture-diagnostics/*.jsonl` jika memakai APK-HEAD) dan `session.json` dari folder sesi uji ke `D:\riset-multilantai\bench-runs\`;
   - hapus **hanya** folder draf sesi uji yang dibuat selama protokol ini:
     ```powershell
     adb shell rm -r /sdcard/Android/data/com.rockhead07.eutopos.capture/files/capture/<NAMA_SESI_UJI>
     ```

---

## Langkah per Run

### R1 (FASE1, dingin)
1. Bila sebelumnya terpasang APK-HEAD dan masih ada draf sesi uji protokol, tarik dulu diagnostik + `session.json`, lalu hapus **hanya** folder draf sesi uji protokol tersebut (jangan hapus sesi non-protokol).
2. Pasang APK-FASE1:
   ```powershell
   adb install -r -d D:\wt\capture-ketahanan\Builds\eutopos-capture-fase1.apk
   ```
3. Pastikan HP dingin (`thermal_status = 0`), mulai sampler di laptop:
   ```powershell
   powershell -ExecutionPolicy Bypass -File tools/bench/sampler.ps1 -Out D:\riset-multilantai\bench-runs\r1-sampler.csv -IntervalS 2
   ```
4. Buka Eutopos Capture, mulai scan baru di rute loop 5 menit (Auto shutter).
5. Setelah 5 menit, keluar ke Home, hentikan sampler (`Ctrl+C`), lalu tarik `session.json` sesi terbaru R1 untuk menghitung `tracking_losses`, dan hapus **hanya** folder draf sesi uji R1 sebelum beralih ke APK-HEAD:
   ```powershell
   adb shell ls -t /sdcard/Android/data/com.rockhead07.eutopos.capture/files/capture/
   adb pull /sdcard/Android/data/com.rockhead07.eutopos.capture/files/capture/<NAMA_SESI_R1>/session.json D:\riset-multilantai\bench-runs\r1-session.json
   adb shell rm -r /sdcard/Android/data/com.rockhead07.eutopos.capture/files/capture/<NAMA_SESI_R1>
   ```

### R2 (HEAD, tanpa `bench.json`, dingin)
1. Pastikan `r1-session.json` sudah ditarik dan folder draf uji `<NAMA_SESI_R1>` sudah dihapus (tanpa menyentuh sesi non-protokol). Pasang APK-HEAD dan pastikan tidak ada `bench.json`:
   ```powershell
   adb install -r D:\wt\capture-ketahanan\Builds\eutopos-capture-head.apk
   adb shell rm -f /sdcard/Android/data/com.rockhead07.eutopos.capture/files/bench.json
   ```
2. Tunggu HP dingin (`thermal_status = 0`), mulai sampler ke `r2-sampler.csv`.
3. Jalankan rute loop 5 menit (Auto shutter), keluar ke Home, hentikan sampler.
4. Tarik berkas diagnostik terbaru dan `session.json` R2 ke laptop:
   ```powershell
   adb shell ls -t /sdcard/Android/data/com.rockhead07.eutopos.capture/files/capture-diagnostics/
   adb pull /sdcard/Android/data/com.rockhead07.eutopos.capture/files/capture-diagnostics/<BERKAS_R2>.jsonl D:\riset-multilantai\bench-runs\r2-diag.jsonl
   adb shell ls -t /sdcard/Android/data/com.rockhead07.eutopos.capture/files/capture/
   adb pull /sdcard/Android/data/com.rockhead07.eutopos.capture/files/capture/<NAMA_SESI_R2>/session.json D:\riset-multilantai\bench-runs\r2-session.json
   ```
   Catat `<NAMA_SESI_R2>` agar nanti bisa dihapus jika suatu saat kembali ke APK-FASE1.

### R6 (HEAD, tanpa `bench.json`, PANAS langsung setelah R2)
1. **Jangan menunggu dingin.** Pastikan `bench.json` tetap tidak ada.
2. Segera mulai sampler ke `r6-sampler.csv` dan jalankan rute loop 5 menit yang sama.
3. Setelah selesai, hentikan sampler dan tarik berkas diagnostik terbaru ke `r6-diag.jsonl`.

### R3 (HEAD, `hud_lite` + tanpa overlay, dingin)
1. Tunggu HP dingin (`thermal_status = 0`).
2. Pasang `bench.json` (tulis lokal lalu `adb push` agar kutip tidak rusak di PowerShell 5.1), verifikasi isinya, lalu restart paksa aplikasi agar konfigurasi terbaca saat `Start()`:
   ```powershell
   [IO.File]::WriteAllText("$env:TEMP\bench.json", '{"hud_lite":true,"points_overlay":false,"frustum_overlay":false}', (New-Object Text.UTF8Encoding($false)))
   adb push "$env:TEMP\bench.json" /sdcard/Android/data/com.rockhead07.eutopos.capture/files/bench.json
   adb shell cat /sdcard/Android/data/com.rockhead07.eutopos.capture/files/bench.json
   adb shell am force-stop com.rockhead07.eutopos.capture
   ```
3. Mulai sampler ke `r3-sampler.csv`, jalankan rute loop 5 menit, hentikan sampler, dan tarik diagnostik ke `r3-diag.jsonl`.

### R4 (HEAD, `encode_on_main=true`, dingin)
1. Tunggu HP dingin (`thermal_status = 0`).
2. Pasang `bench.json`, verifikasi isinya, dan restart aplikasi:
   ```powershell
   [IO.File]::WriteAllText("$env:TEMP\bench.json", '{"encode_on_main":true}', (New-Object Text.UTF8Encoding($false)))
   adb push "$env:TEMP\bench.json" /sdcard/Android/data/com.rockhead07.eutopos.capture/files/bench.json
   adb shell cat /sdcard/Android/data/com.rockhead07.eutopos.capture/files/bench.json
   adb shell am force-stop com.rockhead07.eutopos.capture
   ```
3. Mulai sampler ke `r4-sampler.csv`, jalankan rute loop 5 menit, hentikan sampler, dan tarik diagnostik ke `r4-diag.jsonl`.

### R5 (HEAD, `camera_max_long_side=1280`, dingin)
1. Tunggu HP dingin (`thermal_status = 0`).
2. Pasang `bench.json`, verifikasi isinya, dan restart aplikasi:
   ```powershell
   [IO.File]::WriteAllText("$env:TEMP\bench.json", '{"camera_max_long_side":1280}', (New-Object Text.UTF8Encoding($false)))
   adb push "$env:TEMP\bench.json" /sdcard/Android/data/com.rockhead07.eutopos.capture/files/bench.json
   adb shell cat /sdcard/Android/data/com.rockhead07.eutopos.capture/files/bench.json
   adb shell am force-stop com.rockhead07.eutopos.capture
   ```
3. Mulai sampler ke `r5-sampler.csv`, jalankan rute loop 5 menit, hentikan sampler, dan tarik diagnostik ke `r5-diag.jsonl`.
4. Bersihkan `bench.json` setelah selesai semua run, dan bila akan beralih kembali ke APK-FASE1, pastikan semua diagnostik + `session.json` R2..R6 sudah ditarik lalu hapus **hanya** folder draf sesi uji protokol (`<NAMA_SESI_R2>` sampai `<NAMA_SESI_R6>`, jangan sentuh sesi non-protokol):
   ```powershell
   adb shell rm -f /sdcard/Android/data/com.rockhead07.eutopos.capture/files/bench.json
   adb shell rm -r /sdcard/Android/data/com.rockhead07.eutopos.capture/files/capture/<NAMA_SESI_UJI>
   ```

---

## Menjalankan Analisis Setelah R1 sampai R6 Selesai

```powershell
python tools/bench/analyze.py `
  --runs-dir D:\riset-multilantai\bench-runs `
  --out-json D:\riset-multilantai\laporan\13-hasil\analysis.json `
  --out-csv D:\riset-multilantai\laporan\13-hasil\summary.csv
```

Aturan keputusan terkunci yang dihitung otomatis oleh `analyze.py`:
- **Regresi terbukti** bila R1 punya <= 1/3 macet per menit dibanding R2 (keduanya diukur dari **sampler laptop SurfaceFlinger** yang sama) dan tracking putus R1 <= R2 (dingin).
- **Tersangka utama** = saklar (R3, R4, atau R5) yang menurunkan macet per menit >= 50% dibanding R2 (diukur dari diagnostik in-app karena kedua sisi APK-HEAD; angka sampler juga ditampilkan berdampingan).
- **Panas sebagai pemicu** terbukti bila R6 punya >= 2x macet per menit dibanding R2 (keduanya diukur dari **sampler laptop SurfaceFlinger** yang sama; atau R2 = 0 dan R6 > 0). Diagnostik in-app R2 dan R6 tetap dilaporkan sebagai lapisan penjelasan.
