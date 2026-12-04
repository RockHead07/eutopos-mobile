# Spesifikasi: penyuntingan lantai dan POI di Unity, navigasi NavMesh

Tanggal: 2026-10-21. Status: draf untuk ditinjau Bagus.
Repo: `RockHead07/eutopos-mobile` (publik, AGPL-3.0) dan `RockHead07/eutopos-vps` (publik, AGPL-3.0).
Dasar: uji lapangan pertama HCM lantai 10 (20 Oktober 2026), sesi perancangan 21 Oktober 2026,
riset alur kerja MultiSet dan Immersal (bagian 12), dan spesifikasi
`2026-10-15-mvp-navigasi-design.md` (selanjutnya "spesifikasi MVP").

## 1. Maksud dan alasan

Uji lapangan 20 Oktober membuktikan alur navigasi berjalan (lokalisasi, rute, panah AR, banner Sampai),
tetapi POI dan graf rute ditulis tangan sebagai angka di CSV. Bagus tidak bisa melihat letak POI
terhadap peta, sehingga koordinat ditebak, dan salah atau benarnya baru ketahuan setelah build APK dan
berjalan di lokasi. Satu putaran uji coba menjadi mahal.

Akar masalahnya adalah **penyuntingan tanpa melihat dan tanpa bisa dites di editor**, bukan algoritma
rutenya. Alur yang dituju meniru pola yang sudah Bagus pakai di DARSI dengan MultiSet:

1. Peta hasil capture VPS tampil di Unity.
2. Lantai digambar di atas peta itu, lalu NavMesh di-bake.
3. POI diletakkan sebagai GameObject di atas NavMesh, sehingga titik tibanya terlihat.
4. Rute dan kedatangan dites di Play mode sebelum build.
5. Aplikasi di ponsel memakai lantai dan POI yang sama, dikirim dari server.

## 2. Tujuan, bukan tujuan, dan anti-tujuan

**Tujuan**
- Lantai dan POI disunting secara visual di Unity Editor di atas awan titik peta, tanpa menulis
  koordinat dengan tangan.
- Rute dan kedatangan bisa dites di Play mode dengan **kode navigasi yang sama** dengan aplikasi.
- Aplikasi bernavigasi dengan NavMesh (paket AI Navigation Unity), memakai konten dari server.
- Kriteria MVP dan protokol evaluasi spesifikasi MVP tetap berlaku (bagian 9).

**Bukan tujuan (tidak dikerjakan di spesifikasi ini)**
- Lantai otomatis dari scan (mesh dense COLMAP atau lintasan kamera). Lihat bagian 12 untuk alasannya.
- Aplikasi capture berpose ARCore (eutopos Mapper).
- Multi-lantai, barometer, beberapa area sekaligus di satu aplikasi.
- Sistem manajemen konten, Addressables, AssetBundle, atau UI web untuk menyunting konten.
- Uji lokalisasi di Play mode dengan memutar ulang frame ke `/localize` (catatan lanjutan, bagian 11).
- Rintangan dinamis (`NavMeshObstacle`), off-mesh link, pintu.

**Anti-tujuan (gagal walaupun secara teknis jalan)**
- Koordinat gedung, awan titik, atau konten gedung masuk ke repo publik atau ke APK.
- Dua mesin navigasi berjalan berdampingan (graf A* lama dan NavMesh).
- Logika rute atau kedatangan di Play mode berbeda dari di ponsel, sehingga lolos di editor tidak
  membuktikan apa pun di lapangan.
- Menyalin kode atau aset SDK MultiSet (lisensinya melarang redistribusi). Yang ditiru hanya pola.
- Mengubah ambang Sampai, isi log, atau titik ground truth sehingga hasil uji tidak lagi bisa
  dibandingkan dengan protokol evaluasi.

## 3. Keputusan

