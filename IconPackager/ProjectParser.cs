using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using PatTech.IcoNet;

namespace PatTech.IconPackager {
	/// <summary>
	/// Reads an icon project file into an <see cref="IconProject"/>. The format is described in
	/// docs/project-format.md. Anything that cannot be understood is an <see cref="IconProjectParseError"/>
	/// carrying the line it was found on.
	/// </summary>
	static class ProjectParser {
		// Anchored, so that trailing text or an unknown property is reported rather than passed over, and
		// case-insensitive on the names; values keep their case, since an element name is one.
		static readonly Regex rxIcoName = new(@"^\[(.+\.(ico|cur|ani|png))\]$", RegexOptions.IgnoreCase);
		static readonly Regex rxIcoProp = new(@"^(source|output|hot|rate|frame|ingredients|pack|(16|20|24|32|40|48|64|128|256|512)-(bw|pal|rgb|true))\s*=\s*(.*)$", RegexOptions.IgnoreCase);
		// A hotspot lies inside a frame of at most 256 px, so three digits are plenty, and a longer number cannot overflow.
		static readonly Regex rxHot = new(@"^(\d{1,3})\s*,\s*(\d{1,3})$");
		// An animation step: a .cur output of the same project, optionally followed by |rate N.
		static readonly Regex rxStep = new(@"^(.+?\.cur)\s*(?:\|\s*rate\s+(\d+)\s*)?$", RegexOptions.IgnoreCase);
		static readonly Regex rxRate = new(@"^\d{1,5}$");
		// file|param value|param value...  Values run to the next '|' so element names may contain spaces.
		static readonly Regex rxIcoParam = new(@"^([^|]+?)\s*(?:\|\s*(use|snip|mask|invert|overlay|hot)\s+([^|]+?)\s*)*$", RegexOptions.IgnoreCase);
		static readonly Regex rxCrop = new(@"^(?:(\d+(?:\.\d+)?)(|mm|in|px)(?:[, ]+|$)){4}$");
		// An overlay value: an element name, then a numpad position 1-9, then an optional size percent. The
		// element match is greedy so a name that ends in a number keeps it, and the position is the last digit.
		static readonly Regex rxOverlay = new(@"^(.+)\s+([1-9])(?:\s+(\d{1,3})%?)?$");
		/// <summary>The box an overlay fills when no size is written, as a fraction of the icon.</summary>
		const float DefaultOverlaySize = 0.42f;

