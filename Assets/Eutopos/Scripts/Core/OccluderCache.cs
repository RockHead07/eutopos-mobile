using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Eutopos.Core
{
    /// <summary>
    /// Penentuan jalur dan validasi cache lokal untuk berkas biner penghalang EOCC berdasarkan SHA-256.
    /// </summary>
    public static class OccluderCache
    {
        public static string PathFor(string dir, string sha256)
        {
            if (string.IsNullOrWhiteSpace(dir))
                throw new ArgumentException("direktori cache kosong", nameof(dir));

            string clean = NormalizeSha(sha256);
            if (clean == null)
                throw new ArgumentException("sha256 tidak valid", nameof(sha256));

            return Path.Combine(dir, "occluder", clean + ".bin");
        }

        public static bool IsUsable(string path, string expectedSha256)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            string expected = NormalizeSha(expectedSha256);
            if (expected == null || !File.Exists(path)) return false;

            try
            {
                using (var stream = File.OpenRead(path))
                using (var sha = SHA256.Create())
                {
                    string actual = ToHex(sha.ComputeHash(stream));
                    return string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase);
                }
            }
            catch (IOException)
            {
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
        }

        public static string Sha256Hex(byte[] data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            using (var sha = SHA256.Create())
                return ToHex(sha.ComputeHash(data));
        }

        static string NormalizeSha(string sha256)
        {
            if (string.IsNullOrWhiteSpace(sha256)) return null;
            string trimmed = sha256.Trim().ToLowerInvariant();
            for (int i = 0; i < trimmed.Length; i++)
            {
                char c = trimmed[i];
                bool hex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f');
                if (!hex) return null;
            }
            return trimmed;
        }

        static string ToHex(byte[] hash)
        {
            var sb = new StringBuilder(hash.Length * 2);
            for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2"));
            return sb.ToString();
        }
    }
}
