using System.Drawing;
using System.IO;
using System.Linq;
using Xunit;

namespace PatTech.IconPackager.Tests {
	public class ParserTests {
		static IconProject Parse(TempDir dir, string text) => ProjectParser.Parse(dir.Write("icons.ini", text));

		static IconProjectParseError Error(string text) {
			using var dir = new TempDir();
			string file = dir.Write("icons.ini", text);
			return Assert.Throws<IconProjectParseError>(() => ProjectParser.Parse(file));
		}

		[Fact]
		public void ReadsSectionsAndFrames() {
			using var dir = new TempDir();
			var project = Parse(dir, "; comment\n[app.ico]\nsource=art\npack=logo.svg|use AppIcon\n32-pal=old.bmp ; trailing comment\n\n[pkg.png]\n128-true=logo.svg\n");

			Assert.Equal(2, project.Outputs.Count);
			var app = project.Outputs[0];
			Assert.Equal("app.ico", app.Name);
			Assert.Equal(OutputKind.Ico, app.Kind);
			Assert.Equal(OutputMode.Newest, app.Output);
			Assert.Equal(2, app.Line);
			Assert.Equal(dir.At("app.ico"), app.DestFile);
			Assert.Equal(dir.At("art"), app.LookupFolder);
			var pack = app.Frames[(IconSize.S256, IconDepth.True)];
			Assert.Equal("logo.svg", pack.File);
			Assert.Equal("AppIcon", pack.SvgElement);
			Assert.Equal(4, pack.Line);
			Assert.Equal("old.bmp", app.Frames[(IconSize.S32, IconDepth.Palette)].File);
			Assert.Equal(OutputKind.Png, project.Outputs[1].Kind);
		}

		[Theory]
		[InlineData("[App.ICO]", false)]
		[InlineData("[Pkg.PNG]", true)]
		public void SectionNamesMatchWithoutRegardToCase(string header, bool png) {
			using var dir = new TempDir();
			Assert.Equal(png ? OutputKind.Png : OutputKind.Ico, Parse(dir, header + "\n32-true=a.png\n").Outputs.Single().Kind);
		}

		[Fact]
		public void PropertyAndOptionNamesMatchWithoutRegardToCaseButValuesKeepTheirs() {
			using var dir = new TempDir();
			var output = Parse(dir, "[a.ico]\nOutput=Overwrite\nPACK=a.png\n32-TRUE=b.png|USE Blue Thing\n").Outputs.Single();
			Assert.Equal(OutputMode.Overwrite, output.Output);
			Assert.Equal("a.png", output.Frames[(IconSize.S256, IconDepth.True)].File);
			Assert.Equal("Blue Thing", output.Frames[(IconSize.S32, IconDepth.True)].SvgElement);
		}

		[Theory]
		[InlineData("[app.ico] trailing", 1)]
		[InlineData("32-true=a.png\n[app.ico]", 1)]
		[InlineData("[app.ico]\nboguspack=logo.svg", 2)]
		[InlineData("[app.ico]\noutput=sometimes", 2)]
		[InlineData("[app.ico]\n32-true=a.png|scale 2", 2)]
		[InlineData("[app.ico]\n32-true=a.png|use", 2)]
		[InlineData("[app.ico]\n32-true=a.bmp|mask nosuchcolour", 2)]
		[InlineData("[app.ico]\n32-true=a.svg|snip 1,2,3", 2)]
		[InlineData("[a.ico]\n32-true=a.png\n[./a.ico]\n16-true=a.png", 3)]
		[InlineData("[a.ico]\n32-true=a.png\n[A.ICO]\n16-true=a.png", 3)]
		[InlineData("[a.png]\n48-true=a.png\n32-true=a.png", 3)]
		[InlineData("[a.ico]\n512-true=a.png", 2)]
		[InlineData("[a.ico]\n32-true=a.svg|overlay Badge", 2)]
		[InlineData("[a.ico]\n32-true=a.svg|overlay Badge 0", 2)]
		[InlineData("[a.ico]\n32-true=a.svg|overlay Badge 9 200", 2)]
		[InlineData("[a.ico]\nhot=5,5\n32-true=a.png", 2)]
		[InlineData("[a.cur]\n32-true=a.svg|use M", 1)]
		[InlineData("[a.cur]\nhot=5,x\n32-true=a.svg", 2)]
		[InlineData("[a.cur]\nhot=40,2\n32-true=a.svg|use M", 2)]
		[InlineData("[a.ico]\n32-true=a.png|hot 3,3", 2)]
		[InlineData("[a.cur]\nhot=1,1\n16-true=a.svg|hot 16,2", 3)]
		[InlineData("[a.cur]\n32-true=a.svg|hot 3,3\n16-true=a.svg", 1)]
		[InlineData("[a.ico]\nrate=5", 2)]
		[InlineData("[a.cur]\nhot=1,1\n16-true=a.svg\nframe=a.cur", 4)]
		[InlineData("[s.ani]\n32-true=a.svg", 2)]
		[InlineData("[s.ani]\nrate=8", 1)]
		[InlineData("[s.ani]\nrate=0\nframe=a.cur", 2)]
		[InlineData("[s.ani]\nframe=missing.cur", 2)]
		[InlineData("[a.png]\n32-true=x.png\n[s.ani]\nframe=a.png", 4)]
		[InlineData("[a.cur]\nhot=1,1\n16-true=a.svg\n[b.cur]\nhot=1,1\n32-true=a.svg\n[s.ani]\nframe=a.cur\nframe=b.cur", 9)]
		[InlineData("[a.cur]\nhot=1,1\n16-true=a.svg\ningredients=x", 4)]
		[InlineData("[a.cur]\nhot=1,1\n16-true=a.svg\n[s.ani]\ningredients=x\nframe=a.cur\n[t.ani]\nframe=a.cur", 8)]
		[InlineData("[x/a.cur]\nhot=1,1\n16-true=a.svg\n[a.cur]\nhot=1,1\n16-true=a.svg\n[s.ani]\ningredients=x\nframe=a.cur", 4)]
		[InlineData("[a.cur]\nhot=99999999999,1\n32-true=a.svg", 2)]
		[InlineData("[a.cur]\n32-true=a.svg|hot 99999999999,1", 2)]
		[InlineData("[a.cur]\nhot=1,1\n16-true=a.svg\n[s.ani]\ningredients=..\\escaped\nframe=a.cur", 5)]
		[InlineData("[a.cur]\nhot=1,1\n16-true=a.svg\n[s.ani]\ningredients=C:\\elsewhere\nframe=a.cur", 5)]
		public void BadLinesAreParseErrorsAtTheirLine(string text, int line) {
			Assert.Equal(line, Error(text).Line);
		}

