using System.Drawing;
using PatTech.IcoNet;
using SkiaSharp;

namespace PatTech.IconPackager {
	/// <summary>
	/// A frame's pixels, plus an optional plane that is opaque where the frame should invert the screen.
	/// Those pixels are transparent in <see cref="Image"/>, so a PNG made from it shows nothing there.
	/// </summary>
	sealed class Artwork(ArgbImage image, ArgbImage? invert, Color invertKey) {
		public ArgbImage Image => image;

		/// <summary>
		/// Applies colour keys to an image in place: pixels of the mask colour become transparent, and pixels of
		/// the invert colour become transparent too while being recorded on a separate plane.
		/// </summary>
		public static Artwork Key(ArgbImage image, Color? mask, Color? invert) {
			if (mask is null && invert is null) return new Artwork(image, null, default);
			var pixels = image.Pixels;
			int? maskKey = mask?.ToArgb(), invertKey = invert?.ToArgb();
			var plane = invert is null ? null : new ArgbImage(image.Width, image.Height);
			for (int i = 0; i < pixels.Length; ++i) {
				if (pixels[i] == maskKey) {
					pixels[i] = 0;
				}
				else if (pixels[i] == invertKey) {
					pixels[i] = 0;
					plane!.Pixels[i] = unchecked((int)0xFFFFFFFF);
				}
			}
			return new Artwork(image, plane, invert ?? default);
		}

		/// <summary>Crops (when <paramref name="crop"/> is given) and scales both layers to a <paramref name="size"/> square.</summary>
		public Artwork Fit(Rectangle? crop, int size) =>
			new(Fit(image, crop, size), invert is null ? null : Fit(invert, crop, size), invertKey);

		/// <summary>Encodes the frame as an icon DIB, with the plane's pixels as screen-inverting pixels.</summary>
		public byte[] GetBmpData(int bitCount) {
			if (invert is null) return image.GetBmpData(bitCount);
			// Painting the inverting pixels in the key colour lets the encoder pick them out exactly.
			Paint(image, invert, invertKey);
			return image.GetBmpData(bitCount, invertKey);
		}

		/// <summary>Skia's high quality: mipmaps when shrinking, so every source pixel counts, and a cubic when enlarging.</summary>
		private static ArgbImage Fit(ArgbImage image, Rectangle? crop, int size) {
			using var source = image.ToImage();
			var from = crop is Rectangle rect ? SKRect.Create(rect.X, rect.Y, rect.Width, rect.Height) : SKRect.Create(image.Width, image.Height);
			var sampling = from.Width > size || from.Height > size
				? new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear)
				: new SKSamplingOptions(SKCubicResampler.Mitchell);
			return Skia.Draw(size, size, canvas => canvas.DrawImage(source, from, SKRect.Create(size, size), sampling));
		}

		/// <summary>Sets <paramref name="target"/> to <paramref name="colour"/> wherever <paramref name="plane"/> is at least half opaque.</summary>
		private static void Paint(ArgbImage target, ArgbImage plane, Color colour) {
			int argb = colour.ToArgb();
			for (int i = 0; i < target.Pixels.Length; ++i) {
				if ((uint)plane.Pixels[i] >> 24 >= 128) target.Pixels[i] = argb;
			}
		}
	}
}
