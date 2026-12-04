# Penyuntingan lantai dan POI di Unity, navigasi NavMesh: Rencana Implementasi

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Lantai dan POI disunting di Unity Editor di atas awan titik peta, dites di Play mode, dan aplikasi bernavigasi dengan NavMesh dari konten server (`/navcontent`), menggantikan graf A*.

**Architecture:** Inti tanpa Unity (`Eutopos.Core`) membaca, memvalidasi, dan menulis `navcontent.json`, mengubah mesh G ke B (dengan pembalikan urutan segitiga), dan membaca `/mapcloud` serta CSV titik ukur. `Eutopos.App` membangun NavMesh saat runtime langsung dari mesh lantai lewat `NavMeshBuilder.BuildNavMeshData` + `NavMesh.AddNavMeshData` pada asal dunia di kerangka B (tidak pernah dipindah), dan rute dihitung di B. `Eutopos.Editor` mengimpor peta, mem-bake pratinjau dengan kode yang sama, dan mengekspor konten. Play mode memakai simulator WASD dengan `BuildingRoot` identitas.

**Tech Stack:** Unity 6000.3.14f1, modul bawaan `UnityEngine.AI` (NavMeshBuilder, NavMesh), AR Foundation 6.3.4, ARCore XR Plugin 6.3.4, Input System 1.19.0, Newtonsoft Json 3.2.2, Unity Test Framework 1.6.0, ProBuilder (hanya alat sunting, versi yang ditawarkan Package Manager untuk 6000.3).

**Spec:** `docs/specs/2026-10-21-navmesh-authoring-design.md` (repo ini), dibangun di atas `docs/specs/2026-10-15-mvp-navigasi-design.md`. Server: `eutopos-vps/docs/plans/2026-10-21-navcontent-dan-mapcloud.md`.

## Global Constraints

- Unity 6000.3.14f1; versi paket yang ada tidak diubah. Perintah tes EditMode (Editor proyek ini ditutup dulu):
  `& "D:\Dev\Tools\Unity Editors\6000.3.14f1\Editor\Unity.exe" -batchmode -projectPath "D:\Dev\Projects\eutopos-mobile" -runTests -testPlatform EditMode -testResults "D:\Dev\Projects\eutopos-mobile\TestResults-EditMode.xml" -logFile -`; lolos bila `exit 0`.
- Kerangka: G (server, tangan kanan, z atas, lantai z = 0), B (Unity, `(x, y, z)_G → (x, z, y)`, `FrameConvert.GToB`). Konversi mesh G↔B **membalik urutan setiap segitiga**.
- Format `navcontent.json` skema 1 persis seperti spesifikasi bagian 5 (lihat juga Global Constraints rencana server).
- Ambang yang tidak boleh berubah: Sampai jarak mendatar < 1,0 m; hitung ulang rute bila koreksi diterima atau bergerak > 1 m; inlier >= 50; lompatan 3 m.
- Ambang baru (konstanta, bisa disetel nanti): POI dan titik ukur dianggap di atas NavMesh bila `SamplePosition` <= 0,3 m; pengguna di luar NavMesh bila > 1,0 m; spike bake lolos bila < 3 detik; ketinggian mata simulator 1,3 m.
- Tidak ada `NavMeshAgent`, `NavMeshSurface`, collider trigger POI, atau kode/aset MultiSet. Kueri NavMesh selalu memakai koordinat B.
- Koordinat gedung, awan titik, scene sunting area nyata, dan berkas ekspor hanya di folder gitignored: `/LocalData/` dan `/Assets/EutoposLocal/` (+ `.meta`). Tidak masuk repo atau APK.
- Angka di JSON dan CSV selalu `CultureInfo.InvariantCulture`.
- Mulai setelah `feat/mvp-fase-b` di-commit atas perintah Bagus; kerja di cabang `feat/navmesh` di worktree `D:/wt/`. Commit dan push hanya atas perintah Bagus; langkah "Commit" adalah titik commit yang diusulkan. Tanpa atribusi AI. Teks UI, log, dan dokumen tanpa em dash.
- Memasang APK ke ponsel butuh izin eksplisit Bagus pada saat itu.

## Review Focus

1. Urutan segitiga tidak dibalik saat G ke B: lantai menghadap ke bawah dan bake menghasilkan NavMesh kosong tanpa galat jelas. Dipatok di Task 2 (normal B ke atas) dan Task 4 (bake dari konten G tidak kosong).
2. Ekspor di laptop berlokal Indonesia menulis `0,25`: JSON rusak atau angka salah. Dipatok di Task 2 dengan `CultureInfo("id-ID")`.
3. Pengguna berdiri 0,5 m dari tepi lantai yang digambar (dekat meja): harus tetap mendapat rute dari titik NavMesh terdekat, bukan "di luar area peta". Dipatok di Task 4.
4. Konten dimuat ulang (tombol Lokalisasi memanggil ulang pengambilan): NavMesh lama bertumpuk dengan yang baru dan rute melompat. Dipatok di Task 4 (bake dua kali, jumlah titik triangulasi sama).
5. POI terikat titik ukur (`at_point`) bergeser karena CSV diperbarui, tetapi scene sunting masih menampilkan posisi lama: ekspor harus menulis `at_point`, bukan posisi. Dipatok di Task 2 (penulis tidak menulis `x,y,z` untuk target terikat) dan Task 6 (ekspor dari penanda).

