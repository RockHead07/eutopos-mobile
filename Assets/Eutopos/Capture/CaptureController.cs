using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Eutopos.App;
using Eutopos.Core.Capture;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Profiling;
using Stopwatch = System.Diagnostics.Stopwatch;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
using Unity.XR.CoreUtils;
using NVector = System.Numerics.Vector3;
using NQuaternion = System.Numerics.Quaternion;

namespace Eutopos.Capture
{
    public sealed class CaptureController : MonoBehaviour
    {
        const string TokenKey = "eutopos.capture.app_token";
        const string MapRole = "peta", TestRole = "uji";

        enum ScreenView { Settings, Home, Name, Record, Test, Upload, Status }

        [SerializeField] ARSession arSession;
        [SerializeField] ARCameraManager cameraManager;
        [SerializeField] ARPointCloudManager pointCloudManager;
        [SerializeField] FrameCapture frameCapture;
        [SerializeField] Canvas canvas;
        [SerializeField] Material geometryMaterial;

        readonly UnityHttp http = new UnityHttp();
        CaptureUi ui;
        CaptureDeviceBridge deviceBridge;
        CaptureUi.CameraControls cameraUi;
        Camera arCamera;
        FrustumLayer frustums;
        PointLayer points;
        AnchorTracker anchorTracker;
        PoseContinuity continuity;
        CaptureTrackingGate trackingGate;
        readonly OverlaySegments overlay = new OverlaySegments();
        readonly SegmentNoticeState segmentNotices = new SegmentNoticeState();
        CaptureSession session;
        readonly List<float> frameSamples = new List<float>(128);
        readonly List<float> cpuMainSamples = new List<float>(128);
        readonly List<float> cpuRenderSamples = new List<float>(128);
        readonly List<float> gpuSamples = new List<float>(128);
        readonly List<long> cameraTimestampsNs = new List<long>(128);
        readonly FrameTiming[] frameTimings = new FrameTiming[1];
        readonly FeatureHealth featureHealth = new FeatureHealth();
        readonly List<NVector> featurePositions = new List<NVector>(512);
        int? lastFeatureP50;
        PerfLogWriter perfLog;
        BenchConfig bench = BenchConfig.Default;
        double cameraOpenedAt, nextDiagnostic, nextThermalHeadroom;
        int lastThermal = -1;
        float lastThermalHeadroom = -1f;
        float lastFrameMs;
#if UNITY_ANDROID && !UNITY_EDITOR
        int androidSdkInt = -1;
        AndroidJavaObject androidPowerManager;
        bool androidPowerInit;
#endif
        long lastCameraTimestampNs;
        bool hasLastCameraTimestamp;
        bool hasPrevTrackedPose;
        NVector prevTrackedPos;
        NQuaternion prevTrackedRot;
        string workspace, configError, appToken;
        VpsConfig config;
        ScreenView screen;
        int revision, baseSegment;
        bool paused, taking, auto = true, autoPaused, pointDisplay, tracking;
        double shotTimeout, noticeUntil, nextStorage, nextHud;
        long freeBytes;
        string notice;
        bool noticeIsWarning;

        System.Collections.Generic.IReadOnlyList<BuildingInfo> buildings;
        BuildingInfo building;
        string areaName, existingArea;
        DateTime nameTime;
        bool newArea;
        CancellationTokenSource transfer;

        bool IsCamera => screen == ScreenView.Record || screen == ScreenView.Test;
        string CurrentRole => screen == ScreenView.Test ? TestRole : MapRole;
        int CurrentSegment => baseSegment + continuity.Segment;

        void Start()
        {
            workspace = Path.Combine(Application.persistentDataPath, "capture");
            bench = BenchConfig.Load(Path.Combine(Application.persistentDataPath, "bench.json"),
                message => Debug.LogWarning(message));
            config = VpsConfig.Load(out configError);
            appToken = PlayerPrefs.GetString(TokenKey, "");
            arCamera = cameraManager.GetComponent<Camera>();
            frameCapture.EncodeOnMain = bench.EncodeOnMain;
            if (bench.CameraMaxLongSide > 0) frameCapture.MaxLongSide = bench.CameraMaxLongSide;
            frameCapture.Init(cameraManager, arCamera);
            cameraManager.frameReceived += OnCameraFrame;
            ui = new CaptureUi(canvas, hudLite: bench.HudLite);
            deviceBridge = new CaptureDeviceBridge(CanUseVolumeShutterNow);
            frustums = Layer<FrustumLayer>("Bingkai foto");
            frustums.Initialize(geometryMaterial);
            if (!bench.FrustumOverlay) frustums.gameObject.SetActive(false);
            points = Layer<PointLayer>("Titik ARCore");
            points.EnabledByConfig = bench.PointsOverlay;
            points.Initialize(pointCloudManager, geometryMaterial);
            pointCloudManager.trackablesChanged.AddListener(OnFeaturePoints);
            anchorTracker = Layer<AnchorTracker>("Pelacak anchor");
            GameObject xrOrigin = pointCloudManager != null
                ? (pointCloudManager.GetComponentInParent<XROrigin>()?.gameObject ?? pointCloudManager.gameObject)
                : (cameraManager != null ? cameraManager.GetComponentInParent<XROrigin>()?.gameObject : null);
            anchorTracker.Initialize(xrOrigin, WriteDiagnostic,
                () => Math.Max(0.0, Time.realtimeSinceStartupAsDouble - cameraOpenedAt),
                RebuildFrustums,
                (tS, moved, maxM) => WriteDiagnostic(CapturePerf.AnchorUpdateLine(tS, moved, maxM)));
            if (string.IsNullOrWhiteSpace(appToken)) ShowSettings(ShowHome);
            else ShowHome();
        }

        T Layer<T>(string label) where T : Component
        {
            var layer = new GameObject(label);
            layer.transform.SetParent(transform, false);
            return layer.AddComponent<T>();
        }

