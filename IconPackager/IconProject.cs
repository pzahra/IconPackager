using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using PatTech.IcoNet;

namespace PatTech.IconPackager {
	/// <summary>The outputs a project file describes, and the means to render and write them.</summary>
	class IconProject {
		readonly string file;
		readonly List<IconDef> outputs;

		public IconProject(string file, List<IconDef> outputs) {
			this.file = file;
			this.outputs = outputs;
		}

		/// <summary>The outputs in the order the project file defines them.</summary>
		public IReadOnlyList<IconDef> Outputs => outputs;

		/// <summary>
		/// Reads a project file. See <see cref="ProjectParser"/> for what it may contain. Outputs are written
		/// to <paramref name="outputFolder"/>, or next to the project file when that is null.
		/// </summary>
		public static IconProject FromFile(string file, string? outputFolder = null) => ProjectParser.Parse(file, outputFolder);

		/// <summary>
		/// Renders every output that is due under its <c>output</c> policy and writes each one that has at
		/// least one frame, followed by the montage and exploded frames <paramref name="options"/> ask for.
		/// Problems are reported on standard error in MSBuild's format, one line each, and rendering carries
		/// on with the next frame or output.
		/// </summary>
		/// <returns>True when every frame of every output was rendered and written.</returns>
		public bool RenderAll(Options options) {
			// An animation is assembled from the project's cursors, so asking for one asks for its cursors too.
			var wanted = new HashSet<IconDef>(outputs.Where(o => options.Wants(o.Name)));
			foreach (var animation in wanted.Where(o => o.Kind == OutputKind.Animation).ToList()) {
				foreach (var step in animation.Steps) wanted.Add(step.Target!);
			}

			// Outputs with a file of their own first, then the animations. A section asked for by name is written at its
			// own name even when it is otherwise only a frame of an animation: it was asked for. Each output is rendered
			// at most once in the run, so a cursor used several times is rendered, and any failure reported, once.
			bool ok = true;
			var rendered = new Dictionary<IconDef, Encoded?>();
			bool OwnFile(IconDef o) => o.WritesOwnFile || options.Sections?.Contains(o.Name) == true;
			foreach (var output in outputs.Where(o => wanted.Contains(o) && o.Kind != OutputKind.Animation && OwnFile(o))) {
				ok &= RenderImages(output, options, rendered);
			}
			foreach (var output in outputs.Where(o => wanted.Contains(o) && o.Kind == OutputKind.Animation)) {
				ok &= RenderAnimation(output, rendered);
			}
			return ok;
		}

		/// <summary>An output's file contents, and whether every frame made it in.</summary>
		private readonly record struct Encoded(byte[] Bytes, bool Complete);

		/// <summary>An output's contents, rendered on first use in the run and remembered, failure included. Null when no frame rendered.</summary>
		private Encoded? Rendered(IconDef output, Dictionary<IconDef, Encoded?> rendered) {
			if (!rendered.TryGetValue(output, out var encoded)) {
				encoded = Encode(output);
				rendered[output] = encoded;
			}
			return encoded;
		}

		/// <summary>Renders an icon, cursor or PNG output when it is due and writes it at its own name.</summary>
		private bool RenderImages(IconDef output, Options options, Dictionary<IconDef, Encoded?> rendered) {
			if (output.Output == OutputMode.None) {
				Console.WriteLine($"{output.Name} skipped (output=none)");
				return true;
			}
			if (IsUpToDate(output)) {
				Console.WriteLine($"{output.Name} is up to date");
				// The pictures may still be missing, if they were asked for after the icon was built.
				return Picture(output, options);
			}
			if (Rendered(output, rendered) is not Encoded encoded) return false;

			bool ok = encoded.Complete;
			try {
				WriteFile(output.DestFile, encoded.Bytes);
				ok &= Picture(output, options);
				// An output missing a frame is still useful, but it must not pass as up to date next time,
				// or the failure would go unreported until a source changed. Dating it back guarantees a rerun.
				if (!encoded.Complete) File.SetLastWriteTimeUtc(output.DestFile, DateTime.UnixEpoch);
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
				Report.Error(file, output.Line, Report.Write, $"{output.Name}: {ex.Message}");
				ok = false;
			}
			return ok;
		}