		/// <param name="file">The project file.</param>
		/// <param name="outputFolder">Where the outputs are written, or null for the project file's folder.</param>
		public static IconProject Parse(string file, string? outputFolder = null) {
			if (!File.Exists(file)) throw new FileNotFoundException("Project file not found", file);
			var outputs = new List<IconDef>();
			var destinations = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			IconDef? ico = null;
			string folder = Path.GetDirectoryName(Path.GetFullPath(file))!;
			// Line numbers are kept so that errors can point at the line they concern.
			foreach (var (line, lineNo) in File.ReadAllLines(file)
				.Select((l, i) => (Text: l.Split(';')[0].Trim(), No: i + 1))
				.Where(l => !string.IsNullOrEmpty(l.Text))
			) {
				var section = rxIcoName.Match(line);
				if (section.Success) {
					string name = section.Groups[1].Value;
					ico = new() {
						Name = name,
						DestFile = Path.Combine(outputFolder ?? folder, name),
						Kind = section.Groups[2].Value.ToLowerInvariant() switch {
							"png" => OutputKind.Png,
							"cur" => OutputKind.Cursor,
							"ani" => OutputKind.Animation,
							_ => OutputKind.Ico,
						},
						LookupFolder = folder,
						Line = lineNo,
					};
					// Two sections for one file would overwrite or skip each other, however the name is spelt.
					if (!destinations.Add(FullPath(ico.DestFile, name, lineNo))) {
						throw new IconProjectParseError("Parse Error: output already defined: " + name, lineNo);
					}
					outputs.Add(ico);
					continue;
				}
				// Only a section can open the file, so anything else here is a heading that did not parse.
				if (ico is null) throw new IconProjectParseError("Parse Error: expected a [name.ico], [name.cur], [name.ani] or [name.png] section: " + line, lineNo);

				var prop = rxIcoProp.Match(line);
				if (!prop.Success) {
					throw new IconProjectParseError(DescribeBadProperty(line), lineNo);
				}
				string p = prop.Groups[1].Value.ToLowerInvariant();
				string v = prop.Groups[4].Value;
				switch (p) {
					case "source":
						ico.LookupFolder = Path.Combine(ico.LookupFolder, v);
						continue;
					case "output":
						ico.Output = v.ToLowerInvariant() switch {
							"newest" => OutputMode.Newest,
							"overwrite" => OutputMode.Overwrite,
							"none" => OutputMode.None,
							_ => throw new IconProjectParseError("Parse Error: output must be newest, overwrite or none: " + v, lineNo),
						};
						// An animation's cursor is written at its own name only when its section says so.
						ico.OutputSet = true;
						continue;
					case "hot":
						if (ico.Kind != OutputKind.Cursor) {
							throw new IconProjectParseError("Parse Error: hot is only for a .cur output: " + line, lineNo);
						}
						ico.Hotspot = ParseHot(v, lineNo);
						ico.HotLine = lineNo;
						continue;
					case "rate":
						if (ico.Kind != OutputKind.Animation) {
							throw new IconProjectParseError("Parse Error: rate is only for a .ani output: " + line, lineNo);
						}
						ico.Rate = ParseRate(v, line, lineNo);
						continue;
					case "frame":
						if (ico.Kind != OutputKind.Animation) {
							throw new IconProjectParseError("Parse Error: frame is only for a .ani output: " + line, lineNo);
						}
						var step = rxStep.Match(v);
						if (!step.Success) {
							throw new IconProjectParseError("Parse Error: frame names a .cur output of this project, optionally followed by |rate N: " + line, lineNo);
						}
						ico.Steps.Add(new AnimationStep(step.Groups[1].Value, step.Groups[2].Success ? ParseRate(step.Groups[2].Value, line, lineNo) : null, lineNo));
						continue;
					case "ingredients":
						if (ico.Kind != OutputKind.Animation) {
							throw new IconProjectParseError("Parse Error: ingredients is only for a .ani output: " + line, lineNo);
						}
						if (v.Length == 0) {
							throw new IconProjectParseError("Parse Error: ingredients names a folder for the animation's cursors: " + line, lineNo);
						}
						ico.Ingredients = v;
						ico.IngredientsLine = lineNo;
						continue;
				}
				// An animation is built from the project's cursors, so it holds no image frames of its own.
				if (ico.Kind == OutputKind.Animation) {
					throw new IconProjectParseError("Parse Error: a .ani output lists frame= steps that name .cur outputs, not image frames: " + line, lineNo);
				}

				var (size, depth) = p == "pack"
					? (IconSize.S256, IconDepth.True)
					: ((IconSize)int.Parse(prop.Groups[2].Value, CultureInfo.InvariantCulture), ParseDepth(prop.Groups[3].Value.ToLowerInvariant()));
				// Icon frames store width in one byte (0 means 256), so an icon caps at 256; a larger size is for .png only.
				if (ico.Kind != OutputKind.Png && (int)size > 256) {
					throw new IconProjectParseError("Parse Error: an icon or cursor frame cannot exceed 256 px: " + line, lineNo);
				}
				var frame = ParseFrame(v, lineNo);
				// A frame's own hotspot is in that frame's pixels, for art that differs by size.
				if (frame.Hotspot is Point own) {
					if (ico.Kind != OutputKind.Cursor) {
						throw new IconProjectParseError("Parse Error: hot is only for a .cur output: " + line, lineNo);
					}
					if (own.X >= (int)size || own.Y >= (int)size) {
						throw new IconProjectParseError($"Parse Error: hotspot {own.X},{own.Y} lies outside the {(int)size}px frame: {line}", lineNo);
					}
				}
				if (ico.Kind == OutputKind.Png && ico.Frames.Count > 0) {
					// A PNG holds one image, so a second size has nowhere to go; a later line at the same size,
					// whatever its depth, replaces the earlier one, since the depth does not reach the file.
					if (ico.Frames.Keys.First().Item1 != size) {
						throw new IconProjectParseError("Parse Error: a .png output takes a single frame: " + line, lineNo);
					}
					ico.Frames.Clear();
				}
				ico.Frames[(size, depth)] = frame;
			}
			foreach (var output in outputs) {
				// Nine sizes at four depths would make 36 frames, more than an icon or cursor can hold.
				if ((output.Kind is OutputKind.Ico or OutputKind.Cursor) && output.Frames.Count > IconBuilder.MaxFrames) {
					throw new IconProjectParseError(
						$"Parse Error: an icon or cursor holds at most {IconBuilder.MaxFrames} frames, and {output.Name} defines {output.Frames.Count}", output.Line);
				}
				if (output.Kind != OutputKind.Cursor) continue;
				// The section's hot= is the default for frames without their own, so it is needed unless every frame has one.
				if (output.Hotspot is null) {
					if (output.Frames.Count == 0 || output.Frames.Values.Any(f => f.Hotspot is null)) {
						throw new IconProjectParseError("Parse Error: a .cur output needs a hot=x,y hotspot, or a hot on every frame: " + output.Name, output.Line);
					}
				}
				else if (output.Frames.Count > 0) {
					// Checked once every frame is known, since hot= may come first, but reported on the hot= line.
					int largest = output.Frames.Keys.Max(k => (int)k.Item1);
					var hot = output.Hotspot.Value;
					if (hot.X >= largest || hot.Y >= largest) {
						throw new IconProjectParseError($"Parse Error: hotspot {hot.X},{hot.Y} lies outside the {largest}px cursor: {output.Name}", output.HotLine);
					}
				}
			}
			ResolveAnimations(outputs, outputFolder ?? folder);
			return new IconProject(file, outputs);
		}