---

## Fase A: inti tanpa Unity

### Task 1: `NavContent` dan `Route`

**Files:**
- Create: `Assets/Eutopos/Scripts/Core/NavContent.cs`, `Assets/Eutopos/Scripts/Core/Route.cs`
- Test: `Assets/Eutopos/Tests/EditMode/NavContentTests.cs`

**Interfaces:**
- Produces (namespace `Eutopos.Core`, `System.Numerics`):
  - `public readonly struct NavAgent { public float RadiusM, HeightM, StepHeightM, MaxSlopeDeg; public NavAgent(float radiusM, float heightM, float stepHeightM, float maxSlopeDeg) }`
  - `public sealed class NavContentTarget { public string Id { get; } public string Name { get; } public Vector3 PositionG { get; } public string AtPoint { get; } }` (`AtPoint` null untuk target bebas; untuk target terikat `PositionG = (x, y, 0)` titik ukurnya)
  - `public sealed class NavContent { public const int Schema = 1; public NavAgent Agent; public IReadOnlyList<Vector3> FloorVerticesG; public IReadOnlyList<int> FloorTriangles /* datar, panjang kelipatan 3 */; public IReadOnlyList<NavContentTarget> Targets; public IReadOnlyDictionary<string, Vector2> ReferencePoints; public static NavContent Parse(string json); public static NavContent Create(NavAgent agent, IReadOnlyList<Vector3> floorVerticesG, IReadOnlyList<int> floorTriangles, IReadOnlyList<(string id, string name, Vector3? positionG, string atPoint)> targets, IReadOnlyDictionary<string, Vector2> referencePoints); public static bool Arrived(Vector2 user, Vector2 target, float radiusM = 1.0f) }`
  - `public sealed class Route { public IReadOnlyList<Vector2> Points { get; } public float LengthM { get; } public IReadOnlyList<string> NodeIds { get; } public Route(List<Vector2> points, List<string> nodeIds = null) }` (pindahan dari `NavGraph.cs`; titik berupa `(x_B, z_B)` = `(x_G, y_G)`, sama dengan `Conv.FloorG`; `NodeIds` hanya untuk masa peralihan dan dihapus di Task 5)
- `Parse` dan `Create` menjalankan validasi yang sama; galat berupa `FormatException` dengan alasan pertama.

- [ ] **Step 1: Tulis tes yang gagal**

```csharp
const string Good = @"{""schema"":1,""frame"":""building"",""units"":""m"",
 ""agent"":{""radius_m"":0.25,""height_m"":1.8,""step_height_m"":0.2,""max_slope_deg"":10},
 ""floor"":{""vertices"":[[0,0,0],[4,0,0],[4,3,0],[0,3,0]],""triangles"":[[0,1,2],[0,2,3]]},
 ""targets"":[{""id"":""T01"",""name"":""Pintu Lab"",""x"":3.2,""y"":1.1,""z"":0},
              {""id"":""T02"",""name"":""Uji P02"",""at_point"":""P02""}],
 ""reference_points"":[{""id"":""P01"",""x"":1,""y"":0.5},{""id"":""P02"",""x"":3,""y"":2.5}]}";

[Test] public void ParseReadsAgentFloorTargetsAndPoints()
{
    var c = NavContent.Parse(Good);
    Assert.That(c.Agent.RadiusM, Is.EqualTo(0.25f));
    Assert.That(c.FloorVerticesG.Count, Is.EqualTo(4));
    Assert.That(c.FloorTriangles, Is.EqualTo(new[] { 0, 1, 2, 0, 2, 3 }));
    Assert.That(c.Targets[0].AtPoint, Is.Null);
    Assert.That(c.Targets[0].PositionG, Is.EqualTo(new Vector3(3.2f, 1.1f, 0f)));
    Assert.That(c.Targets[1].AtPoint, Is.EqualTo("P02"));
    Assert.That(c.Targets[1].PositionG, Is.EqualTo(new Vector3(3f, 2.5f, 0f)));
    Assert.That(c.ReferencePoints["P01"], Is.EqualTo(new Vector2(1f, 0.5f)));
}

[TestCase(@"""schema"":1", @"""schema"":2", "schema")]
[TestCase(@"""frame"":""building""", @"""frame"":""model""", "frame")]
[TestCase(@"""radius_m"":0.25", @"""radius_m"":0", "radius_m")]
[TestCase(@"[[0,1,2],[0,2,3]]", @"[[0,1,9],[0,2,3]]", "indeks")]
[TestCase(@"[[0,1,2],[0,2,3]]", @"[[0,0,1],[0,2,3]]", "sama")]
[TestCase(@"[[0,1,2],[0,2,3]]", @"[]", "triangles")]
[TestCase(@"[4,0,0]", @"[4,0]", "vertices")]
[TestCase(@"""id"":""T02""", @"""id"":""T01""", "ganda")]
[TestCase(@"""at_point"":""P02""", @"""at_point"":""P09""", "P09")]
[TestCase(@"""at_point"":""P02""", @"""at_point"":""P02"",""x"":1", "salah satu")]
public void ParseRejectsWithReason(string from, string to, string words)
{
    var e = Assert.Throws<FormatException>(() => NavContent.Parse(Good.Replace(from, to)));
    StringAssert.Contains(words, e.Message);
}

[Test] public void ArrivalUsesAStrictRadius()  // pindahan dari NavGraphTests
{
    Assert.That(NavContent.Arrived(new Vector2(0.99f, 0), Vector2.Zero), Is.True);
    Assert.That(NavContent.Arrived(new Vector2(1.0f, 0), Vector2.Zero), Is.False);
}

[Test] public void RouteLengthIsTheSumOfSegments()  // new Route([(0,0),(3,0),(3,4)]).LengthM == 7
```

