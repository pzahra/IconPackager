using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Svg;

namespace PatTech.IconPackager {
	/// <summary>Rasterises SVG artwork for a frame: the whole page, one named element, or a region of the page.</summary>
	static class SvgRenderer {
		/// <summary>
		/// Opens the file and rasterises it into a <paramref name="size"/> square. A <c>use</c> element is
		/// drawn on its own and fitted to the square; a <c>snip</c> region selects that part of the page instead;
		/// each <c>overlay</c> is drawn on top, scaled into a box and anchored to the frame.
		/// </summary>
		public static Bitmap Render(string file, IconFrame frame, int size) {
			var result = RenderElement(SvgDocument.Open(file), frame.SvgElement, frame.Crop, size, frame.File);
			if (frame.Overlays.Count == 0) return result;
			try {
				using var canvas = Graphics.FromImage(result);
				foreach (var overlay in frame.Overlays) {
					// Scale the overlay into a box that fraction of the frame; a centred overlay at 100% fills it.
					int box = Math.Max(1, (int)Math.Round(size * overlay.Size));
					// A fresh document, because Isolate hides elements and the base render has already hidden this one.
					using var mark = RenderElement(SvgDocument.Open(file), overlay.Element, null, box, frame.File);
					var (x, y) = Anchor(overlay.Position, size, box);
					canvas.DrawImageUnscaled(mark, x, y);
				}
				return result;
			}
			catch {
				result.Dispose();
				throw;
			}
		}

		/// <summary>Rasterises one element, or the whole page when <paramref name="element"/> is null, fitted to a square.</summary>
		private static Bitmap RenderElement(SvgDocument svg, string? element, RectangleF? crop, int size, string source) {
			var region = PageRegion(svg);
			if (element is not null) {
				var found = FindElement(svg, element)
					?? throw new KeyNotFoundException($"Element '{element}' not found in {source}");
				Isolate(found);
				region = DocumentBounds(found);
			}
			if (crop is RectangleF mm) {
				region = MillimetresToUserUnits(svg, mm);
			}
			if (region.Width <= 0 || region.Height <= 0) {
				throw new InvalidOperationException($"Nothing to draw for '{element}' in {source}");
			}

			// Re-frame the document: the region becomes the viewBox and the viewport becomes the icon square,
			// so the region is scaled uniformly to fit and centred. Drawing the page straight into a square
			// would stretch it, because pages are rarely square.
			svg.ViewBox = new SvgViewBox(region.X, region.Y, region.Width, region.Height);
			svg.AspectRatio = new SvgAspectRatio(SvgPreserveAspectRatio.xMidYMid);
			svg.Width = new SvgUnit(SvgUnitType.Pixel, size);
			svg.Height = new SvgUnit(SvgUnitType.Pixel, size);
			return svg.Draw(size, size);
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
			var dim = svg.GetDimensions();
			return new(0, 0, dim.Width, dim.Height);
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
		/// The element's bounds in the document's user space. The library's Bounds include the element's own
		/// transform but not its ancestors', so those are replayed on the way up to the root.
		/// </summary>
		private static RectangleF DocumentBounds(SvgVisualElement element) {
			var bounds = element.Bounds;
			for (var ancestor = element.Parent; ancestor is not null and not SvgDocument; ancestor = ancestor.Parent) {
				if (ancestor.Transforms is not { Count: > 0 }) continue;
				using var matrix = ancestor.Transforms.GetMatrix();
				var corners = new[] {
					new PointF(bounds.Left, bounds.Top), new PointF(bounds.Right, bounds.Top),
					new PointF(bounds.Right, bounds.Bottom), new PointF(bounds.Left, bounds.Bottom),
				};
				matrix.TransformPoints(corners);
				bounds = RectangleF.FromLTRB(
					corners.Min(c => c.X), corners.Min(c => c.Y),
					corners.Max(c => c.X), corners.Max(c => c.Y));
			}
			return bounds;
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

		private static float ToMillimetres(SvgUnit length, float fallbackPx) {
			const float mmPerPx = 25.4f / 96;
			return length.Type switch {
				SvgUnitType.Percentage or SvgUnitType.Em or SvgUnitType.Ex => fallbackPx * mmPerPx,
				_ => length.ToDeviceValue(null, UnitRenderingType.Horizontal, null) * mmPerPx,
			};
		}
	}
}