		[Fact]
		public void ReadsAnAnimationWhoseStepsNameTheProjectsCursors() {
			using var dir = new TempDir();
			var outputs = Parse(dir,
				"[spin.ani]\nrate=8\nframe=a.cur\nframe=B.CUR|rate 20\nframe=./a.cur\n" +
				"[a.cur]\nhot=1,1\n16-true=a.svg\n[b.cur]\nhot=1,1\n16-true=a.svg\n").Outputs;
			var spin = outputs[0];
			Assert.Equal(OutputKind.Animation, spin.Kind);
			Assert.Equal(8, spin.Rate);
			Assert.Equal(new int?[] { null, 20, null }, spin.Steps.Select(s => s.Rate));
			// Steps resolve by path, so any spelling finds the section, and a section may come after the animation.
			Assert.Same(outputs[1], spin.Steps[0].Target);
			Assert.Same(outputs[2], spin.Steps[1].Target);
			Assert.Same(outputs[1], spin.Steps[2].Target);
			// With no ingredients folder and no output= of their own, the cursors exist only inside the animation.
			Assert.False(outputs[1].WritesOwnFile);
			Assert.Null(outputs[1].IngredientFile);
			Assert.False(outputs[2].WritesOwnFile);
		}

		[Fact]
		public void AnIngredientsFolderAndACursorsOwnOutputAreSeparateWaysToWriteIt() {
			using var dir = new TempDir();
			var outputs = Parse(dir,
				"[a.cur]\nhot=1,1\n16-true=a.svg\n[b.cur]\noutput=newest\nhot=1,1\n16-true=a.svg\n[solo.cur]\nhot=1,1\n16-true=a.svg\n" +
				"[spin.ani]\ningredients=frames\nframe=a.cur\nframe=b.cur\n[walk.ani]\ningredients=./frames\nframe=a.cur\n").Outputs;
			// a.cur lives only as its copy in the folder; b.cur asks for its own file too; solo.cur is an ordinary output.
			Assert.False(outputs[0].WritesOwnFile);
			Assert.Equal(Path.Combine(dir.Root, "frames", "a.cur"), outputs[0].IngredientFile);
			Assert.True(outputs[1].WritesOwnFile);
			Assert.Equal(dir.At("b.cur"), outputs[1].DestFile);
			Assert.Equal(Path.Combine(dir.Root, "frames", "b.cur"), outputs[1].IngredientFile);
			Assert.True(outputs[2].WritesOwnFile);
			Assert.Null(outputs[2].IngredientFile);
		}

		[Fact]
		public void MoreFramesThanAnIconHoldsIsAParseError() {
			var lines = new[] { 16, 20, 24, 32, 40, 48, 64, 128, 256 }
				.SelectMany(size => new[] { "bw", "pal", "rgb", "true" }.Select(depth => $"{size}-{depth}=a.png"))
				.Take(PatTech.IcoNet.IconBuilder.MaxFrames + 1);
			Assert.Equal(1, Error("[a.ico]\n" + string.Join("\n", lines)).Line);
		}

		[Fact]
		public void ARateOutOfRangeSaysWhatTheRangeIs() {
			Assert.Contains("1 to 99999", Error("[s.ani]\nrate=100000\nframe=a.cur").Message);
		}

