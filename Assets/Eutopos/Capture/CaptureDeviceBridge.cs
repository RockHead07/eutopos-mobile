using System;
using System.Threading;
using UnityEngine;
#if UNITY_EDITOR
using UnityEngine.InputSystem;
#endif

namespace Eutopos.Capture
{
    /// <summary>
    /// Jembatan perangkat untuk layar kamera Capture:
    /// kunci orientasi Portrait, haptic feedback ringan tanpa izin tambahan,
    /// dan tombol fisik Volume Up/Down sebagai shutter saat diizinkan oleh CaptureHudPolicy.
    /// </summary>
    internal sealed class CaptureDeviceBridge : IDisposable
    {
        readonly Func<bool> canUseVolumeShutter;
        int pendingVolumePress;
        ScreenOrientation? savedOrientation;

#if UNITY_ANDROID && !UNITY_EDITOR
        AndroidJavaObject decorView;
        VolumeKeyListener keyListener;
#endif

        public CaptureDeviceBridge(Func<bool> canUseVolumeShutter)
        {
            this.canUseVolumeShutter = canUseVolumeShutter ?? (() => false);
            InstallVolumeHook();
        }

        public void SetCameraOrientation(bool portraitLocked)
        {
            if (portraitLocked)
            {
                savedOrientation ??= Screen.orientation;
                Screen.orientation = ScreenOrientation.Portrait;
            }
            else if (savedOrientation.HasValue)
            {
                Screen.orientation = savedOrientation.Value;
                savedOrientation = null;
            }
        }

        public bool ConsumeVolumeShutterPress()
        {
            if (Interlocked.Exchange(ref pendingVolumePress, 0) == 1) return true;
#if UNITY_EDITOR
            var kb = Keyboard.current;
            if (kb != null && kb.spaceKey.wasPressedThisFrame && canUseVolumeShutter()) return true;
#endif
            return false;
        }

        public void ClearPendingVolumePress() => Interlocked.Exchange(ref pendingVolumePress, 0);

        public static void TriggerLightHaptic()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity");
                if (activity == null) return;
                activity.Call("runOnUiThread", new AndroidJavaRunnable(() =>
                {
                    try
                    {
                        using var up = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                        using var act = up.GetStatic<AndroidJavaObject>("currentActivity");
                        using var win = act?.Call<AndroidJavaObject>("getWindow");
                        using var decor = win?.Call<AndroidJavaObject>("getDecorView");
                        // HapticFeedbackConstants.KEYBOARD_TAP = 3, FLAG_IGNORE_GLOBAL_SETTING = 2 (tanpa izin VIBRATE)
                        decor?.Call<bool>("performHapticFeedback", 3, 2);
                    }
                    catch { }
                }));
            }
            catch { }
#endif
        }

        void InstallVolumeHook()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using var version = new AndroidJavaClass("android.os.Build$VERSION");
                if (version.GetStatic<int>("SDK_INT") < 28) return;

                using var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity");
                if (activity == null) return;
                activity.Call("runOnUiThread", new AndroidJavaRunnable(() =>
                {
                    try
                    {
                        using var up = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                        using var act = up.GetStatic<AndroidJavaObject>("currentActivity");
                        using var win = act?.Call<AndroidJavaObject>("getWindow");
                        var decor = win?.Call<AndroidJavaObject>("getDecorView");
                        if (decor == null) return;
                        var listener = new VolumeKeyListener(canUseVolumeShutter,
                            () => Interlocked.Exchange(ref pendingVolumePress, 1));
                        decor.Call("addOnUnhandledKeyEventListener", listener);
                        decorView = decor;
                        keyListener = listener;
                    }
                    catch { }
                }));
            }
            catch { }
#endif
        }

        public void Dispose()
        {
            SetCameraOrientation(false);
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                var decor = decorView;
                var listener = keyListener;
                decorView = null;
                keyListener = null;
                if (decor == null || listener == null) return;

                using var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity");
                if (activity == null)
                {
                    decor.Dispose();
                    return;
                }
                activity.Call("runOnUiThread", new AndroidJavaRunnable(() =>
                {
                    try { decor.Call("removeOnUnhandledKeyEventListener", listener); }
                    catch { }
                    finally { decor.Dispose(); }
                }));
            }
            catch { }
#endif
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        sealed class VolumeKeyListener : AndroidJavaProxy
        {
            const int KeyCodeVolumeUp = 24;
            const int KeyCodeVolumeDown = 25;
            const int ActionDown = 0;
            const int ActionUp = 1;

            readonly Func<bool> canIntercept;
            readonly Action onVolumeTrigger;
            bool consumedVolumeDown;

            public VolumeKeyListener(Func<bool> canIntercept, Action onVolumeTrigger)
                : base("android.view.View$OnUnhandledKeyEventListener")
            {
                this.canIntercept = canIntercept;
                this.onVolumeTrigger = onVolumeTrigger;
            }

            public bool onUnhandledKeyEvent(AndroidJavaObject view, AndroidJavaObject keyEvent)
            {
                try
                {
                    int code = keyEvent.Call<int>("getKeyCode");
                    if (code != KeyCodeVolumeUp && code != KeyCodeVolumeDown) return false;
                    int action = keyEvent.Call<int>("getAction");
                    int repeat = keyEvent.Call<int>("getRepeatCount");
                    if (action == ActionDown && canIntercept())
                    {
                        consumedVolumeDown = true;
                        if (repeat == 0) onVolumeTrigger();
                        return true;
                    }
                    if (action == ActionUp && consumedVolumeDown)
                    {
                        consumedVolumeDown = false;
                        return true;
                    }
                }
                catch { }
                return false;
            }
        }
#endif
    }
}
