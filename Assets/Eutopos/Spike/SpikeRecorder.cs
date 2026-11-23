using System;
using System.Globalization;
using System.IO;
using Eutopos.App;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Unity.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace Eutopos.Spike
{
    public sealed class SpikeRecorder : MonoBehaviour
    {
        [SerializeField] ARSession arSession;
        [SerializeField] ARCameraManager cameraManager;

        FrameCapture capture;
        DepthCapture depth;
        readonly DepthStream depthStream = new DepthStream();
        bool smoothingObserved;
        int photosWithoutDepth;
        string screenOrientation, unexpectedDepthFormat;
        readonly JObject depthStatuses = new JObject();
        Transform cameraPose;
        StreamWriter frames, poseDiagnostics;
        PoseContinuity continuity;
        ARAnchorManager anchorManager;
        ARAnchor diagnosticAnchor;
        bool anchorRequested;
        byte[] lastPreview;
        int lastSegment;
        bool lastPoseTrusted, capturePoseTrusted;
        string guidance = "Mula-mula arahkan kamera sepanjang lorong.";
        JObject selectedConfiguration;
        JArray cameraConfigurations;
        string sessionFolder = "";
        int photos, trackingLosses, notTracking, tooFast, belowThreshold, captureFailed;
        bool cameraReady, wasTracking;
        Vector3 lastPosition;
        Quaternion lastRotation;
        TrackingState captureTracking;

        Text statusText, pathText;
        Button startButton, stopButton;
        Toggle smoothing;
        Font font;
        string message = "";

        TrackingState Tracking => arSession.subsystem?.trackingState ?? TrackingState.None;

        void Awake()
        {
            cameraPose = cameraManager.transform;
            depth = new DepthCapture(cameraManager.GetComponent<AROcclusionManager>());
            capture = gameObject.AddComponent<FrameCapture>();
            capture.IncludePreview = true;
            anchorManager = cameraManager.GetComponentInParent<ARAnchorManager>();
            if (anchorManager == null)
                anchorManager = cameraPose.root.gameObject.AddComponent<ARAnchorManager>();

            // FrameCapture handles each request synchronously in this same frameReceived dispatch.
            cameraManager.frameReceived += OnCameraFrame;
            capture.Init(cameraManager, cameraManager.GetComponent<Camera>());
            cameraManager.frameReceived += CameraConfigured;
            cameraManager.frameReceived += OnDepthFrame;

            CreateUi();
            UpdateUi();
        }

        void CameraConfigured(ARCameraFrameEventArgs _)
        {
            // FrameCapture's first frame has already selected the configuration.
            cameraReady = true;
            cameraManager.frameReceived -= CameraConfigured;
        }

        void Update()
        {
            UpdateUi();
        }

        void ObserveTracking(TrackingState tracking)
        {
            bool trackingNow = tracking == TrackingState.Tracking;
            if (wasTracking && !trackingNow) trackingLosses++;
            wasTracking = trackingNow;
        }

        void OnCameraFrame(ARCameraFrameEventArgs args)
        {
            if (frames == null) return;
            var tracking = Tracking;
            ObserveTracking(tracking);
            var position = cameraPose.position;
            var rotation = cameraPose.rotation;
            double now = Time.realtimeSinceStartupAsDouble;
            capturePoseTrusted = continuity.Observe(position, now, tracking == TrackingState.Tracking);
            if (capturePoseTrusted && !anchorRequested) AddDiagnosticAnchor(continuity, new Pose(position, rotation));
            var decision = Keyframes.Decide(tracking, continuity.Speed, position, rotation,
                photos > 0 && lastSegment == continuity.Segment && lastPoseTrusted,
                lastPosition, lastRotation);

            var row = new JObject
            {
                ["t_ns"] = args.timestampNs,
                ["sample_realtime_s"] = now,
                ["position"] = Vector(position),
                ["rotation_xyzw"] = Rotation(rotation),
                ["tracking"] = tracking.ToString(),
                ["screen_orientation"] = Screen.orientation.ToString(),
                ["pose_segment"] = continuity.Segment,
                ["pose_trusted"] = capturePoseTrusted,
                ["pose_event"] = continuity.Event,
                ["speed_mps"] = continuity.Speed,
                ["decision"] = decision.ToString(),
            };
            if (diagnosticAnchor != null)
            {
                var anchor = diagnosticAnchor.transform;
                row["anchor_position"] = Vector(anchor.position);
                row["anchor_rotation_xyzw"] = Rotation(anchor.rotation);
                row["anchor_tracking"] = diagnosticAnchor.trackingState.ToString();
                row["camera_position_relative_to_anchor"] = Vector(anchor.InverseTransformPoint(position));
                row["camera_rotation_relative_to_anchor"] = Rotation(Quaternion.Inverse(anchor.rotation) * rotation);
            }
            try { poseDiagnostics.WriteLine(row.ToString(Formatting.None)); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                StopRecording();
                message = "Log pose gagal disimpan: " + e.Message;
                return;
            }
            if (continuity.Event == "position_jump")
                guidance = "Pose meloncat. Perlambat dan jaga objek terakhir tetap terlihat.";

            switch (decision)
            {
                case KeyframeDecision.NotTracking: notTracking++; return;
                case KeyframeDecision.TooFast: tooFast++; return;
                case KeyframeDecision.BelowThreshold: belowThreshold++; return;
            }
            captureTracking = tracking;
            capture.Request(OnCaptured);
        }

        async void AddDiagnosticAnchor(PoseContinuity session, Pose pose)
        {
            anchorRequested = true;
            var result = await anchorManager.TryAddAnchorAsync(pose);
            if (!result.status.IsSuccess() || anchorManager == null) return;
            if (frames == null || continuity != session)
                anchorManager.TryRemoveAnchor(result.value);
            else
                diagnosticAnchor = result.value;
        }

        static JArray Vector(Vector3 v) => new JArray(v.x, v.y, v.z);
        static JArray Rotation(Quaternion q) => new JArray(q.x, q.y, q.z, q.w);

        void OnDepthFrame(ARCameraFrameEventArgs _)
        {
            if (frames == null) return;
            smoothingObserved = depth.SmoothingEnabled;
            depthStream.Capture(cameraManager, depth, Tracking, Time.realtimeSinceStartupAsDouble * 1000,
                cameraPose.position, cameraPose.rotation, selectedConfiguration);
        }

        void OnCaptured(CapturedFrame frame, string error)
        {
            if (frames == null) return;
            if (frame == null || frame.Jpeg == null || frame.Jpeg.Length == 0)
            {
                captureFailed++;
                message = error ?? "JPEG kamera kosong";
                return;
            }

            try
            {
                string file = (photos + 1).ToString("D6", CultureInfo.InvariantCulture) + ".jpg";
                File.WriteAllBytes(Path.Combine(sessionFolder, "images", file), frame.Jpeg);
                var overlap = FrameOverlap.Estimate(lastPreview, frame.PreviewLuma);
                string photoLine = Keyframes.FrameLine(file, frame, captureTracking,
                    continuity.Segment, capturePoseTrusted, overlap);
                frames.WriteLine(depth.Capture(photoLine, sessionFolder, Path.GetFileNameWithoutExtension(file),
                    frame.TimestampNs, out var depthStatus, out var format));
                depthStatuses[depthStatus] = (depthStatuses[depthStatus]?.Value<int>() ?? 0) + 1;
                if (depthStatus != "captured") photosWithoutDepth++;
                if (format != null) unexpectedDepthFormat = format;
                guidance = overlap switch
                {
                    OverlapResult.WeakTexture => "Tekstur sedikit. Arahkan ke tepi pintu, pilar, atau papan.",
                    OverlapResult.WeakOverlap => "Sambungan visual lemah. Jaga objek yang sama terlihat sambil bergeser.",
                    OverlapResult.Overlap when !capturePoseTrusted || lastSegment != continuity.Segment
                        => "Foto mirip. Kontinuitas pose masih perlu diperiksa.",
                    OverlapResult.Overlap when Vector3.Distance(lastPosition, frame.CamPosU) < 0.15f
                        => "Foto mirip. Bergeser sambil menjaga objek yang sama terlihat.",
                    OverlapResult.Overlap => "Foto berurutan mirip. Jaga objek yang sama saat berbelok.",
                    _ => "Jalan perlahan. Rekam ke depan pada arah pergi dan pulang.",
                };
                photos++;
                lastPreview = frame.PreviewLuma;
                lastSegment = continuity.Segment;
                lastPoseTrusted = capturePoseTrusted;
                lastPosition = frame.CamPosU;
                lastRotation = frame.CamRotU;
                message = "";
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                captureFailed++;
                StopRecording();
                message = "Penyimpanan foto gagal: " + e.Message;
                Debug.LogException(e);
            }
        }

        void StartRecording()
        {
            if (!cameraReady || frames != null) return;
            string date = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            string folder = Path.Combine(Application.persistentDataPath, "spike", date);
            if (Directory.Exists(folder))
            {
                message = "Nama sesi sudah ada. Tunggu satu detik lalu coba lagi.";
                return;
            }

            try
            {
                var available = new JArray();
                using (var configs = cameraManager.GetConfigurations(Allocator.Temp))
                    foreach (var config in configs)
                        available.Add(Config(config));
                selectedConfiguration = cameraManager.currentConfiguration is { } selected
                    ? Config(selected)
                    : null;

                Directory.CreateDirectory(Path.Combine(folder, "images"));
                sessionFolder = folder;
                cameraConfigurations = available;
                depth.RequestSmoothing(smoothing.isOn);
                smoothingObserved = depth.SmoothingEnabled;
                WriteConfigurations();
                photosWithoutDepth = 0;
                depthStatuses.RemoveAll();
                unexpectedDepthFormat = null;
                screenOrientation = Screen.orientation.ToString();
                photos = trackingLosses = notTracking = tooFast = belowThreshold = captureFailed = 0;
                continuity = new PoseContinuity();
                anchorRequested = false;
                lastPreview = null;
                lastPoseTrusted = false;
                guidance = "Awali dengan kamera menghadap sepanjang lorong.";
                wasTracking = Tracking == TrackingState.Tracking;
                message = "";
                frames = new StreamWriter(Path.Combine(folder, "frames.jsonl")) { AutoFlush = true };
                poseDiagnostics = new StreamWriter(Path.Combine(folder, "pose-diagnostics.jsonl"));
                smoothing.interactable = false;
                depthStream.Start(folder);
                WriteMetadata();
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                if (frames != null) StopRecording();
                message = "Sesi gagal dibuat: " + e.Message;
                Debug.LogException(e);
            }
        }

        void WriteConfigurations() => WriteJson("configs.json", new JObject
        {
            ["available"] = cameraConfigurations.DeepClone(),
            ["selected"] = selectedConfiguration?.DeepClone(),
            ["depth"] = depth.Configuration(smoothingObserved),
        });

        static JObject Config(XRCameraConfiguration config) => new JObject
        {
            ["width"] = config.width,
            ["height"] = config.height,
            ["fps"] = config.framerate,
        };

        void StopRecording()
        {
            if (frames == null) return;
            var writer = frames;
            frames = null;
            capture.Request(null);
            if (diagnosticAnchor != null && anchorManager != null)
                anchorManager.TryRemoveAnchor(diagnosticAnchor);
            diagnosticAnchor = null;
            try
            {
                try { writer.Dispose(); }
                finally
                {
                    try { poseDiagnostics?.Dispose(); }
                    finally
                    {
                        poseDiagnostics = null;
                        depthStream.Dispose();
                    }
                }
                WriteMetadata();
                WriteConfigurations();
                message = "Rekaman disimpan.";
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                message = "Sesi gagal ditutup: " + e.Message;
                Debug.LogException(e);
            }
        }

        void WriteMetadata() => WriteJson("meta.json", new JObject
        {
            ["device_model"] = SystemInfo.deviceModel,
            ["app_version"] = Application.version,
            ["selected_configuration"] = selectedConfiguration?.DeepClone(),
            ["photo_count"] = photos,
            ["photos_without_depth"] = photosWithoutDepth,
            ["depth_stream_samples"] = depthStream.Samples,
            ["depth_stream_skipped"] = depthStream.Skipped.DeepClone(),
            ["depth_stream_intrinsics_mismatch"] = depthStream.IntrinsicsMismatch?.DeepClone(),
            ["screen_orientation"] = screenOrientation,
            ["depth_status_counts"] = depthStatuses.DeepClone(),
            ["unexpected_depth_format"] = unexpectedDepthFormat,
            ["tracking_losses"] = trackingLosses,
            ["pose_segments"] = continuity.Segment + 1,
            ["pose_jump_min_m"] = PoseContinuity.MinJumpM,
            ["pose_jump_min_mps"] = PoseContinuity.MinJumpSpeedMps,
            ["pose_diagnostics"] = "pose-diagnostics.jsonl",
            ["skipped_frames"] = new JObject
            {
                ["not_tracking"] = notTracking, ["too_fast"] = tooFast,
                ["below_threshold"] = belowThreshold, ["capture_failed"] = captureFailed,
            },
            ["coordinate_system"] = "unity_world",
            ["up_axis"] = "Y",
            ["handedness"] = "left",
        });

        void WriteJson(string file, JObject data) =>
            File.WriteAllText(Path.Combine(sessionFolder, file), data.ToString() + "\n");

        void OnApplicationPause(bool paused)
        {
            if (paused) StopRecording();
        }

        void OnDestroy()
        {
            StopRecording();
            cameraManager.frameReceived -= OnCameraFrame;
            cameraManager.frameReceived -= OnDepthFrame;
            cameraManager.frameReceived -= CameraConfigured;
        }

        void UpdateUi()
        {
            startButton.interactable = cameraReady && frames == null;
            stopButton.interactable = frames != null;
            smoothing.interactable = frames == null;
            string state = frames != null ? "Merekam" : "Siaga";
            statusText.text = $"{state}  |  Foto: {photos}  |  Hilang: {trackingLosses}\n" +
                $"Pelacakan: {Tracking} ({ARSession.state})\nDepth: {depth.Support}  |  Tanpa depth: {photosWithoutDepth}\n" +
                $"Sampel depth: {depthStream.Samples}";
            if (frames != null) statusText.text += $"  |  Segmen: {continuity.Segment + 1}\n{guidance}";
            if (message.Length > 0) statusText.text += "\n" + message;
            pathText.text = sessionFolder;
        }

        void CreateUi()
        {
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            new GameObject("Spike Event System", typeof(EventSystem), typeof(InputSystemUIInputModule));
            var hud = new GameObject("Spike HUD", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            hud.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = hud.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(720, 1280);

            var panel = new GameObject("Controls", typeof(RectTransform), typeof(Image),
                typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            panel.transform.SetParent(hud.transform, false);
            var rect = (RectTransform)panel.transform;
            rect.anchorMin = new Vector2(0, 1);
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 1);
            rect.sizeDelta = new Vector2(-32, 0);
            rect.anchoredPosition = new Vector2(0, -48);
            panel.GetComponent<Image>().color = new Color(0.09f, 0.12f, 0.16f, 0.92f);
            var layout = panel.GetComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(20, 20, 16, 16);
            layout.spacing = 10;
            layout.childForceExpandHeight = false;
            panel.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var actions = new GameObject("Actions", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            actions.transform.SetParent(panel.transform, false);
            actions.GetComponent<HorizontalLayoutGroup>().spacing = 12;
            startButton = AddButton(actions.transform, "Mulai", StartRecording);
            stopButton = AddButton(actions.transform, "Berhenti", StopRecording);
            smoothing = AddSmoothingToggle(panel.transform);
            statusText = AddText(panel.transform, "Status", 28);
            pathText = AddText(panel.transform, "Folder", 21);
        }

        Toggle AddSmoothingToggle(Transform parent)
        {
            var row = new GameObject("Smoothing", typeof(RectTransform), typeof(Image),
                typeof(Toggle), typeof(LayoutElement));
            row.transform.SetParent(parent, false);
            row.GetComponent<LayoutElement>().minHeight = 50;
            var background = row.GetComponent<Image>();
            background.color = new Color(0.18f, 0.22f, 0.29f);
            var label = AddText(row.transform, "Label", 24);
            label.alignment = TextAnchor.MiddleLeft;
            label.rectTransform.anchorMin = Vector2.zero;
            label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.offsetMin = new Vector2(12, 0);
            label.rectTransform.offsetMax = Vector2.zero;
            label.text = "Smoothing: Off";
            var toggle = row.GetComponent<Toggle>();
            toggle.targetGraphic = background;
            toggle.SetIsOnWithoutNotify(false);
            toggle.onValueChanged.AddListener(enabled =>
            {
                depth.RequestSmoothing(enabled);
                label.text = enabled ? "Smoothing: On" : "Smoothing: Off";
            });
            return toggle;
        }

        Button AddButton(Transform parent, string label, UnityEngine.Events.UnityAction onClick)
        {
            var obj = new GameObject(label, typeof(RectTransform), typeof(Image), typeof(Button),
                typeof(LayoutElement));
            obj.transform.SetParent(parent, false);
            obj.GetComponent<LayoutElement>().minHeight = 70;
            var text = AddText(obj.transform, "Label", 28);
            text.text = label;
            text.color = Color.black;
            text.alignment = TextAnchor.MiddleCenter;
            text.rectTransform.anchorMin = Vector2.zero;
            text.rectTransform.anchorMax = Vector2.one;
            text.rectTransform.sizeDelta = Vector2.zero;
            text.rectTransform.anchoredPosition = Vector2.zero;
            var button = obj.GetComponent<Button>();
            button.targetGraphic = obj.GetComponent<Image>();
            button.onClick.AddListener(onClick);
            return button;
        }

        Text AddText(Transform parent, string label, int size)
        {
            var obj = new GameObject(label, typeof(RectTransform), typeof(Text));
            obj.transform.SetParent(parent, false);
            var text = obj.GetComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.color = Color.white;
            text.raycastTarget = false;
            return text;
        }
    }
}
