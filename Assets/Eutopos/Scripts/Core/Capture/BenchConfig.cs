using System;
using System.Collections.Generic;
using System.IO;
using System.Security;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Eutopos.Core.Capture
{
    // Konfigurasi saklar uji ketahanan yang dibaca opsional dari bench.json.
    public sealed class BenchConfig
    {
        public bool HudLite { get; private set; }
        public bool PointsOverlay { get; private set; } = true;
        public bool FrustumOverlay { get; private set; } = true;
        public bool EncodeOnMain { get; private set; }
        public string CameraPolicy { get; private set; } = "max_res";
        public int CameraMaxLongSide { get; private set; }
        public double MovementWindowS { get; private set; } = MovementCoach.DefaultWindowS;
        public int FeatureHintMinPoints { get; private set; }
        public bool LinkGuard { get; private set; } = true;
        public bool SwingGuide { get; private set; } = true;
        public bool TestGuide { get; private set; } = true;
        public bool LoadedFromFile { get; private set; }

        public static BenchConfig Default => new BenchConfig();

        public static BenchConfig Load(string path, Action<string> onWarning = null)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return Default;
            try
            {
                string json = File.ReadAllText(path);
                var cfg = ParseInternal(json, onWarning, out bool parsedOk);
                cfg.LoadedFromFile = parsedOk;
                return cfg;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException ||
                e is ArgumentException || e is SecurityException || e is NotSupportedException)
            {
                onWarning?.Invoke("Could not read bench.json; falling back to defaults: " + e.Message);
                return Default;
            }
        }

        public static BenchConfig Parse(string json, Action<string> onWarning = null) =>
            ParseInternal(json, onWarning, out _);

        static BenchConfig ParseInternal(string json, Action<string> onWarning, out bool parsedOk)
        {
            parsedOk = false;
            if (string.IsNullOrWhiteSpace(json))
            {
                onWarning?.Invoke("bench.json is empty; falling back to defaults.");
                return Default;
            }

            JObject obj;
            try
            {
                obj = JToken.Parse(json) as JObject;
            }
            catch (JsonException e)
            {
                onWarning?.Invoke("bench.json is malformed; falling back to defaults: " + e.Message);
                return Default;
            }
            if (obj == null)
            {
                onWarning?.Invoke("bench.json must be a JSON object; falling back to defaults.");
                return Default;
            }

            var cfg = new BenchConfig();
            List<string> unknownKeys = null;
            foreach (var prop in obj.Properties())
            {
                switch (prop.Name)
                {
                    case "hud_lite":
                        if (!TryReadBool(prop.Value, out bool hudLite))
                        {
                            onWarning?.Invoke("bench.json has invalid hud_lite; falling back to defaults.");
                            return Default;
                        }
                        cfg.HudLite = hudLite;
                        break;
                    case "points_overlay":
                        if (!TryReadBool(prop.Value, out bool pointsOverlay))
                        {
                            onWarning?.Invoke("bench.json has invalid points_overlay; falling back to defaults.");
                            return Default;
                        }
                        cfg.PointsOverlay = pointsOverlay;
                        break;
                    case "frustum_overlay":
                        if (!TryReadBool(prop.Value, out bool frustumOverlay))
                        {
                            onWarning?.Invoke("bench.json has invalid frustum_overlay; falling back to defaults.");
                            return Default;
                        }
                        cfg.FrustumOverlay = frustumOverlay;
                        break;
                    case "encode_on_main":
                        if (!TryReadBool(prop.Value, out bool encodeOnMain))
                        {
                            onWarning?.Invoke("bench.json has invalid encode_on_main; falling back to defaults.");
                            return Default;
                        }
                        cfg.EncodeOnMain = encodeOnMain;
                        break;
                    case "camera_policy":
                        string policy = prop.Value.Type == JTokenType.String ? prop.Value.Value<string>() : null;
                        if (policy is "max_res" or "arcore_default" or "prefer_fps" or "legacy_1920")
                            cfg.CameraPolicy = policy;
                        else
                            onWarning?.Invoke("bench.json has invalid camera_policy; using max_res.");
                        break;
                    case "camera_max_long_side":
                        if (!TryReadInt(prop.Value, out int maxLongSide) || maxLongSide < 0)
                        {
                            onWarning?.Invoke("bench.json has invalid camera_max_long_side; falling back to defaults.");
                            return Default;
                        }
                        cfg.CameraMaxLongSide = maxLongSide;
                        break;
                    case "movement_window_s":
                        if (prop.Value.Type is JTokenType.Integer or JTokenType.Float &&
                            double.TryParse(prop.Value.ToString(Formatting.None), System.Globalization.NumberStyles.Float,
                                System.Globalization.CultureInfo.InvariantCulture, out double window) &&
                            double.IsFinite(window) && window > 0)
                            cfg.MovementWindowS = window;
                        else
                            onWarning?.Invoke("bench.json has invalid movement_window_s; using 5.");
                        break;
                    case "feature_hint_min_points":
                        if (TryReadInt(prop.Value, out int minPoints))
                            cfg.FeatureHintMinPoints = Math.Max(0, minPoints);
                        else
                            onWarning?.Invoke("bench.json has invalid feature_hint_min_points; using 0.");
                        break;
                    case "link_guard":
                        if (!TryReadBool(prop.Value, out bool linkGuard))
                        {
                            onWarning?.Invoke("bench.json has invalid link_guard; falling back to defaults.");
                            return Default;
                        }
                        cfg.LinkGuard = linkGuard;
                        break;
                    case "swing_guide":
                        if (!TryReadBool(prop.Value, out bool swingGuide))
                        {
                            onWarning?.Invoke("bench.json has invalid swing_guide; falling back to defaults.");
                            return Default;
                        }
                        cfg.SwingGuide = swingGuide;
                        break;
                    case "test_guide":
                        if (!TryReadBool(prop.Value, out bool testGuide))
                        {
                            onWarning?.Invoke("bench.json has invalid test_guide; falling back to defaults.");
                            return Default;
                        }
                        cfg.TestGuide = testGuide;
                        break;
                    default:
                        unknownKeys ??= new List<string>();
                        unknownKeys.Add(prop.Name);
                        break;
                }
            }

            if (unknownKeys != null)
            {
                onWarning?.Invoke("bench.json ignored unknown key(s): " + string.Join(", ", unknownKeys));
            }
            parsedOk = true;
            return cfg;
        }

        public string DiagnosticLine() =>
            new JObject
            {
                ["event"] = "bench",
                ["hud_lite"] = HudLite,
                ["points_overlay"] = PointsOverlay,
                ["frustum_overlay"] = FrustumOverlay,
                ["encode_on_main"] = EncodeOnMain,
                ["camera_policy"] = CameraPolicy,
                ["camera_max_long_side"] = CameraMaxLongSide,
                ["movement_window_s"] = MovementWindowS,
                ["feature_hint_min_points"] = FeatureHintMinPoints,
                ["link_guard"] = LinkGuard,
                ["swing_guide"] = SwingGuide,
                ["test_guide"] = TestGuide,
            }.ToString(Formatting.None);

        static bool TryReadBool(JToken token, out bool value)
        {
            if (token != null && token.Type == JTokenType.Boolean)
            {
                value = token.Value<bool>();
                return true;
            }
            value = false;
            return false;
        }

        static bool TryReadInt(JToken token, out int value)
        {
            value = 0;
            return token != null && token.Type == JTokenType.Integer &&
                int.TryParse(token.ToString(Formatting.None), System.Globalization.NumberStyles.Integer,
                    System.Globalization.CultureInfo.InvariantCulture, out value);
        }
    }
}
