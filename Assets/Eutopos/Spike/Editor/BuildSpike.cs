using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.ARFoundation;

namespace Eutopos.Spike.Editor
{
    public static class BuildSpike
    {
        const string ScenePath = "Assets/Eutopos/Spike/SpikeRecorder.unity";
        const string ApkPath = "Builds/eutopos-spike.apk";

        [MenuItem("Eutopos/Build Spike APK")]
        public static void Build()
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null) CreateScene();
            Directory.CreateDirectory("Builds");
            var android = NamedBuildTarget.Android;
            string originalId = PlayerSettings.GetApplicationIdentifier(android);
            bool originalBundle = EditorUserBuildSettings.buildAppBundle;
            var originalIcons = PlayerSettings.GetSupportedIconKinds(android)
                .ToDictionary(kind => kind, kind => PlayerSettings.GetPlatformIcons(android, kind)
                    .Select(icon => Enumerable.Range(0, icon.layerCount).Select(icon.GetTexture).ToArray())
                    .ToArray());
            var originalDefaultIcons = PlayerSettings.GetIcons(NamedBuildTarget.Unknown, IconKind.Any);
            try
            {
                PlayerSettings.SetApplicationIdentifier(android, originalId + ".spike");
                SetSpikeIcon(android);
                EditorUserBuildSettings.buildAppBundle = false;
                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { ScenePath },
                    locationPathName = ApkPath,
                    target = BuildTarget.Android,
                    options = BuildOptions.None,
                });
                if (report.summary.result != BuildResult.Succeeded)
                    throw new InvalidOperationException("Build spike gagal: " + report.summary.result);
                Debug.Log($"Spike APK: {ApkPath}, {new FileInfo(ApkPath).Length} bytes");
            }
            finally
            {
                EditorUserBuildSettings.buildAppBundle = originalBundle;
                PlayerSettings.SetApplicationIdentifier(android, originalId);
                PlayerSettings.SetIcons(NamedBuildTarget.Unknown, originalDefaultIcons, IconKind.Any);
                foreach (var (kind, textures) in originalIcons)
                {
                    var icons = PlayerSettings.GetPlatformIcons(android, kind);
                    for (int i = 0; i < icons.Length && i < textures.Length; i++)
                        for (int layer = 0; layer < textures[i].Length; layer++)
                            icons[i].SetTexture(textures[i][layer], layer);
                    PlayerSettings.SetPlatformIcons(android, kind, icons);
                }
                Debug.Log("Spike: Android package ID restored to " +
                    PlayerSettings.GetApplicationIdentifier(android));
            }
        }

        const string IconPath = "Assets/Eutopos/Spike/Icon/scanner-icon.png";

        // Ikon hanya untuk APK spike supaya mudah dibedakan dari aplikasi navigasi; dikembalikan setelah build.
        static void SetSpikeIcon(NamedBuildTarget android)
        {
            var icon = AssetDatabase.LoadAssetAtPath<Texture2D>(IconPath)
                ?? throw new FileNotFoundException("Ikon spike tidak ada", IconPath);
            // Tanpa ikon khusus Android, Unity memakai ikon default proyek.
            PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
            foreach (var kind in PlayerSettings.GetSupportedIconKinds(android))
            {
                var icons = PlayerSettings.GetPlatformIcons(android, kind);
                foreach (var slot in icons)
                    for (int layer = 0; layer < slot.layerCount; layer++)
                        slot.SetTexture(icon, layer);
                PlayerSettings.SetPlatformIcons(android, kind, icons);
            }
        }

        public static void CreateScene()
        {
            var previous = SceneManager.GetActiveScene();
            var selected = Selection.activeObject;
            // Batch mode starts with an untitled scene that cannot be kept open additively.
            bool additive = !Application.isBatchMode;
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,
                additive ? NewSceneMode.Additive : NewSceneMode.Single);
            try
            {
                SceneManager.SetActiveScene(scene);
                foreach (var menu in new[] { "GameObject/XR/AR Session", "GameObject/XR/XR Origin (Mobile AR)" })
                {
                    Selection.activeGameObject = null;
                    if (!EditorApplication.ExecuteMenuItem(menu))
                        throw new InvalidOperationException("Menu Unity tidak tersedia: " + menu);
                }

                var roots = scene.GetRootGameObjects();
                var recorder = new GameObject("Spike Recorder").AddComponent<SpikeRecorder>();
                var serialized = new SerializedObject(recorder);
                serialized.FindProperty("arSession").objectReferenceValue =
                    roots.Select(root => root.GetComponent<ARSession>()).Single(session => session != null);
                var cameraManager = roots.Select(root => root.GetComponentInChildren<ARCameraManager>())
                    .Single(camera => camera != null);
                serialized.FindProperty("cameraManager").objectReferenceValue = cameraManager;
                cameraManager.gameObject.AddComponent<AROcclusionManager>();
                serialized.ApplyModifiedPropertiesWithoutUndo();
                if (!EditorSceneManager.SaveScene(scene, ScenePath))
                    throw new IOException("Scene spike gagal disimpan");
                Debug.Log("Spike scene: " + ScenePath);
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
    }
}