- [ ] **Step 2: Jalankan, pastikan gagal.** Run: perintah tes EditMode (Global Constraints). Expected: kompilasi gagal, `NavContent` tidak ditemukan.
- [ ] **Step 3: Tulis `NavContent.cs` dan pindahkan `Route` ke `Route.cs`.** Parse dengan `JObject` (Newtonsoft, sudah direferensikan `Eutopos.Core`). `NavGraph.cs` tetap ada sampai Task 5 dan memakai `Route` dari berkas barunya tanpa perubahan perilaku, jadi `AppController` dan `NavGraphTests` tetap terkompilasi.
- [ ] **Step 4: Jalankan, pastikan lolos.** Expected: `exit 0`, semua tes lama dan baru Passed.
- [ ] **Step 5: Commit (titik commit yang diusulkan)**

```bash
git add Assets/Eutopos/Scripts/Core Assets/Eutopos/Tests/EditMode
git commit -m "feat(core): parse and validate navcontent with free and point-bound targets"
```

### Task 2: Konversi mesh, penulis JSON, CSV titik ukur, dan `/mapcloud`

**Files:**
- Create: `Assets/Eutopos/Scripts/Core/MeshFrames.cs`, `NavContentJson.cs`, `ReferencePointsCsv.cs`, `MapCloud.cs` (semua di `Scripts/Core`)
- Test: `Assets/Eutopos/Tests/EditMode/MeshFramesTests.cs`, `NavContentJsonTests.cs`

**Interfaces:**
- Consumes: `NavContent`, `FrameConvert.GToB`, `FrameConvert.BToG`.
- Produces:
  - `public static class MeshFrames { public static (Vector3[] vertices, int[] triangles) ToB(IReadOnlyList<Vector3> verticesG, IReadOnlyList<int> triangles); public static (Vector3[] vertices, int[] triangles) ToG(IReadOnlyList<Vector3> verticesB, IReadOnlyList<int> triangles) }`
  - `public static class NavContentJson { public static string Write(NavContent c) }` (target terikat ditulis hanya `id`, `name`, `at_point`)
  - `public static class ReferencePointsCsv { public static Dictionary<string, Vector2> Parse(string text) }` (kolom `point,x_m,y_m`, BOM diabaikan, `FormatException` memuat nomor baris)
  - `public sealed class MapCloud { public Vector3[] PositionsG; public byte[] ColorsRgb /* 3 per titik */; public Vector3[] CamerasG; public static MapCloud Parse(string json) }` (bentuk jawaban `/mapcloud` di rencana server Task 3)

- [ ] **Step 1: Tulis tes yang gagal**