		/// <summary>
		/// Points each animation step at the cursor section it names, matched by full path so any spelling of the
		/// name works, and checks that an animation's cursors all hold the same sizes and depths: Windows plays one
		/// size through every step, and a step without it would show another size's art scaled. Then works out
		/// every file the project writes: each output at its own name where it writes one, and each cursor's copy
		/// in its animation's ingredients folder, which must lie inside the output folder.
		/// </summary>
		private static void ResolveAnimations(List<IconDef> outputs, string outputFolder) {
			var byPath = outputs.ToDictionary(o => Path.GetFullPath(o.DestFile), StringComparer.OrdinalIgnoreCase);
			var animations = outputs.Where(o => o.Kind == OutputKind.Animation).ToList();

			// The ingredients folder stays inside the output folder, where Clean and the docs say it is.
			string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(outputFolder));
			var folders = new Dictionary<IconDef, string>();
			foreach (var animation in animations.Where(a => a.Ingredients is not null)) {
				string folder = Path.IsPathRooted(animation.Ingredients!)
					? ""
					: FullPath(Path.Combine(root, animation.Ingredients!), animation.Ingredients!, animation.IngredientsLine);
				if (folder.Length == 0 || !IsUnder(folder, root)) {
					throw new IconProjectParseError("Parse Error: ingredients must name a folder inside the output folder: " + animation.Ingredients, animation.IngredientsLine);
				}
				folders[animation] = folder;
			}
			string Placement(IconDef animation) => folders.TryGetValue(animation, out var folder) ? folder : "";

			foreach (var animation in animations) {
				if (animation.Steps.Count == 0) {
					throw new IconProjectParseError("Parse Error: a .ani output needs at least one frame= step: " + animation.Name, animation.Line);
				}
				IconDef? first = null;
				foreach (var step in animation.Steps) {
					string path = FullPath(Path.Combine(outputFolder, step.Cursor), step.Cursor, step.Line);
					if (!byPath.TryGetValue(path, out var target)) {
						throw new IconProjectParseError($"Parse Error: no [{step.Cursor}] section in this project: {animation.Name}", step.Line);
					}
					if (target.Kind != OutputKind.Cursor) {
						throw new IconProjectParseError($"Parse Error: {step.Cursor} is not a .cur output: {animation.Name}", step.Line);
					}
					step.Target = target;
					if (first is null) {
						first = target;
					}
					else if (!target.Frames.Keys.ToHashSet().SetEquals(first.Frames.Keys)) {
						throw new IconProjectParseError(
							$"Parse Error: every frame of an animation needs the same sizes and depths; {target.Name} has {Describe(target)} but {first.Name} has {Describe(first)}",
							step.Line);
					}
					// A cursor file has one place, so animations that share a cursor must agree where it goes.
					if (target.PartOf is null) {
						target.PartOf = animation;
					}
					else if (target.PartOf != animation && !string.Equals(Placement(target.PartOf), Placement(animation), StringComparison.OrdinalIgnoreCase)) {
						throw new IconProjectParseError(
							$"Parse Error: {target.Name} is a frame of {target.PartOf.Name} and {animation.Name}, which put their ingredients in different places",
							step.Line);
					}
				}
			}