        void Switch(ScreenView target)
        {
            revision++;
            StopShot();
            if (IsCamera && target != ScreenView.Record && target != ScreenView.Test)
            {
                WriteAnchoredSnapshot();
                anchorTracker?.ClearSession();
                perfLog?.FlushBlocking();
            }
            screen = target;
            deviceBridge?.ClearPendingVolumePress();
            deviceBridge?.SetCameraOrientation(IsCamera);
            frustums.gameObject.SetActive(false);
            pointCloudManager.enabled = IsCamera;
            points.SetVisible(IsCamera && pointDisplay && bench.PointsOverlay);
        }

        bool CanUseVolumeShutterNow() =>
            CaptureHudPolicy.CanUseVolumeShutter(
                isCameraScreen: IsCamera,
                isTestStage: screen == ScreenView.Test,
                autoMode: auto,
                canCapture: trackingGate != null && trackingGate.CanCapture,
                needsResume: trackingGate != null && trackingGate.NeedsResume,
                taking: taking,
                paused: paused,
                dialogOpen: ui != null && ui.IsModalOpen);

        void ShowSettings(Action done)
        {
            Switch(ScreenView.Settings);
            var page = ui.Page("Settings", "Server access for the capture app.",
                string.IsNullOrWhiteSpace(appToken) ? null : done);
            var input = ui.Input(page, "App token", password: true, limit: 256);
            var save = ui.Button(page, "Save Token", () =>
            {
                appToken = input.text.Trim();
                if (appToken.Length == 0) return;
                PlayerPrefs.SetString(TokenKey, appToken);
                PlayerPrefs.Save();
                done();
            }, primary: true, interactable: false);
            input.onValueChanged.AddListener(value => save.interactable = !string.IsNullOrWhiteSpace(value));
            if (config == null) ui.Label(page, configError, muted: true);
        }

        void ShowHome() => ShowHome(null);

        void ShowHome(string message)
        {
            Switch(ScreenView.Home);
            var page = ui.Page("Eutopos Capture", "Capture and upload indoor map photos.");
            ui.Button(page, "New Map Capture", ShowName, primary: true);
            ui.Button(page, "Change Token", () => ShowSettings(ShowHome));
            if (message != null) ui.Label(page, message);
            try
            {
                ShowSessionLinks(page, "Unfinished Sessions", CaptureSession.Unfinished(workspace));
                ShowSessionLinks(page, "Upload History", CaptureSession.Submitted(workspace));
            }
            catch (IOException)
            {
                ui.Label(page, "Could not read session list.");
            }
        }

        void ShowSessionLinks(Transform page, string label, System.Collections.Generic.IReadOnlyList<string> paths)
        {
            if (paths.Count == 0) return;
            ui.Label(page, label, bold: true);
            foreach (string path in paths)
                ui.Button(page, Path.GetFileName(path), () => Resume(path));
        }