```csharp
[Test] public void ToBSwapsAxesAndFlipsWindingSoTheFloorFacesUp()
{
    var (v, t) = MeshFrames.ToB(new[] { new Vector3(0,0,0), new Vector3(1,0,0), new Vector3(0,1,0) }, new[] { 0, 1, 2 });
    Assert.That(v, Is.EqualTo(new[] { new Vector3(0,0,0), new Vector3(1,0,0), new Vector3(0,0,1) }));
    var n = Vector3.Cross(v[t[1]] - v[t[0]], v[t[2]] - v[t[0]]);   // konvensi Unity: depan = searah jarum jam
    Assert.That(n.Y, Is.GreaterThan(0f));
}

[Test] public void ToGUndoesToB()  // ToG(ToB(x)) mengembalikan titik dan segitiga semula

[Test] public void WriteThenParseRoundTrips()
{
    var c = NavContent.Parse(NavContentTests.Good);
    var again = NavContent.Parse(NavContentJson.Write(c));
    Assert.That(again.FloorTriangles, Is.EqualTo(c.FloorTriangles));
    Assert.That(again.Targets[1].AtPoint, Is.EqualTo("P02"));
    Assert.That(again.Targets[0].PositionG, Is.EqualTo(c.Targets[0].PositionG));
}

[Test] public void WriteDoesNotStorePositionsForPointBoundTargets()
    // StringAssert.DoesNotContain pada objek T02: tidak ada kunci "x"

[Test] public void WriteUsesDotDecimalsUnderIndonesianCulture()
{
    var old = CultureInfo.CurrentCulture;
    try { CultureInfo.CurrentCulture = new CultureInfo("id-ID");
          var s = NavContentJson.Write(NavContent.Parse(NavContentTests.Good));
          StringAssert.Contains("0.25", s); StringAssert.DoesNotContain("0,25", s); }
    finally { CultureInfo.CurrentCulture = old; }
}

[Test] public void CsvReadsPointsAndIgnoresTheBom()  // "\uFEFFpoint,x_m,y_m\nP01,1.0,0.5\n" -> P01 = (1, 0.5)
[Test] public void CsvCommaDecimalNamesTheLine()     // "point,x_m,y_m\nP01,1,5,0.5\n" -> FormatException memuat "baris 2"
[Test] public void MapCloudParsesPointsColorsAndCameras()
    // {"points":[[1,2,3,255,0,10]],"cameras":[[0,0,1.3]]} -> PositionsG[0]=(1,2,3), ColorsRgb={255,0,10}, CamerasG[0]=(0,0,1.3)
```

`NavContentTests.Good` dijadikan `internal const` supaya dipakai bersama.

- [ ] **Step 2: Jalankan, pastikan gagal.** Expected: kompilasi gagal, `MeshFrames` tidak ditemukan.
- [ ] **Step 3: Tulis keempat berkas.** `Write` memakai `JObject` (Newtonsoft menulis angka invariant); ponytail: tanpa format cantik selain `Formatting.Indented`.
- [ ] **Step 4: Jalankan, pastikan lolos.** Expected: `exit 0`.
- [ ] **Step 5: Commit (titik commit yang diusulkan)**

```bash
git add Assets/Eutopos/Scripts/Core Assets/Eutopos/Tests/EditMode
git commit -m "feat(core): convert floor meshes between frames and read map cloud and reference points"
```

## Fase B: NavMesh

### Task 3: Spike bake NavMesh di ponsel (dibuang setelah dijawab)

Menjawab dua pertanyaan spesifikasi bagian 11 sebelum Task 4: apakah `NavMeshBuilder.BuildNavMeshData` + `NavMesh.AddNavMeshData` berjalan di build Android IL2CPP pada TECNO KL7, dan berapa lama.

**Files (tidak di-commit):** `Assets/EutoposSpike/NavMeshSpike.cs` dan scene `Assets/EutoposSpike/Spike.unity`.

- [ ] **Step 1:** `NavMeshSpike.Start()` membuat mesh lantai berbentuk L di B (persegi 0..6 x 0..2 dan 4..6 x 2..6 pada Y = 0, urutan searah jarum jam dari atas), `NavMesh.CreateSettings()` dengan radius 0,25, tinggi 1,8, step 0,2, slope 10, satu `NavMeshBuildSource` (`shape = Mesh`, `sourceObject = mesh`, `transform = Matrix4x4.identity`), `BuildNavMeshData`, `AddNavMeshData`, lalu `CalculatePath` dari (1, 0, 1) ke (5, 0, 5). Cetak `NAVSPIKE ok=<bool> ms=<waktu bake> corners=<n> status=<status>`.
- [ ] **Step 2:** Jalankan di Play mode editor. Expected: `NAVSPIKE ok=True ... corners>=3 status=PathComplete`.
- [ ] **Step 3:** Build APK dengan scene spike saja (`Eutopos.EditorTools.BuildAndroid.Build` dengan daftar scene sementara). **Minta izin Bagus sebelum `adb install`.** Lalu `adb logcat -s Unity | findstr NAVSPIKE`.
- [ ] **Step 4: Gerbang keputusan.** Lolos bila `ok=True`, `status=PathComplete`, dan `ms < 3000`. Catat angkanya di tabel risiko spesifikasi bagian 11. **Bila gagal, berhenti dan bawa pilihan ke Bagus** (spesifikasi bagian 11); jangan mengganti pendekatan diam-diam.
- [ ] **Step 5:** Hapus `Assets/EutoposSpike/` dan kembalikan daftar scene build. `git status` tidak boleh menampilkan sisa spike.

### Task 4: `NavMeshNav` (bake runtime, rute, pengecekan konten)