| Keputusan | Pilihan | Alasan | Diputuskan oleh |
|---|---|---|---|
| Mesin navigasi | NavMesh Unity, menggantikan graf A*. Bake lewat API bawaan `UnityEngine.AI` (`NavMeshBuilder.BuildNavMeshData` + `NavMesh.AddNavMeshData`) langsung dari mesh lantai; paket `com.unity.ai.navigation` tidak diperlukan (keputusan Claude saat menyusun rencana 21 Okt) | Rute bebas di ruang terbuka; pola yang sudah dikuasai Bagus dari DARSI | Bagus |
| Sumber lantai | Digambar sendiri di Unity (ProBuilder) di atas awan titik | Peta jarang kita hampir tidak memuat titik lantai (bagian 12); cara ini pasti jalan | Bagus |
| Pengiriman konten | Dari server, per area | Aplikasi sudah mengambil graf dari server; peta dan penyelarasan akan berubah beberapa kali sebelum sempro | Bagus (setelah membahas best practice) |
| Kerangka konten | Kerangka gedung G (meter), per area, sama seperti `navgraph.json` | Kerangka gedung tetap saat peta dibangun ulang; koordinat model berganti tiap versi (spesifikasi MVP bagian 8a) | Claude, mengikuti keputusan spesifikasi MVP |
| Pihak ketiga | Boleh bila gratis dan data tetap milik kita | AI Navigation dan ProBuilder memakai Unity Companion License, tanpa biaya, berjalan lokal | Bagus |
| Ruang kueri NavMesh | NavMesh di-bake di kerangka B pada asal dunia dan tidak pernah dipindah; posisi pengguna diubah ke B, rute dihitung di B, lalu digambar lewat `BuildingRoot` | `BuildingRoot` bergeser di setiap koreksi; NavMesh yang sudah di-bake tidak ikut bergerak bersama transform | Claude |
| Bake di ponsel | Saat konten dimuat, dari mesh lantai di berkas konten | Konten dari server tidak bisa membawa `NavMeshData` Unity sebagai data biasa | Claude |
| Instalasi konten ke server | Lewat perintah admin di PC Lab (seperti `manage align`), bukan tulis dari editor lewat jaringan | Penulisan tetap hanya oleh admin; tidak membuka endpoint tulis di balik Access | Claude |

**Mengubah spesifikasi MVP.** Tiga hal di spesifikasi MVP dicabut oleh spesifikasi ini dan harus
ditandai di sana saat implementasi: bagian 3 "Geometri rute: graf titik terukur + A*, tanpa bake
Unity", bagian 2 "NavMesh" dan "anchoring tool untuk POI" sebagai di luar lingkup, dan bagian 13
"Tanpa ... AI Navigation". Kerangka koordinat (bagian 5), alur koreksi (bagian 6), penanganan galat
(bagian 9), dan log (bagian 11) tetap.

## 4. Gambaran alur

```text
PC Lab (eutopos-vps)                      Laptop, Unity Editor                     Ponsel
--------------------                      ---------------------                    ------
peta + align.json ──GET /mapcloud──────►  awan titik + lintasan kamera (B)
                                          gambar lantai (ProBuilder), POI
                                          bake NavMesh, tes Play mode
                                          ekspor navcontent.json (G)
manage navcontent ◄──(ssh, seperti
  pasang_area.sh)──
<maps>/<area>/navcontent.json ──GET /navcontent──────────────────────────────►  bake NavMesh di B,
                                                                                  rute, Sampai
```

## 5. Format konten `navcontent.json`

Satu berkas per area di `<maps>/<area_id>/navcontent.json`, kerangka G (tangan kanan, z ke atas, meter,
lantai z = 0), menggantikan `navgraph.json`.

```json
{
  "schema": 1,
  "frame": "building",
  "units": "m",
  "agent": {"radius_m": 0.25, "height_m": 1.8, "step_height_m": 0.2, "max_slope_deg": 10},
  "floor": {
    "vertices": [[0.0, 0.0, 0.0], [4.0, 0.0, 0.0], [4.0, 3.0, 0.0]],
    "triangles": [[0, 1, 2]]
  },
  "targets": [
    {"id": "T01", "name": "Pintu Lab", "x": 3.2, "y": 1.1, "z": 0.0},
    {"id": "T02", "name": "Titik uji P05", "at_point": "P05"}
  ],
  "reference_points": [{"id": "P01", "x": 1.0, "y": 0.0}]
}
```

