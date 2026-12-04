using System;
using System.Collections.Generic;
using System.IO;
using Eutopos.App;
using Eutopos.Core;
using UnityEditor;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.Rendering;
using NumV2 = System.Numerics.Vector2;
using NumV3 = System.Numerics.Vector3;
using Object = UnityEngine.Object;

namespace Eutopos.EditorTools
{
    /// <summary>
    /// Konten dari scene sunting: lantai = semua MeshFilter di bawah AreaRoot/Floor, target = semua
    /// NavTargetMarker di bawah AreaRoot/Targets. AreaRoot adalah kerangka B (spesifikasi 2026-10-21 bagian 6).
    /// </summary>
    public static class AreaExport
    {
        /// <summary>Null bila ada galat; check = false melewati pemeriksaan NavMesh (untuk bake pratinjau).</summary>
        public static NavContent Build(Transform areaRoot, NavAgent agent, IReadOnlyDictionary<string, NumV2> points,
            out List<string> errors, bool check = true)
        {
            errors = new List<string>();
            var verts = new List<NumV3>();
            var tris = new List<int>();
            var floor = areaRoot.Find("Floor");
            if (floor != null)
                foreach (var mf in floor.GetComponentsInChildren<MeshFilter>())
                {
                    if (mf.sharedMesh == null) continue;
                    int b = verts.Count;
                    foreach (var v in mf.sharedMesh.vertices)
                        verts.Add(Conv.ToNum(areaRoot.InverseTransformPoint(mf.transform.TransformPoint(v))));
                    foreach (var i in mf.sharedMesh.triangles) tris.Add(b + i);
                }

            var targets = new List<(string, string, NumV3?, string)>();
            var markers = areaRoot.Find("Targets");
            if (markers != null)
                foreach (var m in markers.GetComponentsInChildren<NavTargetMarker>())
                {
                    if (!string.IsNullOrEmpty(m.AtPoint)) targets.Add((m.Id, m.DisplayName, null, m.AtPoint));
                    else targets.Add((m.Id, m.DisplayName, FrameConvert.BToG(Conv.ToNum(areaRoot.InverseTransformPoint(m.transform.position))), null));
                }

            NavContent content;
            try
            {
                var (vg, tg) = MeshFrames.ToG(verts, tris);
                content = NavContent.Create(agent, vg, tg, targets, points);
            }
            catch (FormatException e)
            {
                errors.Add(e.Message);
                return null;
            }
            if (!check) return content;

            using (var nav = NavMeshNav.Build(content, out _))
            {
                if (nav == null) errors.Add("bake NavMesh gagal: lantai kosong atau terlalu kecil untuk agen");
                else errors.AddRange(NavContentChecks.Check(content, nav));
            }
            return errors.Count == 0 ? content : null;
        }
    }

    /// <summary>Menu Eutopos/Area: impor peta, pilih titik ukur, bake pratinjau, ekspor navcontent.</summary>
    public static class AreaWorkspace
    {
        const string CsvPref = "Eutopos.ReferencePointsCsv", AreaPref = "Eutopos.AreaId";
        static readonly NavAgent Agent = new NavAgent(0.25f, 1.8f, 0.2f, 10f); // nilai awal spesifikasi bagian 5
        static NavMeshNav preview;

        static string ProjectRoot => Path.GetDirectoryName(Application.dataPath);

        [MenuItem("Eutopos/Area/Impor peta dari server")]
        static void ImportMap()
        {
            var config = VpsConfig.Load(out var err);
            if (config == null) { Debug.LogError(err); return; }
            string body;
            using (var req = UnityWebRequest.Get(config.BaseUrl + "/mapcloud"))
            {
                req.redirectLimit = 0;
                req.SetRequestHeader("CF-Access-Client-Id", config.ClientId);
                req.SetRequestHeader("CF-Access-Client-Secret", config.ClientSecret);
                var op = req.SendWebRequest();
                while (!op.isDone) EditorUtility.DisplayProgressBar("eutopos", "Mengambil /mapcloud", req.downloadProgress);
                EditorUtility.ClearProgressBar();
                if (req.responseCode == 409) { Debug.LogError("Peta aktif belum diselaraskan (align.json belum dipasang)"); return; }
                if (req.responseCode != 200) { Debug.LogError($"/mapcloud gagal: HTTP {req.responseCode} {req.error}"); return; }
                body = req.downloadHandler.text;
            }
            var cloud = MapCloud.Parse(body);
            string area = (string)Newtonsoft.Json.Linq.JObject.Parse(body)["area_id"] ?? "area";
            EditorPrefs.SetString(AreaPref, area);

            var root = Root();
            var mesh = PointMesh(cloud);
            var dir = $"Assets/EutoposLocal/{area}";
            Directory.CreateDirectory(Path.Combine(ProjectRoot, dir));
            AssetDatabase.CreateAsset(mesh, $"{dir}/mapcloud.asset");

            var mc = Child(root, "MapCloud");
            var mf = Ensure<MeshFilter>(mc);
            mf.sharedMesh = mesh;
            var mr = Ensure<MeshRenderer>(mc);
            mr.sharedMaterial = new Material(Shader.Find("Particles/Standard Unlit"));

            var path = Child(root, "CameraPath");
            var lr = Ensure<LineRenderer>(path);
            lr.useWorldSpace = false;
            lr.widthMultiplier = 0.03f;
            lr.positionCount = cloud.CamerasG.Length;
            for (int i = 0; i < cloud.CamerasG.Length; i++) lr.SetPosition(i, Conv.ToUnity(FrameConvert.GToB(cloud.CamerasG[i])));

            Child(root, "Floor");
            Child(root, "Targets");
            RefreshPoints(root);
            Debug.Log($"Peta {area}: {cloud.PositionsG.Length} titik, {cloud.CamerasG.Length} kamera. Simpan scene di Assets/EutoposLocal/.");
        }