        void Resume(string path)
        {
            try
            {
                UseSession(CaptureSession.Open(path), reopening: true);
                switch (session.Stage)
                {
                    case SessionStage.Recording: ShowCamera(false); break;
                    case SessionStage.Testing: ShowCamera(true); break;
                    case SessionStage.Packaged:
                    case SessionStage.Uploading: ShowUpload(); break;
                    case SessionStage.Submitted: ShowStatus(); break;
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is JsonException)
            {
                ShowHome("Could not open session.");
            }
        }

        void ShowName()
        {
            Switch(ScreenView.Name);
            building = null;
            buildings = null;
            areaName = "";
            existingArea = null;
            newArea = true;
            nameTime = DateTime.Now;
            _ = LoadBuildings();
        }

        async Task LoadBuildings()
        {
            if (screen != ScreenView.Name) Switch(ScreenView.Name);
            int current = revision;
            var page = ui.Page("Map Setup", "Choose a building and mapping area.", ShowHome);
            ui.Label(page, "Loading buildings...", muted: true);
            try
            {
                var loaded = await Api().ListBuildings();
                if (revision != current || this == null) return;
                buildings = loaded;
                RenderName();
            }
            catch (Exception e)
            {
                if (revision == current && this != null)
                    ShowFailure("Map Setup", e, () => _ = LoadBuildings(), ShowHome);
            }
        }

        void RenderName()
        {
            var page = ui.Page("Map Setup", "Choose a building and mapping area.", ShowHome);
            ui.Label(page, "Building", bold: true);
            if (buildings.Count == 0) ui.Label(page, "No buildings on server yet.", muted: true);
            foreach (var item in buildings)
                ui.Button(page, item.Name, () =>
                {
                    building = item;
                    existingArea = null;
                    RenderName();
                }, primary: item == building, height: 64);
            if (building == null) return;

            ui.Label(page, "Area", bold: true);
            ui.Button(page, "New Area", () => { newArea = true; RenderName(); }, primary: newArea, height: 64);
            ui.Button(page, "Re-capture Area", () => { newArea = false; RenderName(); },
                primary: !newArea, height: 64);
            if (newArea) RenderNewArea(page);
            else RenderExistingAreas(page);
        }

        void RenderNewArea(Transform page)
        {
            var input = ui.Input(page, "Area name");
            input.SetTextWithoutNotify(areaName);
            var hint = ui.Label(page, "", muted: true);
            var start = ui.Button(page, "Start Capture", () =>
                StartSession(areaName.Trim(), AreaId.FromName(areaName, nameTime), building.Id), primary: true);
            void Validate(string value)
            {
                areaName = value;
                string id = AreaId.FromName(value, nameTime);
                bool exists = CapturePolicy.AreaExists(id, buildings);
                hint.text = exists ? "Area already exists. Select it from the list to re-capture." : "Area ID · " + id;
                start.interactable = !string.IsNullOrWhiteSpace(value) && !exists;
            }
            input.onValueChanged.AddListener(Validate);
            Validate(areaName);
        }

        void RenderExistingAreas(Transform page)
        {
            if (building.AreaIds.Count == 0) ui.Label(page, "This building has no areas yet.", muted: true);
            foreach (string id in building.AreaIds)
                ui.Button(page, id, () => { existingArea = id; RenderName(); },
                    primary: existingArea == id, height: 64);
            ui.Button(page, "Start Capture", () => StartSession(existingArea, existingArea, null),
                primary: true, interactable: existingArea != null);
        }

        void StartSession(string name, string id, int? buildingId)
        {
            try
            {
                UseSession(CaptureSession.Create(workspace, name, id, buildingId, DateTime.UtcNow), reopening: false);
                ShowCamera(false);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException)
            {
                ShowHome("Could not create a new session. Check storage and try again.");
            }
        }

        void UseSession(CaptureSession value, bool reopening)
        {
            bool sameSession = reopening && session?.Dir == value.Dir;
            session = value;
            if (sameSession)
            {
                if (session.RecoveryNote != null) SetNotice(session.RecoveryNote, 8);
                return;
            }
            continuity = new PoseContinuity();
            trackingGate = new CaptureTrackingGate();
            baseSegment = reopening ? session.Records(MapRole).Concat(session.Records(TestRole))
                .Select(photo => photo.Segment + 1).DefaultIfEmpty(0).Max() : 0;
            overlay.Start(CurrentSegment, continuity.FrameEpoch);
            segmentNotices.Reset(reopening, session.Count(MapRole) + session.Count(TestRole));
            if (baseSegment > 0) trackingGate.Interrupt();
            auto = true;
            autoPaused = false;
            pointDisplay = false;
            points.Clear();
            anchorTracker?.ClearSession();
            hasPrevTrackedPose = false;
            notice = null;
            noticeIsWarning = true;
            freeBytes = AvailableStorage();
            nextStorage = nextHud = 0;
            if (session.RecoveryNote != null) SetNotice(session.RecoveryNote, 8);
        }

        void ShowCamera(bool test)
        {
            Switch(test ? ScreenView.Test : ScreenView.Record);
            cameraOpenedAt = Time.realtimeSinceStartupAsDouble;
            nextDiagnostic = cameraOpenedAt + 1;
            nextThermalHeadroom = cameraOpenedAt;
            ResetPerfWindow();
            lastThermal = ThermalStatus();
            lastThermalHeadroom = QueryThermalHeadroom(cameraOpenedAt);
            lastFrameMs = 0f;
            WriteDiagnostic(CapturePerf.FeatureResetLine(0));
            tracking = false;
            autoPaused = false;
            trackingGate.ResetStability();
            cameraUi = ui.CameraPage(
                test: test,
                onExit: RequestExitCamera,
                onUndo: Undo,
                onShutter: OnShutterPressed,
                onFinish: RequestFinishCamera,
                onSelectManual: () => SetAutoMode(false),
                onSelectAuto: () => SetAutoMode(true),
                onTogglePoints: () =>
                {
                    if (!bench.PointsOverlay) return;
                    pointDisplay = !pointDisplay;
                    points.SetVisible(pointDisplay);
                    UpdateHud();
                },
                onResume: () =>
                {
                    trackingGate.ConfirmResume();
                    if (!trackingGate.NeedsResume)
                    {
                        string segmentNotice = segmentNotices.ConsumeOnResume();
                        if (segmentNotice != null) SetNotice(segmentNotice, 8);
                    }
                    UpdateHud();
                });
            RebuildFrustums();
            UpdateHud();
        }

        void SetAutoMode(bool enableAuto)
        {
            if (screen != ScreenView.Record || trackingGate.NeedsResume || ui.IsModalOpen) return;
            auto = enableAuto;
            autoPaused = false;
            UpdateHud();
        }

        void OnShutterPressed()
        {
            if (!IsCamera || ui.IsModalOpen || !trackingGate.CanCapture) return;
            if (screen == ScreenView.Record && auto)
            {
                // Opsi A (terkunci): Shutter saat Auto aktif = Pause / Resume Auto tanpa mengakhiri sesi
                autoPaused = !autoPaused;
                UpdateHud();
                return;
            }
            RequestShot(manual: true);
        }

        void RequestExitCamera()
        {
            if (taking || ui.IsModalOpen) return;
            int mapCount = session.Count(MapRole);
            int testCount = session.Count(TestRole);
            if (!CaptureHudPolicy.NeedsExitConfirmation(mapCount, testCount))
            {
                ShowHome();
                return;
            }
            ui.ShowConfirmDialog(
                title: "Exit to Home?",
                body: CaptureHudPolicy.ExitDialogMessage(mapCount, testCount),
                cancelLabel: "Keep Capturing",
                confirmLabel: "Save Draft & Exit",
                warningAccent: false,
                onConfirm: ShowHome);
        }

        void RequestFinishCamera()
        {
            if (taking || ui.IsModalOpen) return;
            if (screen == ScreenView.Record)
            {
                int mapCount = session.Count(MapRole);
                if (mapCount < 1) return;
                float distanceM = CapturePolicy.DistanceM(session.Records(MapRole));
                string msg = CaptureHudPolicy.FinishRecordDialogMessage(mapCount, distanceM, out bool softWarning);
                ui.ShowConfirmDialog(
                    title: softWarning ? "Low map photo count" : "Continue to Test Photos?",
                    body: msg,
                    cancelLabel: "Keep Capturing",
                    confirmLabel: softWarning ? "Continue Anyway" : "Take Test Photos",
                    warningAccent: softWarning,
                    onConfirm: FinishCamera);
            }
            else if (screen == ScreenView.Test)
            {
                int testCount = session.Count(TestRole);
                if (testCount < CapturePolicy.MinTestPhotos) return;
                ui.ShowConfirmDialog(
                    title: "Start Upload?",
                    body: CaptureHudPolicy.FinishTestDialogMessage(session.Count(MapRole), testCount),
                    cancelLabel: "Keep Capturing",
                    confirmLabel: "Start Upload",
                    warningAccent: false,
                    onConfirm: FinishCamera);
            }
        }

        void Update()
        {
            if (ui == null) return;
            ui.FitSafeArea();
            if (!IsCamera || paused) return;
            double now = Time.realtimeSinceStartupAsDouble;
            // Catat durasi frame aktif sebelum ObservePose agar TrackingLossLine membawa durasi frame macet yang sama.
            lastFrameMs = Time.unscaledDeltaTime * 1000f;
            if (now >= nextStorage)
            {
                freeBytes = AvailableStorage();
                nextStorage = now + 1;
            }
            ObservePose(ToNum(arCamera.transform.position), ToNum(arCamera.transform.rotation), now,
                arSession.subsystem?.trackingState == TrackingState.Tracking);
            SamplePerformance(now);
            anchorTracker?.Tick(now);
            if (taking && now >= shotTimeout)
            {
                StopShot();
                SetNotice("Camera did not return a photo.");
            }
            if (deviceBridge != null && deviceBridge.ConsumeVolumeShutterPress() && CanUseVolumeShutterNow())
            {
                RequestShot(manual: true);
            }
            if (CaptureHudPolicy.CanAutoTrigger(
                isRecordStage: screen == ScreenView.Record,
                autoMode: auto,
                autoPaused: autoPaused,
                canCapture: trackingGate.CanCapture,
                taking: taking,
                paused: paused,
                dialogOpen: ui.IsModalOpen))
            {
                RequestShot(manual: false);
            }
            if (screen == ScreenView.Record && auto && !autoPaused && trackingGate.CanCapture && cameraUi != null)
            {
                cameraUi.SetAutoProgress(ComputeAutoProgress());
            }
            if (now >= nextHud)
            {
                UpdateHud();
                nextHud = now + 0.15;
            }
        }

        float ComputeAutoProgress()
        {
            var photos = session.Records(MapRole);
            var last = photos.Count > 0 ? photos[photos.Count - 1] : null;
            if (last?.Segment != CurrentSegment) last = null;
            var pose = arCamera.transform;
            return CaptureHudPolicy.AutoProgress(
                hasPrevious: last != null,
                position: ToNum(pose.position),
                rotation: ToNum(pose.rotation),
                previousPosition: last?.Position ?? default,
                previousRotation: last?.Rotation ?? NQuaternion.Identity);
        }

        void ObservePose(NVector position, NQuaternion rotation, double now, bool isTracking)
        {
            bool hadPrevPose = hasPrevTrackedPose;
            NVector beforePos = prevTrackedPos;
            NQuaternion beforeRot = prevTrackedRot;

            bool trackingChanged = tracking != isTracking;
            tracking = isTracking;
            continuity.Observe(position, now, tracking);
            bool segmentChanged = overlay.Current != CurrentSegment;
            bool epochChanged = overlay.Observe(CurrentSegment, continuity.FrameEpoch);
            bool eventDetected = continuity.Event != null;
            if (continuity.Event == "position_jump")
            {
                float jumpM = hadPrevPose ? NVector.Distance(beforePos, position) : 0f;
                float yawDeg = hadPrevPose ? AnchorFrames.YawDifferenceDeg(beforeRot, rotation) : 0f;
                WriteDiagnostic(CapturePerf.CorrectionLine(now - cameraOpenedAt, jumpM, yawDeg,
                    TotalPhotos(), CurrentSegment, lastThermal, lastFeatureP50,
                    hadPrevPose ? (float?)beforePos.Y : null, position.Y));
            }
            else if (continuity.Event == "tracking_lost")
            {
                try { session.RecordTrackingLoss(); }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    SetNotice("Could not record tracking loss.");
                }
                WriteDiagnostic(CapturePerf.TrackingLossLine(now - cameraOpenedAt,
                    ARSession.notTrackingReason.ToString(), TotalPhotos(), lastThermal, lastFrameMs));
            }
            if (isTracking)
            {
                prevTrackedPos = position;
                prevTrackedRot = rotation;
                hasPrevTrackedPose = true;
            }
            else if (continuity.Event == "tracking_lost")
            {
                hasPrevTrackedPose = false;
            }
            trackingGate.Observe(now, tracking, eventDetected);
            if (!trackingGate.CanCapture) StopShot();
            if (segmentNotices.NeedsNoticeUpdate(tracking, segmentChanged, epochChanged))
            {
                // Tunggu sampel tracking pertama, lalu simpan pesan sampai banner resume ditutup.
                segmentNotices.UpdateNotice(session.Records(MapRole), session.Records(TestRole), overlay, baseSegment);
            }
            if (eventDetected || epochChanged)
            {
                RebuildFrustums();
                UpdateHud();
            }
            if (trackingChanged) frustums.gameObject.SetActive(tracking && bench.FrustumOverlay);
        }