		[Fact]
		public void CursorFramesMayCarryTheirOwnHotspotInsteadOfTheSections() {
			using var dir = new TempDir();
			var output = Parse(dir, "[wand.cur]\n32-true=w.svg|use Wand|hot 24,4\n16-true=w.svg|use Sparkle|hot 7,7\n").Outputs.Single();
			Assert.Null(output.Hotspot);
			Assert.Equal(new Point(24, 4), output.Frames[(IconSize.S32, IconDepth.True)].Hotspot);
			Assert.Equal(new Point(7, 7), output.Frames[(IconSize.S16, IconDepth.True)].Hotspot);
		}

		[Fact]
		public void ReadsACursorWithItsHotspot() {
			using var dir = new TempDir();
			var output = Parse(dir, "[a.cur]\nhot=5,3\n32-true=a.svg|use Mark\n16-true=a.svg|use Mark\n").Outputs.Single();
			Assert.Equal(OutputKind.Cursor, output.Kind);
			Assert.Equal(new Point(5, 3), output.Hotspot);
		}

		[Fact]
		public void UnsupportedSizeOrDepthSaysWhatIsAllowed() {
			Assert.Contains("frame size 50 is not one of", Error("[a.ico]\n50-true=x.svg").Message);
			Assert.Contains("frame depth 'foo' is not one of", Error("[a.ico]\n32-foo=x.svg").Message);
		}

		[Fact]
		public void ReadsOverlaysWithOptionalSize() {
			using var dir = new TempDir();
			var frames = Parse(dir, "[a.ico]\n32-true=a.svg|use Base|overlay Badge 9\n16-true=a.svg|use Base|overlay Warn Sign 3 25|overlay Dot 1\n").Outputs.Single().Frames;
			var one = Assert.Single(frames[(IconSize.S32, IconDepth.True)].Overlays);
			Assert.Equal("Badge", one.Element);
			Assert.Equal(9, one.Position);
			Assert.Equal(0.42f, one.Size, 3);
			var many = frames[(IconSize.S16, IconDepth.True)].Overlays;
			Assert.Equal(2, many.Count);
			Assert.Equal("Warn Sign", many[0].Element);
			Assert.Equal(3, many[0].Position);
			Assert.Equal(0.25f, many[0].Size, 3);
			Assert.Equal("Dot", many[1].Element);
		}

		[Fact]
		public void AcceptsDpiSizesForIconsAndLargerPngs() {
			using var dir = new TempDir();
			var project = Parse(dir, "[a.ico]\n40-true=a.png\n20-true=a.png\n[b.png]\n512-true=a.png\n");
			var ico = project.Outputs[0];
			Assert.True(ico.Frames.ContainsKey((IconSize.S40, IconDepth.True)));
			Assert.True(ico.Frames.ContainsKey((IconSize.S20, IconDepth.True)));
			Assert.True(project.Outputs[1].Frames.ContainsKey((IconSize.S512, IconDepth.True)));
		}

		[Fact]
		public void PngSectionKeepsTheLastFrameAtItsSize() {
			using var dir = new TempDir();
			var output = Parse(dir, "[a.png]\n48-true=a.png\n48-rgb=b.png\n").Outputs.Single();
			var frame = Assert.Single(output.Frames);
			Assert.Equal((IconSize.S48, IconDepth.RGB), frame.Key);
			Assert.Equal("b.png", frame.Value.File);
		}

		[Fact]
		public void ColourKeysAreRead() {
			using var dir = new TempDir();
			var output = Parse(dir, "[a.ico]\n32-true=a.bmp|mask #ff00ff|invert none\n16-true=a.bmp\n").Outputs.Single();
			var keyed = output.Frames[(IconSize.S32, IconDepth.True)];
			Assert.Equal(Color.FromArgb(255, 255, 0, 255).ToArgb(), keyed.Mask!.Value.ToArgb());
			Assert.Equal(Color.Empty, keyed.Invert);
			var plain = output.Frames[(IconSize.S16, IconDepth.True)];
			Assert.Null(plain.Mask);
			Assert.Null(plain.Invert);
		}

		[Fact]
		public void CropUnitsConvertToMillimetres() {
			using var dir = new TempDir();
			var frame = Parse(dir, "[a.ico]\n32-true=a.svg|snip 1in 2, 96px 4mm\n").Outputs.Single().Frames.Values.Single();
			var crop = frame.Crop!.Value;
			Assert.Equal(25.4f, crop.X, 3);
			Assert.Equal(2f, crop.Y, 3);
			Assert.Equal(25.4f, crop.Width, 3);
			Assert.Equal(4f, crop.Height, 3);
		}

		[Fact]
		public void OutputFolderRedirectsDestinationsButNotSources() {
			using var dir = new TempDir();
			string file = dir.Write("icons.ini", "[a.ico]\nsource=art\n32-true=a.png\n");
			var output = ProjectParser.Parse(file, dir.At("out")).Outputs.Single();
			Assert.Equal(Path.Combine(dir.At("out"), "a.ico"), output.DestFile);
			Assert.Equal(dir.At("art"), output.LookupFolder);
		}

		[Fact]
		public void MissingProjectFileIsFileNotFound() {
			using var dir = new TempDir();
			Assert.Throws<FileNotFoundException>(() => ProjectParser.Parse(dir.At("none.ini")));
		}
	}
}
