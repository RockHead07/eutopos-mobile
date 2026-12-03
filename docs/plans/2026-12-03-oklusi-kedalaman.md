# Oklusi kedalaman Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Panah rute dan penanda pin yang berada di balik benda nyata tidak digambar di atasnya, di HP yang mendukung ARCore Depth API, tanpa mengubah perilaku di HP lain.

**Architecture:** `AROcclusionManager` dipasang di kamera AR `Main.unity`, sehingga latar kamera menulis kedalaman dunia nyata ke depth buffer dan konten yang ZTest-nya normal tertutup otomatis. Keputusan status (memeriksa, aktif, tidak didukung) ada di kelas murni `Eutopos.Core.OcclusionPolicy`; `Eutopos.App.OcclusionController` membaca descriptor dan menerapkannya. Pin mendapat label yang selalu di depan dan salinan penanda x-ray (ZTest Greater).

**Tech Stack:** Unity 6000.3.14f1, Built-in Render Pipeline, AR Foundation dan ARCore XR Plugin 6.3.4, NUnit EditMode.

**Spec:** `docs/specs/2026-12-03-oklusi-kedalaman-design.md`

Status: rencana ditulis 3 Des 2026. Worktree `D:/wt/mobile-oklusi`, cabang `feat/oklusi-kedalaman` dari `main` `b6b5442`. Berkas lokal yang di-gitignore (`Assets/Eutopos/Resources/vps-token.local.json` dan `.meta`) sudah disalin Claude ke worktree; jangan dibaca atau dicetak.

## Global Constraints

- Tanpa paket baru. `Packages/` tidak berubah.
- `Assets/XR/Settings/ARCoreSettings.asset` tetap `m_Depth: 1` (Optional) dan `m_Requirement: 0`. `ProjectSettings/` tidak berubah setelah build (perubahan akhir baris saja dipulihkan dengan `git checkout`).
- `AROcclusionManager` harus ada di objek `Main Camera` di `Main.unity` (bukan ditambah saat runtime): `ARCameraBackground` mengambilnya lewat `GetComponent` di `Awake`.
- Nilai yang diminta: environment depth `EnvironmentDepthMode.Medium`, temporal smoothing `true`, `OcclusionPreferenceMode.PreferEnvironmentOcclusion`, human segmentation Disabled.
- Teks status persis: `memeriksa`, `aktif`, `tidak didukung`, dan `dimatikan` (saklar debug); baris HUD ditambah ` | oklusi <status>`.
- Logika non-tampilan di `Eutopos.Core` (`noEngineReferences: true`) dengan tes EditMode NUnit, gaya `PoiLabelTests`.
- Semua berkas teks CRLF. Komentar bahasa Indonesia, identifier Inggris. Tanpa em dash.
- Tes EditMode: `& "D:\Dev\Tools\Unity Editors\6000.3.14f1\Editor\Unity.exe" -batchmode -projectPath "D:\wt\mobile-oklusi" -runTests -testPlatform EditMode -testResults "D:\wt\mobile-oklusi\TestResults-EditMode.xml" -logFile -`
- Build: `& "D:\Dev\Tools\Unity Editors\6000.3.14f1\Editor\Unity.exe" -batchmode -quit -projectPath "D:\wt\mobile-oklusi" -buildTarget Android -executeMethod Eutopos.EditorTools.BuildAndroid.Build -logFile "D:\wt\mobile-oklusi\Logs\build.log"` menghasilkan `Builds/eutopos-mobile.apk`.
- Jangan membuka proyek di Unity Editor saat batchmode berjalan.

## Review Focus

