# Oklusi kedalaman untuk panah dan pin (desain singkat)

Status: disetujui Bagus 3 Des 2026. Proyek 3 dari pematangan editor 3D (urutan 2 Des). Pekerjaan kecil.

## 1. Maksud

Uji 3 Des di lantai 10: rute di minimap benar memutari pilar, tetapi panah chevron dan pin POI "Lift" yang berada di
balik pilar tetap digambar di atas pilar. Pengguna membacanya sebagai rute yang "tembus pilar". Tujuannya: konten AR
yang berada di balik benda nyata tidak digambar di atas benda itu.

Bukti bahwa ini bukan masalah bake: diagnosis penghalang 3 Des (eutopos-vps, cabang `feat/navbake-penghalang`)
menemukan nol sel walkable di bawah geometri setinggi badan pada bake v3, dan kedua pilar tengah sudah tertutup.

## 2. Tujuan, bukan tujuan, anti tujuan

- Tujuan: di HP yang mendukung ARCore Depth API, panah dan penanda pin yang tertutup benda nyata (pilar, tembok,
  orang) tidak tampil di atasnya. Label nama dan jarak tujuan selalu terbaca, dan penanda pin tetap terlihat samar saat
  tertutup supaya arah tujuan tidak hilang.
- Bukan tujuan: oklusi di HP tanpa Depth API; oklusi memakai mesh atau kotak occluder dari editor; visibilitas lewat
  grid walkable; mengubah server atau editor.
- Anti tujuan: HP tanpa Depth API mengalami error, layar hitam, atau perilaku yang berbeda dari sekarang; aplikasi
  hilang dari Play Store untuk HP tanpa Depth API; FPS turun sampai panah terasa patah-patah.

## 3. Batasan

- AR Foundation dan ARCore XR Plugin 6.3.4, Unity 6000.3.14f1, Built-in Render Pipeline. Tanpa paket baru.
- `Assets/XR/Settings/ARCoreSettings.asset` tetap `m_Depth: 1` (Optional). Jangan diubah ke Required.
- `ARCameraBackground` mengambil `AROcclusionManager` lewat `GetComponent` di `Awake` (sumber paket 6.3.4), jadi
  komponen itu harus ada di objek kamera AR di `Main.unity`, tidak boleh ditambahkan saat runtime.
- Logika yang bukan tampilan masuk `Eutopos.Core` (tanpa referensi mesin) dengan tes EditMode.
- HP uji: TECNO SPARK 30 Pro (daftar perangkat ARCore: "Supports Depth API"). Kedalamannya dari kamera, tanpa ToF.

## 4. Pendekatan

| Pendekatan | Kelebihan | Kekurangan | Keputusan |
|---|---|---|---|
| A. Kedalaman lingkungan (`AROcclusionManager`) | Kecil, bawaan AR Foundation, menutup orang juga, tanpa data server | Hanya HP dengan Depth API (lebih dari 85% HP aktif); tepi bergerigi; akurasi turun di atas sekitar 5 m | **Dipilih** |
| B. Mesh gedung sebagai penghalang tak terlihat | Semua HP, tepi tajam | Unduhan sekitar 15 MB, bergantung keselarasan VPS, orang tidak menutup | Cadangan |
| C. Kotak occluder dari editor | Ringan | Manual per pilar | Ditolak |
| D. Visibilitas per panah lewat grid walkable | Semua HP, tanpa data baru | Panah hilang utuh, bukan per piksel; benda rendah salah menutup | Cadangan |

Bagus memilih A dengan keterbatasan tertulis: HP tanpa Depth API tidak mendapat oklusi. Ini sesuai pola fitur
opsional AR Foundation: fitur dicek saat berjalan lewat `AROcclusionManager.descriptor.environmentDepthImageSupported`
(nilai bisa `Unknown` sebelum menjadi `Supported` atau `Unsupported`), dan aplikasi tetap normal tanpa fitur itu.

## 5. Desain

1. **Komponen.** `AROcclusionManager` ditambahkan ke objek kamera AR di `Main.unity` (objek yang sama dengan
   `ARCameraManager` dan `ARCameraBackground`). Diminta: environment depth **Medium**, temporal smoothing **aktif**,
   occlusion preference **Prefer Environment Occlusion**. Human segmentation dibiarkan Disabled (ARCore tidak punya).
   Nilai ini juga disetel dari kode saat mulai, supaya tidak bergantung pada nilai serial scene.
2. **Deteksi.** Status dukungan dibaca tiap frame sampai pasti. `Unknown`: status "memeriksa", komponen tetap hidup.
   `Supported`: "aktif". `Unsupported`: komponen dimatikan (`enabled = false`, hemat baterai) dan status "tidak
   didukung". Setelah `Unsupported` atau `Supported`, status tidak berubah lagi selama sesi.
3. **Panah.** `RouteView` memakai `Sprites/Default` (ZTest LEqual), jadi panah otomatis diuji terhadap kedalaman yang
   ditulis latar kamera. Tidak ada perubahan kode panah kecuali uji di HP membuktikan sebaliknya.
4. **Pin tujuan.**
   - Label (latar dan teks, Canvas world space) memakai material UI dengan `unity_GUIZTestMode` = `Always`: selalu
     terbaca, juga saat pin tertutup.
   - Penanda (model `MapPointer` atau bola cadangan) digambar normal, ditambah salinan samar dengan shader x-ray
     (unlit, warna oranye pin dengan alpha sekitar 0,35, ZTest Greater, ZWrite Off, antrean transparan) yang hanya
     muncul di bagian yang tertutup.
   - Shader x-ray disimpan di folder `Resources` supaya ikut build.
5. **Status dan log.** Baris pertama status HUD ditambah ` | oklusi <status>` (`memeriksa`, `aktif`, `tidak
   didukung`). Panel debug (ketuk logo 5 kali) mendapat tombol `Oklusi nyala/mati` untuk uji banding; saat dimatikan status `dimatikan`. `SessionLog` mencatat event `occlusion` saat status atau saklar berubah, dan event `pose` per detik ditambah
   `fps` (frame sejak log pose sebelumnya dibagi waktunya), untuk membandingkan FPS sebelum dan sesudah.

## 6. Keterbatasan yang dicatat (juga untuk naskah PA)

- HP tanpa Depth API tidak mendapat oklusi; panah tetap tampil di atas benda nyata seperti sebelumnya.
- Kedalaman dari kamera (tanpa ToF): tepi oklusi bisa bergerigi dan berkedip; akurasi turun di atas sekitar 5 m;
  butuh gerakan HP sebentar sebelum kedalaman stabil.
- Oklusi berdasarkan dunia nyata, bukan peta: benda yang baru dipindah ikut menutup, kaca bening mungkin tidak.

## 7. Bukti selesai

- Tes EditMode penuh lulus; APK pengunjung terbentuk; `ProjectSettings/` dan `ARCoreSettings.asset` tidak berubah.
- Di HP Bagus, di titik yang sama dengan screenshot 3 Des: panah di balik pilar tidak tampil di atas pilar, penanda
  pin samar terlihat, label terbaca, status "oklusi aktif".
- FPS dari log `pose` di rute yang sama, oklusi nyala dibanding dimatikan lewat panel debug. Penurunan dicatat apa adanya.

## 8. Diserahkan ke pelaksana

Cara menambahkan komponen ke `Main.unity` (Editor atau batchmode), asalkan diff scene hanya berisi komponen baru dan
rujukannya. Nama kelas dan berkas selain yang disebut di rencana. Nilai alpha x-ray antara 0,3 dan 0,45.
