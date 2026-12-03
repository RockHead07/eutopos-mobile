# Oklusi mesh peta + kedalaman HP, dengan panah di atas lantai dan uji oklusi (desain)

Status: draf 3 Des 2026, menunggu persetujuan Bagus. Lanjutan dari `2026-12-03-oklusi-kedalaman-design.md`
(lapisan kedalaman sudah jalan dan terbukti di HP, tetapi tepinya kasar). Menyentuh dua repo: eutopos-vps (server) dan
eutopos-mobile (HP).

## 1. Maksud

Uji 3 Des di lantai 10 dengan oklusi kedalaman ARCore: pin di balik pilar memang tertutup, tetapi kualitasnya kurang.
Gambar kedalaman SPARK 30 Pro hanya 160x90 (RHalf), dihitung dari gerakan kamera tanpa ToF, dan Google sendiri menyebut
permukaan tanpa fitur seperti tembok putih menghasilkan kedalaman tidak presisi. Akibatnya tepi pilar kasar, ada sisa
pin di tepi, dan panah di kaki pilar tidak selalu tertutup.

Bagus menginginkan dua hal tambahan:
1. **Oklusi harus bisa diuji** sampai benar-benar terbukti bekerja, bukan hanya dilihat sekali di lapangan.
2. **Panah lantai duduk di atas lantai** dan tidak hilang-hilangan karena tertutup lantai, seperti MultiSet dan Immersal.

## 2. Tujuan, bukan tujuan, anti tujuan

- Tujuan:
  - Pilar, tembok, dan struktur tetap lain menutup panah dan pin dengan tepi tajam dan stabil, di semua HP (dengan atau
    tanpa Depth API), memakai mesh peta yang sudah ada di server.
  - Kedalaman HP tetap menutup benda yang tidak ada di peta (orang, barang yang dipindah) di HP yang mendukung.
  - Panah berada di tinggi lantai yang sebenarnya dan tidak tertutup oleh lantai, baik oleh mesh maupun oleh kedalaman
    HP yang berisik.
  - Oklusi diuji otomatis di Unity (render tanpa HP) dan diuji di lapangan dengan protokol tetap.
- Bukan tujuan: lantai bertingkat atau tangga dalam satu area (tinggi lantai satu nilai per area); mesh dibuat langsung
  di HP; SDK vendor baru (Niantic NSDK); oklusi kaca bening.
- Anti tujuan:
  - Panah berkedip atau hilang di lantai terbuka.
  - Pengguna harus menunggu unduhan besar sebelum bisa navigasi (rute tetap jalan walau mesh belum terunduh).
  - Oklusi salah tempat secara konsisten karena kerangka mesh tidak sama dengan kerangka lokalisasi.
  - Perubahan server merusak APK lama (field baru bersifat tambahan).

## 3. Batasan

- HP: Unity 6000.3.14f1, Built-in Render Pipeline, OpenGL ES 3 saja, AR Foundation dan ARCore 6.3.4. Tanpa paket baru.
  `ARCoreSettings` tetap Depth Optional.
- `ARShaderOcclusion` (oklusi per shader bawaan AR Foundation) menurut dokumentasi 6.3.4 hanya didukung Meta Quest dan
  Android XR, bukan ARCore. Jadi lapisan kedalaman tetap lewat latar kamera yang menulis depth buffer.
- Server: FastAPI, numpy tersedia (lewat hloc); tanpa dependensi Python baru.
- Kerangka: HP memetakan G ke Unity B dengan `B = (gx, gz, gy)` (`FrameConvert.GToB`). Pemetaan ini mencerminkan
  sumbu, jadi urutan simpul segitiga harus dibalik saat mesh G dibawa ke B.
- `/navgraph` dan unduhan mesh tidak memakai identitas pengguna, sama seperti `/localize`.

## 4. Pendekatan

| Pendekatan | Kelebihan | Kekurangan | Keputusan |
|---|---|---|---|
| A. Mesh peta (tanpa lantai) + kedalaman HP | Tajam dan stabil untuk struktur, semua HP; orang tetap tertutup di HP Depth API; pola MultiSet (Map Mesh Handler) dan Immersal (material penghalang pada mesh peta); Niantic menyebut oklusi berbasis mesh lebih stabil | Kerja server + HP; tepi bergeser sebesar galat VPS | **Dipilih** |
| B. Niantic NSDK (kedalaman AI, mesh langsung, stabilisasi) | Kualitas orang terbaik tanpa LiDAR | SDK vendor baru, akun dan API key, kemungkinan biaya, kecocokan Unity 6 belum teruji; pilar tetap kalah dari mesh peta | Ditolak untuk sekarang |
| C. Hanya memperhalus kedalaman HP (shader per objek) | Tepi lebih halus | Data kedalaman pilar putih tetap salah; `ARShaderOcclusion` tidak mendukung ARCore | Hanya sebagai bias kedalaman panah (bagian 5.4) |