**Files:**
- Create: `Assets/Eutopos/Scripts/App/NavMeshNav.cs`, `Assets/Eutopos/Scripts/App/NavContentChecks.cs`
- Create: `Assets/Eutopos/Tests/EditModeApp/Eutopos.App.Tests.asmdef`, `NavMeshNavTests.cs`

**Interfaces:**
- Consumes: `NavContent`, `MeshFrames.ToB`, `FrameConvert.GToB`, `Route`.
- Produces (namespace `Eutopos.App`):
  - `public enum PlanStatus { Ok, OffMesh, Unreachable }`
  - `public sealed class NavMeshNav : IDisposable { public const float OnMeshM = 0.3f, UserSnapM = 1.0f; public int TriangleCount { get; } public static NavMeshNav Build(NavContent content, out float bakeMs) /* null bila bake gagal; selalu menghapus NavMesh dari Build sebelumnya */; public bool IsOnMesh(System.Numerics.Vector3 positionG, float maxM = OnMeshM); public PlanStatus Plan(System.Numerics.Vector2 userFloor, System.Numerics.Vector3 targetG, out Route route); public void Dispose() /* RemoveNavMeshData + RemoveSettings */ }`
  - `public static class NavContentChecks { public static List<string> Check(NavContent content, NavMeshNav nav) }` (pesan memuat ID: target atau titik ukur di luar NavMesh, target tak terjangkau dari titik ukur pertama)
- `userFloor` berupa `(x_B, z_B)` seperti `Conv.FloorG`; kueri di B pada Y = 0 dengan `NavMeshQueryFilter { agentTypeID = settings.agentTypeID, areaMask = NavMesh.AllAreas }`. Titik rute = sudut `NavMeshPath` sebagai `(x, z)`.
- Asmdef `Eutopos.App.Tests`: referensi `Eutopos.App`, `Eutopos.Core`, `UnityEngine.TestRunner`, `UnityEditor.TestRunner`; `includePlatforms: ["Editor"]`; `precompiledReferences: ["nunit.framework.dll", "Newtonsoft.Json.dll"]`; `defineConstraints: ["UNITY_INCLUDE_TESTS"]`.

- [ ] **Step 1: Tulis tes yang gagal**

Konten uji dibuat dengan `NavContent.Create` dalam G: lantai L (persegi 0..6 x 0..2 dan 4..6 x 2..6), plus pulau terpisah 10..12 x 0..2; titik ukur P01 (1, 1) dan P02 (5, 5); target T01 bebas (5, 5, 0) dan T09 bebas (11, 1, 0). `[TearDown]` memanggil `Dispose`.

```csharp
[Test] public void RouteTurnsTheCornerInsideTheFloor()
{
    var nav = NavMeshNav.Build(L, out _);
    Assert.That(nav.Plan(new Vector2(1, 1), new Vector3(5, 5, 0), out var r), Is.EqualTo(PlanStatus.Ok));
    Assert.That(r.Points.Count, Is.GreaterThanOrEqualTo(3));
    foreach (var p in r.Points) Assert.That(InsideL(p, margin: 0.01f), Is.True, p.ToString());
}
[Test] public void UserHalfAMetreOffTheFloorStillGetsARoute()   // Plan((1, 2.5), ...) == Ok
[Test] public void UserTwoMetresOffTheFloorIsOffMesh()          // Plan((1, 4), ...) == OffMesh, route null
[Test] public void TargetOnAnIslandIsUnreachable()              // Plan((1, 1), (11, 1, 0)) == Unreachable
[Test] public void BuildingTwiceDoesNotStackNavMeshes()
{
    NavMeshNav.Build(L, out _);
    int once = NavMesh.CalculateTriangulation().vertices.Length;
    nav = NavMeshNav.Build(L, out _);
    Assert.That(NavMesh.CalculateTriangulation().vertices.Length, Is.EqualTo(once));
}
[Test] public void ContentFromTheGFrameBakesANonEmptyNavMesh()   // TriangleCount > 0 (Review Focus 1)
[Test] public void ChecksNameTargetsAndPointsOffTheFloor()      // titik ukur P03 (1, 4) -> pesan memuat "P03"
[Test] public void ChecksNameUnreachableTargets()               // T09 -> pesan memuat "T09"
[Test] public void ChecksPassForGoodContent()                   // konten tanpa pulau -> daftar kosong
```

- [ ] **Step 2: Jalankan, pastikan gagal.** Expected: kompilasi gagal, `NavMeshNav` tidak ditemukan.
- [ ] **Step 3: Tulis `NavMeshNav.cs` dan `NavContentChecks.cs`** dengan pendekatan Task 3 (sudah terbukti). Bounds = batas titik lantai B ditambah 1 m. Ponytail: satu NavMesh aktif dalam satu waktu (field statis instans terakhir), cukup untuk satu area.
- [ ] **Step 4: Jalankan, pastikan lolos.** Expected: `exit 0`, tes `Eutopos.App.Tests` dan `Eutopos.Core.Tests` Passed.
- [ ] **Step 5: Commit (titik commit yang diusulkan)**

