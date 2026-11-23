using System;
using Eutopos.Core;
using Unity.Collections;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace Eutopos.App
{
    public sealed class CapturedFrame
    {
        public byte[] Jpeg;
        public Intrinsics K;           // sudah diputar tegak dan diskalakan ke ukuran JPEG
        public UnityEngine.Vector3 CamPosU;
        public UnityEngine.Vector3 CamFwdU;
        public UnityEngine.Quaternion CamRotU;
        public long TimestampNs;
        public double CpuTimestampS, PoseSampleRealtimeS;
        public ScreenOrientation Orientation;
        public byte[] PreviewLuma;
        public float CapturedAtS;      // Time.realtimeSinceStartup saat frame diambil
    }

    /// <summary>Gambar CPU ARCore + pose kamera pada frame yang sama, diputar tegak (spesifikasi bagian 6).</summary>
    public sealed class FrameCapture : MonoBehaviour
    {
        public ARCameraManager CameraManager;
        public Camera ArCamera;
        public int MaxLongSide = 1920;
        public const int PreviewSize = 64;
        public bool IncludePreview;

        Action<CapturedFrame, string> pending;
        bool configured;

        /// <summary>Dipanggil sekali setelah AddComponent (OnEnable berjalan sebelum field bisa diisi).</summary>
        public void Init(ARCameraManager cameraManager, Camera arCamera)
        {
            CameraManager = cameraManager;
            ArCamera = arCamera;
            CameraManager.frameReceived += OnFrame;
        }

        void OnDestroy()
        {
            if (CameraManager != null) CameraManager.frameReceived -= OnFrame;
        }

        public void Request(Action<CapturedFrame, string> done) => pending = done;

        /// <summary>Pilih konfigurasi kamera dengan resolusi gambar CPU terbesar yang tidak melebihi MaxLongSide.</summary>
        void SelectCameraConfiguration()
        {
            using (var configs = CameraManager.GetConfigurations(Allocator.Temp))
            {
                XRCameraConfiguration? best = null;
                foreach (var c in configs)
                {
                    int longSide = Mathf.Max(c.width, c.height);
                    if (longSide > MaxLongSide) continue;
                    if (best == null || longSide > Mathf.Max(best.Value.width, best.Value.height)) best = c;
                }
                if (best != null) CameraManager.currentConfiguration = best;
            }
        }

        void OnFrame(ARCameraFrameEventArgs args)
        {
            if (!configured) { configured = true; SelectCameraConfiguration(); }
            if (pending == null) return;
            var done = pending;
            pending = null;

            CapturedFrame frame;
            string error;
            // done dipanggil sekali, di luar try: galat konversi tidak boleh membuat koreksi macet (scheduler.Finish)
            try { error = Capture(args, out frame); }
            catch (Exception e) { frame = null; error = "gambar kamera gagal diproses: " + e.Message; }
            done(frame, error);
        }

        static byte[] Preview(byte[] rgba, int width, int height)
        {
            var luma = new byte[PreviewSize * PreviewSize];
            for (int y = 0; y < PreviewSize; y++)
            for (int x = 0; x < PreviewSize; x++)
            {
                int sx = (2 * x + 1) * width / (2 * PreviewSize);
                int sy = (2 * y + 1) * height / (2 * PreviewSize);
                int i = 4 * (sy * width + sx);
                luma[y * PreviewSize + x] = (byte)((77 * rgba[i] + 150 * rgba[i + 1] + 29 * rgba[i + 2]) >> 8);
            }
            return luma;
        }

        string Capture(ARCameraFrameEventArgs args, out CapturedFrame frame)
        {
            frame = null;
            double poseSampleTime = Time.realtimeSinceStartupAsDouble;
            var orientation = Screen.orientation;
            var camPos = ArCamera.transform.position;
            var camFwd = ArCamera.transform.forward;
            var camRot = ArCamera.transform.rotation;
            if (!CameraManager.TryGetIntrinsics(out var intr)) return "intrinsik kamera tidak tersedia";
            if (!CameraManager.TryAcquireLatestCpuImage(out var image)) return "gambar kamera tidak tersedia";
            try
            {
                int w = image.width, h = image.height;
                var p = new XRCpuImage.ConversionParams(image, TextureFormat.RGBA32, XRCpuImage.Transformation.None);
                var buffer = new NativeArray<byte>(image.GetConvertedDataSize(p), Allocator.Temp);
                try
                {
                    image.Convert(p, buffer);
                    var upright = ImageOps.RotateClockwiseBottomUp(buffer.ToArray(), w, h);
                    var tex = new Texture2D(h, w, TextureFormat.RGBA32, false);
                    tex.LoadRawTextureData(upright);
                    tex.Apply();
                    var jpeg = tex.EncodeToJPG(90);
                    Destroy(tex);
                    var k = new Intrinsics(intr.focalLength.x, intr.focalLength.y, intr.principalPoint.x, intr.principalPoint.y,
                                           intr.resolution.x, intr.resolution.y)
                        .ScaledTo(w, h)
                        .RotatedClockwise();
                    frame = new CapturedFrame
                    {
                        Jpeg = jpeg, K = k, CamPosU = camPos, CamFwdU = camFwd,
                        CamRotU = camRot,
                        TimestampNs = args.timestampNs ?? 0, CapturedAtS = Time.realtimeSinceStartup,
                        CpuTimestampS = image.timestamp, PoseSampleRealtimeS = poseSampleTime,
                        Orientation = orientation,
                        PreviewLuma = IncludePreview ? Preview(upright, h, w) : null,
                    };
                    return null;
                }
                finally { buffer.Dispose(); }
            }
            finally { image.Dispose(); }
        }
    }
}
