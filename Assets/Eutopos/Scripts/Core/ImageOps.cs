using System;

namespace Eutopos.Core
{
    public static class ImageOps
    {
        /// <summary>
        /// Putar citra RGBA (baris atas ke bawah, W x H) 90 derajat searah jarum jam. Hasil H x W disimpan
        /// baris bawah ke atas, sesuai Texture2D.LoadRawTextureData, supaya JPEG yang dikodekan tegak.
        /// </summary>
        public static byte[] RotateClockwiseBottomUp(byte[] src, int width, int height)
        {
            if (src.Length != width * height * 4) throw new ArgumentException("ukuran buffer tidak cocok");
            int nw = height, nh = width;
            var dst = new byte[src.Length];
            for (int vp = 0; vp < nh; vp++)
            {
                for (int up = 0; up < nw; up++)
                {
                    int u = vp, v = height - 1 - up;               // piksel sumber
                    int s = (v * width + u) * 4;
                    int d = ((nh - 1 - vp) * nw + up) * 4;         // tujuan, baris bawah ke atas
                    dst[d] = src[s]; dst[d + 1] = src[s + 1]; dst[d + 2] = src[s + 2]; dst[d + 3] = src[s + 3];
                }
            }
            return dst;
        }

        /// <summary>Hitung ukuran baru supaya sisi panjang tidak melebihi maxLongSide tanpa memperbesar.</summary>
        public static (int width, int height) FitLongSide(int width, int height, int maxLongSide)
        {
            if (width <= 0 || height <= 0 || maxLongSide <= 0) throw new ArgumentException("ukuran citra harus positif");
            int longSide = Math.Max(width, height);
            if (longSide <= maxLongSide) return (width, height);
            double scale = (double)maxLongSide / longSide;
            int outW = Math.Max(1, (int)Math.Round(width * scale));
            int outH = Math.Max(1, (int)Math.Round(height * scale));
            return (outW, outH);
        }

        public const int SharpnessMaxLongSide = 320;

        /// <summary>Varians Laplacian pada citra abu-abu 8-bit rapat (stride = width).</summary>
        public static double LaplacianVariance(byte[] gray, int width, int height) =>
            LaplacianVarianceYPlane(gray, width, height, width, 1, Math.Max(width, height));

        /// <summary>Varians Laplacian pada plane Y dengan subsampling ke sisi panjang maks maxLongSide.</summary>
        public static double LaplacianVarianceYPlane(
            byte[] yPlane, int width, int height, int rowStride, int pixelStride = 1, int maxLongSide = SharpnessMaxLongSide)
        {
            if (yPlane == null) throw new ArgumentNullException(nameof(yPlane));
            if (width < 3 || height < 3 || rowStride < width || pixelStride < 1 || maxLongSide < 3) return 0.0;
            int longSide = Math.Max(width, height);
            int step = longSide > maxLongSide ? (int)Math.Ceiling((double)longSide / maxLongSide) : 1;
            int sw = (width - 1) / step + 1;
            int sh = (height - 1) / step + 1;
            if (sw < 3 || sh < 3) return 0.0;

            double sum = 0.0, sumSq = 0.0;
            long count = 0;
            for (int sy = 1; sy < sh - 1; sy++)
            {
                int y = sy * step;
                int row = y * rowStride;
                int rowUp = (y - step) * rowStride;
                int rowDown = (y + step) * rowStride;
                for (int sx = 1; sx < sw - 1; sx++)
                {
                    int x = sx * step;
                    int col = x * pixelStride;
                    int colL = (x - step) * pixelStride;
                    int colR = (x + step) * pixelStride;
                    double lap =
                        yPlane[row + colL] +
                        yPlane[row + colR] +
                        yPlane[rowUp + col] +
                        yPlane[rowDown + col] -
                        4.0 * yPlane[row + col];
                    sum += lap;
                    sumSq += lap * lap;
                    count++;
                }
            }
            if (count == 0) return 0.0;
            double mean = sum / count;
            double var = (sumSq / count) - mean * mean;
            return var > 0.0 ? var : 0.0;
        }
    }
}