```bash
git add Assets/Eutopos/Scripts/App/NavMeshNav.cs* Assets/Eutopos/Scripts/App/NavContentChecks.cs* Assets/Eutopos/Tests/EditModeApp
git commit -m "feat(app): bake a NavMesh at runtime from navcontent and plan routes in the building frame"
```

### Task 5: Aplikasi memakai `/navcontent` dan NavMesh

Prasyarat untuk uji di ponsel: rencana server Task 1 sudah ter-deploy. Untuk kompilasi dan tes tidak perlu.

**Files:**
- Modify: `Scripts/Core/VpsResponses.cs` (`NavContentResult`, `ParseNavContent` menggantikan `NavGraphResult`, `ParseNavGraph`)
- Modify: `Scripts/App/VpsClient.cs` (`FetchNavContent` ke `/navcontent`)
- Modify: `Scripts/App/AppController.cs`, `AppController.Navigation.cs`, `MiniMap.cs`, `DebugPanel.cs`, `RouteView.cs` (hanya komentar bila tak perlu)
- Delete: `Scripts/Core/NavGraph.cs`, `Tests/EditMode/NavGraphTests.cs`; hapus `Route.NodeIds` dan parameter `nodeIds`
- Modify: `Tests/EditMode/VpsResponsesTests.cs`
- Modify: `docs/specs/2026-10-15-mvp-navigasi-design.md` (tandai bagian 2, 3 baris "Geometri rute", 7, dan 13 sebagai dicabut oleh spesifikasi 2026-10-21), `docs/field/2026-10-mvp-uji-lapangan.md` (T2 memakai target terikat titik ukur)

**Interfaces:**
- Consumes: `NavMeshNav`, `PlanStatus`, `NavContent`, `Route`.
- Produces: `public sealed class NavContentResult { public VpsStatus Status; public NavContent Content; public string AreaId; public int? MapVersion; public string Detail; }`; `public static NavContentResult ParseNavContent(long httpCode, string body, bool connectionError)`; di `AppController`: `void ApplyContent(NavContent content, string source)` (satu jalur muat untuk server dan simulator, dipakai Task 7).

- [ ] **Step 1: Tulis tes yang gagal (`VpsResponsesTests`)**

```csharp
[Test] public void NavContentOkIsParsed()            // 200 {"area_id":"a","map_version":3,"content":<Good>} -> Ok, Content.Targets.Count == 2, MapVersion == 3
[Test] public void NavContentMissingIsNotFound()     // 404 -> NotFound
[Test] public void NavContentRedirectIsUnauthorized() // 302 -> Unauthorized (perilaku Common yang sama dengan navgraph)
[Test] public void BrokenNavContentNamesTheReason()  // 200 dengan triangles [] -> ServerError, Detail memuat "triangles"
```

Tes `ParseNavGraph` lama dihapus bersama `NavGraphTests.cs`.

- [ ] **Step 2: Jalankan, pastikan gagal.** Expected: kompilasi gagal, `ParseNavContent` tidak ditemukan.
- [ ] **Step 3: Migrasi kode aplikasi.**
  - `ApplyContent`: `NavMeshNav.Build` (dispose yang lama), log `navmesh_build` `{source, ok, ms, triangles}`, pilihan target dari `Content.Targets`; selama bake belum berhasil target nonaktif dengan pesan "Konten navigasi gagal dimuat".
  - `Replan` dan `UpdateNavigation`: `nav.Plan(Conv.FloorG(posB), target.PositionG, out route)`. `OffMesh` memberi pesan "Posisi di luar area peta" dan rute dikosongkan; `Unreachable` memberi "Target tidak terjangkau dari posisi ini". Sampai memakai `NavContent.Arrived(user, (target.PositionG.X, target.PositionG.Y))`.
  - Log `route` `{target, status, points, length_m}`; `arrival` `{target, at_point, app_distance_m, duration_s, corrections_accepted}`.
  - `MiniMap.Draw(NavContent content, Route route, NumV2? user, float yawB)`: tepi luar lantai (sisi segitiga yang dipakai tepat satu segitiga) abu, target titik putih, rute biru, pengguna seperti sekarang. Batas skala dari titik lantai.
  - `DebugPanel` dan `MarkGroundTruth`: memilih dari `Content.ReferencePoints`; teks "Belum ada konten atau belum ada posisi".
  - Pesan `NotFound` menjadi "Konten navigasi belum dipasang; target nonaktif".
