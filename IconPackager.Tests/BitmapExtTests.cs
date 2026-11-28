using System;
using System.Drawing;
using System.Linq;
using PatTech.IconPackager.Tests;
using Xunit;

namespace PatTech.IcoNet.Tests {
	public class BitmapExtTests {
		[Fact]
		public void MaskMarksPixelsBelowTheOpaqueThreshold() {
			// One row of four BGRA pixels with alphas 0, 255, 127 and 128.
			byte[] pixels = { 0, 0, 0, 0, 0, 0, 0, 255, 0, 0, 0, 127, 0, 0, 0, 128 };
			Assert.Equal(new byte[] { 0x80, 0, 0, 0 }, BitmapExt.GetMask(pixels, 4).ToArray());
			Assert.Equal(new byte[] { 0xA0, 0, 0, 0 }, BitmapExt.GetMask(pixels, 4, 128).ToArray());
		}

		[Fact]
		public void MaskRejectsBadArguments() {
			Assert.Throws<ArgumentOutOfRangeException>(() => BitmapExt.GetMask(new byte[8], 0).ToArray());
			Assert.Throws<ArgumentException>(() => BitmapExt.GetMask(new byte[6], 1).ToArray());
		}

		[Fact]
		public void BmpDataRejectsDepthsIconsDoNotUse() {
			var art = Images.Solid(4, Color.Red);
			Assert.Throws<ArgumentOutOfRangeException>(() => art.GetBmpData(16));
		}

		[Fact]
		public void PngKeepsEveryPixelIncludingPartialAlpha() {
			var art = new ArgbImage(2, 2, new[] { Color.Red.ToArgb(), Color.FromArgb(128, 0, 255, 0).ToArgb(), 0, Color.FromArgb(1, 2, 3, 4).ToArgb() });
			Assert.Equal(art.Pixels, ArgbImage.FromPng(art.GetPngData()).Pixels);
			Assert.Throws<System.IO.InvalidDataException>(() => ArgbImage.FromPng(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }));
		}

		[WindowsFact]
		public void BitmapsConvertBothWaysWithoutLoss() {
			var art = new ArgbImage(2, 2, new[] { Color.Red.ToArgb(), Color.FromArgb(77, 1, 2, 3).ToArgb(), 0, Color.Teal.ToArgb() });
			using var bitmap = art.ToBitmap();
			Assert.Equal(art.Pixels, bitmap.ToArgbImage().Pixels);
			Assert.Equal(art.GetBmpData(8), bitmap.GetBmpData(8));
		}
	}
}
