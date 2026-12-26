using System;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Eutopos.Core.Capture
{
    public readonly struct CameraOption
    {
        public readonly int Width, Height;
        public readonly int? Fps;
        public readonly string Depth;

        public CameraOption(int width, int height, int? fps, string depth)
        {
            Width = width;
            Height = height;
            Fps = fps;
            Depth = depth;
        }
    }

    public static class CameraPolicy
    {
        // -1 berarti pertahankan konfigurasi aktif, termasuk jika batas menyaring semua pilihan.
        public static int Choose(CameraOption[] options, BenchConfig bench)
        {
            if (bench.CameraPolicy == "arcore_default") return -1;
            bool legacy = bench.CameraPolicy == "legacy_1920";
            bool preferFps = bench.CameraPolicy == "prefer_fps";
            int limit = bench.CameraMaxLongSide;
            if (legacy && limit == 0) limit = 1920;
            int best = -1;
            long bestPrimary = -1, bestSecondary = -1;
            for (int i = 0; i < options.Length; i++)
            {
                var c = options[i];
                int side = Math.Max(c.Width, c.Height);
                if (c.Width <= 0 || c.Height <= 0 || (limit > 0 && side > limit)) continue;
                long pixels = (long)c.Width * c.Height;
                int fps = c.Fps ?? 0;
                // Legacy memilih sisi terpanjang dan mempertahankan urutan saat seri.
                long primary = legacy ? side : preferFps ? fps : pixels;
                long secondary = legacy ? 0 : preferFps ? pixels : fps;
                if (primary < bestPrimary || (primary == bestPrimary && secondary <= bestSecondary)) continue;
                best = i;
                bestPrimary = primary;
                bestSecondary = secondary;
            }
            return best;
        }

        public static string Apply(CameraOption[] options, BenchConfig bench, Func<CameraOption?> current,
            Action<int> select)
        {
            var original = current();
            int index = Choose(options, bench);
            string error = null;
            try
            {
                if (index >= 0) select(index);
                else if (bench.CameraPolicy != "arcore_default") error = "no_matching_configuration";
            }
            catch (Exception e) when (e is InvalidOperationException || e is NotSupportedException ||
                e is ArgumentException)
            {
                error = e.GetType().Name;
            }
            // Baca ulang pilihan aktif juga bila perangkat menolak permintaan.
            return Describe(options, original, current(), bench, error);
        }

        static JObject Entry(CameraOption? value)
        {
            if (!value.HasValue) return null;
            var c = value.Value;
            return new JObject
            {
                ["width"] = c.Width, ["height"] = c.Height,
                ["framerate"] = c.Fps, ["depth_sensor"] = c.Depth,
            };
        }

        public static string Describe(CameraOption[] options, CameraOption? original,
            CameraOption? selected, BenchConfig bench, string error = null)
        {
            var available = new JArray();
            foreach (var c in options) available.Add(Entry(c));
            return new JObject
            {
                ["event"] = "camera_configs",
                ["camera_policy"] = bench.CameraPolicy,
                ["camera_max_long_side"] = bench.CameraMaxLongSide,
                ["available"] = available,
                ["default"] = Entry(original),
                ["selected"] = Entry(selected),
                ["error"] = error,
            }.ToString(Formatting.None);
        }

        static string PathFor(CaptureSession session) => Path.Combine(session.Dir, "peta", "configs.json");

        // Pertahankan asal foto ketika draf dilanjutkan setelah aplikasi dibuka ulang.
        public static void Remember(CaptureSession session, string json)
        {
            if (session.Count("peta") == 0) CaptureDisk.WriteText(PathFor(session), json);
        }

        public static string ForPackage(CaptureSession session, string role)
        {
            string path = PathFor(session);
            return role == "peta" && File.Exists(path) ? File.ReadAllText(path) : "{}";
        }
    }
}
