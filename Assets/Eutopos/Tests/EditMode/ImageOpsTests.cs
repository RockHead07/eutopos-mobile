using NUnit.Framework;

namespace Eutopos.Core.Tests
{
    public class ImageOpsTests
    {
        [TestCase(1920, 1080, 1024, 1024, 576)]
        [TestCase(1080, 1920, 1024, 576, 1024)]
        [TestCase(1280, 720, 1024, 1024, 576)]
        [TestCase(1024, 768, 1024, 1024, 768)]
        [TestCase(640, 480, 1024, 640, 480)]
        public void FitLongSideScalesDownPreservingAspectWithoutUpscaling(
            int w, int h, int maxLongSide, int expectedW, int expectedH)
        {
            Assert.That(ImageOps.FitLongSide(w, h, maxLongSide), Is.EqualTo((expectedW, expectedH)));
        }

        [Test]
        public void GaussianBlurredImageScoresLowerThanOriginal()
        {
            const int w = 64, h = 64;
            var sharp = MakeCheckerboard(w, h, 4);
            var blurred = GaussianBlur3x3(sharp, w, h);

            double sharpScore = ImageOps.LaplacianVariance(sharp, w, h);
            double blurScore = ImageOps.LaplacianVariance(blurred, w, h);

            Assert.That(sharpScore, Is.GreaterThan(0.0));
            Assert.That(blurScore, Is.LessThan(sharpScore));
        }

        [Test]
        public void FlatImageHasZeroLaplacianVariance()
        {
            var flat = new byte[32 * 32];
            for (int i = 0; i < flat.Length; i++) flat[i] = 128;
            Assert.That(ImageOps.LaplacianVariance(flat, 32, 32), Is.EqualTo(0.0).Within(1e-9));
        }

        [Test]
        public void YPlaneDownsampledWithRowStrideStillRanksSharpAboveBlurred()
        {
            const int w = 640, h = 480, stride = 672;
            var sharp = MakeCheckerboard(w, h, 8);
            var blurred = GaussianBlur3x3(GaussianBlur3x3(sharp, w, h), w, h);

            var sharpPadded = PadStride(sharp, w, h, stride);
            var blurPadded = PadStride(blurred, w, h, stride);

            double sharpScore = ImageOps.LaplacianVarianceYPlane(sharpPadded, w, h, stride, 1, ImageOps.SharpnessMaxLongSide);
            double blurScore = ImageOps.LaplacianVarianceYPlane(blurPadded, w, h, stride, 1, ImageOps.SharpnessMaxLongSide);

            Assert.That(sharpScore, Is.GreaterThan(blurScore));
        }

        static byte[] MakeCheckerboard(int w, int h, int cell)
        {
            var img = new byte[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    img[y * w + x] = (((x / cell) + (y / cell)) & 1) == 0 ? (byte)220 : (byte)30;
            return img;
        }

        static byte[] GaussianBlur3x3(byte[] src, int w, int h)
        {
            var dst = new byte[src.Length];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    if (x == 0 || y == 0 || x == w - 1 || y == h - 1)
                    {
                        dst[y * w + x] = src[y * w + x];
                        continue;
                    }
                    int sum =
                        src[(y - 1) * w + (x - 1)] + 2 * src[(y - 1) * w + x] + src[(y - 1) * w + (x + 1)] +
                        2 * src[y * w + (x - 1)] + 4 * src[y * w + x] + 2 * src[y * w + (x + 1)] +
                        src[(y + 1) * w + (x - 1)] + 2 * src[(y + 1) * w + x] + src[(y + 1) * w + (x + 1)];
                    dst[y * w + x] = (byte)(sum / 16);
                }
            }
            return dst;
        }

        static byte[] PadStride(byte[] src, int w, int h, int stride)
        {
            var dst = new byte[stride * h];
            for (int y = 0; y < h; y++)
                System.Buffer.BlockCopy(src, y * w, dst, y * stride, w);
            return dst;
        }
    }
}
