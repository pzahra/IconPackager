using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using MetadataExtractor;
using MetadataExtractor.Formats.Bmp;
using MetadataExtractor.Formats.Png;
using PatTech.IcoNet;
using SkiaSharp;

namespace PatTech.IconPackager {
	/// <summary>
	/// Renders one frame from its source file at the frame's size: SVG through <see cref="SvgRenderer"/>,
	/// anything else through Skia, with the frame's colour keys and crop applied.
	/// </summary>
	static class FrameLoader {
		/// <summary>The colours classic icon editors used to mark transparent and screen-inverting pixels.</summary>
		internal static readonly Color DefaultMask = Color.Magenta, DefaultInvert = Color.Teal;

		public static Artwork Load(string lookup, IconFrame frame, int size) {
			var file = Path.Combine(lookup, frame.File);
			if (!File.Exists(file)) throw new FileNotFoundException($"Source file not found: {file}");
			if (frame.File.EndsWith(".svg", StringComparison.OrdinalIgnoreCase)) {
				// Vector artwork carries its own transparency, so keys apply only when written.
				var (mask, invert) = ResolveKeys(frame, hasAlpha: true);
				return Artwork.Key(SvgRenderer.Render(file, frame, size), mask, invert);
			}

			using var codec = SKCodec.Create(file) ?? throw new InvalidDataException($"Not a PNG or BMP image: {file}");
			var (rasterMask, rasterInvert) = ResolveKeys(frame, codec.Info.AlphaType != SKAlphaType.Opaque);
			Rectangle? crop = frame.Crop is RectangleF mm ? Rectangle.Round(ToPixels(mm, Resolution(file))) : null;
			// Keys are applied to the source pixels, before scaling can blend the key colours into their
			// neighbours, and on a 32-bit copy so every source format is handled the same way.
			return Artwork.Key(Decode(codec, file), rasterMask, rasterInvert).Fit(crop, size);
		}

		/// <summary>A raster image's pixels, in straight alpha.</summary>
		private static ArgbImage Decode(SKCodec codec, string file) {
			var image = new ArgbImage(codec.Info.Width, codec.Info.Height);
			var pin = GCHandle.Alloc(image.Pixels, GCHandleType.Pinned);
			try {
				var info = new SKImageInfo(image.Width, image.Height, SKColorType.Bgra8888, SKAlphaType.Unpremul);
				var result = codec.GetPixels(info, pin.AddrOfPinnedObject());
				if (result is not (SKCodecResult.Success or SKCodecResult.IncompleteInput)) throw new InvalidDataException($"{result} decoding {file}");
			}
			finally {
				pin.Free();
			}
			return image;
		}

		/// <summary>A region given in millimetres of the image, in its pixels. The image's own resolution says how many make up a millimetre.</summary>
		private static RectangleF ToPixels(RectangleF mm, (float X, float Y) dpi) {
			float px = dpi.X / 25.4f;
			float py = dpi.Y / 25.4f;
			return new(mm.X * px, mm.Y * py, mm.Width * px, mm.Height * py);
		}

		/// <summary>The resolution a PNG <c>pHYs</c> chunk or a BMP header records; 96 dpi when there is none.</summary>
		private static (float X, float Y) Resolution(string file) {
			IReadOnlyList<MetadataExtractor.Directory> metadata;
			try {
				metadata = ImageMetadataReader.ReadMetadata(file);
			}
			catch (Exception ex) when (ex is ImageProcessingException or IOException) {
				return (96, 96);
			}
			foreach (var png in metadata.OfType<PngDirectory>()) {
				if (png.TryGetInt32(PngDirectory.TagUnitSpecifier, out int unit) && unit == 1
					&& png.TryGetInt32(PngDirectory.TagPixelsPerUnitX, out int x) && png.TryGetInt32(PngDirectory.TagPixelsPerUnitY, out int y) && x > 0 && y > 0) {
					return (x * 0.0254f, y * 0.0254f);
				}
			}
			foreach (var bmp in metadata.OfType<BmpHeaderDirectory>()) {
				if (bmp.TryGetInt32(BmpHeaderDirectory.TagXPixelsPerMeter, out int x) && bmp.TryGetInt32(BmpHeaderDirectory.TagYPixelsPerMeter, out int y) && x > 0 && y > 0) {
					return (x * 0.0254f, y * 0.0254f);
				}
			}
			return (96, 96);
		}

		/// <summary>
		/// The colour keys for a frame. A key written in the project file applies to any source, and <c>none</c>
		/// (stored as <see cref="Color.Empty"/>) disables it. When nothing is written, artwork that has no
		/// transparency of its own gets the classic defaults, magenta for transparent and teal for inverting
		/// pixels; artwork with an alpha channel is left as drawn.
		/// </summary>
		private static (Color? Mask, Color? Invert) ResolveKeys(IconFrame frame, bool hasAlpha) =>
			(Resolve(frame.Mask, DefaultMask, hasAlpha), Resolve(frame.Invert, DefaultInvert, hasAlpha));

		private static Color? Resolve(Color? key, Color fallback, bool hasAlpha) => key switch {
			null => hasAlpha ? null : fallback,
			{ IsEmpty: true } => null,
			_ => key,
		};
	}
}