- [ ] **Step 4: Jalankan tes dan build.** Run: perintah tes EditMode, Expected `exit 0`. Lalu build Android (`Eutopos.EditorTools.BuildAndroid.Build`, perintah di rencana 2026-10-15 Task 7), Expected: `Builds/eutopos-mobile.apk` terbuat tanpa galat kompilasi. `grep -rn "NavGraph" Assets/Eutopos` Expected: kosong.
- [ ] **Step 5: Commit (titik commit yang diusulkan)**

```bash
git add -A Assets/Eutopos docs
git commit -m "feat(app): navigate on a NavMesh from /navcontent and retire the route graph"
```

## Fase C: editor

### Task 6: Ruang sunting area di editor

**Files:**
- Create: `Assets/Eutopos/Scripts/App/NavTargetMarker.cs`, `Assets/Eutopos/Scripts/App/NavMeshGizmo.cs`
- Create: `Assets/Eutopos/Editor/AreaWorkspace.cs`
- Modify: `Assets/Eutopos/Editor/Eutopos.Editor.asmdef` (tambah referensi `Eutopos.App`, `Eutopos.Core`)
- Modify: `.gitignore` (tambah `/LocalData/`, `/Assets/EutoposLocal/`, `/Assets/EutoposLocal.meta`)

**Interfaces:**
- Consumes: `VpsConfig.Load`, `MapCloud.Parse`, `ReferencePointsCsv.Parse`, `MeshFrames`, `NavContent.Create`, `NavContentJson.Write`, `NavMeshNav.Build`, `NavContentChecks.Check`.
- Produces:
  - `public sealed class NavTargetMarker : MonoBehaviour { public string Id; public string DisplayName; public string AtPoint; }`
  - `public sealed class NavMeshGizmo : MonoBehaviour` (menggambar `NavMesh.CalculateTriangulation()` di `OnDrawGizmos`, berlaku di editor dan Play mode)
  - Menu `Eutopos/Area/Impor peta dari server`, `Eutopos/Area/Pilih reference_points.csv`, `Eutopos/Area/Bake pratinjau`, `Eutopos/Area/Ekspor navcontent`.
  - Susunan scene: `AreaRoot` (identitas, kerangka B) dengan anak `MapCloud`, `CameraPath`, `ReferencePoints`, `Floor`, `Targets`. Lantai = semua `MeshFilter` di bawah `Floor`; target = semua `NavTargetMarker` di bawah `Targets`.
  - Ekspor ke `LocalData/<area_id>/navcontent.json`; aset awan titik di `Assets/EutoposLocal/<area_id>/`.

**Ruling:** spesifikasi bagian 6b menyebut lantai pada "layer khusus". Rencana memakai anak `AreaRoot/Floor`, supaya tidak perlu mengubah pengaturan layer proyek. Isinya sama: mesh apa pun di bawahnya menjadi lantai.

- [ ] **Step 1: Tulis tes yang gagal untuk logika ekspor**

Logika yang bisa salah dipisah ke fungsi statis di `AreaWorkspace` (kelas `internal static class AreaExport` di berkas yang sama, diuji lewat asmdef tes editor baru `Assets/Eutopos/Tests/EditModeEditor/Eutopos.Editor.Tests.asmdef` yang mereferensikan `Eutopos.Editor`, `Eutopos.App`, `Eutopos.Core`):

```csharp
[Test] public void ExportWritesAtPointForBoundMarkersNotTheirPosition()
    // penanda AtPoint="P02" diletakkan di (9, 0, 9) B -> konten T: AtPoint "P02", PositionG (3, 2.5, 0) dari CSV
[Test] public void ExportConvertsFloorFromBToG()
    // satu quad di bawah Floor pada Y_B = 0 -> FloorVerticesG z == 0, dan ContentFromTheGFrameBakesANonEmptyNavMesh berlaku
[Test] public void ExportRefusesWhenChecksFail()
    // penanda bebas di luar lantai -> tidak ada berkas ditulis, pesan memuat ID penanda
```

`AreaExport.Build(Transform areaRoot, NavAgent agent, IReadOnlyDictionary<string, System.Numerics.Vector2> points, out List<string> errors) -> NavContent` (null bila ada galat).

- [ ] **Step 2: Jalankan, pastikan gagal.** Expected: kompilasi gagal, `AreaExport` tidak ditemukan.
- [ ] **Step 3: Tulis berkasnya.**
  - Impor: `UnityWebRequest` ke `<base_url>/mapcloud` dengan header service token dari `VpsConfig`; awan titik sebagai mesh `MeshTopology.Points` berwarna vertex (cara tampil diserahkan ke pembangun, syarat: 40.000 titik lancar diputar); lintasan kamera sebagai `LineRenderer`. Galat 409 ditampilkan "Peta aktif belum diselaraskan".
  - Penanda titik ukur dibuat dari CSV terpilih (path disimpan di `EditorPrefs`); penanda `AtPoint` di-snap ke titik ukurnya setiap impor dan ekspor.
  - Bake pratinjau memakai `NavMeshNav.Build` dari hasil `AreaExport.Build` tanpa validasi navmesh, lalu `NavMeshGizmo` menampilkan hasilnya.
  - Ekspor menjalankan `NavContentChecks`, menulis berkas hanya bila tanpa galat, dan menampilkan galat di Console.