			// Every file the project may write, so that no two outputs claim the same one. Each section's own name is
			// claimed even when it is written only on request, since asking for it by name writes it there. A cursor may
			// claim one file twice, at its own name and as its copy in an ingredients folder that is the output folder itself.
			var files = new Dictionary<string, IconDef>(StringComparer.OrdinalIgnoreCase);
			void Claim(string path, IconDef owner) {
				if (files.TryGetValue(path, out var other) && other != owner) {
					throw new IconProjectParseError($"Parse Error: {owner.Name} and {other.Name} would both be written to {path}", owner.Line);
				}
				files[path] = owner;
			}
			foreach (var output in outputs) Claim(Path.GetFullPath(output.DestFile), output);
			foreach (var output in outputs) {
				if (output.PartOf is IconDef animation && folders.TryGetValue(animation, out var folder)) {
					string copy = FullPath(Path.Combine(folder, output.Name), output.Name, output.Line);
					if (!IsUnder(copy, folder)) {
						throw new IconProjectParseError(
							$"Parse Error: {output.Name} cannot go in the ingredients folder of {animation.Name}; give it a name without a drive or ..", output.Line);
					}
					output.IngredientFile = copy;
					Claim(copy, output);
				}
			}
		}

		/// <summary>Whether <paramref name="path"/> is <paramref name="folder"/> or lies inside it. Both are full paths.</summary>
		private static bool IsUnder(string path, string folder) {
			folder = Path.TrimEndingDirectorySeparator(folder);
			return path.Equals(folder, StringComparison.OrdinalIgnoreCase)
				|| path.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
		}

		/// <summary>A cursor's frames as a project file would write them, largest first: <c>32-true, 16-true</c>.</summary>
		private static string Describe(IconDef cursor) =>
			cursor.Frames.Count == 0 ? "no frames" : string.Join(", ", cursor.Frames.Keys
				.OrderByDescending(k => (int)k.Item1).ThenByDescending(k => (int)k.Item2)
				.Select(k => $"{(int)k.Item1}-{k.Item2 switch { IconDepth.BlackWhite => "bw", IconDepth.Palette => "pal", IconDepth.RGB => "rgb", _ => "true" }}"));

		/// <summary>A rate in jiffies of 1/60 s: a whole number from 1 to 99999, about 27 minutes.</summary>
		private static int ParseRate(string value, string line, int lineNo) {
			if (!rxRate.IsMatch(value) || int.Parse(value, CultureInfo.InvariantCulture) < 1) {
				throw new IconProjectParseError("Parse Error: rate is a whole number of jiffies (1/60 s) from 1 to 99999: " + line, lineNo);
			}
			return int.Parse(value, CultureInfo.InvariantCulture);
		}

		/// <summary>The full path of an output, so that two spellings of one file can be told apart.</summary>
		private static string FullPath(string path, string name, int lineNo) {
			try {
				return Path.GetFullPath(path);
			}
			catch (Exception ex) when (ex is ArgumentException or NotSupportedException) {
				throw new IconProjectParseError("Parse Error: not a file name: " + name, lineNo);
			}
		}

		static readonly Regex rxFrameShape = new(@"^(\d{1,4})-([A-Za-z0-9]+)\s*=", RegexOptions.IgnoreCase);
		static readonly string[] allowedSizes = { "16", "20", "24", "32", "40", "48", "64", "128", "256", "512" };
		static readonly string[] allowedDepths = { "bw", "pal", "rgb", "true" };

		/// <summary>A message for a line that is not a property: names the allowed sizes or depths when it looks like a frame.</summary>
		private static string DescribeBadProperty(string line) {
			var shape = rxFrameShape.Match(line);
			if (shape.Success) {
				if (System.Array.IndexOf(allowedSizes, shape.Groups[1].Value) < 0) {
					return $"Parse Error: frame size {shape.Groups[1].Value} is not one of 16, 20, 24, 32, 40, 48, 64, 128, 256 (512 for a .png output): {line}";
				}
				if (System.Array.IndexOf(allowedDepths, shape.Groups[2].Value.ToLowerInvariant()) < 0) {
					return $"Parse Error: frame depth '{shape.Groups[2].Value}' is not one of bw, pal, rgb, true: {line}";
				}
			}
			return "Parse Error: " + line;
		}

