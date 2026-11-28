using System.Collections.Generic;
using System.Drawing;

namespace PatTech.IconPackager {
	/// <summary>One frame of an output: the source file and the options written after it.</summary>
	class IconFrame(string source) {
		public string File { get; set; } = source;
		/// <summary>The project file line the frame is defined on.</summary>
		public int Line { get; set; }
		/// <summary>The SVG element to draw on its own, by id or Inkscape label. Null draws the page.</summary>
		public string? SvgElement { get; set; }
		/// <summary>The region of the source to draw, in millimetres. Null draws it all.</summary>
		public RectangleF? Crop { get; set; }
		/// <summary>The colour drawn as transparent: null when not written, <see cref="Color.Empty"/> for <c>none</c>.</summary>
		public Color? Mask { get; set; }
		/// <summary>The colour drawn as screen-inverting pixels: null when not written, <see cref="Color.Empty"/> for <c>none</c>.</summary>
		public Color? Invert { get; set; }
		/// <summary>SVG elements laid over the base art, in the order written. Empty when none.</summary>
		public List<IconOverlay> Overlays { get; } = [];
		/// <summary>This frame's cursor hotspot in its own pixels, for art that differs by size. Null scales the section's <c>hot=</c>.</summary>
		public Point? Hotspot { get; set; }
	}

	/// <summary>An SVG element drawn over the base art, scaled into a box and anchored to the frame.</summary>
	class IconOverlay(string element, int position, float size) {
		/// <summary>The SVG element to draw, by id or Inkscape label.</summary>
		public string Element { get; } = element;
		/// <summary>Where to anchor it on the numpad grid: 7 top-left to 3 bottom-right, 5 centre.</summary>
		public int Position { get; } = position;
		/// <summary>The box it is scaled into, as a fraction of the icon from 0 to 1. A centred overlay at 1 fills the frame.</summary>
		public float Size { get; } = size;
	}

	/// <summary>Frame sizes a project file may ask for, in pixels. Over 256 is for <c>.png</c> outputs only; an icon frame caps at 256.</summary>
	enum IconSize {
		S16 = 16,
		S20 = 20,
		S24 = 24,
		S32 = 32,
		S40 = 40,
		S48 = 48,
		S64 = 64,
		S128 = 128,
		S256 = 256,
		S512 = 512,
	}

	/// <summary>Frame depths a project file may ask for, in bits per pixel.</summary>
	enum IconDepth {
		BlackWhite = 1,
		Palette = 8,
		RGB = 24,
		True = 32,
	}
}