## 5. Desain

### 5.1 Task 0: pemeriksaan kerangka (baca saja, sebelum kode)

Dua kejanggalan dari kode harus dijawab dengan data sebelum mesh dipasang:
1. **Versi.** HP menampilkan `peta v1` (`map_version` dari lokalisasi), sedangkan mesh dan bake terakhir milik v3
   (version id 12). Periksa di server: versi mana yang aktif untuk lokalisasi, versi mana pemilik `mesh.glb` area aktif,
   dan apakah keduanya punya penyelarasan ke G yang sama (`Alignment` berstatus applied).
2. **Tinggi lantai.** Bake v3 mencatat `floor_z = -0,2435` di G, sedangkan panah HP sekarang di `y = 0,03` di B (= z G).
   Periksa dari log sesi HP (`pose.b_pos[1]`, tinggi kamera di B) saat HP dipegang biasa: bila sekitar 1,1 sampai 1,2 m,
   lantai nyata ada di sekitar z = -0,24 dan panah sekarang melayang sekitar 27 cm.

Bila versi lokalisasi dan versi mesh tidak berbagi G yang sama, berhenti dan bawa ke Bagus sebelum lanjut.

### 5.2 Server: mesh penghalang

- Sumber: `mesh.glb` area aktif lewat `area_api.active_mesh` (berkas yang sama dengan yang dibuka editor), dibaca dengan
  `mesh_io.read_textured_glb` (posisi dunia glTF), lalu dipetakan ke G persis seperti editor
  (`web/lib/navbake/glb.ts`): GLB `(x, y, z)` menjadi G `(x, -z, y)`.
- Aturan (versi aturan `occ1`):
  1. Buang segitiga yang **semua** simpulnya di bawah `floor_z + 0,15 m` (lantai dan benda setinggi pijakan hilang;
     dinding dan pilar tetap, kehilangan potongan 15 cm di kakinya).
  2. Buang segitiga di dalam kotak `ignore` objek navigasi (aturan yang sama dengan bake).
  3. Sederhanakan dengan vertex clustering grid 5 cm (numpy), buang segitiga degenerasi. Batas: paling banyak 80.000
     segitiga dan 2,5 MB setelah gzip; bila lewat, grid dinaikkan bertahap ke 8 lalu 10 cm.
- `floor_z` diambil dari bake tersimpan area itu (`nav_bake`), sumber yang sama dengan editor.
- Format biner `EOCC` versi 1, little-endian: `magic "EOCC"`, `uint32 version = 1`, `uint32 vertexCount`,
  `uint32 indexCount`, `float32 floorZ`, `float32[3 * vertexCount]` posisi G, `uint32[indexCount]` indeks. Tidak memakai
  glTF supaya HP tidak butuh pemuat glTF.
- Di-cache di memori proses API (`lru_cache` kecil, pola yang sama dengan gzip `mesh.glb`) dengan kunci
  `(jalur mesh, sha256 mesh, floor_z, rules "occ1")`; dibuat malas saat pertama diminta. Bukan di disk, karena `/maps`
  dipasang read-only di container API. Restart API berarti dibuat ulang sekali.
- Kontrak: menambah field tidak menaikkan `contract_version` (`docs/contract.md`). Berkas contoh bersama
  `tests/fixtures/navgraph_response.json` dibuat ulang dari jawaban server dan disalin byte demi byte ke
  eutopos-mobile.
- `GET /occluder.bin` (area aktif, tanpa identitas, seperti `/navgraph`): gzip bila `Accept-Encoding` memuat gzip,
  `ETag` = sha256 isi biner, 304 untuk `If-None-Match` yang cocok. 404 bila area tidak punya mesh atau bake.
- `/navgraph` mendapat field tambahan (APK lama mengabaikannya): `floor_z` (float G, atau null) dan
  `occluder: {sha256, triangles, bytes}` (atau null).

### 5.3 HP: memuat dan menggambar mesh penghalang

- Core (murni, dites): pengurai `EOCC` (tolak magic atau versi salah, panjang tidak cocok, indeks di luar jangkauan) dan
  konversi G ke B dengan urutan simpul dibalik.
- App: unduh `/occluder.bin` setelah `/navgraph` sukses, cache di `persistentDataPath/occluder/<sha256>.bin`, pakai cache
  bila sha sama. Rute tetap jalan tanpa mesh; status HUD menampilkan `penghalang <status>` (`memuat`, `siap`,
  `tidak ada`, `gagal`).
- Mesh dipasang sebagai anak `BuildingRoot` (ikut koreksi VPS), `IndexFormat.UInt32`, material shader
  `Eutopos/OccluderDepth`: `ColorMask 0`, `ZWrite On`, `ZTest LEqual`, `Cull Off` (normal mesh scan tidak dapat
  dipercaya), antrean `Geometry-10` supaya tergambar sebelum panah dan pin.
