using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using PatTech.IcoNet;
using SkiaSharp;
using Svg;
using Svg.Skia;

namespace PatTech.IconPackager {
	/// <summary>
	/// Rasterises SVG artwork for a frame: the whole page, one named element, or a region of the page. The document
	/// model is Svg.Custom (Svg.NET without GDI+), and Svg.Skia measures and draws it.
	/// </summary>
	static class SvgRenderer {
		/// <summary>
		/// Opens the file and rasterises it into a <paramref name="size"/> square. A <c>use</c> element is
		/// drawn on its own and fitted to the square; a <c>snip</c> region selects that part of the page instead;
		/// each <c>overlay</c> is drawn on top, scaled into a box and anchored to the frame.
		/// </summary>
		public static ArgbImage Render(string file, IconFrame frame, int size) => Skia.Draw(size, size, canvas => {
			RenderElement(canvas, SvgDocument.Open<SvgDocument>(file), frame.SvgElement, frame.Crop, size, frame.File);
			foreach (var overlay in frame.Overlays) {
				// Scale the overlay into a box that fraction of the frame; a centred overlay at 100% fills it.
				int box = Math.Max(1, (int)Math.Round(size * overlay.Size));
				var (x, y) = Anchor(overlay.Position, size, box);
				canvas.Save();
				canvas.Translate(x, y);
				// A fresh document, because Isolate hides elements and the base render has already hidden this one.
				RenderElement(canvas, SvgDocument.Open<SvgDocument>(file), overlay.Element, null, box, frame.File);
				canvas.Restore();
			}
		});

		/// <summary>Draws one element, or the whole page when <paramref name="element"/> is null, fitted to a square at the canvas origin.</summary>
		private static void RenderElement(SKCanvas canvas, SvgDocument svg, string? element, RectangleF? crop, int size, string source) {
			var region = PageRegion(svg);
			SvgVisualElement? found = null;
			if (element is not null) {
				found = FindElement(svg, element)
					?? throw new KeyNotFoundException($"Element '{element}' not found in {source}");
				Isolate(found);
			}
			if (crop is RectangleF mm) {
				region = MillimetresToUserUnits(svg, mm);
			}
			else if (found is not null) {
				region = DocumentBounds(svg, found, region);
			}
			if (region.Width <= 0 || region.Height <= 0) {
				throw new InvalidOperationException($"Nothing to draw for '{element}' in {source}");
			}

			// Re-frame the document: the region becomes the viewBox and the viewport becomes the icon square,
			// so the region is scaled uniformly to fit and centred. Drawing the page straight into a square
			// would stretch it, because pages are rarely square.
			Reframe(svg, region, size, size, SvgPreserveAspectRatio.xMidYMid);
			using var drawing = SKSvg.CreateFromSvgDocument(svg);
			canvas.Save();
			canvas.ClipRect(SKRect.Create(size, size));
			canvas.DrawPicture(drawing.Picture ?? throw new InvalidOperationException($"Nothing to draw for '{element}' in {source}"));
			canvas.Restore();
		}

		private static void Reframe(SvgDocument svg, RectangleF region, float width, float height, SvgPreserveAspectRatio align) {
			svg.ViewBox = new SvgViewBox(region.X, region.Y, region.Width, region.Height);
			svg.AspectRatio = new SvgAspectRatio(align);
			svg.Width = new SvgUnit(SvgUnitType.Pixel, width);
			svg.Height = new SvgUnit(SvgUnitType.Pixel, height);
		}

		/// <summary>The top-left pixel of a <paramref name="box"/>-square overlay within a <paramref name="size"/>-square
		/// frame, placed at a numpad position: 7, 8, 9 across the top down to 1, 2, 3 along the bottom, 5 centred.
		/// Inset from the edge comes from the overlay's own margins, not from here.</summary>
		private static (int X, int Y) Anchor(int position, int size, int box) {
			int far = size - box, mid = far / 2;
			return position switch {
				7 => (0, 0), 8 => (mid, 0), 9 => (far, 0),
				4 => (0, mid), 5 => (mid, mid), 6 => (far, mid),
				1 => (0, far), 2 => (mid, far), 3 => (far, far),
				_ => (mid, mid), // unreachable: the parser allows only 1-9
			};
		}

		/// <summary>The page in user units: its viewBox, or its width and height when it has none.</summary>
		private static RectangleF PageRegion(SvgDocument svg) {
			var box = svg.ViewBox;
			if (box.Width > 0 && box.Height > 0) {
				return new(box.MinX, box.MinY, box.Width, box.Height);
			}
			return new(0, 0, ToPixels(svg.Width, 0), ToPixels(svg.Height, 0));
		}

