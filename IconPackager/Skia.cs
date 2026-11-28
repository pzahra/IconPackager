using System;
using System.Runtime.InteropServices;
using PatTech.IcoNet;
using SkiaSharp;

namespace PatTech.IconPackager {
	/// <summary>Moves pixels between <see cref="ArgbImage"/>, which the library encodes, and Skia, which draws them.</summary>
	static class Skia {
		/// <summary>Runs <paramref name="paint"/> on a fresh transparent canvas and returns what it drew, in straight alpha.</summary>
		public static ArgbImage Draw(int width, int height, Action<SKCanvas> paint) {
			var info = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
			using var surface = SKSurface.Create(info) ?? throw new InvalidOperationException("Skia could not create a drawing surface");
			surface.Canvas.Clear(SKColors.Transparent);
			paint(surface.Canvas);
			var image = new ArgbImage(width, height);
			var pin = GCHandle.Alloc(image.Pixels, GCHandleType.Pinned);
			try {
				surface.ReadPixels(info.WithAlphaType(SKAlphaType.Unpremul), pin.AddrOfPinnedObject(), width * 4, 0, 0);
			}
			finally {
				pin.Free();
			}
			return image;
		}

		/// <summary>A PNG file of the pixels, from Skia's encoder, which compresses better than the library's.</summary>
		public static byte[] EncodePng(this ArgbImage image) {
			using var source = image.ToImage();
			using var png = source.Encode(SKEncodedImageFormat.Png, 100) ?? throw new InvalidOperationException("Skia could not encode the PNG");
			return png.ToArray();
		}

		/// <summary>A Skia image of the pixels, which are BGRA in memory on the little-endian machines .NET runs on.</summary>
		public static SKImage ToImage(this ArgbImage image) {
			var info = new SKImageInfo(image.Width, image.Height, SKColorType.Bgra8888, SKAlphaType.Unpremul);
			var pin = GCHandle.Alloc(image.Pixels, GCHandleType.Pinned);
			try {
				return SKImage.FromPixelCopy(info, pin.AddrOfPinnedObject(), image.Width * 4)
					?? throw new InvalidOperationException("Skia could not take the pixels");
			}
			finally {
				pin.Free();
			}
		}
	}
}
