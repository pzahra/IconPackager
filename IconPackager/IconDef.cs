using System.Collections.Generic;
using System.Drawing;

namespace PatTech.IconPackager {
	/// <summary>One output file of a project: an icon or cursor holding several frames, or a single PNG image.</summary>
	class IconDef {
		/// <summary>The section name as written in the project file, used in messages.</summary>
		public string Name = "";
		public string DestFile = "";
		public OutputKind Kind = OutputKind.Ico;
		public OutputMode Output = OutputMode.Newest;
		public string LookupFolder = "";
		public Dictionary<(IconSize, IconDepth), IconFrame> Frames = [];
		/// <summary>The cursor hotspot in pixels of the largest frame; set only for a <see cref="OutputKind.Cursor"/>.</summary>
		public Point? Hotspot;
		/// <summary>The default time each step shows, in jiffies of 1/60 s, for an <see cref="OutputKind.Animation"/>; null for the builder's default.</summary>
		public int? Rate;
		/// <summary>The steps of an <see cref="OutputKind.Animation"/>, in the order they play.</summary>
		public List<AnimationStep> Steps = [];
		/// <summary>For an <see cref="OutputKind.Animation"/>: the folder, under the output folder, its cursors are written into. Null leaves them unwritten.</summary>
		public string? Ingredients;
		/// <summary>The animation this cursor is a frame of, or null for a standalone output.</summary>
		public IconDef? PartOf;
		/// <summary>Whether the output is written as a file: all are, except the cursors of an animation that names no ingredients folder.</summary>
		public bool Writes => PartOf is null || PartOf.Ingredients is not null;
		/// <summary>The project file line the section starts on.</summary>
		public int Line;
	}

	/// <summary>One step of an animated cursor: a <c>.cur</c> output of the same project, shown for a time.</summary>
	class AnimationStep(string cursor, int? rate, int line) {
		/// <summary>The cursor section's name as written on the <c>frame=</c> line.</summary>
		public string Cursor { get; } = cursor;
		/// <summary>This step's own rate in jiffies, or null for the section's.</summary>
		public int? Rate { get; } = rate;
		/// <summary>The project file line the step is written on.</summary>
		public int Line { get; } = line;
		/// <summary>The cursor output the step shows, resolved once the whole project file has been read.</summary>
		public IconDef? Target { get; set; }
	}

	/// <summary>What a section writes, decided by the extension of its name.</summary>
	enum OutputKind {
		/// <summary>A Windows icon holding every frame of the section.</summary>
		Ico,
		/// <summary>A Windows cursor holding every frame of the section, with a hotspot.</summary>
		Cursor,
		/// <summary>A Windows animated cursor whose steps show the project's cursor outputs in turn.</summary>
		Animation,
		/// <summary>A single PNG image from the section's one frame.</summary>
		Png,
	}

	/// <summary>When an output is rendered and written. Set per section with <c>output=</c>.</summary>
	enum OutputMode {
		/// <summary>When it is missing, or older than the project file or any frame source. The default.</summary>
		Newest,
		/// <summary>On every run.</summary>
		Overwrite,
		/// <summary>Never: the section is skipped entirely.</summary>
		None,
	}
}
