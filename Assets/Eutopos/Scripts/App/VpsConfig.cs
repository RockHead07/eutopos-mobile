using System;
using UnityEngine;

namespace Eutopos.App
{
    public sealed class VpsConfig
    {
        public const string ResourceName = "vps-token.local";

        [Serializable]
        sealed class TokenFile { public string base_url; public string client_id; public string client_secret; }

        public string BaseUrl { get; private set; }
        public string ClientId { get; private set; }
        public string ClientSecret { get; private set; }

        /// <summary>Membaca Resources/vps-token.local.json (gitignored). Null dan pesan bila tidak ada.</summary>
        public static VpsConfig Load(out string error)
        {
            return Parse(Resources.Load<TextAsset>(ResourceName)?.text, out error);
        }

        public static VpsConfig Parse(string json, out string error)
        {
            if (json == null)
            {
                error = "vps-token.local.json tidak ada di Assets/Eutopos/Resources";
                return null;
            }
            TokenFile f;
            try
            {
                f = JsonUtility.FromJson<TokenFile>(json);
            }
            catch (ArgumentException)
            {
                // Pesan parser dapat memuat potongan kredensial.
                error = "JSON di vps-token.local.json tidak valid.";
                return null;
            }
            if (f == null || string.IsNullOrWhiteSpace(f.base_url) ||
                string.IsNullOrWhiteSpace(f.client_id) || string.IsNullOrWhiteSpace(f.client_secret))
            {
                error = "vps-token.local.json tidak lengkap (base_url, client_id, client_secret)";
                return null;
            }
            error = null;
            return new VpsConfig { BaseUrl = f.base_url.TrimEnd('/'), ClientId = f.client_id, ClientSecret = f.client_secret };
        }
    }
}