1. HP tanpa Depth API, atau `descriptor` masih `null` sebelum subsystem jalan: tidak boleh ada exception; status `memeriksa` lalu `tidak didukung`, panah dan pin tampil seperti sebelum perubahan. Dipaku oleh tes `NullDescriptorCountsAsUnknown` (lewat `OcclusionPolicy.FromDescriptor`) dan uji Play mode Editor di Task 2.
2. Salinan x-ray berkedip saat pin TIDAK tertutup (z-fighting dengan penanda aslinya): salinan memakai mesh dan transform yang sama dengan penanda (anak dari objek yang sama), jadi kedalamannya sama dan ZTest Greater gagal. Diperiksa di Task 3 Step 3.
3. Bola cadangan (aset `MapPointer` gagal dimuat) juga harus mendapat salinan x-ray. Diperiksa di Task 3 Step 3.
4. Status tidak bolak-balik bila descriptor berubah setelah pasti. Dipaku oleh tes `FinalStateDoesNotFlap`.
5. FPS turun karena kedalaman Medium di HP kelas menengah: dicatat dari log `pose.fps` sebelum dan sesudah di Task 5; bila rata-rata turun di bawah 24, turunkan ke `Fastest` dan catat.

---

### Task 1: Kebijakan status oklusi (Core)

**Files:**
- Create: `Assets/Eutopos/Scripts/Core/OcclusionPolicy.cs` (beserta `.meta` dari Unity)
- Test: `Assets/Eutopos/Tests/EditMode/OcclusionPolicyTests.cs` (beserta `.meta`)

**Interfaces:**
- Produces (namespace `Eutopos.Core`):
  - `public enum DepthSupport { Unknown, Supported, Unsupported }`
  - `public enum OcclusionState { Checking, Active, Unsupported }`
  - `public sealed class OcclusionPolicy` dengan `OcclusionState State { get; }` (awal `Checking`), `bool UserEnabled { get; set; }` (awal `true`, saklar debug), `bool ManagerEnabled { get; }` (`State != Unsupported && UserEnabled`), `bool Update(DepthSupport support)` (true bila `State` berubah), `static string StatusText(OcclusionState state)`, `string Text { get; }` (`dimatikan` bila `!UserEnabled` dan `State != Unsupported`, selain itu `StatusText(State)`), `static DepthSupport FromDescriptor(bool hasDescriptor, int supportedValue)` (`hasDescriptor == false` menjadi `Unknown`; `supportedValue` adalah nilai int `UnityEngine.XR.ARSubsystems.Supported`: 0 Unknown, 1 Unsupported, 2 Supported; nilai lain menjadi `Unknown`).
  - `public static class FrameRate` dengan `static float Compute(int frames, float seconds)` (0 bila `seconds <= 0` atau `frames < 0`).

- [ ] **Step 1: Tulis tes yang gagal**

```csharp
[Test] StartsChecking: var p = new OcclusionPolicy(); State == Checking; ManagerEnabled == true
[Test] UnknownStaysChecking: p.Update(Unknown) == false; State == Checking; ManagerEnabled == true
[Test] SupportedBecomesActive: p.Update(Supported) == true; State == Active
[Test] UnsupportedDisablesManager: p.Update(Unsupported) == true; State == Unsupported; ManagerEnabled == false
[Test] FinalStateDoesNotFlap: Update(Supported); Update(Unsupported) == false; State == Active
                              (dan policy baru: Update(Unsupported); Update(Supported) == false; State == Unsupported)
[TestCase(Checking, "memeriksa")] [TestCase(Active, "aktif")] [TestCase(Unsupported, "tidak didukung")] StatusTextIsExact
[Test] NullDescriptorCountsAsUnknown: FromDescriptor(false, 2) == Unknown
[TestCase(0, Unknown)] [TestCase(1, Unsupported)] [TestCase(2, Supported)] [TestCase(7, Unknown)] MapsSupportedValue (hasDescriptor true)
[Test] UserSwitchTurnsManagerOff: Update(Supported); UserEnabled = false; ManagerEnabled == false; Text == "dimatikan"; UserEnabled = true; Text == "aktif"
[Test] UserSwitchDoesNotMaskUnsupported: Update(Unsupported); UserEnabled = false; Text == "tidak didukung"
[TestCase(60, 2f, 30f)] [TestCase(10, 0f, 0f)] [TestCase(-1, 1f, 0f)] FrameRateCompute (toleransi 1e-4)
```

