# Protokol Uji Lapangan Spike Anchor (A0, A1, A2)

Panduan singkat untuk Bagus menjalankan 3 run di HP TECNO KL7 untuk menguji apakah anchor ARCore (AR Foundation 6.3.4) ikut bergeser saat koreksi posisi mendadak dan apakah biayanya aman di HP panas.

## Persiapan Umum

- **Rute:** hall yang sama dengan sesi 10 Des (`20261210-070009` / `20261210-070344`):
  - jalan lurus sekitar **15 m**,
  - berbalik arah di ujung jalur,
  - jalan pulang di **garis yang sama** sampai kembali ke titik awal,
  - pakai mode **Auto shutter**,
  - **tetap memotret setelah pesan segmen muncul** sampai benar-benar kembali ke titik awal (bila banner Resume muncul, ketuk Resume lalu lanjutkan berjalan pulang).
- **Kondisi dingin sebelum setiap run (A0, A1, A2):**
  - `thermal_status` harus **0** menurut `sampler.ps1`;
  - HP **tidak dicas**;
  - **casing dilepas**.
- **Folder simpan data di laptop:** buat folder `D:\riset-multilantai\anchor-runs\`.
- **Sesi uji tidak perlu diunggah.** Cukup tekan **Exit** (Save Draft & Exit) setelah kembali ke titik awal (jangan tekan **Done**, karena Done berpindah ke tahap foto uji dan mereset penghitung waktu diagnostik).

## Kedua APK

- **APK-HEAD (baseline tanpa anchor):** `D:\wt\capture-ketahanan\Builds\eutopos-capture-head.apk` (dari cabang `debug/capture-ketahanan`, tanpa `bench.json`)
- **APK-ANCHOR (spike anchor):** `D:\wt\capture-anchor\Builds\eutopos-capture-anchor.apk` (dari cabang `spike/capture-anchor`, tanpa `bench.json`)

Jalur data aplikasi di HP Android:
- `/sdcard/Android/data/com.rockhead07.eutopos.capture/files/bench.json`
- `/sdcard/Android/data/com.rockhead07.eutopos.capture/files/capture-diagnostics/`
- `/sdcard/Android/data/com.rockhead07.eutopos.capture/files/capture/`

## Aturan Wajib Sebelum Ganti APK

1. Catat daftar folder sesi yang sudah ada di HP **sebelum protokol dimulai**:
   ```powershell
   adb shell ls -t /sdcard/Android/data/com.rockhead07.eutopos.capture/files/capture/
   ```
   **Jangan pernah menghapus sesi lama milik pekerjaan lain** yang bukan dibuat untuk protokol ini.
2. Setelah setiap run dan sebelum ganti APK (`adb install`):
   - tarik dulu semua berkas yang dibutuhkan (`peta/frames.jsonl`, `frames-anchored.jsonl` untuk A1/A2, `session.json`, dan diagnostik `.jsonl`);
   - hapus **hanya** folder draf sesi uji protokol yang baru saja dibuat:
     ```powershell
     adb shell rm -r /sdcard/Android/data/com.rockhead07.eutopos.capture/files/capture/<NAMA_SESI_UJI>
     ```

---

## Ringkasan 3 Run

| Run | APK | `bench.json` | Kondisi |
|---|---|---|---|
| A0 | APK-HEAD (`debug/capture-ketahanan`) | tidak ada (hapus dulu) | dingin (`thermal_status = 0`) |
| A1 | APK-ANCHOR (`spike/capture-anchor`) | tidak ada (hapus dulu) | dingin (`thermal_status = 0`) |
| A2 | APK-ANCHOR (`spike/capture-anchor`) | tidak ada (hapus dulu) | dingin (`thermal_status = 0`) |

---

## Langkah per Run

### Run A0 (APK-HEAD, baseline tanpa anchor, dingin)

1. Pasang APK-HEAD dan pastikan `bench.json` tidak ada:
   ```powershell
   adb install -r -d D:\wt\capture-ketahanan\Builds\eutopos-capture-head.apk
   adb shell rm -f /sdcard/Android/data/com.rockhead07.eutopos.capture/files/bench.json
   adb shell am force-stop com.rockhead07.eutopos.capture
   ```
2. Pastikan `thermal_status = 0`, lalu mulai sampler di laptop:
   ```powershell
   New-Item -ItemType Directory -Force -Path D:\riset-multilantai\anchor-runs\a0\peta | Out-Null
   powershell -ExecutionPolicy Bypass -File tools/bench/sampler.ps1 -Out D:\riset-multilantai\anchor-runs\a0-sampler.csv -IntervalS 2
   ```
3. Buka Eutopos Capture, mulai scan baru di rute hall 15 m pergi-pulang (mode Auto). Bila pesan segmen muncul, tetap lanjutkan memotret sampai kembali ke titik awal, lalu tekan **Exit** (Save Draft & Exit).
4. Hentikan sampler (`Ctrl+C`), cek nama sesi terbaru dan tarik berkas A0:
   ```powershell
   adb shell ls -t /sdcard/Android/data/com.rockhead07.eutopos.capture/files/capture/
   adb shell ls -t /sdcard/Android/data/com.rockhead07.eutopos.capture/files/capture-diagnostics/
   adb pull /sdcard/Android/data/com.rockhead07.eutopos.capture/files/capture/<SESI_A0>/peta/frames.jsonl D:\riset-multilantai\anchor-runs\a0\peta\frames.jsonl
   adb pull /sdcard/Android/data/com.rockhead07.eutopos.capture/files/capture/<SESI_A0>/session.json D:\riset-multilantai\anchor-runs\a0\session.json
   adb pull /sdcard/Android/data/com.rockhead07.eutopos.capture/files/capture-diagnostics/<DIAG_A0>.jsonl D:\riset-multilantai\anchor-runs\a0-diag.jsonl
   ```
5. Hapus **hanya** folder draf uji `<SESI_A0>` sebelum memasang APK-ANCHOR:
   ```powershell
   adb shell rm -r /sdcard/Android/data/com.rockhead07.eutopos.capture/files/capture/<SESI_A0>
   ```

### Run A1 (APK-ANCHOR, percobaan 1, dingin)

1. Pasang APK-ANCHOR dan pastikan `bench.json` tidak ada:
   ```powershell
   adb install -r D:\wt\capture-anchor\Builds\eutopos-capture-anchor.apk
   adb shell rm -f /sdcard/Android/data/com.rockhead07.eutopos.capture/files/bench.json
   adb shell am force-stop com.rockhead07.eutopos.capture
   ```
2. Dinginkan HP sampai `thermal_status = 0`, lalu mulai sampler:
   ```powershell
   New-Item -ItemType Directory -Force -Path D:\riset-multilantai\anchor-runs\a1\peta | Out-Null
   powershell -ExecutionPolicy Bypass -File tools/bench/sampler.ps1 -Out D:\riset-multilantai\anchor-runs\a1-sampler.csv -IntervalS 2
   ```
3. Jalankan rute hall 15 m pergi-pulang yang sama (mode Auto, **tetap memotret setelah pesan segmen muncul** sampai titik awal), lalu tekan **Exit** (Save Draft & Exit).
4. Hentikan sampler (`Ctrl+C`), lalu tarik semua berkas A1 (termasuk `frames-anchored.jsonl`):
   ```powershell
   adb shell ls -t /sdcard/Android/data/com.rockhead07.eutopos.capture/files/capture/
   adb shell ls -t /sdcard/Android/data/com.rockhead07.eutopos.capture/files/capture-diagnostics/
   adb pull /sdcard/Android/data/com.rockhead07.eutopos.capture/files/capture/<SESI_A1>/peta/frames.jsonl D:\riset-multilantai\anchor-runs\a1\peta\frames.jsonl
   adb pull /sdcard/Android/data/com.rockhead07.eutopos.capture/files/capture/<SESI_A1>/frames-anchored.jsonl D:\riset-multilantai\anchor-runs\a1\frames-anchored.jsonl
   adb pull /sdcard/Android/data/com.rockhead07.eutopos.capture/files/capture/<SESI_A1>/session.json D:\riset-multilantai\anchor-runs\a1\session.json
   adb pull /sdcard/Android/data/com.rockhead07.eutopos.capture/files/capture-diagnostics/<DIAG_A1>.jsonl D:\riset-multilantai\anchor-runs\a1-diag.jsonl
   ```

### Run A2 (APK-ANCHOR, percobaan 2, dingin)

1. Dinginkan HP kembali sampai `thermal_status = 0` (tidak dicas, casing dilepas).
2. Mulai sampler:
   ```powershell
   New-Item -ItemType Directory -Force -Path D:\riset-multilantai\anchor-runs\a2\peta | Out-Null
   powershell -ExecutionPolicy Bypass -File tools/bench/sampler.ps1 -Out D:\riset-multilantai\anchor-runs\a2-sampler.csv -IntervalS 2
   ```
3. Jalankan rute hall 15 m pergi-pulang yang sama (mode Auto, tetap memotret setelah pesan segmen muncul), lalu tekan **Exit** (Save Draft & Exit).
4. Hentikan sampler (`Ctrl+C`), lalu tarik semua berkas A2:
   ```powershell
   adb shell ls -t /sdcard/Android/data/com.rockhead07.eutopos.capture/files/capture/
   adb shell ls -t /sdcard/Android/data/com.rockhead07.eutopos.capture/files/capture-diagnostics/
   adb pull /sdcard/Android/data/com.rockhead07.eutopos.capture/files/capture/<SESI_A2>/peta/frames.jsonl D:\riset-multilantai\anchor-runs\a2\peta\frames.jsonl
   adb pull /sdcard/Android/data/com.rockhead07.eutopos.capture/files/capture/<SESI_A2>/frames-anchored.jsonl D:\riset-multilantai\anchor-runs\a2\frames-anchored.jsonl
   adb pull /sdcard/Android/data/com.rockhead07.eutopos.capture/files/capture/<SESI_A2>/session.json D:\riset-multilantai\anchor-runs\a2\session.json
   adb pull /sdcard/Android/data/com.rockhead07.eutopos.capture/files/capture-diagnostics/<DIAG_A2>.jsonl D:\riset-multilantai\anchor-runs\a2-diag.jsonl
   ```
5. Setelah semua berkas A1 dan A2 berhasil ditarik, hapus **hanya** folder draf uji `<SESI_A1>` dan `<SESI_A2>` bila ingin kembali ke APK lain (jangan hapus sesi non-protokol).

---

## Menjalankan Analisis Setelah A0, A1, A2 Selesai

```powershell
python tools/bench/anchor_analyze.py `
  --session D:\riset-multilantai\anchor-runs\a1 `
  --diag D:\riset-multilantai\anchor-runs\a1-diag.jsonl `
  --sampler D:\riset-multilantai\anchor-runs\a1-sampler.csv `
  --a0-diag D:\riset-multilantai\anchor-runs\a0-diag.jsonl `
  --a0-session D:\riset-multilantai\anchor-runs\a0\session.json `
  --a0-sampler D:\riset-multilantai\anchor-runs\a0-sampler.csv `
  --out-json D:\riset-multilantai\anchor-runs\a1-analysis.json

python tools/bench/anchor_analyze.py `
  --session D:\riset-multilantai\anchor-runs\a2 `
  --diag D:\riset-multilantai\anchor-runs\a2-diag.jsonl `
  --sampler D:\riset-multilantai\anchor-runs\a2-sampler.csv `
  --a0-diag D:\riset-multilantai\anchor-runs\a0-diag.jsonl `
  --a0-session D:\riset-multilantai\anchor-runs\a0\session.json `
  --a0-sampler D:\riset-multilantai\anchor-runs\a0-sampler.csv `
  --out-json D:\riset-multilantai\anchor-runs\a2-analysis.json
```

Aturan terkunci yang dihitung otomatis oleh `anchor_analyze.py`:
- **M1 (anchor ikut koreksi):** untuk tiap `correction`, perubahan `disp_max_m` pada rentang -1 s sampai +3 s >= 0,3 x `jump_m`, berlaku untuk minimal separuh kejadian dan minimal 1 kejadian.
- **M2 (pergi-pulang lebih rapat):** foto dibagi di titik terjauh dari foto pertama; median jarak horizontal foto pulang ke foto pergi terdekat pada `frames-anchored.jsonl` <= 50% median mentah (`peta/frames.jsonl`). Tidak meyakinkan bila median mentah < 0,3 m.
- **M3 (biaya):** macet > 100 ms per menit <= 1,5 x A0 dan tidak ada tracking putus tambahan (detik pertama thermal >= 3 juga dilaporkan).
- **Putusan:** `GO` bila M1, M2, M3 lulus; `TIDAK-MEYAKINKAN` bila M2 tidak meyakinkan atau tidak ada kejadian koreksi; selain itu `NO-GO`.
