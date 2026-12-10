# Alat Pencatat Uji Ketahanan Eutopos Capture (`tools/bench`)

Folder ini berisi pencatat metrik perangkat dari laptop lewat `adb` (`sampler.ps1`) yang bekerja untuk semua build APK, termasuk build fase 1 (`fd6b71f`) yang belum memiliki diagnostik v2.

## Menjalankan Sampler (USB)

1. Hubungkan HP ke laptop lewat kabel USB dan pastikan `adb devices` menampilkan perangkat `device`.
2. Jalankan dari PowerShell:

```powershell
powershell -ExecutionPolicy Bypass -File tools/bench/sampler.ps1 `
  -Package com.rockhead07.eutopos.capture `
  -Out D:\riset-multilantai\bench-runs\r1-sampler.csv `
  -IntervalS 2
```

Tekan `Ctrl+C` setelah run selesai. Opsional: tambahkan `-DurationS 120` untuk berhenti otomatis setelah 120 detik, atau `-Serial <id>` bila lebih dari satu perangkat terhubung.

## Menjalankan Sampler lewat ADB Wi-Fi (Tanpa Kabel)

Disarankan saat berjalan mengelilingi rute loop 5 menit di dekat laptop (pastikan laptop dan HP berada di jaringan Wi-Fi yang sama):

1. Hubungkan HP lewat USB sekali untuk mengaktifkan mode TCP/IP:
   ```powershell
   adb tcpip 5555
   ```
2. Cek alamat IP Wi-Fi HP (dari Settings > About Phone / Wi-Fi, atau lewat USB):
   ```powershell
   adb shell ip route
   ```
3. Lepas kabel USB, lalu sambungkan lewat Wi-Fi:
   ```powershell
   adb connect <IP_HP>:5555
   adb devices
   ```
4. Jalankan `sampler.ps1` (gunakan `-Serial <IP_HP>:5555` bila perlu).

Jika koneksi Wi-Fi sempat terputus di tengah run, `sampler.ps1` tidak berhenti: ia menulis baris dengan `adb_ok=0` lalu otomatis mencoba ulang di interval berikutnya sampai koneksi pulih.

## Kolom CSV Keluaran

- `t_s`: waktu sejak sampler mulai (detik).
- `thermal_status`: status thermal Android dari `dumpsys thermalservice` (0 = NONE, 1 = LIGHT, 2 = MODERATE, 3 = SEVERE, 4 = CRITICAL).
- `temp_cpu_c`, `temp_gpu_c`, `temp_skin_c`, `temp_battery_c`, `temp_npu_c`: suhu sensor HAL (derajat C).
- `cpu_cluster_mhz`: frekuensi saat ini tiap cluster CPU (`policy0=...;policy6=...` dalam MHz).
- `sf_layer`: nama layer Unity di SurfaceFlinger yang terdeteksi otomatis.
- `sf_frames`, `sf_gap_p50_ms`, `sf_gap_p95_ms`, `sf_gap_max_ms`, `sf_stall_100ms`: jumlah frame baru, persentil/maksimum jeda presentasi frame (ms), dan jumlah jeda > 100 ms dari `dumpsys SurfaceFlinger --latency`.
- `adb_ok`: `1` bila pembacaan berhasil, `0` bila `adb` gagal/terputus.
