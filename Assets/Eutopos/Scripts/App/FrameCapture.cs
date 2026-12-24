using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Eutopos.Core;
using Eutopos.Core.Capture;
using Stopwatch = System.Diagnostics.Stopwatch;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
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
        public double ConvertMs, RotateMs, EncodeMs, MainMs;
        public long TimestampNs;
        public double? ExposureS, EdgeEnergy;
        public float CapturedAtS;      // Time.realtimeSinceStartup saat frame diambil
    }

    /// <summary>Gambar CPU ARCore + pose kamera pada frame yang sama, diputar tegak (spesifikasi bagian 6).</summary>
    public sealed class FrameCapture : MonoBehaviour
    {
        public ARCameraManager CameraManager;
        public Camera ArCamera;
        public int MaxLongSide = 1920;
        public bool EncodeOnMain;

        Action<CapturedFrame, string> pending;
        Func<CapturedFrame, bool> checkPose;
        bool measureMap;
        Action<CapturedFrame, string> encoded;
        CapturedFrame encodingFrame;
        Task<(byte[] Jpeg, double RotateMs, double EncodeMs, string Error)> encoding;
        bool configured;
        Action configureCamera;

        public bool IsEncoding => encoding != null;
        byte[] conversionBuffer, rotationBuffer;

        /// <summary>Dipanggil sekali setelah AddComponent (OnEnable berjalan sebelum field bisa diisi).</summary>
        public void Init(ARCameraManager cameraManager, Camera arCamera, Action configure = null)
        {
            configureCamera = configure ?? SelectCameraConfiguration;
            CameraManager = cameraManager;
            ArCamera = arCamera;
            CameraManager.frameReceived += OnFrame;
        }

        void OnDestroy()
        {
            if (CameraManager != null) CameraManager.frameReceived -= OnFrame;
        }

        public void Request(Action<CapturedFrame, string> done, Func<CapturedFrame, bool> check = null,
            bool measureMapQuality = false)
        {
            pending = done;
            checkPose = check;
            measureMap = measureMapQuality;
            // Hasil yang dibatalkan dibuang. Buffer tetap dimiliki encoder sampai Update.
            if (done == null) encoded = null;
        }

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
            if (!configured) { configured = true; configureCamera(); }
            if (pending == null || IsEncoding) return;
            var done = pending;
            var check = checkPose;
            bool measure = measureMap;
            Request(null);

            CapturedFrame frame;
            string error;
            long start = Stopwatch.GetTimestamp();
            try
            {
                error = ConvertFrame(args, out frame, out int w, out int h);
                if (error == null)
                {
                    if (measure)
                    {
                        frame.ExposureS = args.exposureDuration;
                        frame.EdgeEnergy = ManualGuidance.EdgeEnergy(conversionBuffer, w, h);
                    }
                    if (check == null)
                    {
                        // Pemanggil sinkron (SpikeRecorder/AppController) tetap memakai encoder tanpa Texture2D.
                        var result = EncodeUprightJpeg(conversionBuffer, w, h, rotationBuffer);
                        frame.Jpeg = result.Jpeg;
                        frame.RotateMs = result.RotateMs;
                        frame.EncodeMs = result.EncodeMs;
                        error = result.Error;
                        if (error != null) frame = null;
                    }
                    else if (check(frame))
                    {
                        if (EncodeOnMain)
                        {
                            var result = EncodeUprightJpeg(conversionBuffer, w, h, rotationBuffer);
                            frame.Jpeg = result.Jpeg;
                            frame.RotateMs = result.RotateMs;
                            frame.EncodeMs = result.EncodeMs;
                            error = result.Error;
                            if (error != null) frame = null;
                        }
                        else
                        {
                            var source = conversionBuffer;
                            var upright = rotationBuffer;
                            encoding = Task.Run(() => EncodeUprightJpeg(source, w, h, upright));
                            frame.MainMs = CapturePerf.ElapsedMs(start);
                            encodingFrame = frame;
                            encoded = done;
                            return;
                        }
                    }
                    else frame = null;
                }
            }
            catch (Exception e) { frame = null; error = CameraError(e); }
            if (frame != null) frame.MainMs = CapturePerf.ElapsedMs(start);
            // Callback tetap di thread utama dan di luar try konversi.
            done(frame, error);
        }

        void Update()
        {
            if (encoding == null || !encoding.IsCompleted) return;
            long start = Stopwatch.GetTimestamp();
            var result = encoding.GetAwaiter().GetResult();
            var frame = encodingFrame;
            var done = encoded;
            encoding = null;
            encodingFrame = null;
            encoded = null;
            frame.Jpeg = result.Jpeg;
            frame.RotateMs = result.RotateMs;
            frame.EncodeMs = result.EncodeMs;
            frame.MainMs += CapturePerf.ElapsedMs(start);
            done?.Invoke(result.Error == null ? frame : null, result.Error);
        }

        string ConvertFrame(ARCameraFrameEventArgs args, out CapturedFrame frame, out int w, out int h)
        {
            frame = null;
            w = h = 0;
            var camPos = ArCamera.transform.position;
            var camFwd = ArCamera.transform.forward;
            var camRot = ArCamera.transform.rotation;
            if (!CameraManager.TryGetIntrinsics(out var intr)) return "intrinsik kamera tidak tersedia";
            if (!CameraManager.TryAcquireLatestCpuImage(out var image)) return "gambar kamera tidak tersedia";
            try
            {
                w = image.width;
                h = image.height;
                var p = new XRCpuImage.ConversionParams(image, TextureFormat.RGBA32, XRCpuImage.Transformation.None);
                long stage = Stopwatch.GetTimestamp();
                int size = image.GetConvertedDataSize(p);
                if (conversionBuffer == null || conversionBuffer.Length != size)
                {
                    conversionBuffer = new byte[size];
                    rotationBuffer = new byte[size];
                }
                // Pin hanya selama Convert. Kedua buffer tetap dipakai sampai encoder selesai.
                var pinned = GCHandle.Alloc(conversionBuffer, GCHandleType.Pinned);
                try { image.Convert(p, pinned.AddrOfPinnedObject(), conversionBuffer.Length); }
                finally { pinned.Free(); }

                double convertMs = CapturePerf.ElapsedMs(stage);
                var k = new Intrinsics(intr.focalLength.x, intr.focalLength.y, intr.principalPoint.x, intr.principalPoint.y,
                                       intr.resolution.x, intr.resolution.y)
                    .ScaledTo(w, h)
                    .RotatedClockwise();
                frame = new CapturedFrame
                {
                    K = k, CamPosU = camPos, CamFwdU = camFwd, CamRotU = camRot,
                    ConvertMs = convertMs, TimestampNs = args.timestampNs ?? 0,
                    CapturedAtS = Time.realtimeSinceStartup,
                };
                return null;
            }
            finally { image.Dispose(); }
        }

        static (byte[] Jpeg, double RotateMs, double EncodeMs, string Error) EncodeUprightJpeg(
            byte[] source, int width, int height, byte[] upright)
        {
            try
            {
                long stage = Stopwatch.GetTimestamp();
                ImageOps.RotateClockwiseBottomUp(source, width, height, upright);
                double rotateMs = CapturePerf.ElapsedMs(stage);
                stage = Stopwatch.GetTimestamp();
                var jpeg = ImageConversion.EncodeArrayToJPG(
                    upright, GraphicsFormat.R8G8B8A8_SRGB, (uint)height, (uint)width, quality: 90);
                double encodeMs = CapturePerf.ElapsedMs(stage);
                if (jpeg == null || jpeg.Length == 0) return (null, rotateMs, encodeMs, "gambar kamera gagal dikodekan");
                return (jpeg, rotateMs, encodeMs, null);
            }
            catch (Exception e) { return (null, 0, 0, CameraError(e)); }
        }

        static string CameraError(Exception e) => "gambar kamera gagal diproses: " + e.Message;
    }
}