- Lapisan kedalaman HP tetap seperti sekarang. Depth buffer berisi yang terdekat dari keduanya.

### 5.4 Panah di atas lantai

- Tinggi panah = `floor_z` dari `/navgraph` + 0,03 m (di B, `y = z G`). Bila `floor_z` null, tetap 0,03 seperti sekarang.
- Shader panah baru `Eutopos/RouteArrow` (warna `_Color` dengan alpha, sama seperti sekarang lewat
  `MaterialPropertyBlock`) dengan **bias kedalaman 0,20 m ke arah kamera** untuk uji kedalaman saja: posisi layar tidak
  berubah, tetapi kedalaman yang diuji diambil dari titik 0,20 m lebih dekat ke kamera. Akibatnya lantai (dari kedalaman
  HP yang berisik beberapa cm) tidak bisa menutup panah, sedangkan pilar (mesh) dan orang yang berdiri lebih dari 0,20 m
  di depan panah tetap menutup.
- Pin: tidak berubah (penanda dengan salinan x-ray alpha 0,45, label selalu terbaca).

### 5.5 Uji oklusi

1. **Server (pytest):** aturan lantai (segitiga lantai hilang, sisi pilar tetap), kotak ignore, batas segitiga dan ukuran,
   pengurai/penulis `EOCC` bolak-balik, endpoint (gzip, ETag, 304, 404), field `/navgraph`.
2. **HP, logika (EditMode):** pengurai `EOCC`, konversi G ke B dan arah segitiga, tinggi panah dari `floor_z`.
3. **HP, render (EditMode, batchmode dengan grafis):** scene dibangun lewat kode, kamera dirender ke `RenderTexture`,
   piksel dihitung per kasus:
   - panah di balik kotak penghalang (shader `OccluderDepth`) tidak terlihat;
   - panah di depan penghalang terlihat;
   - bidang lantai berisik (penulis kedalaman, tinggi acak ±5 cm di sekitar lantai) tidak menghilangkan panah lantai;
   - kotak setinggi orang 1 m di depan panah menutup panah;
   - pin di balik penghalang tampil sebagai warna x-ray, bukan warna aslinya.
   Bidang lantai berisik dan kotak orang mewakili kedalaman HP, karena di HP kedalaman juga hanya menulis depth buffer.
4. **Lapangan (Bagus):** protokol tetap di lantai 10: titik pilar dekat Lift, titik Lift Dosen, satu titik lantai terbuka
   panjang. Per titik: screenshot dengan penghalang nyala, tampilan debug penghalang (mesh diwarnai transparan) untuk
   melihat keselarasan, dan catatan lulus/gagal. FPS: rute yang sama dengan oklusi kedalaman nyala dan mati.

### 5.6 Debug

- Panel debug: `Oklusi nyala/mati` (kedalaman, sudah ada), `Lihat depth` (sudah ada), dan `Lihat penghalang` (mesh
  penghalang digambar oranye transparan di atas kamera untuk menilai keselarasan).
- Baris diagnosis sementara di status dihapus.

## 6. Keterbatasan (untuk naskah PA)

- Tepi oklusi struktur bergeser sebesar galat lokalisasi VPS, tetapi bergeser bersama panah dan pin.
- Kaca, permukaan sangat mengilap, dan celah scan tidak punya mesh, jadi tidak menutup.
- Barang yang dipindah setelah scan: hanya ditutup kedalaman HP (bila didukung).
- Pilar kehilangan 15 cm terbawah di mesh penghalang; panah di sana tetap terlihat (memang di lantai).
- Bias 0,20 m: benda nyata yang kurang dari 0,20 m di depan panah tidak menutupnya.
- Satu tinggi lantai per area.

## 7. Bukti selesai

- Semua tes server, EditMode logika, dan EditMode render lulus.
- APK terbentuk; `ProjectSettings/`, `Assets/XR/`, `Packages/` bersih.
- Protokol lapangan lulus di tiga titik, dengan screenshot; FPS dicatat.

## 8. Diserahkan ke pelaksana

Nama kelas dan berkas di luar yang disebut rencana; cara membangun scene uji render; nilai warna debug; letak cache di
server.

## 9. Pemeriksaan pembangun (dilakukan Claude sendiri, kuota subagen habis sampai 6 Des)

- Lantai di mesh penghalang dibuang, jadi bias kedalaman hanya melawan kedalaman HP. Keduanya dibutuhkan: tanpa bias,
  lantai kedalaman HP menutup panah; tanpa membuang lantai, mesh lantai yang berisik juga menutupnya.
- Cull Off karena mesh scan bisa berlubang dan normalnya tidak konsisten; biaya fill rate kecil untuk 80 ribu segitiga
  depth-only.
- Kunci cache server memakai sha mesh dan floor_z, jadi bake ulang atau mesh baru otomatis membuat penghalang baru.