Sebelum menulis `FromDescriptor`, pastikan nilai int enum `Supported` di paket (`Library/PackageCache/com.unity.xr.arsubsystems*` atau `com.unity.xr.arfoundation*`, cari `enum Supported`). Bila urutannya berbeda dari 0/1/2 di atas, ikuti paket dan sesuaikan TestCase, lalu tulis di laporan.

- [ ] **Step 2: Jalankan tes, pastikan gagal karena tipe belum ada**

Run: perintah tes EditMode (Global Constraints). Expected: kompilasi gagal, `OcclusionPolicy` tidak ditemukan.

- [ ] **Step 3: Implementasikan `OcclusionPolicy`, enum, dan `FrameRate` di `OcclusionPolicy.cs`**

Transisi hanya dari `Checking`; `Active` dan `Unsupported` final.

- [ ] **Step 4: Jalankan tes EditMode penuh**

Expected: semua lulus, jumlah = garis dasar + tes baru.

### Task 2: Komponen di scene dan pengendali oklusi (App)

**Files:**
- Modify: `Assets/Eutopos/Scenes/Main.unity` (hanya: komponen `AROcclusionManager` baru di `Main Camera` dan entri `m_Component`-nya)
- Create: `Assets/Eutopos/Scripts/App/OcclusionController.cs` (beserta `.meta`)
- Modify: `Assets/Eutopos/Scripts/App/AppController.cs` (`Awake`, `UpdateStatus`, `LogPose`, metode publik `ToggleOcclusion()`)
- Modify: `Assets/Eutopos/Scripts/App/DebugPanel.cs` (satu tombol `Oklusi nyala/mati` yang memanggil `app.ToggleOcclusion`, ditempatkan sebelum `Ekspor log`)

**Interfaces:**
- Consumes: Task 1 (`OcclusionPolicy`, `FrameRate`).
- Produces: `public sealed class OcclusionController : MonoBehaviour` dengan `void Init(AROcclusionManager manager, SessionLog log)`, `string StatusText { get; }` (dari `OcclusionPolicy.Text`), `bool UserEnabled { get; set; }` (meneruskan ke policy lalu menerapkan `manager.enabled = policy.ManagerEnabled` dan mencatat event `occlusion`). `manager == null` (komponen hilang) diperlakukan sebagai `tidak didukung` tanpa exception.

- [ ] **Step 1: Tambahkan `AROcclusionManager` ke `Main Camera` di `Main.unity`**

Lewat Editor atau metode batchmode sekali pakai yang tidak ikut di-commit. Nilai serial: environment depth Medium, temporal smoothing aktif, preference Prefer Environment Occlusion, human segmentation Disabled.
Periksa: `git diff --stat Assets/Eutopos/Scenes/Main.unity` hanya berisi blok komponen baru dan satu entri `m_Component`; tidak ada perubahan lain di scene.

- [ ] **Step 2: Tulis `OcclusionController`**

`Init` menyetel `requestedEnvironmentDepthMode`, `environmentDepthTemporalSmoothingRequested`, `requestedOcclusionPreferenceMode`. `Update` memanggil `policy.Update(OcclusionPolicy.FromDescriptor(manager.descriptor != null, (int)manager.descriptor.environmentDepthImageSupported))` selama `State == Checking`; saat berubah: `manager.enabled = policy.ManagerEnabled` dan `log.Write("occlusion", { "state": <Text>, "user": UserEnabled })`.

- [ ] **Step 3: Sambungkan ke `AppController`**

`Awake`: `GetComponent<AROcclusionManager>()` pada objek kamera (`cameraManager`), `AddComponent<OcclusionController>()` pada `gameObject`, lalu `Init`. `UpdateStatus` baris pertama menjadi `peta v{ver} | {inl} inlier | {age} | {track} | oklusi {occlusion.StatusText}`. `LogPose` menambah `["fps"] = FrameRate.Compute(frames sejak log pose sebelumnya, detik sejak log pose sebelumnya)` (pakai `Time.frameCount` dan `Time.realtimeSinceStartup`).

- [ ] **Step 4: Kompilasi, tes, dan uji Play mode Editor**