		private static IconDepth ParseDepth(string token) => token switch {
			"bw" => IconDepth.BlackWhite,
			"pal" => IconDepth.Palette,
			"rgb" => IconDepth.RGB,
			"true" => IconDepth.True,
			_ => throw new UnreachableException(),
		};

		/// <summary>The value of a frame line: a source file followed by <c>|option value</c> pairs.</summary>
		private static IconFrame ParseFrame(string value, int lineNo) {
			var param = rxIcoParam.Match(value);
			if (!param.Success) {
				throw new IconProjectParseError("Parse Error: " + value, lineNo);
			}
			var frame = new IconFrame(param.Groups[1].Value) { Line = lineNo };
			foreach (var (par, val) in param.Groups[2].Captures
				.Select((c, i) => (c.Value, param.Groups[3].Captures[i].Value))) {
				switch (par.ToLowerInvariant()) {
					case "use":
						frame.SvgElement = val;
						break;
					case "snip":
						frame.Crop = ParseCrop(val, lineNo);
						break;
					case "mask":
						frame.Mask = ParseKey(val, lineNo);
						break;
					case "invert":
						frame.Invert = ParseKey(val, lineNo);
						break;
					case "overlay":
						frame.Overlays.Add(ParseOverlay(val, lineNo));
						break;
					case "hot":
						frame.Hotspot = ParseHot(val, lineNo);
						break;
				}
			}
			return frame;
		}

		/// <summary>
		/// A <c>snip</c> value: x, y, width and height, returned in millimetres. Each number may carry a unit,
		/// <c>mm</c> (the default), <c>in</c>, or <c>px</c> at 96 to the inch.
		/// </summary>
		private static RectangleF ParseCrop(string value, int lineNo) {
			var crop = rxCrop.Match(value);
			if (!crop.Success) {
				throw new IconProjectParseError("Parse Error: " + value, lineNo);
			}
			var mm = new float[4];
			for (int i = 0; i < mm.Length; ++i) {
				mm[i] = float.Parse(crop.Groups[1].Captures[i].Value, CultureInfo.InvariantCulture);
				switch (crop.Groups[2].Captures[i].Value) {
					case "in": mm[i] *= 25.4f; break;
					case "px": mm[i] *= 25.4f / 96; break;
				}
			}
			return new(mm[0], mm[1], mm[2], mm[3]);
		}

		/// <summary>A colour key value: <c>none</c> gives <see cref="Color.Empty"/>, anything else must be an HTML colour.</summary>
		private static Color ParseKey(string value, int lineNo) {
			if (value.Equals("none", StringComparison.OrdinalIgnoreCase)) return Color.Empty;
			try {
				var colour = ColorTranslator.FromHtml(value);
				if (!colour.IsEmpty) return colour;
			}
			catch (Exception) {
				// FromHtml throws for unknown names and bad hex; the parse error below says which value.
			}
			throw new IconProjectParseError("Parse Error: not a colour: " + value, lineNo);
		}

		/// <summary>An <c>overlay</c> value: an element name, a numpad position 0-9, and an optional size percent.</summary>
		private static IconOverlay ParseOverlay(string value, int lineNo) {
			var overlay = rxOverlay.Match(value);
			if (!overlay.Success) {
				throw new IconProjectParseError("Parse Error: overlay needs an element and a position 1-9: " + value, lineNo);
			}
			int position = int.Parse(overlay.Groups[2].Value, CultureInfo.InvariantCulture);
			float size = DefaultOverlaySize;
			if (overlay.Groups[3].Success) {
				int percent = int.Parse(overlay.Groups[3].Value, CultureInfo.InvariantCulture);
				if (percent < 1 || percent > 100) {
					throw new IconProjectParseError("Parse Error: overlay size must be 1 to 100: " + value, lineNo);
				}
				size = percent / 100f;
			}
			return new IconOverlay(overlay.Groups[1].Value, position, size);
		}

		/// <summary>A <c>hot</c> value: the cursor hotspot as <c>x,y</c> in pixels of the largest frame.</summary>
		private static Point ParseHot(string value, int lineNo) {
			var hot = rxHot.Match(value);
			if (!hot.Success) {
				throw new IconProjectParseError("Parse Error: hot needs two numbers, x,y: " + value, lineNo);
			}
			return new Point(
				int.Parse(hot.Groups[1].Value, CultureInfo.InvariantCulture),
				int.Parse(hot.Groups[2].Value, CultureInfo.InvariantCulture));
		}
	}
}
