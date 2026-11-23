using System;
using Eutopos.App;

namespace Eutopos.Spike
{
    public enum OverlapResult { FirstFrame, WeakTexture, WeakOverlap, Overlap }

    public static class FrameOverlap
    {
        public const int Size = FrameCapture.PreviewSize;
        const int PatchSize = 8;
        const int Shift = 8;

        // Nine sample patches, each searched locally. Remove mean brightness before comparing.
        public static OverlapResult Estimate(byte[] previous, byte[] current)
        {
            if (previous == null) return OverlapResult.FirstFrame;
            int previousTextured = 0, currentTextured = 0, matched = 0;
            int rows = 0, columns = 0;
            for (int row = 0; row < 3; row++)
            for (int column = 0; column < 3; column++)
            {
                int x = 12 + 16 * column, y = 12 + 16 * row;
                int mean = Mean(previous, x, y);
                previousTextured += Contrast(previous, x, y, mean) >= 9 ? 1 : 0;
                int currentMean = Mean(current, x, y);
                if (Contrast(current, x, y, currentMean) < 9) continue;
                currentTextured++;
                if (!Matches(current, currentMean, previous, x, y)) continue;
                matched++;
                rows |= 1 << row;
                columns |= 1 << column;
            }

            if (previousTextured < 4 || currentTextured < 4) return OverlapResult.WeakTexture;
            return matched >= 4 && (rows & (rows - 1)) != 0 && (columns & (columns - 1)) != 0
                ? OverlapResult.Overlap : OverlapResult.WeakOverlap;
        }

        static bool Matches(byte[] current, int mean, byte[] previous, int x, int y)
        {
            for (int dy = -Shift; dy <= Shift; dy++)
            for (int dx = -Shift; dx <= Shift; dx++)
            {
                int previousMean = Mean(previous, x + dx, y + dy);
                int cost = 0;
                for (int i = 0; i < PatchSize; i++)
                for (int j = 0; j < PatchSize; j++)
                    cost += Math.Abs(current[(y + i) * Size + x + j] - mean -
                        (previous[(y + dy + i) * Size + x + dx + j] - previousMean));
                if (cost <= 18 * PatchSize * PatchSize) return true;
            }
            return false;
        }

        static int Mean(byte[] image, int x, int y)
        {
            int sum = 0;
            for (int i = 0; i < PatchSize; i++)
            for (int j = 0; j < PatchSize; j++)
                sum += image[(y + i) * Size + x + j];
            return sum / (PatchSize * PatchSize);
        }

        static int Contrast(byte[] image, int x, int y, int mean)
        {
            int sum = 0;
            for (int i = 0; i < PatchSize; i++)
            for (int j = 0; j < PatchSize; j++)
                sum += Math.Abs(image[(y + i) * Size + x + j] - mean);
            return sum / (PatchSize * PatchSize);
        }
    }
}
