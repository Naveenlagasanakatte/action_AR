using System;
using LightWars.AR.Camera;
using NUnit.Framework;

namespace LightWars.AR.Tests
{
    public class DownscalerTests
    {
        [Test]
        public void CenterCropAndDownscale_PreservesSolidColor_OnNonSquareAndOddInput()
        {
            int w = 17, h = 11, dst = 5;
            byte[] src = new byte[w * h * 3];
            for (int i = 0; i < src.Length; i += 3)
            {
                src[i] = 42;
                src[i + 1] = 128;
                src[i + 2] = 210;
            }

            byte[] outNearest = Downscaler.CenterCropAndDownscale(src, w, h, dst, 3, DownscaleFilterMode.Nearest);
            byte[] outBilinear = Downscaler.CenterCropAndDownscale(src, w, h, dst, 3, DownscaleFilterMode.Bilinear);

            Assert.AreEqual(dst * dst * 3, outNearest.Length);
            Assert.AreEqual(dst * dst * 3, outBilinear.Length);

            for (int i = 0; i < outNearest.Length; i += 3)
            {
                Assert.AreEqual(42, outNearest[i]);
                Assert.AreEqual(128, outNearest[i + 1]);
                Assert.AreEqual(210, outNearest[i + 2]);

                Assert.AreEqual(42, outBilinear[i]);
                Assert.AreEqual(128, outBilinear[i + 1]);
                Assert.AreEqual(210, outBilinear[i + 2]);
            }
        }

        [Test]
        public void CenterCrop_SelectsCenterSquare_IgnoringOuterBorders()
        {
            // 6x4 image: outer left/right columns (x=0, x=5) are Red (255,0,0), center 4x4 is Green (0,255,0)
            int w = 6, h = 4;
            byte[] src = new byte[w * h * 3];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int idx = (y * w + x) * 3;
                    bool isBorder = (x == 0 || x == 5);
                    src[idx] = isBorder ? (byte)255 : (byte)0;
                    src[idx + 1] = isBorder ? (byte)0 : (byte)255;
                    src[idx + 2] = 0;
                }
            }

            byte[] cropped = Downscaler.CenterCropAndDownscale(src, w, h, 2, 3, DownscaleFilterMode.Nearest);
            for (int i = 0; i < cropped.Length; i += 3)
            {
                Assert.AreEqual(0, cropped[i], "Red border should be cropped out.");
                Assert.AreEqual(255, cropped[i + 1]);
            }
        }

        [Test]
        public void CenterCropAndDownscale_ThrowsOnNullOrInvalidArgs()
        {
            Assert.Throws<ArgumentNullException>(() => Downscaler.CenterCropAndDownscale(null, 4, 4, 2));
            Assert.Throws<ArgumentOutOfRangeException>(() => Downscaler.CenterCropAndDownscale(new byte[12], 0, 4, 2));
            Assert.Throws<ArgumentOutOfRangeException>(() => Downscaler.CenterCropAndDownscale(new byte[12], 4, 4, 0));
            Assert.Throws<ArgumentException>(() => Downscaler.CenterCropAndDownscale(new byte[3], 4, 4, 2));
        }
    }
}