        void RequestShot(bool manual)
        {
            if (!IsCamera || taking || paused || frameCapture.IsEncoding || !trackingGate.CanCapture ||
                (ui != null && ui.IsModalOpen)) return;
            bool test = screen == ScreenView.Test;
            string role = CurrentRole;
            var photos = session.Records(role);
            var last = photos.Count > 0 ? photos[photos.Count - 1] : null;
            if (last?.Segment != CurrentSegment) last = null;
            var pose = arCamera.transform;
            NVector pos = ToNum(pose.position);
            ShotDecision decision = manual
                ? CapturePolicy.Manual(tracking, continuity.Speed, photos.Count, freeBytes)
                : CapturePolicy.Auto(tracking, continuity.Speed, pos, ToNum(pose.rotation), last != null,
                    last?.Position ?? default, last?.Rotation ?? NQuaternion.Identity, photos.Count, freeBytes);
            if (test && decision == ShotDecision.Capture)
                decision = CapturePolicy.TestShot(tracking, continuity.Speed, pos, photos.Select(p => p.Position).ToArray());
            if (decision != ShotDecision.Capture)
            {
                if (manual) SetNotice(CapturePolicy.Reason(decision));
                return;
            }
            int current = revision;
            taking = true;
            shotTimeout = Time.realtimeSinceStartupAsDouble + 2;
            frameCapture.Request((frame, error) => ReceivePhoto(current, role, frame, error, manual),
                frame => CheckShotPose(ToNum(frame.CamPosU), ToNum(frame.CamRotU)));
            UpdateHud();
        }