- [ ] **Step 4: Jalankan, pastikan lolos.** Expected: `exit 0`. Lalu manual di editor dengan peta `hcm-lantai-10`: impor menampilkan awan titik dan lintasan kamera, gambar satu lantai ProBuilder, bake pratinjau tampil biru, ekspor menulis `LocalData/hcm-lantai-10/navcontent.json`. `git status` Expected: tidak ada berkas di `LocalData/` atau `Assets/EutoposLocal/` yang terlacak.
- [ ] **Step 5: Commit (titik commit yang diusulkan)**

```bash
git add .gitignore Assets/Eutopos/Editor Assets/Eutopos/Scripts/App/NavTargetMarker.cs* Assets/Eutopos/Scripts/App/NavMeshGizmo.cs* Assets/Eutopos/Tests/EditModeEditor
git commit -m "feat(editor): area workspace to import the map, draw the floor, place targets and export navcontent"
```

### Task 7: Simulator Play mode

**Files:**
- Create: `Assets/Eutopos/Scripts/App/EditorSimulator.cs`
- Modify: `Scripts/App/AppController.cs` (aktifkan simulator bila `Application.isEditor`), `Scripts/App/BuildingRootController.cs` (`AlignIdentity()`)

**Interfaces:**
- Consumes: `AppController.ApplyContent`, `NavContent.Parse`.
- Produces: `public void AlignIdentity()` di `BuildingRootController` (`HasAlignment = true`, `BuildingRoot` di asal dengan rotasi identitas, tanpa anchor); `public sealed class EditorSimulator : MonoBehaviour` (WASD bergerak di bidang mendatar, tombol kanan mouse + gerak untuk menoleh, ketinggian mata 1,3 m, mulai di titik ukur pertama bila ada).

- [ ] **Step 1:** Di editor, `AppController.Awake` menambahkan `EditorSimulator`, mematikan `TrackedPoseDriver` kamera, memanggil `rootCtl.AlignIdentity()`, dan menandai `needsRelocalize = false`. Koreksi tidak dijalankan (tombol Lokalisasi menampilkan "Simulator: lokalisasi nonaktif").
- [ ] **Step 2:** Konten dimuat dari `LocalData/*/navcontent.json` terbaru (berdasarkan waktu ubah) lewat `ApplyContent(content, "local")`; bila tidak ada, jalur server biasa (`FetchNavContent`).
- [ ] **Step 3: Verifikasi manual.** Play mode dengan konten Task 6: pilih target, Mulai, jalan dengan WASD ke target. Expected: rute dan panah tampil, denah mini bergerak, banner "Sampai di ..." muncul saat jarak < 1,0 m, dan log berisi `navmesh_build`, `route`, `arrival`. Berjalan ke luar lantai lebih dari 1 m. Expected: pesan "Posisi di luar area peta". Console tanpa galat merah.
- [ ] **Step 4:** Tes EditMode tetap lolos (perintah di Global Constraints), Expected `exit 0`. Build Android tetap jalan (simulator tidak aktif di ponsel: cek log `session_start` di ponsel nanti tidak memuat `simulator`).
- [ ] **Step 5: Commit (titik commit yang diusulkan)**

```bash
git add Assets/Eutopos/Scripts/App
git commit -m "feat(app): Play mode simulator that walks the route with the same navigation code"
```

## Fase D: ponsel dan lapangan

### Task 8: Uji perangkat dan lapangan

Prasyarat: rencana server Task 1 sampai 3 ter-deploy (tidak saat uji lapangan atau pembangunan peta berjalan), koordinat titik ukur hasil meteran sungguhan dan `align.json` baru terpasang (spesifikasi bagian 11), konten diekspor dari editor di atas penyelarasan itu dan dipasang dengan `pasang_area.sh`.

- [ ] **Step 1:** Build APK, **minta izin Bagus**, pasang. Expected: log `navmesh_build` dengan `ok: true` dan `ms` < 3000.
- [ ] **Step 2:** T1 sampai T3 sesuai `docs/field/2026-10-mvp-uji-lapangan.md` (sudah diperbarui di Task 5). T2 hanya ke target terikat titik ukur, minimal 3 kali per pasangan, jarak sebenarnya diukur dengan meteran.
- [ ] **Step 3:** Setelah APK baru terpasang dan T2 berjalan, jalankan rencana server Task 4 (pensiunkan `/navgraph`).
- [ ] **Step 4:** Perbarui tabel risiko spesifikasi bagian 11 dengan hasil nyata (waktu bake, kejadian di luar NavMesh, jumlah Sampai yang sah).
