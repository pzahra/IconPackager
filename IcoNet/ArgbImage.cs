using System;
using System.IO;
using StbImageSharp;

namespace PatTech.IcoNet {
	/// <summary>
	/// A frame's pixels, for platforms without System.Drawing: row by row from the top, each <c>0xAARRGGBB</c> and not
	/// premultiplied, as <see cref="System.Drawing.Color.ToArgb"/> gives them. Encode it with
	/// <see cref="BitmapExt.GetBmpData(ArgbImage, int, System.Drawing.Color?)"/> or <see cref="BitmapExt.GetPngData(ArgbImage)"/>.
	/// </summary>
	public sealed class ArgbImage {
		/// <summary>Width in pixels.</summary>
		public int Width { get; }

		/// <summary>Height in pixels.</summary>
		public int Height { get; }

		/// <summary>The pixels, the image's own array: writing to it changes the image.</summary>
		public int[] Pixels { get; }

		/// <summary>Creates a fully transparent image.</summary>
		public ArgbImage(int width, int height) : this(width, height, new int[Math.Max(0, width) * Math.Max(0, height)]) { }

		/// <summary>Creates an image over existing pixels, which it keeps rather than copies.</summary>
		/// <exception cref="ArgumentException">A dimension is less than 1, or the array does not hold width times height pixels.</exception>
		public ArgbImage(int width, int height, int[] pixels) {
			if (width < 1 || height < 1 || pixels.Length != (long)width * height) {
				throw new ArgumentException("An image needs at least one pixel each way, and exactly width times height of them");
			}
			Width = width;
			Height = height;
			Pixels = pixels;
		}

		/// <summary>The pixel at column <paramref name="x"/> of row <paramref name="y"/>, counted from the top left.</summary>
		public int this[int x, int y] {
			get => Pixels[y * Width + x];
			set => Pixels[y * Width + x] = value;
		}

		/// <summary>Decodes a PNG file of any colour type and bit depth to 8-bit pixels. Gamma and colour profiles are not applied.</summary>
		/// <exception cref="InvalidDataException">The data is not a PNG file, or is corrupt.</exception>
		public static ArgbImage FromPng(byte[] png) {
			if (png.Length < 8 || png[0] != 0x89 || png[1] != 'P' || png[2] != 'N' || png[3] != 'G') throw new InvalidDataException("Not a PNG file");
			ImageResult decoded;
			try {
				decoded = ImageResult.FromMemory(png, ColorComponents.RedGreenBlueAlpha);
			}
			catch (Exception ex) when (!(ex is OutOfMemoryException)) {
				throw new InvalidDataException("The PNG could not be decoded: " + ex.Message, ex);
			}
			var image = new ArgbImage(decoded.Width, decoded.Height);
			for (int i = 0; i < image.Pixels.Length; ++i) {
				byte[] d = decoded.Data;
				image.Pixels[i] = d[i * 4 + 3] << 24 | d[i * 4] << 16 | d[i * 4 + 1] << 8 | d[i * 4 + 2];
			}
			return image;
		}
	}
}
