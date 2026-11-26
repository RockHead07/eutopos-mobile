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
        public float CapturedAtS;      // Time.realtimeSinceStartup saat frame diambil
        public double Sharpness;       // varians Laplacian plane Y (R4)
        public float PoseOffsetMs;     // selisih waktu pose terhadap timestamp citra (ms)
        public int WindowFramesSeen;
        public int WindowFramesKept;
    }

    /// <summary>
    /// Gambar CPU ARCore + pose kamera yang dicocokkan menurut timestamp, diperkecil ke 1024 px sebelum diputar
    /// tegak (R7) dan dipilih paling tajam dari jendela pendek bebas gerak/blur (R4).
    /// </summary>
    public sealed class FrameCapture : MonoBehaviour
    {
        public const int UploadMaxLongSide = 1024;
        public const int JpegQuality = 90;

        public ARCameraManager CameraManager;
        public Camera ArCamera;
        public int MaxLongSide = 1920;

        readonly PoseRingBuffer poseBuffer = new PoseRingBuffer();
        readonly FrameSelector selector = new FrameSelector();

        ARSession arSession;
        Action<CapturedFrame, string> pending;
        Candidate bestCandidate;
        bool configured, hasClockAnchor, hasPrevPose;
        long anchorFrameTsNs;
        double anchorArrivalS;
        PoseSample prevPose;

        sealed class Candidate
        {
            public byte[] Rgba;
            public int Width, Height;
            public Intrinsics K;
            public PoseSample Pose;
            public long TimestampNs;
            public float CapturedAtS;
            public double Sharpness;
            public float PoseOffsetMs;
        }

        /// <summary>Dipanggil sekali setelah AddComponent (OnEnable berjalan sebelum field bisa diisi).</summary>
        public void Init(ARCameraManager cameraManager, Camera arCamera)
        {
            CameraManager = cameraManager;
            ArCamera = arCamera;
            arSession = FindFirstObjectByType<ARSession>();
            CameraManager.frameReceived += OnFrame;
            Application.onBeforeRender += OnBeforeRender;
        }

        void OnDestroy()
        {
            if (CameraManager != null) CameraManager.frameReceived -= OnFrame;
            Application.onBeforeRender -= OnBeforeRender;
        }

        public void Request(Action<CapturedFrame, string> done)
        {
            bestCandidate = null;
            selector.BeginWindow();
            pending = done;
        }

        void OnBeforeRender()
        {
            if (ArCamera == null || !hasClockAnchor) return;
            long tsNs = anchorFrameTsNs + (long)((Time.realtimeSinceStartupAsDouble - anchorArrivalS) * 1e9);
            poseBuffer.Add(ReadCurrentPose(tsNs));
        }

        PoseSample ReadCurrentPose(long tsNs)
        {
            var t = ArCamera.transform;
            var r = t.rotation;
            return new PoseSample(
                tsNs,
                Conv.ToNum(t.position),
                new System.Numerics.Quaternion(r.x, r.y, r.z, r.w),
                Conv.ToNum(t.forward));
        }

        bool IsCameraTracking()
        {
            if (arSession != null && arSession.subsystem != null)
                return arSession.subsystem.trackingState == TrackingState.Tracking;
            return ARSession.state == ARSessionState.SessionTracking;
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
            if (!configured) { configured = true; SelectCameraConfiguration(); }

            double arrivalS = Time.realtimeSinceStartupAsDouble;
            if (args.timestampNs.HasValue)
            {
                anchorFrameTsNs = args.timestampNs.Value;
                anchorArrivalS = arrivalS;
                hasClockAnchor = true;
            }
            long frameTsNs = args.timestampNs ?? (long)(arrivalS * 1e9);

            if (!poseBuffer.TryMatch(frameTsNs, out var matchedPose, out float offsetMs))
            {
                matchedPose = ReadCurrentPose(frameTsNs);
                poseBuffer.Add(matchedPose);
                offsetMs = 0f;
            }

            var framePose = new PoseSample(frameTsNs, matchedPose.PositionU, matchedPose.RotationU, matchedPose.ForwardU);
            float linearMps = 0f, angularDps = 0f;
            bool hasSpeed = hasPrevPose && FrameSelector.ComputeSpeeds(prevPose, framePose, out linearMps, out angularDps);
            prevPose = framePose;
            hasPrevPose = true;

            if (pending == null) return;

            string fatalError = null;
            try
            {
                EvaluateCandidate(frameTsNs, matchedPose, offsetMs, hasSpeed, linearMps, angularDps);
            }
            catch (Exception e)
            {
                fatalError = "gambar kamera gagal diproses: " + e.Message;
            }

            if (fatalError != null)
            {
                var done = pending;
                pending = null;
                bestCandidate = null;
                done(null, fatalError);
                return;
            }

            if (!selector.IsWindowComplete) return;

            var finish = pending;
            var winner = bestCandidate;
            pending = null;
            bestCandidate = null;

            CapturedFrame frame = null;
            string error = null;
            // done dipanggil sekali, di luar try: galat konversi tidak boleh membuat koreksi macet (scheduler.Finish)
            try
            {
                if (winner == null)
                {
                    error = "kamera bergerak terlalu cepat atau pelacakan belum stabil";
                }
                else
                {
                    frame = EncodeWinner(winner, selector.SeenFrames, selector.KeptFrames);
                }
            }
            catch (Exception e)
            {
                frame = null;
                error = "gambar kamera gagal diproses: " + e.Message;
            }
            finish(frame, error);
        }

        void EvaluateCandidate(
            long frameTsNs, PoseSample pose, float offsetMs, bool hasSpeed, float linearMps, float angularDps)
        {
            bool tracking = IsCameraTracking();
            if (!tracking)
            {
                selector.Consider(false, hasSpeed, linearMps, angularDps, 0.0);
                return;
            }
            if (!CameraManager.TryGetIntrinsics(out var intr) || !CameraManager.TryAcquireLatestCpuImage(out var image))
            {
                selector.Consider(false, hasSpeed, linearMps, angularDps, 0.0);
                return;
            }
            try
            {
                double sharpness = ComputeSharpness(image);
                if (!selector.Consider(true, hasSpeed, linearMps, angularDps, sharpness)) return;

                var (outW, outH) = ImageOps.FitLongSide(image.width, image.height, UploadMaxLongSide);
                var p = new XRCpuImage.ConversionParams
                {
                    inputRect = new RectInt(0, 0, image.width, image.height),
                    outputDimensions = new Vector2Int(outW, outH),
                    outputFormat = TextureFormat.RGBA32,
                    transformation = XRCpuImage.Transformation.None,
                };
                var buffer = new NativeArray<byte>(image.GetConvertedDataSize(p), Allocator.Temp);
                try
                {
                    image.Convert(p, buffer);
                    var k = new Intrinsics(intr.focalLength.x, intr.focalLength.y, intr.principalPoint.x, intr.principalPoint.y,
                                           intr.resolution.x, intr.resolution.y)
                        .ScaledTo(outW, outH)
                        .RotatedClockwise();
                    bestCandidate = new Candidate
                    {
                        Rgba = buffer.ToArray(),
                        Width = outW,
                        Height = outH,
                        K = k,
                        Pose = pose,
                        TimestampNs = frameTsNs,
                        CapturedAtS = Time.realtimeSinceStartup,
                        Sharpness = sharpness,
                        PoseOffsetMs = offsetMs,
                    };
                }
                finally { buffer.Dispose(); }
            }
            finally { image.Dispose(); }
        }

        static double ComputeSharpness(XRCpuImage image)
        {
            if (image.planeCount >= 1 &&
                (image.format == XRCpuImage.Format.AndroidYuv420_888 ||
                 image.format == XRCpuImage.Format.IosYpCbCr420_8BiPlanarFullRange ||
                 image.format == XRCpuImage.Format.OneComponent8))
            {
                var yPlane = image.GetPlane(0);
                return ImageOps.LaplacianVarianceYPlane(
                    yPlane.data.ToArray(),
                    image.width,
                    image.height,
                    yPlane.rowStride,
                    yPlane.pixelStride,
                    ImageOps.SharpnessMaxLongSide);
            }

            var (sw, sh) = ImageOps.FitLongSide(image.width, image.height, ImageOps.SharpnessMaxLongSide);
            var p = new XRCpuImage.ConversionParams
            {
                inputRect = new RectInt(0, 0, image.width, image.height),
                outputDimensions = new Vector2Int(sw, sh),
                outputFormat = TextureFormat.R8,
                transformation = XRCpuImage.Transformation.None,
            };
            var gray = new NativeArray<byte>(image.GetConvertedDataSize(p), Allocator.Temp);
            try
            {
                image.Convert(p, gray);
                return ImageOps.LaplacianVariance(gray.ToArray(), sw, sh);
            }
            finally { gray.Dispose(); }
        }

        static CapturedFrame EncodeWinner(Candidate c, int seenFrames, int keptFrames)
        {
            var upright = ImageOps.RotateClockwiseBottomUp(c.Rgba, c.Width, c.Height);
            var tex = new Texture2D(c.Height, c.Width, TextureFormat.RGBA32, false);
            tex.LoadRawTextureData(upright);
            tex.Apply();
            var jpeg = tex.EncodeToJPG(JpegQuality);
            Destroy(tex);
            var q = c.Pose.RotationU;
            return new CapturedFrame
            {
                Jpeg = jpeg,
                K = c.K,
                CamPosU = Conv.ToUnity(c.Pose.PositionU),
                CamFwdU = Conv.ToUnity(c.Pose.ForwardU),
                CamRotU = new UnityEngine.Quaternion(q.X, q.Y, q.Z, q.W),
                TimestampNs = c.TimestampNs,
                CapturedAtS = c.CapturedAtS,
                Sharpness = c.Sharpness,
                PoseOffsetMs = c.PoseOffsetMs,
                WindowFramesSeen = seenFrames,
                WindowFramesKept = keptFrames,
            };
        }
    }
}
