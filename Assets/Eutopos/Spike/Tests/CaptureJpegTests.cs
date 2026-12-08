using System.Reflection;
using System.Threading.Tasks;
using Eutopos.App;
using Eutopos.Core;
using NUnit.Framework;
using UnityEngine;

namespace Eutopos.Spike.Tests
{
    public sealed class CaptureJpegTests
    {
        [Test]
        public void EncodedOrientationMatchesTexturePath()
        {
            var encode = typeof(FrameCapture).GetMethod("EncodeUprightJpeg", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.That(encode, Is.Not.Null, "Background JPEG encoder is missing.");
            const int width = 48, height = 32;
            var input = new byte[width * height * 4];
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int i = (y * width + x) * 4;
                input[i] = x < width / 2 ? (byte)240 : (byte)20;
                input[i + 1] = y < height / 2 ? (byte)240 : (byte)20;
                input[i + 2] = ((x < width / 2) == (y < height / 2)) ? (byte)240 : (byte)20;
                input[i + 3] = 255;
            }

            var upright = ImageOps.RotateClockwiseBottomUp(input, width, height);
            var source = new Texture2D(height, width, TextureFormat.RGBA32, false);
            var expected = new Texture2D(2, 2);
            var actual = new Texture2D(2, 2);
            try
            {
                source.LoadRawTextureData(upright);
                source.Apply();
                Assert.That(expected.LoadImage(source.EncodeToJPG(90)), Is.True);
                var workBuffer = new byte[input.Length];
                var (jpeg, _, _, error) = Task.Run(() =>
                        ((byte[], double, double, string))encode.Invoke(null, new object[] { input, width, height, workBuffer }))
                    .GetAwaiter().GetResult();
                Assert.That(error, Is.Null);
                Assert.That(actual.LoadImage(jpeg), Is.True);
                Assert.That((actual.width, actual.height), Is.EqualTo((expected.width, expected.height)));
                Assert.That((actual.width, actual.height), Is.EqualTo((height, width)));
                for (int i = 0; i < 4; i++)
                {
                    int x = i % 2 == 0 ? 5 : height - 6;
                    int y = i < 2 ? 5 : width - 6;
                    Color reference = expected.GetPixel(x, y);
                    Color observed = actual.GetPixel(x, y);
                    Assert.That(observed.r, Is.EqualTo(reference.r).Within(0.04f), $"red at corner {i}");
                    Assert.That(observed.g, Is.EqualTo(reference.g).Within(0.04f), $"green at corner {i}");
                    Assert.That(observed.b, Is.EqualTo(reference.b).Within(0.04f), $"blue at corner {i}");
                }
            }
            finally
            {
                Object.DestroyImmediate(source);
                Object.DestroyImmediate(expected);
                Object.DestroyImmediate(actual);
            }
        }
    }
}