        [MenuItem("Eutopos/Area/Pilih reference_points.csv")]
        static void PickCsv()
        {
            var p = EditorUtility.OpenFilePanel("reference_points.csv", EditorPrefs.GetString(CsvPref, ""), "csv");
            if (string.IsNullOrEmpty(p)) return;
            EditorPrefs.SetString(CsvPref, p);
            RefreshPoints(Root());
        }

        [MenuItem("Eutopos/Area/Bake pratinjau")]
        static void BakePreview()
        {
            var root = Root();
            var c = AreaExport.Build(root, Agent, Points(), out var errors, check: false);
            if (c == null) { foreach (var e in errors) Debug.LogError(e); return; }
            preview?.Dispose();
            preview = NavMeshNav.Build(c, out float ms);
            Ensure<NavMeshGizmo>(root);
            Debug.Log(preview == null ? "Bake gagal" : $"NavMesh pratinjau: {preview.TriangleCount} segitiga, {ms:0} ms");
            SceneView.RepaintAll();
        }

        [MenuItem("Eutopos/Area/Ekspor navcontent")]
        static void Export()
        {
            var root = Root();
            RefreshPoints(root);
            var c = AreaExport.Build(root, Agent, Points(), out var errors);
            if (c == null)
            {
                foreach (var e in errors) Debug.LogError("Ekspor ditolak: " + e);
                return;
            }
            var file = Path.Combine(ProjectRoot, "LocalData", EditorPrefs.GetString(AreaPref, "area"), "navcontent.json");
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllText(file, NavContentJson.Write(c));
            Debug.Log($"Diekspor: {file} ({c.Targets.Count} target, {c.FloorTriangles.Count / 3} segitiga lantai)");
        }

        static IReadOnlyDictionary<string, NumV2> Points()
        {
            var p = EditorPrefs.GetString(CsvPref, "");
            if (string.IsNullOrEmpty(p) || !File.Exists(p))
            {
                Debug.LogWarning("reference_points.csv belum dipilih (Eutopos/Area/Pilih reference_points.csv)");
                return new Dictionary<string, NumV2>();
            }
            return ReferencePointsCsv.Parse(File.ReadAllText(p));
        }

        /// <summary>Penanda titik ukur dari CSV, dan penanda target terikat di-snap ke titiknya.</summary>
        static void RefreshPoints(Transform root)
        {
            var points = Points();
            var holder = Child(root, "ReferencePoints");
            for (int i = holder.childCount - 1; i >= 0; i--) Object.DestroyImmediate(holder.GetChild(i).gameObject);
            foreach (var p in points)
            {
                var s = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Object.DestroyImmediate(s.GetComponent<Collider>());
                s.name = p.Key;
                s.transform.SetParent(holder, false);
                s.transform.localPosition = new Vector3(p.Value.X, 0f, p.Value.Y);
                s.transform.localScale = Vector3.one * 0.15f;
            }
            var targets = root.Find("Targets");
            if (targets == null) return;
            foreach (var m in targets.GetComponentsInChildren<NavTargetMarker>())
                if (!string.IsNullOrEmpty(m.AtPoint) && points.TryGetValue(m.AtPoint, out var pt))
                    m.transform.position = root.TransformPoint(new Vector3(pt.X, 0f, pt.Y));
        }

        static Transform Root()
        {
            var go = GameObject.Find("AreaRoot");
            if (go == null) go = new GameObject("AreaRoot");
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            go.transform.localScale = Vector3.one;
            return go.transform;
        }

        static Transform Child(Transform root, string name)
        {
            var t = root.Find(name);
            if (t != null) return t;
            t = new GameObject(name).transform;
            t.SetParent(root, false);
            return t;
        }

        // GetComponent di editor mengembalikan objek "null palsu" Unity, jadi tidak boleh memakai ??
        static T Ensure<T>(Component c) where T : Component
        {
            var x = c.GetComponent<T>();
            return x != null ? x : c.gameObject.AddComponent<T>();
        }

        static Mesh PointMesh(MapCloud cloud)
        {
            int n = cloud.PositionsG.Length;
            var v = new Vector3[n];
            var c = new Color32[n];
            var idx = new int[n];
            for (int i = 0; i < n; i++)
            {
                v[i] = Conv.ToUnity(FrameConvert.GToB(cloud.PositionsG[i]));
                c[i] = new Color32(cloud.ColorsRgb[i * 3], cloud.ColorsRgb[i * 3 + 1], cloud.ColorsRgb[i * 3 + 2], 255);
                idx[i] = i;
            }
            var mesh = new Mesh { name = "MapCloud", indexFormat = n > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.vertices = v;
            mesh.colors32 = c;
            mesh.SetIndices(idx, MeshTopology.Points, 0);
            return mesh;
        }
    }
}