**Dua jenis target** (keputusan Bagus, 21 Okt):
- **Bebas:** posisi (`x`, `y`, `z`) diletakkan di editor. Untuk tujuan pengguna, misalnya "Pintu Lab".
- **Terikat titik ukur:** `at_point` berisi ID titik ukur. Posisinya **diturunkan** dari
  `reference_points` (z = 0) saat konten dimuat, tidak disimpan di target. Uji lapangan T2 hanya
  memakai target jenis ini, sehingga setiap target uji punya tanda fisik di lantai dan hasilnya
  sebanding dengan protokol evaluasi spesifikasi MVP.
Satu target berisi tepat salah satu: posisi atau `at_point`.

- `agent` dibaca oleh editor dan ponsel, sehingga NavMesh di keduanya di-bake dengan pengaturan sama.
  Angka di contoh adalah nilai awal, bukan hasil ukur.
- `floor` adalah segitiga lantai saja, dalam G. Urutan titik segitiga dinyatakan berlawanan jarum
  jam bila dilihat dari atas (+z) di G.
- `targets[].id` adalah ID stabil (tidak berubah saat POI digeser atau diganti nama). Log memakai ID,
  bukan nama.
- `reference_points` adalah titik ukur meteran untuk evaluasi, **terpisah dari targets**. Pemiliknya
  tetap `reference_points.csv` lapangan; berkas ini mendapatkannya saat instalasi (bagian 7c), bukan
  disalin tangan.
- Nama berkas, nama kunci, dan angka di contoh boleh diubah pembangun selama isinya sama.

**Konversi G ke B untuk mesh.** Posisi memakai `FrameConvert.GToB` (menukar komponen kedua dan
ketiga). Penukaran sumbu membalik kiralitas, sehingga **urutan setiap segitiga harus dibalik** saat
konversi (dan saat ekspor B ke G). Tanpa itu lantai menghadap ke bawah dan bisa tidak terbaca oleh
bake. Ini wajib punya tes.

## 6. Unity Editor: ruang sunting area

**a. Impor peta.** Perintah editor mengambil `GET /mapcloud` untuk area aktif (service token yang
sama dengan aplikasi) dan menampilkan:
- awan titik peta dalam B (sudah diselaraskan dengan `align.json` di server), berwarna;
- lintasan kamera peta (posisi kamera) sebagai garis, sebagai petunjuk area yang benar-benar dilalui;
- konten `navcontent.json` yang sedang terpasang, bila ada;
- titik ukur dari `reference_points.csv` lokal (gitignored, kolom `point,x_m,y_m`, pemiliknya tetap
  berkas lapangan itu), supaya editor tidak bergantung pada konten yang sudah terpasang.

Semua hasil impor disimpan di folder yang di-gitignore. Cara menampilkan awan titik (mesh titik,
partikel, atau gizmo) diserahkan ke pembangun; yang wajib: 40.000 titik tetap lancar diputar di Scene
view.

**b. Menyunting.** Scene sunting berisi satu induk berkerangka B pada asal dunia. Di bawahnya:
- objek lantai: mesh apa pun (ProBuilder, atau impor dari Blender) pada layer khusus lantai;
- objek POI: GameObject dengan komponen penanda target (ID, nama). Posisinya adalah titik tiba;
- `NavMeshSurface` untuk bake pratinjau dengan pengaturan `agent`.

ProBuilder hanya alat; eksportir membaca mesh apa pun di layer lantai.

**c. Ekspor dan validasi.** Perintah editor menulis `navcontent.json` (G) ke folder yang di-gitignore,
setelah memeriksa:
- lantai tidak kosong; semua indeks segitiga sah;
- setiap POI berada di atas NavMesh hasil bake (jarak ke NavMesh terdekat di bawah ambang kecil, nilai
  diserahkan ke pembangun) dan bisa dicapai dari POI lain;
- ID POI unik dan tidak kosong; setiap target berisi tepat salah satu dari posisi atau `at_point`, dan
  `at_point` merujuk titik ukur yang ada;
- semua titik ukur yang dipakai uji (titik awal P1 dan target terikat) berada di atas NavMesh, supaya
  uji T2 tidak langsung gagal dengan "Posisi di luar area peta".
Ekspor menolak seluruhnya bila ada yang gagal, dengan pesan yang menyebut POI atau segitiga mana.

