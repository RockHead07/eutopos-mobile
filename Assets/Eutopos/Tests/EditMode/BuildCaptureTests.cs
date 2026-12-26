using Eutopos.Capture.EditorTools;
using NUnit.Framework;
using UnityEditor.Build;

namespace Eutopos.Core.Tests
{
    public sealed class BuildCaptureTests
    {
        const string Valid = "{\"base_url\":\"https://example.org/\",\"client_id\":\"id-test\",\"client_secret\":\"secret-test\"}";

        [TestCase(null)]
        [TestCase("")]
        [TestCase("{\"client_secret\":\"secret-test\",")]
        [TestCase("{}")]
        public void MissingOrBrokenConfigStopsBuildWithoutExposingContents(string json)
        {
            var error = Assert.Throws<BuildFailedException>(() => BuildCapture.ValidateServerConfig(json));
            Assert.That(error.Message, Does.Contain("vps-token.local.json"));
            Assert.That(error.ToString(), Does.Not.Contain("secret-test"));
        }

        [TestCase("https://example.org/", " ")]
        [TestCase("https://example.org/", "example.org")]
        [TestCase("https://example.org/", "file:///tmp/config")]
        [TestCase("id-test", " ")]
        [TestCase("secret-test", "")]
        [TestCase("id-test", "ISI-CLIENT-ID.access")]
        [TestCase("secret-test", "ISI-CLIENT-SECRET")]
        public void UnusableServerOrCredentialsStopBuild(string field, string replacement)
        {
            var json = Valid.Replace(field, replacement);
            var error = Assert.Throws<BuildFailedException>(() => BuildCapture.ValidateServerConfig(json));
            Assert.That(error.ToString(), Does.Not.Contain("secret-test"));
        }

        [TestCase("{\"base_url\":\"https://example.org/\"}")]
        [TestCase("{\"base_url\":\"https://example.org/\",\"client_id\":\"\",\"client_secret\":\" \"}")]
        public void ServerWithoutCloudflareNeedsOnlyItsAddress(string json)
        {
            Assert.DoesNotThrow(() => BuildCapture.ValidateServerConfig(json));
        }

        [Test]
        public void CompleteConfigAllowsBuildWithoutUserToken()
        {
            Assert.DoesNotThrow(() => BuildCapture.ValidateServerConfig(Valid));
        }
    }
}
