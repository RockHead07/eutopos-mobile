# Uji rumah kesehatan fitur ARCore (F1 sampai F4)

Empat run ini mengukur apakah koreksi ARCore didahului kekurangan fitur atau kenaikan proporsi titik yang terdeteksi jauh di bawah kamera. Gunakan APK `D:/wt/capture-fitur/Builds/eutopos-capture-fitur.apk` untuk keempat run. Ambang petunjuk awal 0. Biarkan nilainya 0 selama eksperimen agar petunjuk tidak memengaruhi arah kamera.

## Kondisi dan rute

Pilih satu jalur pergi-pulang sekitar 6 sampai 10 m. Tandai titik mulai dan putar balik, dan pakai jalur yang sama untuk semua run. Mulai dengan HP dingin, lepas kabel dan jangan dicas di antara run. Pertahankan kecepatan, tinggi HP, pencahayaan, dan mode **Auto** yang sama.

| Run | Kondisi di jalur yang sama | Arah kamera | Label analisis |
| --- | --- | --- | --- |
| F1 | Rak, lemari, pintu, atau benda bertekstur terlihat | Datar | `textured` |
| F2 | Dinding polos dan/atau lantai mengilap terlihat | Datar | `plain` |
| F3 | Seperti F2 | Dongakkan 15 sampai 20 derajat | `plain` |
| F4 | Seperti F1 | Dongakkan 15 sampai 20 derajat | `textured` |

Untuk tiap run, mulai sesi baru. Pada lintasan balik, berjalan membelakangi dinding yang sama. Pertahankan arah yang ditetapkan untuk run dan tetap memotret sampai kembali ke titik mulai. Bila pesan segmen muncul, catat lokasinya, gunakan **Resume Segment** saat tersedia, lalu lanjutkan. Catat juga pergeseran bingkai, posisi saat koreksi, kondisi awal HP, dan gangguan seperti notifikasi atau jeda.

Keluar dengan **Exit** dan simpan draf setelah kembali ke awal. Gunakan hanya layar rekam untuk keempat run. **Done** membuka tahap foto uji dan memulai ulang jam diagnostik. Hindari **Start Upload**.

## Salin log ke laptop

Di PowerShell, gunakan fungsi berwaktu berikut untuk pemasangan dan penyalinan. Jika waktu habis, hentikan urutan perintah dan periksa perangkat. Fungsi membiarkan proses yang berjalan selesai sendiri.

```powershell
$adb = (Get-Command adb.exe -ErrorAction Stop).Source
function Invoke-TimedCaptureAdb([string]$Arguments, [int]$Seconds = 60) {
    $process = Start-Process -FilePath $adb -ArgumentList $Arguments -NoNewWindow -PassThru
    if (-not $process.WaitForExit($Seconds * 1000)) {
        throw "ADB melewati batas $Seconds detik. Periksa perangkat sebelum lanjut."
    }
    $process.Refresh()
    if ($process.ExitCode -ne 0) { throw "ADB keluar dengan kode $($process.ExitCode)." }
}

Invoke-TimedCaptureAdb 'devices' 20
Invoke-TimedCaptureAdb 'install -r "D:/wt/capture-fitur/Builds/eutopos-capture-fitur.apk"' 120
```

Sambungkan USB untuk menyalin setelah setiap run. Pilih nomor run dan folder sesi yang baru dibuat. Jalankan blok ini untuk F1, F2, F3, dan F4, dengan `$run` dan `$sessionId` sesuai hasil masing-masing.

```powershell
$root = '/sdcard/Android/data/com.rockhead07.eutopos.capture/files'
Invoke-TimedCaptureAdb "shell ls -t $root/capture" 20
$run = 'F1'
$sessionId = Read-Host 'ID folder sesi yang baru dibuat'
if ($sessionId -notmatch '^\d{8}-\d{6}$') { throw 'Format ID sesi tidak cocok.' }
$destination = "D:/riset-multilantai/bench-runs/rumah-$(Get-Date -Format yyyyMMdd)-$run"
if (Test-Path -LiteralPath $destination) { throw 'Folder tujuan sudah ada. Pilih folder untuk run ini.' }
New-Item -Path $destination -ItemType Directory | Out-Null

Invoke-TimedCaptureAdb "pull $root/capture-diagnostics/$sessionId.jsonl `"$destination/diag.jsonl`""
Invoke-TimedCaptureAdb "pull $root/capture/$sessionId/session.json `"$destination/session.json`""
Invoke-TimedCaptureAdb "pull $root/capture/$sessionId/peta/frames.jsonl `"$destination/frames.jsonl`""
Invoke-TimedCaptureAdb "pull $root/capture/$sessionId/frames-anchored.jsonl `"$destination/frames-anchored.jsonl`""
```

`frames-anchored.jsonl` opsional untuk analisis fitur. Bila tidak ada, catat di hasil run. Pastikan `diag.jsonl` bisa dibaca dan periksa ada baris dengan `"event":"features"`. Simpan semua data rumah di folder pribadi ini. Foto dan ZIP tidak perlu disalin. Jangan commit, unggah, atau kirim data rumah ke layanan luar.

Tambah satu baris per run di `D:/riset-multilantai/bench-runs/CATATAN.md` dengan format berikut.

```text
YYYY-MM-DD | F<n> | APK dan SHA-256 | tekstur/polos | datar/dongak | rute dan jarak | kondisi awal HP | apa yang terlihat di layar
```

## Analisis setelah keempat run tersedia

Isi `$date` dengan tanggal yang dipakai di nama folder. Jalankan dari worktree `D:/wt/capture-fitur`. Urutan label mengikuti urutan folder. Tambahkan `--json` untuk JSON di stdout.

```powershell
$date = Read-Host 'Tanggal pada nama folder (YYYYMMDD)'
$prefix = "D:/riset-multilantai/bench-runs/rumah-$date"
python -B tools/bench/feature_analyze.py "$prefix-F1" "$prefix-F2" "$prefix-F3" "$prefix-F4" --label textured --label plain --label plain --label textured
```

Gunakan keluaran P10 sebagai usulan. Perubahan ambang menunggu data dan keputusan setelah run. Hasil rumah menguji pola koreksi dan pembacaan log di lingkungan tersebut. Validasi kualitas peta atau navigasi kampus memerlukan uji di kampus.
