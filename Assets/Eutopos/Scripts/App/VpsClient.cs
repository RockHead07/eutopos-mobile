using System;
using System.Collections;
using System.Collections.Generic;
using Eutopos.Core;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Networking;

namespace Eutopos.App
{
    public sealed class VpsClient : MonoBehaviour
    {
        public VpsConfig Config;
        public int TimeoutS = 15;
        public int MultiTimeoutS = 25;

        public IEnumerator Localize(
            byte[] jpeg,
            Intrinsics k,
            Action<LocalizeResult, float> done,
            float? priorX = null,
            float? priorY = null,
            float? priorRadiusM = null,
            Action onUploaded = null)
        {
            var form = new List<IMultipartFormSection>
            {
                new MultipartFormFileSection("image", jpeg, "frame.jpg", "image/jpeg"),
                new MultipartFormDataSection("fx", VpsResponses.Number(k.Fx)),
                new MultipartFormDataSection("fy", VpsResponses.Number(k.Fy)),
                new MultipartFormDataSection("cx", VpsResponses.Number(k.Cx)),
                new MultipartFormDataSection("cy", VpsResponses.Number(k.Cy)),
            };
            if (priorX.HasValue && priorY.HasValue)
            {
                form.Add(new MultipartFormDataSection("prior_x", VpsResponses.Number(priorX.Value)));
                form.Add(new MultipartFormDataSection("prior_y", VpsResponses.Number(priorY.Value)));
                if (priorRadiusM.HasValue)
                    form.Add(new MultipartFormDataSection("prior_radius_m", VpsResponses.Number(priorRadiusM.Value)));
            }
            using (var req = UnityWebRequest.Post(Config.BaseUrl + "/localize", form))
            {
                Prepare(req, TimeoutS);
                float t0 = Time.realtimeSinceStartup;
                yield return SendWithUploadCallback(req, onUploaded);
                float latency = Time.realtimeSinceStartup - t0;
                bool connection = req.result == UnityWebRequest.Result.ConnectionError;
                done(VpsResponses.ClassifyLocalize(req.responseCode, req.downloadHandler?.text, connection), latency);
            }
        }

        public IEnumerator LocalizeMulti(
            IReadOnlyList<CapturedFrame> frames,
            Action<MultiLocalizeResult, float> done,
            Action onUploaded = null)
        {
            var form = new List<IMultipartFormSection>();
            var meta = new JArray();
            for (int i = 0; i < frames.Count; i++)
            {
                var f = frames[i];
                form.Add(new MultipartFormFileSection($"image_{i}", f.Jpeg, $"frame_{i}.jpg", "image/jpeg"));
                meta.Add(new JObject
                {
                    ["fx"] = f.K.Fx,
                    ["fy"] = f.K.Fy,
                    ["cx"] = f.K.Cx,
                    ["cy"] = f.K.Cy,
                    ["ar_position"] = new JArray(f.CamPosU.x, f.CamPosU.y, f.CamPosU.z),
                    ["ar_rotation"] = new JArray(f.CamRotU.x, f.CamRotU.y, f.CamRotU.z, f.CamRotU.w),
                });
            }
            form.Add(new MultipartFormDataSection("frames", meta.ToString(Formatting.None)));

            using (var req = UnityWebRequest.Post(Config.BaseUrl + "/localize-multi", form))
            {
                Prepare(req, MultiTimeoutS);
                float t0 = Time.realtimeSinceStartup;
                yield return SendWithUploadCallback(req, onUploaded);
                float latency = Time.realtimeSinceStartup - t0;
                bool connection = req.result == UnityWebRequest.Result.ConnectionError;
                done(VpsResponses.ParseLocalizeMulti(req.responseCode, req.downloadHandler?.text, connection), latency);
            }
        }

        public IEnumerator FetchNavGraph(Action<NavGraphResult> done)
        {
            using (var req = UnityWebRequest.Get(Config.BaseUrl + "/navgraph"))
            {
                Prepare(req, TimeoutS);
                yield return req.SendWebRequest();
                bool connection = req.result == UnityWebRequest.Result.ConnectionError;
                done(VpsResponses.ParseNavGraph(req.responseCode, req.downloadHandler?.text, connection));
            }
        }

        static IEnumerator SendWithUploadCallback(UnityWebRequest req, Action onUploaded)
        {
            var op = req.SendWebRequest();
            bool notified = false;
            while (!op.isDone)
            {
                if (!notified && onUploaded != null && req.uploadProgress >= 1f)
                {
                    notified = true;
                    onUploaded();
                }
                yield return null;
            }
        }

        void Prepare(UnityWebRequest req, int timeoutS)
        {
            req.timeout = timeoutS;
            req.redirectLimit = 0; // Access mengalihkan ke halaman login: tampilkan sebagai 3xx, jangan diikuti
            req.SetRequestHeader("CF-Access-Client-Id", Config.ClientId);
            req.SetRequestHeader("CF-Access-Client-Secret", Config.ClientSecret);
        }
    }
}
