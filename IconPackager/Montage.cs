using System;
using System.Collections.Generic;
using PatTech.IcoNet;
using SkiaSharp;

namespace PatTech.IconPackager {
	/// <summary>Draws every frame of an icon on one sheet, each over a checkerboard with its size and depth beneath.</summary>
	static class Montage {
		/// <summary>The square each frame is drawn in.</summary>
		const int Cell = 128;
		const int Gap = 10;
		const int LabelHeight = 16;
		const int Check = 8;
		const int Columns = 4;

		/// <summary>
		/// Frames up to the cell size are magnified by a whole number, so that their pixels stay square and
		/// the 1-bit and palette frames can be judged; larger frames are shrunk to fit. A null image, one
		/// that failed to decode, leaves its cell empty.
		/// </summary>
		public static ArgbImage Render(IReadOnlyList<(string Label, ArgbImage? Image)> frames) {
			int columns = Math.Max(1, Math.Min(Columns, frames.Count));
			int rows = Math.Max(1, (frames.Count + columns - 1) / columns);
			using var font = new SKFont(SKTypeface.Default, 11);
			using var light = new SKPaint { Color = new SKColor(0xDC, 0xDC, 0xDC) };
			using var dark = new SKPaint { Color = new SKColor(0xC8, 0xC8, 0xC8) };
			using var ink = new SKPaint { Color = SKColors.Black, IsAntialias = true };
			using var outline = new SKPaint { Color = SKColors.Black, Style = SKPaintStyle.Stroke };
			return Skia.Draw(columns * (Cell + Gap) + Gap, rows * (Cell + Gap + LabelHeight) + Gap, g => {
				g.Clear(SKColors.White);
				for (int i = 0; i < frames.Count; ++i) {
					int x = Gap + i % columns * (Cell + Gap);
					int y = Gap + i / columns * (Cell + Gap + LabelHeight);
					for (int cy = 0; cy < Cell; cy += Check) {
						for (int cx = 0; cx < Cell; cx += Check) {
							g.DrawRect(x + cx, y + cy, Check, Check, (cx + cy) / Check % 2 == 0 ? light : dark);
						}
					}
					var (label, image) = frames[i];
					if (image != null) {
						int largest = Math.Max(image.Width, image.Height);
						float scale = largest <= Cell ? Cell / largest : (float)Cell / largest;
						int width = (int)(image.Width * scale), height = (int)(image.Height * scale);
						var sampling = scale >= 1 ? new SKSamplingOptions(SKFilterMode.Nearest) : new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear);
						using var shown = image.ToImage();
						g.DrawImage(shown, SKRect.Create(x + (Cell - width) / 2, y + (Cell - height) / 2, width, height), sampling);
					}
					// Half a pixel in, so the one-pixel line falls on whole pixels.
					g.DrawRect(x + 0.5f, y + 0.5f, Cell, Cell, outline);
					g.DrawText(label, x, y + Cell + 2 - font.Metrics.Ascent, SKTextAlign.Left, font, ink);
				}
			});
		}
	}
}
