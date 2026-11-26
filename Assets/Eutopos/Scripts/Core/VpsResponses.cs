using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Numerics;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Eutopos.Core
{
    public enum VpsStatus { Ok, Failed, NotAligned, NoMap, NotFound, Unauthorized, NetworkError, ServerError }

    public sealed class LocalizeResult
    {
        public VpsStatus Status;
        public int Inliers;
        public Vector3 PositionG;
        public Quaternion RotationG;
        public string AreaId;
        public int? MapVersion;
        public IReadOnlyDictionary<string, float> TimingsS = new Dictionary<string, float>();
        public string Detail;
        /// <summary>Versi kontrak server (docs/contract.md di eutopos-vps); 0 dari server lama tanpa bidang ini.</summary>
        public int ContractVersion;
        public float? InlierRatio;
        public float? ReprojectionErrorPxMedian;
        public float? RetrievalTop1;
        public bool Ambiguous;
        public bool PriorUsed;
        public bool OutsidePrior;
        public bool DeepSearch;
    }

    public sealed class MultiLocalizeResult
    {
        public VpsStatus Status;
        public string Reason;
        public Alignment? Alignment;
        public int FramesAgreeing;
        public int FramesTotal;
        public float? ViewSpreadDeg;
        public bool ViewDiverse;
        public int Inliers;
        public int Correspondences;
        public float? InlierRatio;
        public bool Ambiguous;
        public string AreaId;
        public int? MapVersion;
        public IReadOnlyDictionary<string, float> TimingsS = new Dictionary<string, float>();
        public string Detail;
        public int ContractVersion;
    }

    public sealed class NavGraphResult
    {
        public VpsStatus Status;
        public WalkableGrid Nav;
        public string Revision;
        public string AreaId;
        public int? MapVersion;
        public string Detail;
        public int ContractVersion;
    }

    public static class VpsResponses
    {
        public const int MinInliers = 50;

        public static string Number(float v) => v.ToString("R", CultureInfo.InvariantCulture);

        /// <summary>Jawaban yang tidak pulih dengan mengulang: token salah, atau layanan belum punya peta.</summary>
        public static bool StopsTimer(VpsStatus s) => s == VpsStatus.Unauthorized || s == VpsStatus.NoMap;

        /// <summary>Status yang sama untuk semua endpoint. Cloudflare Access mengalihkan ke halaman login (3xx).</summary>
        static VpsStatus? Common(long code, bool connectionError)
        {
            if (code >= 300 && code < 400 || code == 401 || code == 403) return VpsStatus.Unauthorized;
            if (connectionError && code == 0) return VpsStatus.NetworkError;
            // Cloudflare tidak menjangkau server di belakang terowongan (530 = Error 1033): sama dengan jaringan putus
            if (code == 502 || code == 504 || (code >= 520 && code <= 530)) return VpsStatus.NetworkError;
            if (code == 503) return VpsStatus.NoMap;
            return null;
        }

        /// <summary>Teks untuk layar dan log: halaman HTML (Cloudflare, proxy) tidak pernah ditampilkan mentah.</summary>
        static string Short(string s)
        {
            if (s == null) return "";
            if (s.TrimStart().StartsWith("<")) return "(halaman HTML)";
            return s.Length > 200 ? s.Substring(0, 200) : s;
        }

        public static LocalizeResult ClassifyLocalize(long httpCode, string body, bool connectionError)
        {
            var common = Common(httpCode, connectionError);
            if (common != null) return new LocalizeResult { Status = common.Value, Detail = Short(body) };
            if (httpCode != 200) return new LocalizeResult { Status = VpsStatus.ServerError, Detail = $"HTTP {httpCode}: {Short(body)}" };
            // batas kepercayaan: jawaban apa pun tidak boleh melempar ke pemanggil (coroutine mati, scheduler macet)
            try { return ParseLocalize(ParseJson(body)); }
            catch (JsonReaderException) { return new LocalizeResult { Status = VpsStatus.ServerError, Detail = "jawaban bukan JSON" }; }
            catch (Exception e) { return new LocalizeResult { Status = VpsStatus.ServerError, Detail = "jawaban rusak: " + e.Message }; }
        }

        public static MultiLocalizeResult ParseLocalizeMulti(long httpCode, string body, bool connectionError)
        {
            var common = Common(httpCode, connectionError);
            if (common != null) return new MultiLocalizeResult { Status = common.Value, Detail = Short(body) };
            if (httpCode == 409) return new MultiLocalizeResult { Status = VpsStatus.NotAligned, Detail = Short(body) };
            if (httpCode != 200) return new MultiLocalizeResult { Status = VpsStatus.ServerError, Detail = $"HTTP {httpCode}: {Short(body)}" };
            try { return ParseMulti(ParseJson(body)); }
            catch (JsonReaderException) { return new MultiLocalizeResult { Status = VpsStatus.ServerError, Detail = "jawaban bukan JSON" }; }
            catch (Exception e) { return new MultiLocalizeResult { Status = VpsStatus.ServerError, Detail = "jawaban rusak: " + e.Message }; }
        }

        /// <summary>
        /// Seperti JObject.Parse, tetapi string berformat tanggal (revision) tetap string. Tanpa ini Newtonsoft
        /// mengubahnya menjadi DateTime dan (string) mengembalikan tanggal berformat budaya setempat.
        /// </summary>
        static JObject ParseJson(string body)
        {
            using (var reader = new JsonTextReader(new StringReader(body)) { DateParseHandling = DateParseHandling.None })
            {
                var j = JObject.Load(reader);
                while (reader.Read())
                    if (reader.TokenType != JsonToken.Comment)
                        throw new JsonReaderException("teks tambahan setelah JSON");
                return j;
            }
        }

        static LocalizeResult ParseLocalize(JObject j)
        {
            var r = new LocalizeResult
            {
                ContractVersion = (int?)j["contract_version"] ?? 0,
                Inliers = (int?)j["inliers"] ?? 0,
                AreaId = (string)j["area_id"],
                MapVersion = (int?)j["map_version"],
                InlierRatio = OptionalFloat(j["inlier_ratio"]),
                ReprojectionErrorPxMedian = OptionalFloat(j["reprojection_error_px_median"]),
                RetrievalTop1 = OptionalFloat(j["retrieval_top1"]),
                Ambiguous = OptionalBool(j["ambiguous"]),
                PriorUsed = OptionalBool(j["prior_used"]),
                OutsidePrior = OptionalBool(j["outside_prior"]),
                DeepSearch = OptionalBool(j["deep_search"]),
            };
            var timings = new Dictionary<string, float>();
            if (j["t_s"] is JObject ts)
                foreach (var p in ts.Properties()) timings[p.Name] = (float)p.Value;
            r.TimingsS = timings;

            if ((string)j["status"] != "ok" || r.Inliers < MinInliers) { r.Status = VpsStatus.Failed; return r; }
            if (!(j["pose_building"] is JObject pose)) { r.Status = VpsStatus.NotAligned; return r; }
            var pos = (JArray)pose["position"];
            var q = (JArray)pose["rotation_xyzw"];
            r.PositionG = new Vector3((float)pos[0], (float)pos[1], (float)pos[2]);
            r.RotationG = new Quaternion((float)q[0], (float)q[1], (float)q[2], (float)q[3]);
            r.Status = VpsStatus.Ok;
            return r;
        }

        static MultiLocalizeResult ParseMulti(JObject j)
        {
            var r = new MultiLocalizeResult
            {
                ContractVersion = (int?)j["contract_version"] ?? 0,
                Reason = (string)j["reason"],
                FramesAgreeing = (int?)j["frames_agreeing"] ?? 0,
                FramesTotal = (int?)j["frames_total"] ?? 0,
                ViewSpreadDeg = OptionalFloat(j["view_spread_deg"]),
                ViewDiverse = OptionalBool(j["view_diverse"]),
                Inliers = (int?)j["inliers"] ?? 0,
                Correspondences = (int?)j["correspondences"] ?? 0,
                InlierRatio = OptionalFloat(j["inlier_ratio"]),
                Ambiguous = OptionalBool(j["ambiguous"]),
                AreaId = (string)j["area_id"],
                MapVersion = (int?)j["map_version"],
            };
            var timings = new Dictionary<string, float>();
            if (j["t_s"] is JObject ts)
                foreach (var p in ts.Properties()) timings[p.Name] = (float)p.Value;
            r.TimingsS = timings;

            string status = (string)j["status"];
            if (status == "not_found")
            {
                r.Status = VpsStatus.NotFound;
                return r;
            }
            if (status != "ok")
            {
                r.Status = VpsStatus.Failed;
                return r;
            }
            if (!(j["alignment"] is JObject align)) throw new FormatException("alignment tidak ada");
            var tr = (JArray)align["translation"];
            if (tr == null || tr.Count != 3) throw new FormatException("translation harus 3 angka");
            float yaw = (float)align["yaw_deg"];
            r.Alignment = new Alignment(yaw, new Vector3((float)tr[0], (float)tr[1], (float)tr[2]));
            r.Status = VpsStatus.Ok;
            return r;
        }

        static float? OptionalFloat(JToken t) =>
            t == null || t.Type == JTokenType.Null ? (float?)null : (float)t;

        static bool OptionalBool(JToken t) =>
            t != null && t.Type != JTokenType.Null && (bool)t;

        public static NavGraphResult ParseNavGraph(long httpCode, string body, bool connectionError)
        {
            var common = Common(httpCode, connectionError);
            if (common != null) return new NavGraphResult { Status = common.Value, Detail = Short(body) };
            if (httpCode == 404) return new NavGraphResult { Status = VpsStatus.NotFound, Detail = Short(body) };
            if (httpCode != 200) return new NavGraphResult { Status = VpsStatus.ServerError, Detail = $"HTTP {httpCode}: {Short(body)}" };
            try
            {
                var j = ParseJson(body);
                // server lama atau area yang belum menerbitkan walkable: target nonaktif, bukan galat
                var walkToken = j["walkable"];
                if (walkToken == null || walkToken.Type == JTokenType.Null)
                    return new NavGraphResult { Status = VpsStatus.NotFound, Detail = "walkable belum diterbitkan" };
                if (!(walkToken is JObject walk)) throw new FormatException("walkable bukan objek");
                return new NavGraphResult
                {
                    Status = VpsStatus.Ok,
                    Nav = WalkableGrid.Parse(walk.ToString(Formatting.None)),
                    Revision = (string)j["revision"],
                    AreaId = (string)j["area_id"],
                    MapVersion = (int?)j["map_version"],
                    ContractVersion = (int?)j["contract_version"] ?? 0,
                };
            }
            catch (Exception e)
            {
                return new NavGraphResult { Status = VpsStatus.ServerError, Detail = "graf rusak: " + e.Message };
            }
        }
    }
}
