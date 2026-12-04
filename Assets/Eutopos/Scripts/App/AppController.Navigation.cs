using Eutopos.Core;
using Newtonsoft.Json.Linq;
using UnityEngine;
using NumV2 = System.Numerics.Vector2;

namespace Eutopos.App
{
    public sealed partial class AppController
    {
        RouteView routeView;
        MiniMap miniMap;
        NavContent content;
        NavMeshNav nav;
        Route route;
        int targetIndex = -1;
        bool navigating;
        NumV2 lastPlanPos;
        float navStartT, lastMiniMapT;
        int acceptedAtStart;

        void AwakeNavigation(Transform root)
        {
            routeView = root.gameObject.AddComponent<RouteView>();
            miniMap = new MiniMap(ui.MiniMap);
            RefreshTargetLabel();
        }

        bool fetchingContent;

        /// <summary>Ambil konten bila belum ada dan tidak sedang diambil (saat mulai dan tiap tombol Lokalisasi).</summary>
        void EnsureNavContent()
        {
            if (nav != null || fetchingContent || vps.Config == null) return;
            fetchingContent = true;
            StartCoroutine(vps.FetchNavContent(OnNavContent));
        }

        void OnNavContent(NavContentResult r)
        {
            fetchingContent = false;
            log.Write("navcontent", new JObject { ["status"] = r.Status.ToString(), ["detail"] = r.Detail, ["map_version"] = r.MapVersion });
            if (r.Status == VpsStatus.Ok) ApplyContent(r.Content, "server");
            else if (r.Status == VpsStatus.NotFound) lastMessage = "Konten navigasi belum dipasang; target nonaktif";
            else if (r.Status == VpsStatus.Unauthorized) lastMessage = "Token akses tidak ada atau salah";
            else if (r.Status == VpsStatus.NetworkError) lastMessage = "Server tidak terjangkau; konten navigasi dicoba lagi saat Lokalisasi";
            else lastMessage = "Konten navigasi gagal dimuat: " + r.Detail;
            RefreshTargetLabel();
        }

        /// <summary>Satu jalur muat untuk server dan simulator editor: bake NavMesh, lalu target aktif.</summary>
        void ApplyContent(NavContent c, string source)
        {
            if (navigating) StopNavigation("konten baru");
            nav?.Dispose();
            nav = NavMeshNav.Build(c, out float ms);
            log.Write("navmesh_build", new JObject
            {
                ["source"] = source,
                ["ok"] = nav != null,
                ["ms"] = ms,
                ["triangles"] = nav?.TriangleCount ?? 0,
                ["targets"] = c.Targets.Count,
            });
            content = nav != null ? c : null;
            targetIndex = content != null && content.Targets.Count > 0 ? 0 : -1;
            if (nav == null) lastMessage = "Konten navigasi gagal dimuat";
            RefreshTargetLabel();
        }