		/// <summary>
		/// Renders every frame of an output and packs them into its file contents, reporting each frame that fails.
		/// Null, reported, when no frame rendered at all.
		/// </summary>
		private Encoded? Encode(IconDef output) {
			var frames = new List<(int Size, byte[] Data, Point? Hot)>();
			bool complete = true;
			foreach (var ((size, depth), frame) in output.Frames) {
				try {
					using var artwork = FrameLoader.Load(output.LookupFolder, frame, (int)size);
					bool asPng = output.Kind == OutputKind.Png || size is IconSize.S256;
					frames.Add(((int)size, asPng ? artwork.Image.GetPngData() : artwork.GetBmpData((int)depth), frame.Hotspot));
				}
				catch (Exception ex) {
					Report.Error(file, frame.Line, Report.Frame, $"{output.Name}: {(int)size}px frame from {frame.File}: {ex.Message}");
					complete = false;
				}
			}
			if (frames.Count == 0) {
				Report.Error(file, output.Line, Report.Empty, $"{output.Name}: no frames rendered, not written");
				return null;
			}
			return new Encoded(Pack(output, frames), complete);
		}

		/// <summary>
		/// Assembles an animated cursor from the cursors its steps name, each distinct cursor stored once, and writes
		/// each cursor's copy into the animation's ingredients folder when it has one. A cursor already rendered in
		/// the run is reused; any other is rendered here. The animation is rebuilt when the project file or any
		/// cursor's artwork is newer than it, when an ingredient copy is missing or stale, or under the usual policy.
		/// </summary>
		private bool RenderAnimation(IconDef output, Dictionary<IconDef, Encoded?> rendered) {
			if (output.Output == OutputMode.None) {
				Console.WriteLine($"{output.Name} skipped (output=none)");
				return true;
			}
			var cursors = output.Steps.Select(s => s.Target!).Distinct().ToList();
			if (IsAnimationUpToDate(output, cursors)) {
				Console.WriteLine($"{output.Name} is up to date");
				return true;
			}

			var builder = new AnimatedCursorBuilder();
			if (output.Rate is int rate) builder.DefaultRate = rate;
			var frameOf = new Dictionary<IconDef, int>();
			var contents = new Dictionary<IconDef, Encoded>();
			bool complete = true;
			foreach (var cursor in cursors) {
				// A cursor that failed outright has already been reported, so only the consequence is added here.
				if (Rendered(cursor, rendered) is not Encoded encoded) {
					int line = output.Steps.First(s => s.Target == cursor).Line;
					Report.Error(file, line, Report.Frame, $"{output.Name}: frame {cursor.Name} could not be built, so the animation was not written");
					return false;
				}
				contents[cursor] = encoded;
				complete &= encoded.Complete;
				frameOf[cursor] = builder.AddFrame(encoded.Bytes);
			}
			foreach (var step in output.Steps) {
				builder.AddStep(frameOf[step.Target!], step.Rate);
			}
			try {
				// The ingredient copies are written whenever the animation is, so the two always match.
				foreach (var cursor in cursors.Where(c => c.IngredientFile is not null)) {
					WriteFile(cursor.IngredientFile!, contents[cursor].Bytes);
					if (!contents[cursor].Complete) File.SetLastWriteTimeUtc(cursor.IngredientFile!, DateTime.UnixEpoch);
				}
				Directory.CreateDirectory(Path.GetDirectoryName(output.DestFile)!);
				AtomicFile.Write(output.DestFile, stream => {
					using var writer = new BinaryWriter(stream);
					builder.Write(writer);
				});
				// A cursor short of a frame leaves a step short of a size, so the animation is rebuilt until it is whole.
				if (!complete) File.SetLastWriteTimeUtc(output.DestFile, DateTime.UnixEpoch);
				return complete;
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
				Report.Error(file, output.Line, Report.Write, $"{output.Name}: {ex.Message}");
				return false;
			}
		}