        bool CheckShotPose(NVector position, NQuaternion rotation)
        {
            double now = Time.realtimeSinceStartupAsDouble;
            bool isTracking = arSession.subsystem?.trackingState == TrackingState.Tracking;
            // Callback kamera dapat tiba sebelum Update melihat posisi baru.
            if (isTracking && !continuity.WouldJump(position, now)) return true;
            ObservePose(position, rotation, now, isTracking);
            return false;
        }

        void ReceivePhoto(int current, string role, CapturedFrame frame, string error, bool manual)
        {
            if (revision != current) return;
            taking = false;
            if (!IsCamera || paused || !trackingGate.CanCapture || (ui != null && ui.IsModalOpen)) return;
            if (Time.realtimeSinceStartupAsDouble >= shotTimeout)
            {
                SetNotice("Camera did not return a photo.");
                return;
            }
            if (frame == null)
            {
                if (manual) SetNotice(error ?? "Camera is not ready.");
                return;
            }
            long callbackStart = Stopwatch.GetTimestamp();
            var position = ToNum(frame.CamPosU);
            if (!CheckShotPose(ToNum(arCamera.transform.position), ToNum(arCamera.transform.rotation))) return;
            if (role == TestRole)
            {
                var decision = CapturePolicy.TestShot(true, continuity.Speed, position,
                    session.Records(TestRole).Select(p => p.Position).ToArray());
                if (decision != ShotDecision.Capture)
                {
                    SetNotice(CapturePolicy.Reason(decision));
                    return;
                }
            }

            try
            {
                long saveStart = Stopwatch.GetTimestamp();
                session.Add(role, frame.Jpeg, new FrameRecord
                {
                    TimestampNs = frame.TimestampNs, Position = position, Rotation = ToNum(frame.CamRotU),
                    Tracking = "Tracking", K = frame.K, Segment = CurrentSegment,
                });
                double saveMs = CapturePerf.ElapsedMs(saveStart);
                if (role == MapRole)
                {
                    var mapRecords = session.Records(MapRole);
                    if (mapRecords.Count > 0) anchorTracker?.AttachMapPhoto(mapRecords[mapRecords.Count - 1]);
                }
                freeBytes = Math.Max(0, freeBytes - frame.Jpeg.LongLength);
                RebuildFrustums();
                cameraUi?.TriggerCaptureFeedback();
                CaptureDeviceBridge.TriggerLightHaptic();
                UpdateHud();
                WriteDiagnostic(CapturePerf.ShotLine(session.Count(MapRole) + session.Count(TestRole),
                    frame.ConvertMs, frame.RotateMs, frame.EncodeMs, saveMs,
                    frame.MainMs + CapturePerf.ElapsedMs(callbackStart)));
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException)
            {
                auto = false;
                SetNotice("Could not save photo. Check storage space.");
            }
        }

        void StopShot()
        {
            if (!taking) return;
            taking = false;
            frameCapture.Request(null);
        }