Run: perintah tes EditMode. Expected: lulus semua, tanpa error kompilasi.
Lalu Play mode `Main.unity` di Editor (tanpa AR) sekitar 10 detik. Expected: tidak ada exception di Console/log; status memuat `oklusi memeriksa` atau `oklusi tidak didukung`. Catat yang muncul.

### Task 3: Pin tujuan: label selalu terbaca dan penanda x-ray

**Files:**
- Create: `Assets/Eutopos/Resources/EutoposXRay.shader` (beserta `.meta`), nama shader `Eutopos/XRayTint`
- Modify: `Assets/Eutopos/Scripts/App/PoiPin.cs`

**Interfaces:**
- Consumes: tidak ada dari Task 1 atau 2.
- Produces: shader `Eutopos/XRayTint` dengan properti `_Color`; unlit, `Queue = Transparent+10`, `ZWrite Off`, `ZTest Greater`, `Blend SrcAlpha OneMinusSrcAlpha`, `Cull Back`.

- [ ] **Step 1: Tulis shader x-ray** sesuai Produces. Hanya warna, tanpa tekstur, tanpa lighting.

- [ ] **Step 2: Ubah `PoiPin`**
  - Label: satu material salinan dari `Canvas.GetDefaultCanvasMaterial()` dengan `SetInt("unity_GUIZTestMode", (int)UnityEngine.Rendering.CompareFunction.Always)`, dipasang ke `Image` latar dan `Text`.
  - Penanda: setelah `BuildMarker`, untuk setiap `MeshFilter` di bawah penanda (model `MapPointer` atau bola cadangan), buat objek anak saudara di bawah transform yang sama dengan mesh yang sama dan material `Eutopos/XRayTint`, warna `Orange` dengan alpha 0,35. Bila `Shader.Find("Eutopos/XRayTint")` null, lewati salinan dan `Debug.LogWarning` sekali.

- [ ] **Step 3: Tes EditMode dan Play mode Editor**

Run: perintah tes EditMode. Expected: lulus semua.
Play mode Editor dengan target dipilih bila memungkinkan (tanpa AR boleh tidak muncul pin; tulis apa adanya). Periksa lewat inspeksi hierarki atau log: penanda punya salinan x-ray, juga untuk jalur bola cadangan (baca kode), dan salinan berbagi transform dengan penandanya (Review Focus 2 dan 3).

### Task 4: Build APK dan pemeriksaan proyek

**Files:** tidak ada berkas sumber baru.

- [ ] **Step 1: Build** dengan perintah Build (Global Constraints). Expected: `Builds/eutopos-mobile.apk` terbentuk; log tanpa `error CS`.
- [ ] **Step 2: Pastikan shader ikut build:** cari `Eutopos/XRayTint` di log build atau di daftar shader APK; tulis buktinya.
- [ ] **Step 3: Kebersihan:** `git status --short` hanya berisi berkas di Task 1 sampai 3 dan rencana/spec; `git diff --ignore-cr-at-eol ProjectSettings/ Assets/XR/ Packages/` kosong.
- [ ] **Step 4: Laporan** `D:/wt/mobile-oklusi/LAPORAN-OKLUSI.md` (tidak di-commit), lalu berhenti. Commit hanya atas perintah Bagus, pesan gaya `feat(app): ...` tanpa atribusi AI.

### Task 5: Uji HP (Bagus, Claude memverifikasi)

- [ ] **Step 1:** Pasang APK di TECNO SPARK 30 Pro. Di titik screenshot 3 Des (pilar dekat lift), target "Lift": panah di balik pilar tidak tampil di atas pilar; penanda pin samar terlihat; label terbaca; status `oklusi aktif`. Ambil screenshot.
- [ ] **Step 2:** FPS: dengan APK baru, jalani rute yang sama dua kali, sekali oklusi nyala dan sekali dimatikan lewat panel debug (ketuk logo 5 kali), lalu ekspor log. Claude menghitung rata-rata `pose.fps` per bagian dari event `occlusion`. Bila rata-rata saat nyala di bawah 24, ulangi dengan `Fastest` (Review Focus 5).
- [ ] **Step 3:** Claude menulis hasil ke spec bagian 7 (bukti) dan keterbatasan yang teramati ke bagian 6.