		/// <summary>
		/// An animation is current when it exists, is no older than the project file or the artwork of any of its
		/// cursors, and every ingredient copy it keeps exists and is no older than that cursor's artwork. The artwork
		/// is checked rather than the cursors' own files, since a cursor need not be written at its own name.
		/// </summary>
		private bool IsAnimationUpToDate(IconDef output, List<IconDef> cursors) {
			if (output.Output == OutputMode.Overwrite || !File.Exists(output.DestFile)) return false;
			if (!IsCurrent(output.DestFile, cursors.SelectMany(Sources))) return false;
			return cursors.All(c => c.IngredientFile is null || File.Exists(c.IngredientFile) && IsCurrent(c.IngredientFile, Sources(c)));
		}

		/// <summary>The files an output is rendered from: the project file and each frame's artwork.</summary>
		private IEnumerable<string> Sources(IconDef output) =>
			output.Frames.Values.Select(f => Path.Combine(output.LookupFolder, f.File)).Prepend(file);

		/// <summary>A written file is current when every source exists and none is newer than it. A missing source counts as newer.</summary>
		private static bool IsCurrent(string path, IEnumerable<string> sources) {
			var written = File.GetLastWriteTimeUtc(path);
			return sources.All(s => File.Exists(s) && File.GetLastWriteTimeUtc(s) <= written);
		}

		/// <summary>Writes a file all or nothing, making its folder first, so an output may name a subfolder that does not exist yet.</summary>
		private static void WriteFile(string path, byte[] bytes) {
			Directory.CreateDirectory(Path.GetDirectoryName(path)!);
			AtomicFile.Write(path, stream => stream.Write(bytes));
		}

		/// <summary>The file contents of an output: the single PNG, or the frames assembled into an icon or cursor.</summary>
		private static byte[] Pack(IconDef output, List<(int Size, byte[] Data, Point? Hot)> frames) {
			if (output.Kind == OutputKind.Png) return frames[0].Data;
			var builder = new IconBuilder(output.Kind == OutputKind.Cursor ? IconBuilder.IconType.CUR : IconBuilder.IconType.ICO);
			if (output.Kind == OutputKind.Cursor) {
				// A frame's own hot is used as written. Otherwise the section's hot=, given in pixels of the largest
				// frame the section defines, is scaled to the frame; the parser has made sure one of the two exists.
				int largest = output.Frames.Keys.Max(k => (int)k.Item1);
				foreach (var (size, data, own) in frames) {
					var hot = own ?? new Point(
						Scale(output.Hotspot!.Value.X, size, largest),
						Scale(output.Hotspot!.Value.Y, size, largest));
					builder.Add(size, data, hot.X, hot.Y);
				}
			}
			else {
				foreach (var (size, data, _) in frames) {
					builder.Add(size, data);
				}
			}
			using var stream = new MemoryStream();
			using (var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true)) {
				builder.Write(writer);
			}
			return stream.ToArray();
		}

		/// <summary>A hotspot coordinate scaled from the largest frame to a smaller one, kept inside the frame.</summary>
		private static int Scale(int value, int size, int largest) {
			int scaled = value * size / largest;
			return scaled < 0 ? 0 : scaled >= size ? size - 1 : scaled;
		}

		/// <summary>The montage and exploded frames of an icon or cursor output, when asked for. A PNG output is its own picture.</summary>
		private static bool Picture(IconDef output, Options options) {
			if (output.Kind is not (OutputKind.Ico or OutputKind.Cursor) || !(options.Montage || options.Explode)) return true;
			return IconInspector.Inspect(output.DestFile, null, options.Montage, options.Explode);
		}

		/// <summary>
		/// Applies the section's <c>output</c> policy to an existing file: <c>overwrite</c> always renders,
		/// and <c>newest</c> renders when the file is missing or older than the project file or any frame
		/// source. A missing source counts as newer, so its error is reported.
		/// </summary>
		private bool IsUpToDate(IconDef output) =>
			output.Output != OutputMode.Overwrite && File.Exists(output.DestFile) && IsCurrent(output.DestFile, Sources(output));
	}
}