		/// <summary>Finds a drawable element by id, or failing that by its Inkscape label (the name shown in
		/// Inkscape's Layers and Objects panel).</summary>
		private static SvgVisualElement? FindElement(SvgDocument svg, string name) {
			if (svg.GetElementById(name) is SvgVisualElement byId) return byId;
			return Descendants(svg).OfType<SvgVisualElement>().FirstOrDefault(e => e.CustomAttributes
				.Any(a => a.Key.EndsWith(":label", StringComparison.Ordinal) && a.Value == name));
		}

		private static IEnumerable<SvgElement> Descendants(SvgElement element) {
			foreach (var child in element.Children) {
				yield return child;
				foreach (var grandchild in Descendants(child)) yield return grandchild;
			}
		}

		/// <summary>
		/// Hides everything that is not the element, one of its descendants or one of its ancestors, so that
		/// overlapping artwork elsewhere on the page does not bleed into the icon. Ancestors are shown so that
		/// an element on a hidden layer still renders. Inherited styles and gradients are left intact.
		/// </summary>
		private static void Isolate(SvgVisualElement element) {
			for (SvgElement current = element; current.Parent is SvgElement parent; current = parent) {
				current.Display = "inline";
				foreach (var sibling in parent.Children.OfType<SvgVisualElement>()) {
					if (sibling != current) sibling.Display = "none";
				}
			}
		}

		/// <summary>
		/// The element's bounds in the document's user space: every shape's geometry, widened by half its stroke,
		/// through its own transform and its ancestors'. Shapes that draw nothing still count, so a transparent spacer
		/// sets a margin. Svg.Skia measures in viewport pixels, so the page is given a viewport that maps one to one.
		/// </summary>
		private static RectangleF DocumentBounds(SvgDocument svg, SvgVisualElement element, RectangleF page) {
			Reframe(svg, page, page.Width, page.Height, SvgPreserveAspectRatio.none);
			using var measure = SKSvg.CreateFromSvgDocument(svg);
			if (!measure.TryGetRetainedSceneNode(element, out var node) || node is null) return RectangleF.Empty;
			SKRect? bounds = null;
			void Measure(SvgSceneNode shape) {
				if (shape.IsDisplayNone) return;
				if (shape.Children.Count == 0) {
					// The scene graph speaks Svg.Model's stand-ins for Skia's rectangle and matrix; carry them across.
					var g = shape.GeometryBounds;
					var local = new SKRect(g.Left, g.Top, g.Right, g.Bottom);
					if (shape.Stroke is not null && shape.StrokeWidth > 0) local.Inflate(shape.StrokeWidth / 2, shape.StrokeWidth / 2);
					var t = shape.TotalTransform;
					var placed = new SKMatrix(t.ScaleX, t.SkewX, t.TransX, t.SkewY, t.ScaleY, t.TransY, t.Persp0, t.Persp1, t.Persp2).MapRect(local);
					bounds = bounds is SKRect sofar ? SKRect.Union(sofar, placed) : placed;
				}
				foreach (var child in shape.Children) Measure(child);
			}
			Measure(node);
			var b = bounds ?? SKRect.Empty;
			return new(b.Left + page.X, b.Top + page.Y, b.Width, b.Height);
		}

		/// <summary>
		/// Maps a region given in millimetres of the physical page onto the page's user units. A page without a
		/// physical size (percentage or unitless dimensions) is taken to be 96 dpi pixels, as browsers do.
		/// </summary>
		private static RectangleF MillimetresToUserUnits(SvgDocument svg, RectangleF mm) {
			var page = PageRegion(svg);
			float unitsPerMmX = page.Width / ToMillimetres(svg.Width, page.Width);
			float unitsPerMmY = page.Height / ToMillimetres(svg.Height, page.Height);
			return new(
				page.X + mm.X * unitsPerMmX, page.Y + mm.Y * unitsPerMmY,
				mm.Width * unitsPerMmX, mm.Height * unitsPerMmY);
		}

		private static float ToMillimetres(SvgUnit length, float fallbackPx) => ToPixels(length, fallbackPx) * 25.4f / 96;

		/// <summary>A length in 96 dpi pixels; a relative one (percentage, em, ex) is <paramref name="fallbackPx"/>.</summary>
		private static float ToPixels(SvgUnit length, float fallbackPx) => length.Type switch {
			SvgUnitType.Millimeter => length.Value * 96 / 25.4f,
			SvgUnitType.Centimeter => length.Value * 96 / 2.54f,
			SvgUnitType.Inch => length.Value * 96,
			SvgUnitType.Point => length.Value * 96 / 72,
			SvgUnitType.Pica => length.Value * 16,
			SvgUnitType.Percentage or SvgUnitType.Em or SvgUnitType.Ex => fallbackPx,
			_ => length.Value,
		};
	}
}