        /// <summary>Simulator: navcontent.json terbaru di LocalData (ekspor editor), lewat jalur muat yang sama.</summary>
        bool LoadLocalContent()
        {
            var dir = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Application.dataPath), "LocalData");
            if (!System.IO.Directory.Exists(dir)) return false;
            System.IO.FileInfo newest = null;
            foreach (var f in new System.IO.DirectoryInfo(dir).GetFiles("navcontent.json", System.IO.SearchOption.AllDirectories))
                if (newest == null || f.LastWriteTimeUtc > newest.LastWriteTimeUtc) newest = f;
            if (newest == null) return false;
            try { ApplyContent(NavContent.Parse(System.IO.File.ReadAllText(newest.FullName)), "local"); }
            catch (System.FormatException e) { lastMessage = "navcontent lokal rusak: " + e.Message; return false; }
            var sim = arCamera.GetComponent<EditorSimulator>();
            if (content != null && sim != null)
                foreach (var p in content.ReferencePoints.Values) { sim.PlaceAt(new Vector2(p.X, p.Y)); break; } // mulai di titik ukur pertama
            return nav != null;
        }

        public void CycleTarget(int step)
        {
            if (content == null || content.Targets.Count == 0 || navigating) return;
            targetIndex = (targetIndex + step + content.Targets.Count) % content.Targets.Count;
            RefreshTargetLabel();
        }

        void RefreshTargetLabel()
        {
            bool has = content != null && targetIndex >= 0;
            ui.TargetLabel.text = has ? "Target: " + content.Targets[targetIndex].Name : "Target: -";
            ui.PrevTarget.interactable = ui.NextTarget.interactable = ui.NavButton.interactable = has;
        }

        public void OnNavPressed()
        {
            if (navigating) { StopNavigation("berhenti"); return; }
            if (content == null || targetIndex < 0) return;
            if (!rootCtl.HasAlignment || needsRelocalize) { lastMessage = "Tekan Lokalisasi dulu"; return; }
            navigating = true;
            scheduler.Navigating = true;
            scheduler.Resume(); // navigasi baru mencoba lagi; bila token masih salah, jawaban 401 pertama mendiamkannya lagi
            navStartT = Time.realtimeSinceStartup;
            acceptedAtStart = acceptedCount;
            ui.NavButton.GetComponentInChildren<UnityEngine.UI.Text>().text = "Berhenti";
            ui.ShowBanner(null);
            Replan();
        }

        void StopNavigation(string reason)
        {
            navigating = false;
            scheduler.Navigating = false;
            routeView.Clear();
            route = null;
            ui.NavButton.GetComponentInChildren<UnityEngine.UI.Text>().text = "Mulai";
            log.Write("nav_stop", new JObject { ["reason"] = reason });
        }

        void OnCorrectionAccepted()
        {
            if (navigating) Replan();
        }

        void Replan()
        {
            if (!rootCtl.TryUserPoseB(arCamera.transform, out var posB, out _)) return;
            var user = Conv.FloorG(posB);
            var target = content.Targets[targetIndex];
            var status = nav.Plan(user, target.PositionG, out route);
            lastPlanPos = user;
            if (status != PlanStatus.Ok)
            {
                routeView.Clear();
                lastMessage = status == PlanStatus.OffMesh ? "Posisi di luar area peta" : "Target tidak terjangkau dari posisi ini";
                log.Write("route", new JObject { ["target"] = target.Id, ["status"] = status.ToString() });
                return;
            }
            routeView.Show(route);
            log.Write("route", new JObject
            {
                ["target"] = target.Id,
                ["status"] = status.ToString(),
                ["points"] = route.Points.Count,
                ["length_m"] = route.LengthM,
            });
        }

        void UpdateNavigation(float now)
        {
            bool hasPose = rootCtl.TryUserPoseB(arCamera.transform, out var posB, out var yawB);
            NumV2? user = hasPose ? Conv.FloorG(posB) : (NumV2?)null;
            if (navigating && user.HasValue && !needsRelocalize)
            {
                if (NumV2.Distance(user.Value, lastPlanPos) > 1f) Replan();
                var target = content.Targets[targetIndex];
                var goal = new NumV2(target.PositionG.X, target.PositionG.Y);
                if (NavContent.Arrived(user.Value, goal))
                {
                    float d = NumV2.Distance(user.Value, goal);
                    ui.ShowBanner($"Sampai di {target.Name} ({d:0.00} m menurut aplikasi)");
                    log.Write("arrival", new JObject
                    {
                        ["target"] = target.Id,
                        ["at_point"] = target.AtPoint,
                        ["app_distance_m"] = d,
                        ["duration_s"] = now - navStartT,
                        ["corrections_accepted"] = acceptedCount - acceptedAtStart,
                    });
                    StopNavigation("arrived");
                }
            }
            if (navigating && needsRelocalize) routeView.Clear();
            if (now - lastMiniMapT >= 0.2f)
            {
                lastMiniMapT = now;
                miniMap.Draw(content, route, user, yawB);
            }
        }

        public void OnLogoTapped() => DebugPanel.OnLogoTapped(this); // Task 10

        int pointIndex;

        public void ToggleDebug()
        {
            if (ui.DebugRoot == null) return;
            ui.DebugRoot.SetActive(!ui.DebugRoot.activeSelf);
            RefreshDebug();
        }

        public void AdjustInterval(float deltaS)
        {
            scheduler.IntervalS = Mathf.Clamp(scheduler.IntervalS + deltaS, 2f, 30f);
            LogSettings();
            RefreshDebug();
        }

        public void AdjustJump(float deltaM)
        {
            guard.JumpThresholdM = Mathf.Clamp(guard.JumpThresholdM + deltaM, 1f, 10f);
            LogSettings();
            RefreshDebug();
        }

        public void CyclePoint(int step)
        {
            if (content == null || content.ReferencePoints.Count == 0) return;
            pointIndex = (pointIndex + step + content.ReferencePoints.Count) % content.ReferencePoints.Count;
            RefreshDebug();
        }

        string SelectedPoint()
        {
            if (content == null) return null;
            int i = 0;
            foreach (var id in content.ReferencePoints.Keys) { if (i++ == pointIndex) return id; }
            return null;
        }

        public void ExportLog()
        {
            try { ui.DebugInfo.text = "Log disalin ke " + LogExporter.Export(log.FilePath, LogFiles.ExportName(lastResult?.AreaId, log.FilePath)); }
            catch (System.Exception e) { ui.DebugInfo.text = "Ekspor gagal: " + e.Message; }
        }

        public void MarkGroundTruth()
        {
            var id = SelectedPoint();
            if (id == null || !rootCtl.TryUserPoseB(arCamera.transform, out var posB, out var yawB))
            {
                ui.DebugInfo.text = "Belum ada konten atau belum ada posisi";
                return;
            }
            var app = Conv.FloorG(posB);
            var truth = content.ReferencePoints[id];
            float err = NumV2.Distance(app, truth);
            log.Write("ground_truth", new JObject
            {
                ["point"] = id,
                ["app_xy"] = new JArray(app.X, app.Y),
                ["truth_xy"] = new JArray(truth.X, truth.Y),
                ["error_m"] = err,
                ["app_yaw_b"] = float.IsNaN(yawB) ? null : (JToken)yawB,
            });
            ui.DebugInfo.text = $"{id}: galat {err:0.00} m dicatat\n{log.FilePath}";
        }

        void RefreshDebug()
        {
            if (ui.DebugRoot == null || !ui.DebugRoot.activeSelf) return;
            ui.DebugInterval.text = $"{scheduler.IntervalS:0} s";
            ui.DebugJump.text = $"{guard.JumpThresholdM:0.0} m";
            ui.DebugPoint.text = SelectedPoint() ?? "-";
            ui.DebugInfo.text = log.FilePath;
        }

        void LogSettings() => log.Write("settings", new JObject
        {
            ["interval_s"] = scheduler.IntervalS,
            ["jump_m"] = guard.JumpThresholdM,
        });
    }
}