        void Undo()
        {
            if (taking || ui.IsModalOpen) return;
            try
            {
                string removedMapFile = null;
                if (CurrentRole == MapRole)
                {
                    var mapRecords = session.Records(MapRole);
                    if (mapRecords.Count > 0) removedMapFile = mapRecords[mapRecords.Count - 1].File;
                }
                if (session.UndoLast(CurrentRole))
                {
                    if (removedMapFile != null) anchorTracker?.RemoveMapPhoto(removedMapFile);
                    RebuildFrustums();
                    SetNotice("1 photo removed", 2.5, warning: false);
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                SetNotice("Could not remove the last photo.");
            }
            UpdateHud();
        }

        void FinishCamera()
        {
            if (taking) return;
            try
            {
                if (screen == ScreenView.Record && session.Count(MapRole) > 0)
                {
                    WriteAnchoredSnapshot();
                    session.SetStage(SessionStage.Testing);
                    ShowCamera(true);
                }
                else if (screen == ScreenView.Test && session.Count(TestRole) >= CapturePolicy.MinTestPhotos)
                {
                    session.SetStage(SessionStage.Packaged);
                    ShowUpload();
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                SetNotice("Could not save session changes.");
            }
        }

        void WriteAnchoredSnapshot()
        {
            if (session == null || anchorTracker == null) return;
            anchorTracker.WriteAnchoredFile(session.Dir, session.Records(MapRole));
        }

        void RebuildFrustums()
        {
            if (session == null) return;
            if (!bench.FrustumOverlay)
            {
                frustums.gameObject.SetActive(false);
                return;
            }
            frustums.Rebuild(session.Records(MapRole), session.Records(TestRole), overlay,
                anchorTracker != null ? (Func<FrameRecord, (NVector, NQuaternion)>)anchorTracker.ResolvePose : null);
        }

        void SetNotice(string message, double seconds = 2, bool warning = true)
        {
            notice = message;
            noticeIsWarning = warning;
            noticeUntil = Time.realtimeSinceStartupAsDouble + seconds;
        }

        void UpdateHud()
        {
            if (!IsCamera || cameraUi == null) return;
            bool isTest = screen == ScreenView.Test;
            int count = session.Count(CurrentRole);
            float distanceM = isTest ? 0f : CapturePolicy.DistanceM(session.Records(MapRole));
            var elapsed = DateTime.UtcNow - session.StartedUtc;

            cameraUi.TelemetryText.text = CaptureHudPolicy.TelemetryLine(isTest, count, distanceM);
            cameraUi.DurationText.text = CaptureHudPolicy.DurationText(elapsed);
            cameraUi.SetTrackingIndicator(CaptureHudPolicy.TrackingLevel(
                tracking, trackingGate.IsStable, trackingGate.NeedsResume, continuity.Speed));
            cameraUi.SetStorageAlert(CaptureHudPolicy.StorageAlert(freeBytes), CaptureHudPolicy.StorageAlertText(freeBytes));

            cameraUi.SetResumeBanner(trackingGate.NeedsResume, trackingGate.IsStable);

            // Micro-toast kontekstual (disembunyikan saat banner Lanjut segmen mengambil prioritas utama di zona bawah)
            string activeToast = null;
            bool toastWarn = true;
            if (!trackingGate.NeedsResume)
            {
                if (Time.realtimeSinceStartupAsDouble < noticeUntil && !string.IsNullOrEmpty(notice))
                {
                    activeToast = notice;
                    toastWarn = noticeIsWarning;
                }
                else if (freeBytes < CapturePolicy.MinFreeBytes)
                {
                    activeToast = CapturePolicy.Reason(ShotDecision.LowStorage);
                }
                else if (!trackingGate.IsStable)
                {
                    activeToast = tracking ? "Waiting for stable tracking..." : "Tracking not ready";
                }
                else if (continuity.Speed > CapturePolicy.MaxSpeedMps)
                {
                    activeToast = CapturePolicy.Reason(ShotDecision.TooFast);
                }
            }
            cameraUi.SetToast(activeToast, toastWarn);

            cameraUi.SetModeSwitcher(visible: !isTest, autoMode: auto, locked: trackingGate.NeedsResume);
            var shutterMode = CaptureHudPolicy.ShutterMode(isTest, auto, autoPaused, trackingGate.CanCapture);
            float autoProgress = shutterMode == ShutterVisualMode.AutoActive ? ComputeAutoProgress() : 0f;
            cameraUi.SetShutterState(shutterMode, autoProgress,
                interactable: !taking && !frameCapture.IsEncoding && trackingGate.CanCapture);
            cameraUi.SetUndoEnabled(count > 0 && !taking);
            cameraUi.SetFinishEnabled(!taking && count >= (isTest ? CapturePolicy.MinTestPhotos : 1));
            cameraUi.SetPointsActive(pointDisplay);
        }

        int TotalPhotos() => session == null ? 0 : session.Count(MapRole) + session.Count(TestRole);

        void OnCameraFrame(ARCameraFrameEventArgs args)
        {
            if (!IsCamera || paused || !args.timestampNs.HasValue) return;
            long ts = args.timestampNs.Value;
            // Sertakan timestamp terakhir jendela sebelumnya agar jeda lintas batas 1 detik tetap tercatat.
            if (cameraTimestampsNs.Count == 0 && hasLastCameraTimestamp)
                cameraTimestampsNs.Add(lastCameraTimestampNs);
            cameraTimestampsNs.Add(ts);
            lastCameraTimestampNs = ts;
            hasLastCameraTimestamp = true;
        }

        void OnFeaturePoints(ARTrackablesChangedEventArgs<ARPointCloud> change)
        {
            if (!IsCamera || paused) return;
            featurePositions.Clear();
            bool hasPositions = CopyFeaturePoints(change.added);
            hasPositions |= CopyFeaturePoints(change.updated);
            if (hasPositions)
                featureHealth.AddFrame(Time.realtimeSinceStartupAsDouble, featurePositions, ToNum(arCamera.transform.position));
        }

        bool CopyFeaturePoints(IReadOnlyList<ARPointCloud> clouds)
        {
            bool hasPositions = false;
            for (int cloudIndex = 0; cloudIndex < clouds.Count; cloudIndex++)
            {
                var cloud = clouds[cloudIndex];
                var positions = cloud.positions;
                if (!positions.HasValue) continue;
                hasPositions = true;
                var samples = positions.Value;
                var toWorld = cloud.transform.localToWorldMatrix;
                for (int i = 0; i < samples.Length; i++)
                {
                    Vector3 point = toWorld.MultiplyPoint3x4(samples[i]);
                    if (float.IsFinite(point.x) && float.IsFinite(point.y) && float.IsFinite(point.z))
                        featurePositions.Add(ToNum(point));
                }
            }
            return hasPositions;
        }

        void ResetPerfWindow()
        {
            featureHealth.ResetWindow();
            lastFeatureP50 = null;
            frameSamples.Clear();
            cpuMainSamples.Clear();
            cpuRenderSamples.Clear();
            gpuSamples.Clear();
            cameraTimestampsNs.Clear();
            hasLastCameraTimestamp = false;
        }

        void SamplePerformance(double now)
        {
            float frameMs = lastFrameMs;
            frameSamples.Add(frameMs);

            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, frameTimings) > 0)
            {
                var timing = frameTimings[0];
                if (timing.cpuMainThreadFrameTime > 0 && double.IsFinite(timing.cpuMainThreadFrameTime))
                    cpuMainSamples.Add((float)timing.cpuMainThreadFrameTime);
                if (timing.cpuRenderThreadFrameTime > 0 && double.IsFinite(timing.cpuRenderThreadFrameTime))
                    cpuRenderSamples.Add((float)timing.cpuRenderThreadFrameTime);
                if (timing.gpuFrameTime > 0 && double.IsFinite(timing.gpuFrameTime))
                    gpuSamples.Add((float)timing.gpuFrameTime);
            }

            if (frameMs > 100f)
            {
                WriteDiagnostic(CapturePerf.StallLine(now - cameraOpenedAt, frameMs, TotalPhotos(),
                    frameCapture.IsEncoding, points != null ? points.PointCount : 0,
                    frustums != null ? frustums.FrustumCount : 0, tracking, lastThermal));
            }

            if (now < nextDiagnostic) return;
            // Jaga irama 1 detik tanpa drift frame_dt agar jendela M1 [-1 s, +3 s] tidak bolong.
            nextDiagnostic = (now - nextDiagnostic < 1.0) ? nextDiagnostic + 1.0 : now + 1.0;

            var gaps = CapturePerf.CameraGaps(cameraTimestampsNs, 50.0);
            var window = new FrameWindow
            {
                FrameMs = CapturePerf.FrameStats(frameSamples),
                CpuMainMs = CapturePerf.FrameStats(cpuMainSamples),
                CpuRenderMs = CapturePerf.FrameStats(cpuRenderSamples),
                GpuMs = CapturePerf.FrameStats(gpuSamples),
                CameraGapCount50Ms = gaps.Count,
                CameraGapMaxMs = gaps.MaxMs,
            };
            frameSamples.Clear();
            cpuMainSamples.Clear();
            cpuRenderSamples.Clear();
            gpuSamples.Clear();
            cameraTimestampsNs.Clear();

            lastThermal = ThermalStatus();
            float headroom = QueryThermalHeadroom(now);
            if (window.FrameMs.HasValue)
            {
                WriteDiagnostic(CapturePerf.WindowLine(now - cameraOpenedAt, TotalPhotos(),
                    CurrentSegment, tracking, session.TrackingLosses, window, lastThermal, headroom,
                    Profiler.GetMonoUsedSizeLong(), Profiler.GetMonoHeapSizeLong(), GC.CollectionCount(0)));
            }
            var features = featureHealth.Flush(now);
            lastFeatureP50 = features.Frames > 0 ? (int?)features.PointsP50 : null;
            WriteDiagnostic(CapturePerf.FeaturesLine(now - cameraOpenedAt, features, arCamera.transform.position.y,
                tracking, ARSession.notTrackingReason.ToString(), TotalPhotos(), CurrentSegment));
            if (featureHealth.ShouldShowHint(features, bench.FeatureHintMinPoints, now))
                SetNotice("Few details here. Point the camera at doors, signs or the ceiling edge.", 3);

            if (anchorTracker != null)
            {
                var snap = anchorTracker.SnapshotMetrics();
                WriteDiagnostic(CapturePerf.AnchorsLine(now - cameraOpenedAt, snap.Count, snap.Tracking,
                    snap.DispMedianM, snap.DispMaxM, snap.DispMaxDeg));
            }
            perfLog?.FlushAsync();
        }

