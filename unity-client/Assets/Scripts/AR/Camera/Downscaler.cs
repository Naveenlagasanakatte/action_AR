using System;

namespace LightWars.AR.Camera
{
    public enum DownscaleFilterMode
    {
        Nearest = 0,
        Bilinear = 1
    }

    /// <summary>
    /// Pure-C# center-crop + downscale utility operating on packed byte arrays (e.g. RGB24).
    /// Zero UnityEngine dependencies so it is fast and directly testable in EditMode.
    /// </summary>
    public static class Downscaler
    {
        public static byte[] CenterCropAndDownscale(
            byte[] src,
            int srcWidth,
            int srcHeight,
            int dstSize,
            int channels = 3,
            DownscaleFilterMode mode = DownscaleFilterMode.Bilinear)
        {
            if (src == null) throw new ArgumentNullException(nameof(src));
            if (srcWidth <= 0 || srcHeight <= 0) throw new ArgumentOutOfRangeException(nameof(srcWidth), "Source dimensions must be positive.");
            if (dstSize <= 0) throw new ArgumentOutOfRangeException(nameof(dstSize), "Target size must be positive.");
            if (channels <= 0) throw new ArgumentOutOfRangeException(nameof(channels), "Channels must be positive.");

            int requiredBytes = srcWidth * srcHeight * channels;
            if (src.Length < requiredBytes)
            {
                throw new ArgumentException($"Source buffer too small: expected >= {requiredBytes} bytes, got {src.Length}.", nameof(src));
            }

            byte[] dst = new byte[dstSize * dstSize * channels];
            CenterCropAndDownscaleInto(src, srcWidth, srcHeight, dst, dstSize, channels, mode);
            return dst;
        }

        public static void CenterCropAndDownscaleInto(
            byte[] src,
            int srcWidth,
            int srcHeight,
            byte[] dst,
            int dstSize,
            int channels = 3,
            DownscaleFilterMode mode = DownscaleFilterMode.Bilinear)
        {
            int cropSize = Math.Min(srcWidth, srcHeight);
            int cropX0 = (srcWidth - cropSize) / 2;
            int cropY0 = (srcHeight - cropSize) / 2;

            if (mode == DownscaleFilterMode.Nearest)
            {
                for (int dy = 0; dy < dstSize; dy++)
                {
                    int sy = cropY0 + (dy * cropSize) / dstSize;
                    int srcRow = sy * srcWidth * channels;
                    int dstRow = dy * dstSize * channels;

                    for (int dx = 0; dx < dstSize; dx++)
                    {
                        int sx = cropX0 + (dx * cropSize) / dstSize;
                        int sIdx = srcRow + sx * channels;
                        int dIdx = dstRow + dx * channels;
                        for (int c = 0; c < channels; c++)
                        {
                            dst[dIdx + c] = src[sIdx + c];
                        }
                    }
                }
                return;
            }

            // Bilinear
            float scale = (float)cropSize / dstSize;
            for (int dy = 0; dy < dstSize; dy++)
            {
                float fy = cropY0 + (dy + 0.5f) * scale - 0.5f;
                int y0 = Math.Clamp((int)Math.Floor(fy), cropY0, cropY0 + cropSize - 1);
                int y1 = Math.Min(y0 + 1, cropY0 + cropSize - 1);
                float ty = Math.Clamp(fy - y0, 0f, 1f);

                int dstRow = dy * dstSize * channels;
                for (int dx = 0; dx < dstSize; dx++)
                {
                    float fx = cropX0 + (dx + 0.5f) * scale - 0.5f;
                    int x0 = Math.Clamp((int)Math.Floor(fx), cropX0, cropX0 + cropSize - 1);
                    int x1 = Math.Min(x0 + 1, cropX0 + cropSize - 1);
                    float tx = Math.Clamp(fx - x0, 0f, 1f);

                    int i00 = (y0 * srcWidth + x0) * channels;
                    int i10 = (y0 * srcWidth + x1) * channels;
                    int i01 = (y1 * srcWidth + x0) * channels;
                    int i11 = (y1 * srcWidth + x1) * channels;
                    int dIdx = dstRow + dx * channels;

                    for (int c = 0; c < channels; c++)
                    {
                        float top = src[i00 + c] + (src[i10 + c] - src[i00 + c]) * tx;
                        float bot = src[i01 + c] + (src[i11 + c] - src[i01 + c]) * tx;
                        dst[dIdx + c] = (byte)Math.Clamp((int)Math.Round(top + (bot - top) * ty), 0, 255);
                    }
                }
            }
        }
    }
}
