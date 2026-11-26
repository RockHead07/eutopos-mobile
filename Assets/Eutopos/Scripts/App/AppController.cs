using System;
using System.Collections.Generic;
using System.IO;
using Eutopos.Core;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace Eutopos.App
{
    public sealed partial class AppController : MonoBehaviour
    {
        ARCameraManager cameraManager;
        Camera arCamera;
        FrameCapture capture;
        VpsClient vps;
        BuildingRootController rootCtl;
        SessionLog log;
        AppUi ui;

        readonly CorrectionScheduler scheduler = new CorrectionScheduler();
        readonly JumpGuard guard = new JumpGuard();
        readonly TrackingRecovery recovery = new TrackingRecovery();
        readonly FirstFixRetrier firstFix = new FirstFixRetrier();
        readonly MultiFrameCollector<CapturedFrame> collector = new MultiFrameCollector<CapturedFrame>();
        int consecutiveFailures, acceptedCount;
        bool needsRelocalize = true, wasTracking, everTracked, appWasPaused, pendingWorldReset;
        bool collectingMulti, multiCaptureBusy;
        string multiTrigger;
        float multiCollectStartT;
        RecoveryPhase lastRecoveryPhase = RecoveryPhase.None;
        float lastPoseLogT;
        string configError, lastMessage = "Mencari posisi...";
        LocalizeResult lastResult;
        int? lastMapVersion;
        int? lastInliers;
        string lastAreaId;
        float lastCorrectionT = float.NegativeInfinity;
        float lastTrackingLostT = float.NegativeInfinity;

        void Awake()
        {
            Screen.orientation = ScreenOrientation.Portrait;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            cameraManager = FindFirstObjectByType<ARCameraManager>();
            arCamera = cameraManager.GetComponent<Camera>();
            var root = new GameObject("BuildingRoot").transform;

            capture = gameObject.AddComponent<FrameCapture>();
            capture.Init(cameraManager, arCamera);
            vps = gameObject.AddComponent<VpsClient>();
            vps.Config = VpsConfig.Load(out configError);
            rootCtl = gameObject.AddComponent<BuildingRootController>();
            rootCtl.AnchorManager = FindFirstObjectByType<ARAnchorManager>();
            rootCtl.BuildingRoot = root;
            log = new SessionLog(Application.persistentDataPath);
            ui = AppUi.Build(this);
            AwakeNavigation(root); // Task 9
        }

        void Start()
        {
            log.Write("session_start", new JObject
            {
                ["device"] = SystemInfo.deviceModel,
                ["app_version"] = Application.version,
                ["interval_s"] = scheduler.IntervalS,
                ["jump_m"] = guard.JumpThresholdM,
                ["yaw_deg"] = guard.YawThresholdDeg,
                ["config_error"] = configError,
            });
            EnsureNavGraph();
        }

        void OnDestroy() => log?.Dispose();

        void OnApplicationPause(bool paused)
        {
            if (paused) appWasPaused = true;
            else if (appWasPaused) { appWasPaused = false; pendingWorldReset = true; }
        }

        TrackingKind ClassifyTracking()
        {
            if (pendingWorldReset)
            {
                pendingWorldReset = false;
                everTracked = false;
                return TrackingKind.WorldOriginReset;
            }
            if (ARSession.state == ARSessionState.SessionTracking)
            {
                everTracked = true;
                return TrackingKind.Normal;
            }
            if (everTracked && (ARSession.state == ARSessionState.Ready || ARSession.state == ARSessionState.None))
            {
                everTracked = false;
                return TrackingKind.WorldOriginReset;
            }
            var reason = ARSession.notTrackingReason;
            if (reason == NotTrackingReason.CameraUnavailable || reason == NotTrackingReason.Unsupported)
                return TrackingKind.Interrupted;
            return TrackingKind.Limited;
        }

        void Update()
        {
            float now = Time.realtimeSinceStartup;
            TrackingKind kind = ClassifyTracking();
            bool tracking = kind == TrackingKind.Normal;
            var rec = recovery.Update(now, kind, scheduler.InFlight, scheduler.Halted);

            if (tracking != wasTracking || rec.Phase != lastRecoveryPhase || rec.ClearAnchor)
            {
                log.Write("tracking", new JObject
                {
                    ["tracking"] = tracking,
                    ["state"] = ARSession.state.ToString(),
                    ["reason"] = ARSession.notTrackingReason.ToString(),
                    ["kind"] = kind.ToString().ToLowerInvariant(),
                    ["recovery"] = rec.Phase.ToString().ToLowerInvariant(),
                });
                wasTracking = tracking;
                lastRecoveryPhase = rec.Phase;
            }

            if (rec.ClearAnchor)
            {
                CancelMultiCollection(finishScheduler: true);
                guard.Reset();
                rootCtl.Clear();
                lastTrackingLostT = now;
                log.Write("anchor_reset", new JObject { ["reason"] = "world_origin_reset" });
            }

            if (rec.BecameOutOfPlace)
            {
                needsRelocalize = true;
                lastTrackingLostT = now;
                lastMessage = "Gerakkan ponsel perlahan";
                routeView.Clear();
                poiPin.Hide();
                rootCtl.SetContentVisible(false);
            }

            if (collectingMulti)
                StepMultiCollection(now);

            scheduler.Tracking = tracking;
            if (rec.ShouldRequestRealign)
            {
                if (StartCorrection("recovery")) recovery.OnAttemptStarted(now);
            }
            else if (firstFix.ShouldStart(now, tracking, vps.Config != null, scheduler.InFlight, scheduler.Halted))
            {
                if (StartCorrection("auto_first")) firstFix.OnStarted();
            }
            else if (!rec.SceneOutOfPlace && firstFix.Completed && scheduler.ShouldFireTimer(now))
            {
                StartCorrection("timer");
            }
            if (now - lastPoseLogT >= 1f) { lastPoseLogT = now; LogPose(); }
            UpdateNavigation(now); // Task 9
            UpdateStatus(now);
        }

        public void OnLocalizePressed()
        {
            EnsureNavGraph(refresh: true); // server mungkin baru hidup lagi, atau dashboard baru menerbitkan rute
            StartCorrection("button");
        }

        static bool IsMultiTrigger(string trigger) =>
            trigger == "auto_first" || trigger == "recovery" || trigger == "button";

        bool StartCorrection(string trigger)
        {
            if (vps.Config == null) { lastMessage = configError; return false; }
            float now = Time.realtimeSinceStartup;
            if (!scheduler.TryStart(now)) return false;
            if (IsMultiTrigger(trigger))
            {
                collector.Begin(now);
                collectingMulti = true;
                multiCaptureBusy = false;
                multiTrigger = trigger;
                multiCollectStartT = now;
                UpdateMultiCollectStage();
                StepMultiCollection(now);
                return true;
            }
            capture.Request((frame, error) => OnCaptured(frame, error, trigger, showStage: false, hintLowSpreadOnFail: false));
            return true;
        }

        void CancelMultiCollection(bool finishScheduler)
        {
            if (!collectingMulti) return;
            collectingMulti = false;
            multiCaptureBusy = false;
            ui?.ShowStage(null);
            if (finishScheduler && scheduler.InFlight) scheduler.Finish();
        }

        void UpdateMultiCollectStage()
        {
            ui?.ShowStage($"<- Putar HP perlahan ke kiri dan kanan ({collector.Count}/{collector.MaxFrames}) ->");
        }

        void StepMultiCollection(float now)
        {
            var state = collector.Tick(now);
            if (state == CollectorState.Ready)
            {
                FinishMultiCollectionAndSend();
                return;
            }
            if (state == CollectorState.GiveUp)
            {
                FinishMultiCollectionGiveUp();
                return;
            }
            if (!multiCaptureBusy && collector.CanAcceptAt(now))
            {
                multiCaptureBusy = true;
                capture.Request(OnMultiFrameCaptured);
            }
        }

        void OnMultiFrameCaptured(CapturedFrame frame, string error)
        {
            multiCaptureBusy = false;
            if (!collectingMulti) return;
            float now = Time.realtimeSinceStartup;
            CollectorState state = frame != null
                ? collector.TryAdd(now, frame, Conv.ToNum(frame.CamFwdU))
                : collector.Tick(now);
            UpdateMultiCollectStage();
            if (state == CollectorState.Ready)
                FinishMultiCollectionAndSend();
            else if (state == CollectorState.GiveUp)
                FinishMultiCollectionGiveUp();
        }

        void FinishMultiCollectionGiveUp()
        {
            collectingMulti = false;
            multiCaptureBusy = false;
            var collected = new List<CapturedFrame>(collector.Frames);
            float collectS = Time.realtimeSinceStartup - multiCollectStartT;
            float spreadDeg = collector.SpreadDeg;
            string trigger = multiTrigger;
            log.Write("correction", new JObject
            {
                ["trigger"] = trigger,
                ["mode"] = "multi",
                ["frames_collected"] = collected.Count,
                ["collected_spread_deg"] = spreadDeg,
                ["collect_s"] = collectS,
                ["latency_s"] = 0f,
                ["status"] = "give_up",
                ["frames_agreeing"] = 0,
                ["view_spread_deg"] = null,
                ["view_diverse"] = false,
                ["decision"] = "fallback_single",
            });
            if (collected.Count > 0)
            {
                SendSingle(PickSharpest(collected), trigger, showStage: true, hintLowSpreadOnFail: true);
                return;
            }
            ui?.ShowStage(null);
            capture.Request((f, err) => OnCaptured(f, err, trigger, showStage: true, hintLowSpreadOnFail: false));
        }

        void FinishMultiCollectionAndSend()
        {
            collectingMulti = false;
            multiCaptureBusy = false;
            var frames = new List<CapturedFrame>(collector.Frames);
            float collectS = Time.realtimeSinceStartup - multiCollectStartT;
            float spreadDeg = collector.SpreadDeg;
            bool wasDiverse = collector.HasDiverseView;
            string trigger = multiTrigger;
            var sharpest = PickSharpest(frames);
            File.WriteAllBytes(Path.Combine(Application.persistentDataPath, "last-frame.jpg"), sharpest.Jpeg);
            ui?.ShowStage("Mengirim...");
            StartCoroutine(vps.LocalizeMulti(
                frames,
                (r, latency) => OnMultiLocalized(frames, collectS, spreadDeg, wasDiverse, r, latency, trigger),
                () => { if (!collectingMulti) ui?.ShowStage("Mencocokkan..."); }));
        }

        static CapturedFrame PickSharpest(List<CapturedFrame> frames)
        {
            CapturedFrame best = frames[0];
            for (int i = 1; i < frames.Count; i++)
                if (frames[i].Sharpness > best.Sharpness) best = frames[i];
            return best;
        }

        void OnMultiLocalized(
            List<CapturedFrame> frames,
            float collectS,
            float spreadDeg,
            bool wasDiverse,
            MultiLocalizeResult r,
            float latency,
            string trigger)
        {
            float now = Time.realtimeSinceStartup;
            lastCorrectionT = now;
            if (r.MapVersion.HasValue) lastMapVersion = r.MapVersion;
            if (!string.IsNullOrEmpty(r.AreaId)) lastAreaId = r.AreaId;
            if (r.Status == VpsStatus.Ok || r.Inliers > 0) lastInliers = r.Inliers;

            var entry = new JObject
            {
                ["trigger"] = trigger,
                ["mode"] = "multi",
                ["frames_collected"] = frames.Count,
                ["collected_spread_deg"] = spreadDeg,
                ["collect_s"] = collectS,
                ["latency_s"] = latency,
                ["status"] = r.Status.ToString(),
                ["reason"] = r.Reason,
                ["frames_agreeing"] = r.FramesAgreeing,
                ["frames_total"] = r.FramesTotal,
                ["view_spread_deg"] = r.ViewSpreadDeg,
                ["view_diverse"] = r.ViewDiverse,
                ["inliers"] = r.Inliers,
                ["inlier_ratio"] = r.InlierRatio,
                ["ambiguous"] = r.Ambiguous,
                ["map_version"] = r.MapVersion,
                ["server_t_s"] = JObject.FromObject(r.TimingsS),
            };

            bool fallbackNotAligned = r.Status == VpsStatus.NotAligned;
            bool fallbackNonDiverseNoConsensus =
                r.Status == VpsStatus.NotFound && r.Reason == "no_consensus" && !wasDiverse;
            if (fallbackNotAligned || fallbackNonDiverseNoConsensus)
            {
                entry["decision"] = "fallback_single";
                log.Write("correction", entry);
                SendSingle(
                    PickSharpest(frames),
                    trigger,
                    showStage: true,
                    hintLowSpreadOnFail: fallbackNonDiverseNoConsensus);
                return;
            }

            scheduler.Finish();
            ui?.ShowStage(null);

            string errorMessage = null;
            switch (r.Status)
            {
                case VpsStatus.Ok:
                    if (r.Alignment.HasValue)
                    {
                        HandleMultiOk(frames, r, entry, trigger);
                    }
                    else
                    {
                        errorMessage = "Galat server: alignment kosong";
                        entry["decision"] = "rejected";
                        entry["reason"] = "missing_alignment";
                    }
                    break;
                case VpsStatus.NotFound:
                    errorMessage = "Coba putar HP lebih lebar";
                    entry["decision"] = "rejected";
                    entry["reason"] = string.IsNullOrEmpty(r.Reason) ? "no_consensus" : r.Reason;
                    break;
                case VpsStatus.Failed:
                    consecutiveFailures++;
                    errorMessage = consecutiveFailures >= 3
                        ? "Arahkan kamera ke area bertekstur, bukan dinding polos"
                        : $"Koreksi gagal ({r.Inliers} inlier)";
                    entry["decision"] = "rejected";
                    entry["reason"] = "few_inliers";
                    break;
                case VpsStatus.NoMap:
                    errorMessage = "Layanan belum punya peta";
                    entry["decision"] = "rejected";
                    entry["reason"] = "no_map";
                    break;
                case VpsStatus.Unauthorized:
                    errorMessage = "Token akses tidak ada atau salah";
                    entry["decision"] = "rejected";
                    entry["reason"] = "unauthorized";
                    break;
                case VpsStatus.NetworkError:
                    errorMessage = "Koreksi gagal (jaringan)";
                    entry["decision"] = "rejected";
                    entry["reason"] = "network";
                    break;
                default:
                    errorMessage = "Galat server: " + r.Detail;
                    entry["decision"] = "rejected";
                    entry["reason"] = "server_error";
                    break;
            }

            if (r.Status != VpsStatus.Ok)
            {
                if (trigger == "auto_first" && !firstFix.Completed)
                {
                    var retry = firstFix.OnResult(now, r.Status);
                    entry["retry_delay_s"] = retry.NextDelayS;
                    entry["retry_silent"] = retry.Silent;
                    lastMessage = retry.Silent ? "Mencari posisi..." : errorMessage;
                }
                else if (trigger == "recovery" && !VpsResponses.StopsTimer(r.Status))
                {
                    lastMessage = r.Status == VpsStatus.NotFound ? "Coba putar HP lebih lebar" : "Gerakkan ponsel perlahan";
                }
                else
                {
                    lastMessage = errorMessage;
                }
            }
            if (VpsResponses.StopsTimer(r.Status)) scheduler.Halt();
            log.Write("correction", entry);
        }

        void HandleMultiOk(List<CapturedFrame> frames, MultiLocalizeResult r, JObject entry, string trigger)
        {
            scheduler.Resume();
            float now = Time.realtimeSinceStartup;
            var lastFrame = frames[frames.Count - 1];
            if (lastFrame.CapturedAtS < lastTrackingLostT)
            {
                if (trigger == "auto_first" && !firstFix.Completed) firstFix.OnResult(now, VpsStatus.Failed);
                if (trigger != "recovery") lastMessage = "Pelacakan sempat hilang, koreksi diulang";
                entry["decision"] = "rejected";
                entry["reason"] = "stale_frame";
                return;
            }
            var camPosU = Conv.ToNum(lastFrame.CamPosU);
            float camYawU = FrameConvert.YawDeg(Conv.ToNum(lastFrame.CamFwdU)) ?? 0f;
            var g = guard.EvaluateMulti(
                now,
                rootCtl.CurrentAlignment(),
                r.Alignment.Value,
                camPosU,
                camYawU,
                r.Inliers,
                r.FramesAgreeing,
                r.ViewDiverse);
            WriteGuardEntry(entry, g);
            if (g.Decision == CorrectionDecision.Candidate || g.Decision == CorrectionDecision.Rejected)
            {
                if (!r.ViewDiverse)
                {
                    lastMessage = "Coba putar HP lebih lebar";
                }
                else
                {
                    lastMessage = g.Violation == GuardViolation.Yaw
                        ? $"Beda arah {g.YawDiffDeg:0} djt ditahan ({g.ChallengerSupport}/{g.RequiredSupport})"
                        : $"Lompatan {g.JumpM:0.0} m ditahan ({g.ChallengerSupport}/{g.RequiredSupport})";
                }
                return;
            }
            rootCtl.Apply(g.AppliedAlignment);
            rootCtl.SetContentVisible(true);
            recovery.OnFixAccepted();
            firstFix.OnFixAccepted();
            consecutiveFailures = 0;
            acceptedCount++;
            needsRelocalize = false;
            lastMessage = r.ViewDiverse
                ? $"Posisi diperbarui ({r.FramesAgreeing}/{r.FramesTotal} frame)"
                : $"Posisi sementara ({r.FramesAgreeing}/{r.FramesTotal} frame), putar HP lebih lebar";
            OnCorrectionAccepted();
        }

        void OnCaptured(CapturedFrame frame, string error, string trigger, bool showStage, bool hintLowSpreadOnFail)
        {
            if (frame == null)
            {
                scheduler.Finish();
                if (showStage) ui?.ShowStage(null);
                float now = Time.realtimeSinceStartup;
                if (trigger == "auto_first" && !firstFix.Completed)
                {
                    var retry = firstFix.OnResult(now, VpsStatus.Failed);
                    lastMessage = retry.Silent ? "Mencari posisi..." : error;
                }
                else if (trigger != "recovery")
                {
                    lastMessage = error;
                }
                log.Write("correction", new JObject { ["trigger"] = trigger, ["mode"] = "single", ["decision"] = "rejected", ["reason"] = error });
                return;
            }
            SendSingle(frame, trigger, showStage, hintLowSpreadOnFail);
        }

        void SendSingle(CapturedFrame frame, string trigger, bool showStage, bool hintLowSpreadOnFail)
        {
            File.WriteAllBytes(Path.Combine(Application.persistentDataPath, "last-frame.jpg"), frame.Jpeg);
            float? priorX = null, priorY = null, priorRadius = null;
            bool priorSent = false;
            if (trigger == "timer" &&
                guard.TryComputePrior(rootCtl.CurrentAlignment(), Conv.ToNum(frame.CamPosU), out float px, out float py, out float pr))
            {
                priorX = px;
                priorY = py;
                priorRadius = pr;
                priorSent = true;
            }
            if (showStage) ui?.ShowStage("Mengirim...");
            StartCoroutine(vps.Localize(
                frame.Jpeg,
                frame.K,
                (r, latency) => OnLocalized(frame, r, latency, trigger, priorSent, showStage, hintLowSpreadOnFail),
                priorX,
                priorY,
                priorRadius,
                showStage ? () => { if (!collectingMulti) ui?.ShowStage("Mencocokkan..."); } : (Action)null));
        }

        void OnLocalized(
            CapturedFrame frame,
            LocalizeResult r,
            float latency,
            string trigger,
            bool priorSent,
            bool showStage,
            bool hintLowSpreadOnFail)
        {
            scheduler.Finish();
            if (showStage) ui?.ShowStage(null);
            lastResult = r;
            if (r.MapVersion.HasValue) lastMapVersion = r.MapVersion;
            if (!string.IsNullOrEmpty(r.AreaId)) lastAreaId = r.AreaId;
            lastInliers = r.Inliers;
            float now = Time.realtimeSinceStartup;
            lastCorrectionT = now;
            var entry = new JObject
            {
                ["trigger"] = trigger,
                ["mode"] = "single",
                ["status"] = r.Status.ToString(),
                ["inliers"] = r.Inliers,
                ["inlier_ratio"] = r.InlierRatio,
                ["reprojection_error_px_median"] = r.ReprojectionErrorPxMedian,
                ["retrieval_top1"] = r.RetrievalTop1,
                ["ambiguous"] = r.Ambiguous,
                ["prior_sent"] = priorSent,
                ["prior_used"] = r.PriorUsed,
                ["outside_prior"] = r.OutsidePrior,
                ["deep_search"] = r.DeepSearch,
                ["latency_s"] = latency,
                ["server_t_s"] = JObject.FromObject(r.TimingsS),
                ["map_version"] = r.MapVersion,
                ["sharpness"] = frame.Sharpness,
                ["pose_offset_ms"] = frame.PoseOffsetMs,
                ["window_frames"] = frame.WindowFramesSeen,
                ["window_kept"] = frame.WindowFramesKept,
                ["k"] = new JArray(frame.K.Fx, frame.K.Fy, frame.K.Cx, frame.K.Cy, frame.K.Width, frame.K.Height),
            };
            string errorMessage = null;
            switch (r.Status)
            {
                case VpsStatus.Ok:
                    HandleOk(frame, r, entry, trigger);
                    break;
                case VpsStatus.Failed:
                    consecutiveFailures++;
                    if (hintLowSpreadOnFail)
                        errorMessage = "Coba putar HP lebih lebar";
                    else
                        errorMessage = consecutiveFailures >= 3
                            ? "Arahkan kamera ke area bertekstur, bukan dinding polos"
                            : $"Koreksi gagal ({r.Inliers} inlier)";
                    entry["decision"] = "rejected";
                    entry["reason"] = "few_inliers";
                    break;
                case VpsStatus.NotAligned:
                    errorMessage = "Peta belum diselaraskan";
                    entry["decision"] = "rejected";
                    entry["reason"] = "not_aligned";
                    break;
                case VpsStatus.NoMap:
                    errorMessage = "Layanan belum punya peta";
                    entry["decision"] = "rejected";
                    entry["reason"] = "no_map";
                    break;
                case VpsStatus.Unauthorized:
                    errorMessage = "Token akses tidak ada atau salah";
                    entry["decision"] = "rejected";
                    entry["reason"] = "unauthorized";
                    break;
                case VpsStatus.NetworkError:
                    errorMessage = "Koreksi gagal (jaringan)";
                    entry["decision"] = "rejected";
                    entry["reason"] = "network";
                    break;
                default:
                    errorMessage = "Galat server: " + r.Detail;
                    entry["decision"] = "rejected";
                    entry["reason"] = "server_error";
                    break;
            }
            if (r.Status != VpsStatus.Ok)
            {
                if (trigger == "auto_first" && !firstFix.Completed)
                {
                    var retry = firstFix.OnResult(now, r.Status);
                    entry["retry_delay_s"] = retry.NextDelayS;
                    entry["retry_silent"] = retry.Silent;
                    lastMessage = retry.Silent ? "Mencari posisi..." : errorMessage;
                }
                else if (trigger == "recovery" && !VpsResponses.StopsTimer(r.Status))
                {
                    lastMessage = hintLowSpreadOnFail ? "Coba putar HP lebih lebar" : "Gerakkan ponsel perlahan";
                }
                else
                {
                    lastMessage = errorMessage;
                }
            }
            // Timer diam; tombol Lokalisasi tetap aktif sebagai jalan pulih (peta diterbitkan, token diganti), lalu HandleOk menyalakannya lagi.
            if (VpsResponses.StopsTimer(r.Status)) scheduler.Halt();
            log.Write("correction", entry);
        }

        void HandleOk(CapturedFrame frame, LocalizeResult r, JObject entry, string trigger)
        {
            scheduler.Resume(); // server menjawab ok: token benar dan peta ada, apa pun keputusan atas koreksi ini
            float now = Time.realtimeSinceStartup;
            // Spesifikasi bagian 9: setelah pelacakan hilang, tunggu koreksi dari frame BARU.
            if (frame.CapturedAtS < lastTrackingLostT)
            {
                if (trigger == "auto_first" && !firstFix.Completed) firstFix.OnResult(now, VpsStatus.Failed);
                if (trigger != "recovery") lastMessage = "Pelacakan sempat hilang, koreksi diulang";
                entry["decision"] = "rejected";
                entry["reason"] = "stale_frame";
                return;
            }
            var posB = FrameConvert.GToB(r.PositionG);
            var fwdB = FrameConvert.ForwardB(r.RotationG);
            var camPosU = Conv.ToNum(frame.CamPosU);
            entry["pose_b"] = new JArray(posB.X, posB.Y, posB.Z);
            var proposed = Aligner4Dof.Solve(camPosU, Conv.ToNum(frame.CamFwdU), posB, fwdB);
            if (proposed == null)
            {
                if (trigger == "auto_first" && !firstFix.Completed) firstFix.OnResult(now, VpsStatus.Failed);
                lastMessage = "Tegakkan ponsel";
                entry["decision"] = "rejected";
                entry["reason"] = "camera_too_steep";
                return;
            }
            float camYawU = FrameConvert.YawDeg(Conv.ToNum(frame.CamFwdU)) ?? 0f;
            var g = guard.Evaluate(
                now,
                rootCtl.CurrentAlignment(),
                proposed.Value,
                camPosU,
                camYawU,
                r.Inliers,
                r.Ambiguous,
                r.OutsidePrior);
            WriteGuardEntry(entry, g);
            if (g.Decision == CorrectionDecision.Rejected)
            {
                if (!string.IsNullOrEmpty(g.RejectReason)) entry["reason"] = g.RejectReason;
                if (trigger == "auto_first" && !firstFix.Completed) firstFix.OnResult(now, VpsStatus.Failed);
                if (trigger != "timer" && trigger != "recovery")
                    lastMessage = "Coba putar HP lebih lebar";
                return;
            }
            if (g.Decision == CorrectionDecision.Candidate)
            {
                lastMessage = g.Violation == GuardViolation.Yaw
                    ? $"Beda arah {g.YawDiffDeg:0} djt ditahan ({g.ChallengerSupport}/{g.RequiredSupport})"
                    : $"Lompatan {g.JumpM:0.0} m ditahan ({g.ChallengerSupport}/{g.RequiredSupport})";
                return;
            }
            rootCtl.Apply(g.AppliedAlignment);
            rootCtl.SetContentVisible(true);
            recovery.OnFixAccepted();
            firstFix.OnFixAccepted();
            consecutiveFailures = 0;
            acceptedCount++;
            needsRelocalize = false;
            lastMessage = $"Posisi diperbarui ({r.Inliers} inlier)";
            OnCorrectionAccepted(); // Task 9
        }

        static void WriteGuardEntry(JObject entry, GuardResult g)
        {
            entry["jump_m"] = g.JumpM;
            entry["yaw_diff_deg"] = g.YawDiffDeg;
            entry["violation"] = g.Violation.ToString().ToLowerInvariant();
            entry["anchor_trust"] = g.AnchorTrust.ToString().ToLowerInvariant();
            entry["anchor_support"] = g.AnchorSupport;
            entry["challenger_support"] = g.ChallengerSupport;
            entry["required_support"] = g.RequiredSupport;
            entry["consecutive_rejections"] = g.ConsecutiveRejections;
            entry["dropped_candidate"] = g.DroppedCandidate;
            entry["decision"] = g.Decision.ToString().ToLowerInvariant();
            if (!string.IsNullOrEmpty(g.RejectReason)) entry["reject_reason"] = g.RejectReason;
        }

        void LogPose()
        {
            var t = arCamera.transform;
            var e = new JObject
            {
                ["u_pos"] = new JArray(t.position.x, t.position.y, t.position.z),
                ["u_rot"] = new JArray(t.rotation.x, t.rotation.y, t.rotation.z, t.rotation.w),
            };
            if (rootCtl.TryUserPoseB(t, out var posB, out var yawB))
            {
                e["b_pos"] = new JArray(posB.X, posB.Y, posB.Z);
                e["b_yaw"] = float.IsNaN(yawB) ? null : (JToken)yawB;
            }
            log.Write("pose", e);
        }

        void UpdateStatus(float now)
        {
            string age = float.IsNegativeInfinity(lastCorrectionT) ? "-" : $"{now - lastCorrectionT:0}s";
            string inl = lastInliers.HasValue ? lastInliers.Value.ToString() : "-";
            string ver = lastMapVersion.HasValue ? lastMapVersion.Value.ToString() : "-";
            string track = wasTracking ? "lacak" : "hilang";
            ui.Status.text = $"peta v{ver} | {inl} inlier | {age} | {track}\n{lastMessage}";
        }
    }
}