        PerfLogWriter EnsurePerfLog()
        {
            if (session == null) return null;
            string path = Path.Combine(Application.persistentDataPath, "capture-diagnostics",
                Path.GetFileName(session.Dir) + ".jsonl");
            if (perfLog != null && perfLog.FilePath == path) return perfLog;
            perfLog?.FlushAsync();
            perfLog = new PerfLogWriter(path, message => Debug.LogWarning(message));
            perfLog.Enqueue(bench.DiagnosticLine());
            return perfLog;
        }

        void WriteDiagnostic(string line) => EnsurePerfLog()?.Enqueue(line);

        float QueryThermalHeadroom(double now)
        {
            // Android membatasi laju panggilan getThermalHeadroom (~10 detik); pakai cache di antara panggilan.
            if (now >= nextThermalHeadroom)
            {
                lastThermalHeadroom = ThermalHeadroom();
                nextThermalHeadroom = now + 10.0;
            }
            return lastThermalHeadroom;
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        void EnsureAndroidPower()
        {
            if (androidPowerInit) return;
            androidPowerInit = true;
            try
            {
                using var version = new AndroidJavaClass("android.os.Build$VERSION");
                androidSdkInt = version.GetStatic<int>("SDK_INT");
                if (androidSdkInt < 29) return;
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                androidPowerManager = activity?.Call<AndroidJavaObject>("getSystemService", "power");
            }
            catch (AndroidJavaException)
            {
                androidPowerManager = null;
            }
        }
#endif

        int ThermalStatus()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                EnsureAndroidPower();
                if (androidSdkInt < 29 || androidPowerManager == null) return -1;
                return androidPowerManager.Call<int>("getCurrentThermalStatus");
            }
            catch (AndroidJavaException)
            {
                return -1;
            }
#else
            return -1;
#endif
        }

        float ThermalHeadroom()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                EnsureAndroidPower();
                if (androidSdkInt < 30 || androidPowerManager == null) return -1f;
                float headroom = androidPowerManager.Call<float>("getThermalHeadroom", 10);
                return float.IsFinite(headroom) ? headroom : -1f;
            }
            catch (AndroidJavaException)
            {
                return -1f;
            }
#else
            return -1f;
