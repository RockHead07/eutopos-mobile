using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using NUnit.Framework;

namespace Eutopos.Core.Tests
{
    public class OccluderCacheTests
    {
        string tempDir;

        [SetUp]
        public void SetUp()
        {
            tempDir = Path.Combine(Path.GetTempPath(), "eutopos-occ-cache-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
        }

        [TearDown]
        public void TearDown()
        {
            if (!string.IsNullOrEmpty(tempDir) && Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }

        static string ComputeSha256(byte[] data)
        {
            using (var sha = SHA256.Create())
            {
                var hash = sha.ComputeHash(data);
                var sb = new StringBuilder(hash.Length * 2);
                foreach (byte b in hash) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }

        [Test]
        public void CachePathDependsOnSha()
        {
            const string shaA = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
            const string shaB = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";

            string pathA = OccluderCache.PathFor(tempDir, shaA);
            string pathB = OccluderCache.PathFor(tempDir, shaB);

            Assert.That(pathA, Is.Not.EqualTo(pathB));
            StringAssert.Contains(shaA, pathA);
            StringAssert.Contains(shaB, pathB);
            StringAssert.EndsWith(".bin", pathA);
            StringAssert.EndsWith(".bin", pathB);
        }

        [Test]
        public void StaleCacheIsNotUsed()
        {
            byte[] oldBytes = Encoding.ASCII.GetBytes("mesh lama");
            byte[] newBytes = Encoding.ASCII.GetBytes("mesh baru");
            string oldSha = ComputeSha256(oldBytes);
            string newSha = ComputeSha256(newBytes);

            string path = OccluderCache.PathFor(tempDir, oldSha);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, oldBytes);

            Assert.That(OccluderCache.IsUsable(path, oldSha), Is.True);
            Assert.That(OccluderCache.IsUsable(path, newSha), Is.False);
        }

        [Test]
        public void MissingFileIsNotUsable()
        {
            const string sha = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
            string missingPath = OccluderCache.PathFor(tempDir, sha);
            Assert.That(OccluderCache.IsUsable(missingPath, sha), Is.False);
            Assert.That(OccluderCache.IsUsable(null, sha), Is.False);
        }
    }
}