**d. Data tidak masuk repo.** Scene sunting yang berisi lantai dan POI area nyata, awan titik, dan
berkas ekspor berada di folder yang di-gitignore. Yang masuk repo hanya kode editor dan, bila perlu,
scene templat kosong. Ini memenuhi keputusan spesifikasi MVP bagian 3 ("koordinat gedung tidak masuk
repo publik atau APK").

## 7. Server (PR terpisah di eutopos-vps)

**a. `GET /mapcloud`.** Untuk area aktif: titik 3D peta dan posisi kamera peta, diubah ke G dengan
`align.json` versi aktif. Dilindungi sama seperti `/navgraph` (Cloudflare Access service token, di luar
`/api`). 503 bila tidak ada peta aktif, 409 bila versi aktif belum diselaraskan. Format keluaran
(misalnya PLY biner atau JSON) diserahkan ke pembangun, selama warna titik ikut.

**b. `GET /navcontent`.** Mengembalikan `{"area_id", "map_version", "content": <navcontent.json>}`.
404 bila belum ada, 503 bila tidak ada peta aktif. Menggantikan `GET /navgraph`, yang dihapus pada
rilis yang sama karena hanya ada satu klien.

**c. `python -m server.manage navcontent --area <area_id> --content <navcontent.json>
[--reference-points <reference_points.csv>]`.** Memeriksa berkas (skema, `frame`, `units`, indeks
segitiga, ID unik, angka sah), lalu memasang ke `<maps>/<area_id>/navcontent.json`. Bila CSV titik
ukur diberi, `reference_points` diisi dari CSV itu dan menimpa isi berkas. Berkas rusak ditolak tanpa
penyalinan sebagian. Layanan memakai berkas baru tanpa restart, seperti `align.json`.

**d. Alat lapangan.** Langkah pembuatan navgraph di `pa-academic/tools/lapangan/pasang_area.sh`
diganti pemasangan `navcontent.json`. `edges.csv` dan `targets.csv` pensiun.

## 8. Aplikasi ponsel

**a. Memuat konten.** Saat aplikasi mulai, `GET /navcontent` (menggantikan `FetchNavGraph`). Mesh
lantai diubah ke B, dibuat sebagai objek tersembunyi pada asal dunia, lalu NavMesh di-bake dengan
pengaturan `agent`. Waktu bake dicatat di log. Selama bake belum selesai, pilihan target nonaktif.

**b. Rute.** Posisi pengguna di B (sudah ada: `BuildingRootController.TryUserPoseB`) diproyeksikan ke
NavMesh terdekat; rute dihitung dari titik itu ke POI target. Jadwal hitung ulang sama dengan spesifikasi
MVP: setiap koreksi diterima atau pengguna bergerak > 1 m sejak perhitungan terakhir. Titik-titik rute
(dalam B) digambar di AR lewat `BuildingRoot.TransformPoint`, di ketinggian lantai.

**c. Sampai.** Tidak berubah: jarak mendatar posisi pengguna ke POI target < 1,0 m, dan tidak dalam
keadaan perlu lokalisasi ulang. Bukan collider trigger seperti MultiSet, supaya ambang tetap sama
dengan protokol evaluasi.

**d. Bila posisi pengguna di luar NavMesh** (lebih jauh dari ambang dari NavMesh terdekat): pesan
"Posisi di luar area peta" dan rute tidak digambar. Ambangnya diserahkan ke pembangun dan dicatat di log.

**e. Komponen yang berubah.**

| Komponen | Perubahan |
|---|---|
| `NavGraph` (inti) | Dihapus; diganti parser dan validator `navcontent` (inti, tanpa Unity, teruji EditMode) dan pembungkus NavMesh (Unity) |
| `RouteView` | Menggambar titik rute NavMesh, bukan simpul graf |
| `MiniMap` | Menggambar garis tepi lantai, POI, rute, dan posisi, bukan simpul dan sisi |
| `DebugPanel` dan "Saya berdiri di titik ..." | Memilih dari `reference_points`, bukan simpul graf |
| `VpsClient`, `VpsResponses` | `/navcontent` menggantikan `/navgraph` |
| `SessionLog` | `route` memuat titik rute dan panjangnya; kejadian baru `navmesh_build` (durasi, jumlah segitiga); `arrival` memakai ID target |

## 9. Play mode di editor

- Saat dijalankan di editor, sesi AR dimatikan dan kamera dikendalikan WASD + mouse pada ketinggian
  mata tetap (ketinggian pegangan ponsel, nilai awal 1,3 m) di atas lantai.
- `BuildingRoot` dianggap sudah selaras pada transformasi identitas, sehingga B = dunia.
- Konten dimuat dari `navcontent.json` hasil ekspor lokal (tanpa jaringan), atau dari server bila
  diminta. Keduanya melewati jalur muat yang sama dengan ponsel (bagian 8a).
- Rute, panah, denah mini, banner Sampai, dan log berjalan lewat kode yang sama dengan ponsel. Yang
  berbeda hanya sumber pose kamera.
- Lokalisasi dan koreksi berkala tidak berjalan di Play mode pada versi ini.

## 10. Pengujian

**Otomatis, EditMode (inti, tanpa Unity):**
- Parser `navcontent`: berkas sah terbaca; ditolak bila skema salah, indeks segitiga di luar batas,
  ID target ganda atau kosong, angka tidak sah.
- Konversi mesh G ke B dan B ke G: posisi benar, **urutan segitiga terbalik**, dan bolak-balik
  menghasilkan berkas semula.
- Ambang Sampai tetap (< 1,0 m), seperti tes yang ada.

**Otomatis, dengan NavMesh Unity (EditMode atau PlayMode, pilihan pembangun):**
- Lantai sintetis berbentuk L di-bake dari data konten: rute dari satu ujung ke ujung lain melewati
  sudut, bukan memotong.
- POI di luar lantai ditolak oleh validasi ekspor.
- Ruang kueri di B: menggeser `BuildingRoot` tidak mengubah hasil rute di B.

**Server (pytest):** `/navcontent` 200, 404, 503; `/mapcloud` 200, 409, 503; `manage navcontent`
menolak berkas rusak tanpa penyalinan sebagian dan mengisi titik ukur dari CSV.

**Perangkat (sebelum uji lapangan):** bake NavMesh dari konten di TECNO KL7 berhasil, waktu bake
tercatat.

**Lapangan:** T1 sampai T3 spesifikasi MVP bagian 12, tanpa perubahan. T2 diukur dengan meteran
**setelah** NavMesh dipakai, supaya navigasi tidak diukur dua kali dengan dua mesin berbeda.

## 11. Risiko, prasyarat, dan catatan lanjutan

| Hal | Mengapa penting | Cara cek |
|---|---|---|
| **Kerangka gedung G malam 20 Okt masih dari koordinat asumsi** | Lantai dan POI yang digambar di atas G itu bergeser bila titik diukur ulang dengan meteran | Ukur titik sungguhan dan pasang `align.json` baru sebelum menyunting konten yang akan dipakai untuk evaluasi; konten di G asumsi hanya untuk mencoba alat |
| Bake NavMesh saat runtime di ponsel | Paket mendukung runtime, tetapi belum dicoba di perangkat dan Unity 6000.3 | Spike kecil di awal: bake lantai sintetis di TECNO KL7, ukur waktu. Lolos bila bake satu lantai di bawah 3 detik (keputusan Claude). **Bila gagal**, rencana tidak diubah diam-diam: pilihan jalan keluar dibawa ke Bagus, karena kemungkinan menyentuh keputusan "koordinat gedung tidak masuk APK". Langkah 2 sampai 5 tidak bergantung pada hasil spike |
| API bake bawaan berjalan di build Android | Dokumentasi `NavMeshBuilder.BuildNavMeshData` tidak menyebut dukungan runtime di player. Karena bake langsung dari mesh (tanpa GameObject), soal lantai tersembunyi tidak muncul | Spike yang sama |
| NavMesh pada asal dunia bertumpuk dengan ruang dunia sesi AR | NavMesh hanya untuk kueri, tetapi tidak boleh terpakai komponen lain | Tidak ada `NavMeshAgent` di aplikasi; kueri selalu dengan koordinat B |
| Ketinggian lantai di G | Lantai digambar di z = 0 G, yang ditentukan oleh penyelarasan dan ketinggian pegangan ponsel | Bandingkan lintasan kamera (median tinggi sekitar 1,33 m pada peta sekarang) dengan lantai di editor |
| Awan titik jarang | Dinding dan meja cukup sebagai patokan, tetapi detailnya kasar | Lintasan kamera membantu menunjukkan area yang dilalui |

**Catatan lanjutan (bukan lingkup sekarang):** uji lokalisasi di Play mode dengan mengirim frame peta
ke `/localize` milik kita (lebih kuat dari simulasi MultiSet karena server-nya milik sendiri); lantai
otomatis dari lintasan kamera atau mesh dense; Mapper ARCore untuk skala metrik tanpa meteran.

## 12. Ringkasan riset (21 Oktober 2026)

- **MultiSet** (kode SDK 1.11.5 dan dokumentasi resmi): peta sebagai mesh `.glb` metrik di bawah
  `MapSpace`; `NavMeshSurface` di-bake di atas mesh; dokumentasi menyarankan bidang bantu bila lantai
  hasil scan tidak akurat; POI berupa collider trigger; rute dengan `NavMesh.CalculatePath`; Play mode
  memakai kamera WASD dan data simulasi rekaman ponsel. Berbayar, data di cloud mereka (opsi
  on-premise hanya Enterprise). Lisensi melarang redistribusi.
- **Immersal** (dokumentasi resmi): sampel graf (waypoint + A*) dan sampel NavMesh. Pada sampel NavMesh,
  lantai **dibangun sendiri** dengan ProBuilder atau alat 3D, memakai awan titik jarang dari portal
  sebagai patokan. Cara inilah yang diikuti spesifikasi ini.
- **Posisi rancangan ini terhadap keduanya:** pembuatan lantai mengikuti Immersal, POI sebagai
  GameObject dan tes Play mode mengikuti MultiSet, sedangkan VPS lokal, konten dari server sendiri,
  dan target uji terikat titik ukur adalah milik eutopos. Karena polanya sudah ada di industri, alat
  penyunting ini **bukan kebaruan penelitian PA**; kebaruan tetap di VPS lokal dan evaluasinya.
- **Peta kita** (`hcm-lantai-10` versi aktif, diukur 21 Okt, hanya baca): dari 38.744 titik, hanya 2
  berada di ketinggian lantai (±0,15 m); dari 32 sel 0,5 m yang dilalui kamera, tidak satu pun punya
  titik lantai. Bake langsung dari scan seperti MultiSet tidak mungkin dengan data ini.
- **Mesh dense:** COLMAP dense wajib CUDA; di worker kita tidak ada binary `colmap` dan `pycolmap`
  tanpa CUDA. FAQ COLMAP mengakui permukaan minim tekstur sulit. Ditunda.
- **ARCore** (XR Plugin 6.3, ARCore 1.48): meshing tidak didukung; deteksi bidang, point cloud, dan
  occlusion didukung.

Sumber: docs.multiset.ai (NavMesh Navigation, Navigation sample, output asset, simulation data,
on-premises), developers.immersal.com (Navigation Sample NavMesh dan Graph), colmap.github.io (tutorial,
FAQ), docs.unity3d.com (ARCore XR Plugin 6.3, AI Navigation), unity.com (Unity Companion License).

## 13. Urutan kerja (garis besar untuk rencana implementasi)

0. Prasyarat lapangan (Bagus): koordinat titik dengan meteran dan `align.json` baru (bagian 11).
1. Spike risiko: bake NavMesh runtime di ponsel dan ruang kueri B (bagian 11), dibuang setelah dijawab.
2. Inti: parser dan validator `navcontent`, konversi mesh, tes EditMode.
3. Server: `/mapcloud`, `/navcontent`, `manage navcontent`, pytest; ganti langkah di `pasang_area.sh`.
4. Editor: impor peta, scene sunting, ekspor dan validasi.
5. Aplikasi: muat konten dan bake, rute, Sampai, `RouteView`, `MiniMap`, `DebugPanel`, log; hapus
   `NavGraph` dan `/navgraph`.
6. Play mode simulator.
7. Tes perangkat, lalu uji lapangan T1 sampai T3.

## 14. Yang diserahkan ke pembangun

Cara menampilkan awan titik di editor, format keluaran `/mapcloud`, nama berkas dan kunci (selama isinya
sama dengan bagian 5), ambang "POI di atas NavMesh" dan "posisi di luar NavMesh", gaya garis rute,
struktur kelas Unity, dan apakah tes NavMesh berjalan di EditMode atau PlayMode.