#endif
        }

        long AvailableStorage()
        {
            try
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                using var stat = new AndroidJavaObject("android.os.StatFs", Application.persistentDataPath);
                return stat.Call<long>("getAvailableBytes");
#else
                return new DriveInfo(Path.GetPathRoot(workspace)).AvailableFreeSpace;
#endif
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is AndroidJavaException)
            {
                return 0;
            }
        }

        void ShowUpload()
        {
            Switch(ScreenView.Upload);
            var page = ui.Page("Upload", session.AreaName);
            var status = ui.Label(page, "Preparing photo packages...");
            ui.Button(page, "Pause", PauseTransfer);
            _ = Upload(status, revision);
        }

        async Task Upload(Text status, int current)
        {
            var run = new CancellationTokenSource();
            transfer = run;
            var ct = run.Token;
            int sleepBefore = Screen.sleepTimeout;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            try
            {
                var active = session;
                string version = Application.version;
                string model = SystemInfo.deviceModel;
                var files = await Task.Run(() => new[] { Package(active, MapRole, version, model),
                    Package(active, TestRole, version, model) }, ct);
                ct.ThrowIfCancellationRequested();
                var auth = Auth();
                if (active.JobId == null)
                {
                    int id = await new CaptureApi(http, auth).CreateJob(active.AreaId, active.AreaName,
                        files.Select(f => (f.name, f.role, f.size)).ToArray(), active.BuildingId);
                    active.SetJobId(id);
                }
                ct.ThrowIfCancellationRequested();
                active.SetStage(SessionStage.Uploading);
                var uploader = new TusUploader(http, auth);
                long done = 0, total = files.Sum(f => f.size);
                foreach (var file in files)
                {
                    ct.ThrowIfCancellationRequested();
                    string stateFile = active.UploadStatePath(file.role);
                    var state = UploadState.LoadOrCreate(stateFile, active.JobId.Value, file.name, file.path, file.size);
                    long baseBytes = done;
                    var progress = new Progress<double>(fraction =>
                    {
                        if (this != null && current == revision)
                            status.text = "Uploading " + ((baseBytes + fraction * file.size) / total).ToString("P0");
                    });
                    await uploader.Upload(state, stateFile, progress, ct);
                    done += file.size;
                }
                active.SetStage(SessionStage.Submitted);
                if (this != null && current == revision) ShowStatus();
            }
            catch (OperationCanceledException)
            {
                if (this != null && current == revision)
                    ShowUploadFailure("Upload paused.", null);
            }
            catch (Exception e)
            {
                if (this != null && current == revision) ShowUploadFailure(FailureMessage(e), e);
            }
            finally
            {
                if (transfer == run) transfer = null;
                run.Dispose();
                Screen.sleepTimeout = sleepBefore;
            }
        }

        static (string name, string role, string path, long size) Package(CaptureSession active, string role,
            string version, string model)
        {
            string path = FramePackage.PrepareForUpload(active, role,
                CaptureMeta.Json(version, model, active.StartedUtc, active.Count(role), active.TrackingLosses, role), "{}");
            return (Path.GetFileName(path), role, path, new FileInfo(path).Length);
        }

        void ShowUploadFailure(string message, Exception error)
        {
            var page = ui.Page("Upload", session.AreaName, ShowHome);
            ui.Label(page, message);
            if (error is CaptureHttpException { Kind: FailureKind.JobClosed })
            {
                ui.Button(page, "Create New Job", () =>
                {
                    try { session.ResetUpload(); ShowUpload(); }
                    catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                    {
                        ShowUploadFailure("Could not reset upload state.", error);
                    }
                }, primary: true);
                return;
            }
            ui.Button(page, "Retry", ShowUpload, primary: true);
            if (error is CaptureHttpException { Kind: FailureKind.TokenRejected })
                ui.Button(page, "Change Token", () => ShowSettings(ShowUpload));
        }

        void ShowStatus()
        {
            Switch(ScreenView.Status);
            var page = ui.Page("Status", session.AreaName, ShowHome);
            if (session.JobId.HasValue) ui.Label(page, $"Job #{session.JobId.Value}", muted: true);
            var label = ui.Label(page, "Loading job status...", bold: true);
            _ = Poll(label, revision, session.JobId);
        }

        async Task Poll(Text label, int current, int? job)
        {
            try
            {
                if (!job.HasValue) throw new InvalidOperationException("Session does not have a job yet.");
                var api = Api();
                while (this != null && revision == current)
                {
                    if (!paused)
                    {
                        var snapshot = await api.GetJob(job.Value);
                        if (this == null || revision != current) return;
                        var display = JobStatusView.Map(snapshot);
                        label.text = display.text;
                        if (display.view == JobView.Held || display.view == JobView.Failed)
                        {
                            ui.Button(label.transform.parent, "Re-capture",
                                () => StartSession(session.AreaName, session.AreaId, null), primary: true);
                            return;
                        }
                        if (display.view == JobView.ReadyToTest || display.view == JobView.Deleting) return;
                    }
                    await Task.Delay(TimeSpan.FromSeconds(5));
                }
            }
            catch (Exception e)
            {
                if (this != null && revision == current) ShowFailure("Status", e, ShowStatus, ShowHome);
            }
        }

        void ShowFailure(string title, Exception error, Action retry, Action back)
        {
            var page = ui.Page(title, null, back);
            ui.Label(page, FailureMessage(error));
            ui.Button(page, "Retry", retry, primary: true);
            if (error is CaptureHttpException { Kind: FailureKind.TokenRejected })
                ui.Button(page, "Change Token", () => ShowSettings(retry));
        }

        static string FailureMessage(Exception error) => error switch
        {
            CaptureHttpException { Kind: FailureKind.TokenRejected } =>
                "App token rejected. Check or update your token in Settings.",
            CaptureHttpException { Kind: FailureKind.AccessRedirect } => "Cloudflare Access denied the request.",
            CaptureHttpException { Kind: FailureKind.JobClosed } => "This job is no longer accepting uploads.",
            CaptureHttpException { Kind: FailureKind.Retryable } => "Connection issue.",
            CaptureHttpException httpError => httpError.Detail,
            IOException => "Could not read or write session files.",
            _ => error.Message,
        };

        CaptureApi Api() => new CaptureApi(http, Auth());

        CaptureAuth Auth()
        {
            if (config == null) throw new InvalidOperationException("Server configuration is missing in this APK.");
            return new CaptureAuth { BaseUrl = config.BaseUrl, ClientId = config.ClientId,
                ClientSecret = config.ClientSecret, AppToken = appToken };
        }

        void OnApplicationPause(bool isPaused)
        {
            paused = isPaused;
            if (!isPaused)
            {
                if (IsCamera)
                {
                    nextDiagnostic = Time.realtimeSinceStartupAsDouble + 1;
                    ResetPerfWindow();
                }
                return;
            }
            StopShot();
            if (IsCamera)
            {
                revision++;
                continuity.Suspend();
                ResetPerfWindow();
                WriteDiagnostic(CapturePerf.FeatureResetLine(Time.realtimeSinceStartupAsDouble - cameraOpenedAt));
                WriteAnchoredSnapshot();
                perfLog?.FlushBlocking();
                tracking = false;
                trackingGate.Interrupt();
                frustums.gameObject.SetActive(false);
                UpdateHud();
            }
            PauseTransfer();
        }

        void PauseTransfer()
        {
            transfer?.Cancel();
            http.AbortUploads();
        }

        void OnDestroy()
        {
            if (cameraManager != null) cameraManager.frameReceived -= OnCameraFrame;
            if (pointCloudManager != null) pointCloudManager.trackablesChanged.RemoveListener(OnFeaturePoints);
            StopShot();
            PauseTransfer();
            if (IsCamera) WriteAnchoredSnapshot();
            anchorTracker?.ClearSession();
            perfLog?.FlushBlocking();
#if UNITY_ANDROID && !UNITY_EDITOR
            androidPowerManager?.Dispose();
            androidPowerManager = null;
#endif
            deviceBridge?.Dispose();
            ui?.Dispose();
        }

        // Konverter assembly aplikasi navigasi bersifat internal.
        static NVector ToNum(Vector3 value) => new NVector(value.x, value.y, value.z);
        static NQuaternion ToNum(Quaternion value) => new NQuaternion(value.x, value.y, value.z, value.w);
    }
}
