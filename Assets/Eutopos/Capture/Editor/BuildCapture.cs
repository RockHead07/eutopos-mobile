using System;
using System.IO;
using System.Linq;
using Eutopos.App;
using UnityEditor;
using UnityEditor.Android;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.ARFoundation;

namespace Eutopos.Capture.EditorTools
{
    public static class BuildCapture
    {
        const string ScenePath = "Assets/Eutopos/Capture/Capture.unity";
        const string ApkPath = "Builds/eutopos-capture.apk";
        const string IconPath = "Assets/Eutopos/Capture/LauncherIcon.png";
        const string ShaderPath = "Assets/Eutopos/Capture/OverlayGeometry.shader";
        const string MaterialPath = "Assets/Eutopos/Capture/OverlayGeometry.mat";

        [MenuItem("Eutopos/Build Capture APK")]
        public static void Build()
        {
            ValidateServerConfig(Resources.Load<TextAsset>(VpsConfig.ResourceName)?.text);
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null) CreateScene();
            Directory.CreateDirectory("Builds");
            var android = NamedBuildTarget.Android;
            string originalId = PlayerSettings.GetApplicationIdentifier(android);
            string originalName = PlayerSettings.productName;
            bool originalBundle = EditorUserBuildSettings.buildAppBundle;
            bool originalFrameTimingStats = PlayerSettings.enableFrameTimingStats;
            var launcherIcon = AssetDatabase.LoadAssetAtPath<Texture2D>(IconPath)
                ?? throw new FileNotFoundException("Ikon Eutopos Capture tidak ditemukan.", IconPath);
            var iconKinds = PlayerSettings.GetSupportedIconKinds(android);
            var slotsByKind = iconKinds.ToDictionary(kind => kind, kind => PlayerSettings.GetPlatformIcons(android, kind));
            var originalTextures = slotsByKind.ToDictionary(entry => entry.Key,
                entry => entry.Value.Select(slot => slot.GetTextures()).ToArray());
            try
            {
                PlayerSettings.SetApplicationIdentifier(android, originalId + ".capture");
                PlayerSettings.productName = "Eutopos Capture";
                foreach (var (kind, slots) in slotsByKind)
                {
                    // The supplied artwork is a single image. Let Android mask the launcher icon.
                    var textures = kind.Equals(AndroidPlatformIconKind.Adaptive)
                        ? Array.Empty<Texture2D>() : new[] { launcherIcon };
                    foreach (var slot in slots) slot.SetTextures(textures);
                    PlayerSettings.SetPlatformIcons(android, kind, slots);
                }
                EditorUserBuildSettings.buildAppBundle = false;
                // Aktifkan statistik FrameTimingManager sementara agar diagnostik v2 merekam cpu_main/cpu_render/gpu di build Release.
                PlayerSettings.enableFrameTimingStats = true;
                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { ScenePath },
                    locationPathName = ApkPath,
                    target = BuildTarget.Android,
                    options = BuildOptions.None,
                    extraScriptingDefines = new[] { "EUTOPOS_CAPTURE" },
                });
                if (report.summary.result != BuildResult.Succeeded)
                    throw new BuildFailedException("Build capture gagal: " + report.summary.result);
                Debug.Log($"Capture APK: {ApkPath}, {new FileInfo(ApkPath).Length} byte");
            }
            finally
            {
                PlayerSettings.enableFrameTimingStats = originalFrameTimingStats;
                EditorUserBuildSettings.buildAppBundle = originalBundle;
                PlayerSettings.productName = originalName;
                PlayerSettings.SetApplicationIdentifier(android, originalId);
                foreach (var (kind, slots) in slotsByKind)
                {
                    var textures = originalTextures[kind];
                    for (int i = 0; i < slots.Length; i++) slots[i].SetTextures(textures[i]);
                    PlayerSettings.SetPlatformIcons(android, kind, slots);
                }
                AssetDatabase.SaveAssets();
            }
        }

        public static void ValidateServerConfig(string json)
        {
            const string prefix = "Build Capture dibatalkan. ";
            var config = VpsConfig.Parse(json, out string error);
            if (config == null)
                throw new BuildFailedException(prefix + error);
            if (!Uri.TryCreate(config.BaseUrl, UriKind.Absolute, out var url) ||
                (url.Scheme != Uri.UriSchemeHttps && url.Scheme != Uri.UriSchemeHttp))
                throw new BuildFailedException(prefix + "Periksa base_url di vps-token.local.json (HTTP atau HTTPS).");
            if (config.ClientId.Trim() == "ISI-CLIENT-ID.access" || config.ClientSecret.Trim() == "ISI-CLIENT-SECRET")
                throw new BuildFailedException(prefix + "Ganti kredensial contoh di vps-token.local.json.");
        }

        public static void CreateScene()
        {
            var previous = SceneManager.GetActiveScene();
            var selected = Selection.activeObject;
            bool additive = !Application.isBatchMode;
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,
                additive ? NewSceneMode.Additive : NewSceneMode.Single);
            try
            {
                SceneManager.SetActiveScene(scene);
                foreach (string menu in new[] { "GameObject/XR/AR Session", "GameObject/XR/XR Origin (Mobile AR)" })
                {
                    Selection.activeObject = null;
                    if (!EditorApplication.ExecuteMenuItem(menu))
                        throw new InvalidOperationException("Menu Unity tidak tersedia: " + menu);
                }

                var roots = scene.GetRootGameObjects();
                var session = roots.Select(root => root.GetComponent<ARSession>()).Single(x => x != null);
                var camera = roots.Select(root => root.GetComponentInChildren<ARCameraManager>()).Single(x => x != null);
                var origin = camera.transform.root.gameObject;
                var points = origin.AddComponent<ARPointCloudManager>();
                points.enabled = false;

                var canvas = new GameObject("Capture Canvas", typeof(RectTransform), typeof(Canvas),
                    typeof(CanvasScaler), typeof(GraphicRaycaster)).GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                var scaler = canvas.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(720, 1280);
                scaler.matchWidthOrHeight = 0.5f;
                new GameObject("Event System", typeof(EventSystem), typeof(InputSystemUIInputModule));

                var controller = new GameObject("Capture Controller");
                var frameCapture = controller.AddComponent<FrameCapture>();
                var settings = new SerializedObject(controller.AddComponent<CaptureController>());
                settings.FindProperty("arSession").objectReferenceValue = session;
                settings.FindProperty("cameraManager").objectReferenceValue = camera;
                settings.FindProperty("pointCloudManager").objectReferenceValue = points;
                settings.FindProperty("frameCapture").objectReferenceValue = frameCapture;
                settings.FindProperty("canvas").objectReferenceValue = canvas;
                settings.FindProperty("geometryMaterial").objectReferenceValue = GeometryMaterial();
                settings.ApplyModifiedPropertiesWithoutUndo();

                if (!EditorSceneManager.SaveScene(scene, ScenePath))
                    throw new IOException("Scene capture gagal disimpan.");
            }
            finally
            {
                if (additive)
                {
                    SceneManager.SetActiveScene(previous);
                    EditorSceneManager.CloseScene(scene, true);
                }
                Selection.activeObject = selected;
            }
        }

        static Material GeometryMaterial()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (material != null) return material;
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath);
            if (shader == null) throw new IOException("Shader visualisasi capture tidak tersedia.");
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, MaterialPath);
            return material;
        }
    }
}
