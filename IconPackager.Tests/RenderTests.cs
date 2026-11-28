using System;
using System.Drawing;
using System.IO;
using System.Linq;
using PatTech.IcoNet;
using Xunit;

namespace PatTech.IconPackager.Tests {
	public class RenderTests {
		static readonly Options Plain = new();

		[Fact]
		public void BuildsAnIconThenSkipsItWhileUpToDate() {
			using var dir = new TempDir();
			Images.WritePng(dir, "a.png", 64, Color.Red);
			var project = ProjectParser.Parse(dir.Write("icons.ini", "[a.ico]\n32-true=a.png\n16-bw=a.png\n"));
			Assert.True(project.RenderAll(Plain));

			string ico = dir.At("a.ico");
			var icon = IconReader.Read(ico);
			Assert.Equal(2, icon.Frames.Count);
			Assert.Equal(32, icon.Frames[0].Width);
			Assert.Equal(32, icon.Frames[0].BitCount);
			Assert.Equal(16, icon.Frames[1].Width);
			Assert.Equal(1, icon.Frames[1].BitCount);
			Assert.Equal(Color.Red.ToArgb(), icon.Frames[0].Decode()[16, 16]);
			Assert.False(File.Exists(ico + ".tmp"));

			// Nothing changed, so nothing is rewritten.
			var written = File.GetLastWriteTimeUtc(ico);
			Assert.True(project.RenderAll(Plain));
			Assert.Equal(written, File.GetLastWriteTimeUtc(ico));

			// A newer source is.
			File.SetLastWriteTimeUtc(dir.At("a.png"), written.AddSeconds(5));
			Assert.True(project.RenderAll(Plain));
			Assert.True(File.GetLastWriteTimeUtc(ico) > written);
		}

		[Fact]
		public void MissingSourceIsReportedAndTheOutputDatedBack() {
			using var dir = new TempDir();
			Images.WritePng(dir, "a.png", 64, Color.Red);
			var project = ProjectParser.Parse(dir.Write("icons.ini", "[a.ico]\n32-true=a.png\n16-true=missing.png\n"));
			using var errors = new ErrorCapture();

			Assert.False(project.RenderAll(Plain));
			Assert.Contains("icons.ini(3): error IP1002:", errors.Text);
			string ico = dir.At("a.ico");
			Assert.Single(IconReader.Read(ico).Frames);
			Assert.Equal(DateTime.UnixEpoch, File.GetLastWriteTimeUtc(ico));
		}

		[Fact]
		public void NothingIsWrittenWhenNoFrameRenders() {
			using var dir = new TempDir();
			var project = ProjectParser.Parse(dir.Write("icons.ini", "[a.ico]\n32-true=missing.png\n"));
			using var errors = new ErrorCapture();

			Assert.False(project.RenderAll(Plain));
			Assert.Contains("error IP1002:", errors.Text);
			Assert.Contains("icons.ini(1): error IP1003:", errors.Text);
			Assert.False(File.Exists(dir.At("a.ico")));
		}

		[Fact]
		public void FailedWriteLeavesTheOldOutputUntouched() {
			using var dir = new TempDir();
			Images.WritePng(dir, "a.png", 64, Color.Red);
			var project = ProjectParser.Parse(dir.Write("icons.ini", "[a.ico]\n32-true=a.png\n"));
			Assert.True(project.RenderAll(Plain));
			string ico = dir.At("a.ico");
			byte[] before = File.ReadAllBytes(ico);
			File.SetLastWriteTimeUtc(dir.At("a.png"), DateTime.UtcNow.AddMinutes(1));

			using var errors = new ErrorCapture();
			if (OperatingSystem.IsWindows()) {
				using (File.Open(ico, FileMode.Open, FileAccess.Read, FileShare.None)) {
					Assert.False(project.RenderAll(Plain));
				}
			}
			else {
				// Linux and macOS do not enforce sharing, so a folder that cannot be written to makes the write fail.
				var mode = File.GetUnixFileMode(dir.Root);
				File.SetUnixFileMode(dir.Root, UnixFileMode.UserRead | UnixFileMode.UserExecute);
				try {
					Assert.False(project.RenderAll(Plain));
				}
				finally {
					File.SetUnixFileMode(dir.Root, mode);
				}
			}
			Assert.Contains("icons.ini(1): error IP1004:", errors.Text);
			Assert.Equal(before, File.ReadAllBytes(ico));
			Assert.False(File.Exists(ico + ".tmp"));
		}

		[Fact]
		public void WritesPngOutputsAndSkipsOutputNone() {
			using var dir = new TempDir();
			Images.WritePng(dir, "src.png", 64, Color.Blue);
			var project = ProjectParser.Parse(dir.Write("icons.ini", "[a.png]\n128-true=src.png\n[b.ico]\noutput=none\n32-true=src.png\n"));
			Assert.True(project.RenderAll(Plain));

			var image = ArgbImage.FromPng(File.ReadAllBytes(dir.At("a.png")));
			Assert.Equal(128, image.Width);
			Assert.Equal(128, image.Height);
			Assert.False(File.Exists(dir.At("b.ico")));
		}

		[Fact]
		public void PicturesAreWrittenBesideTheIconAndFollowIt() {
			using var dir = new TempDir();
			Images.WritePng(dir, "src.png", 64, Color.Blue);
			Directory.CreateDirectory(dir.At("out"));
			var project = ProjectParser.Parse(dir.Write("icons.ini", "[a.ico]\n32-true=src.png\n16-bw=src.png\n"), dir.At("out"));
			var options = new Options { Montage = true, Explode = true };
			Assert.True(project.RenderAll(options));

			string montage = Path.Combine(dir.At("out"), "a.montage.png");
			Assert.True(File.Exists(montage));
			Assert.True(File.Exists(Path.Combine(dir.At("out"), "a.32-true.png")));
			Assert.True(File.Exists(Path.Combine(dir.At("out"), "a.16-bw.png")));
			Assert.Equal(16, ArgbImage.FromPng(File.ReadAllBytes(Path.Combine(dir.At("out"), "a.16-bw.png"))).Width);

			var written = File.GetLastWriteTimeUtc(montage);
			Assert.True(project.RenderAll(options));
			Assert.Equal(written, File.GetLastWriteTimeUtc(montage));
		}

		[Fact]
		public void RendersOnlyTheRequestedSections() {
			using var dir = new TempDir();
			Images.WritePng(dir, "src.png", 32, Color.Green);
			var project = ProjectParser.Parse(dir.Write("icons.ini", "[a.ico]\n32-true=src.png\n[b.ico]\n32-true=src.png\n"));
			var options = new Options { Sections = new(System.StringComparer.OrdinalIgnoreCase) { "B.ICO" } };

			Assert.True(project.RenderAll(options));
			Assert.False(File.Exists(dir.At("a.ico")));
			Assert.True(File.Exists(dir.At("b.ico")));
		}

		[Fact]
		public void RendersACursorWithTheHotspotScaledPerFrame() {
			using var dir = new TempDir();
			Images.WritePng(dir, "a.png", 32, Color.Red);
			var project = ProjectParser.Parse(dir.Write("icons.ini", "[a.cur]\nhot=5,3\n32-true=a.png\n16-true=a.png\n"));
			Assert.True(project.RenderAll(Plain));

			byte[] cur = File.ReadAllBytes(dir.At("a.cur"));
			Assert.Equal(2, BitConverter.ToInt16(cur, 2));   // CUR
			Assert.Equal(2, BitConverter.ToUInt16(cur, 4));
			Assert.Equal(32, cur[6]);                        // first frame is 32 px
			Assert.Equal(5, BitConverter.ToInt16(cur, 10));  // its hotspot as given
			Assert.Equal(3, BitConverter.ToInt16(cur, 12));
			Assert.Equal(16, cur[22]);                       // second frame is 16 px
			Assert.Equal(2, BitConverter.ToInt16(cur, 26));  // hotspot scaled: 5*16/32
			Assert.Equal(1, BitConverter.ToInt16(cur, 28));  // 3*16/32
		}

		[Fact]
		public void ACursorFramesOwnHotspotIsWrittenAsGivenNotScaled() {
			using var dir = new TempDir();
			Images.WritePng(dir, "a.png", 32, Color.Red);
			var project = ProjectParser.Parse(dir.Write("icons.ini", "[wand.cur]\nhot=24,4\n32-true=a.png\n16-true=a.png|hot 7,7\n"));
			Assert.True(project.RenderAll(Plain));

			byte[] cur = File.ReadAllBytes(dir.At("wand.cur"));
			Assert.Equal(32, cur[6]);                        // the 32 px frame takes the section's hot= as given
			Assert.Equal(24, BitConverter.ToInt16(cur, 10));
			Assert.Equal(4, BitConverter.ToInt16(cur, 12));
			Assert.Equal(16, cur[22]);                       // the 16 px frame keeps its own, not the scaled 12,2
			Assert.Equal(7, BitConverter.ToInt16(cur, 26));
			Assert.Equal(7, BitConverter.ToInt16(cur, 28));
		}

		[Fact]
		public void AnAnimationIsAssembledFromItsCursorsAndFollowsThem() {
			using var dir = new TempDir();
			Images.WritePng(dir, "red.png", 32, Color.Red);
			Images.WritePng(dir, "blue.png", 32, Color.Blue);
			var project = ProjectParser.Parse(dir.Write("icons.ini",
				"[spin.ani]\nrate=8\ningredients=frames\nframe=a.cur\nframe=b.cur|rate 20\nframe=a.cur\n" +
				"[a.cur]\nhot=2,2\n16-true=red.png\n[b.cur]\nhot=2,2\n16-true=blue.png\n"));
			Assert.True(project.RenderAll(Plain));

			// The cursors are written into the ingredients folder, which is made for them, and the animation stores
			// each one once, byte for byte.
			string ani = dir.At("spin.ani");
			Assert.False(File.Exists(dir.At("a.cur")));
			var chunks = Riff.Animation(File.ReadAllBytes(ani));
			Assert.Equal(new[] { 36, 2, 3, 0, 0, 0, 0, 8, 3 }, Riff.Dwords(Riff.Data(chunks, "anih")));
			Assert.Equal(new[] { 8, 20, 8 }, Riff.Dwords(Riff.Data(chunks, "rate")));
			Assert.Equal(new[] { 0, 1, 0 }, Riff.Dwords(Riff.Data(chunks, "seq ")));
			var frames = Riff.Chunks(Riff.Data(chunks, "LIST"), 4);
			Assert.Equal(File.ReadAllBytes(Path.Combine(dir.Root, "frames", "a.cur")), frames[0].Data);
			Assert.Equal(File.ReadAllBytes(Path.Combine(dir.Root, "frames", "b.cur")), frames[1].Data);

			// Nothing changed, so nothing is rewritten; a newer source rebuilds its cursor and the animation.
			var written = File.GetLastWriteTimeUtc(ani);
			Assert.True(project.RenderAll(Plain));
			Assert.Equal(written, File.GetLastWriteTimeUtc(ani));
			File.SetLastWriteTimeUtc(dir.At("blue.png"), written.AddSeconds(5));
			Assert.True(project.RenderAll(Plain));
			Assert.True(File.GetLastWriteTimeUtc(ani) > written);
		}

		[Fact]
		public void WithoutAnIngredientsFolderTheCursorsAreBuiltButNotWritten() {
			using var dir = new TempDir();
			Images.WritePng(dir, "red.png", 32, Color.Red);
			Images.WritePng(dir, "blue.png", 32, Color.Blue);
			var project = ProjectParser.Parse(dir.Write("icons.ini",
				"[spin.ani]\nframe=a.cur\nframe=b.cur\n[a.cur]\nhot=2,2\n16-true=red.png\n[b.cur]\nhot=2,2\n16-true=blue.png\n"));
			Assert.True(project.RenderAll(Plain));

			string ani = dir.At("spin.ani");
			Assert.Equal(2, Riff.Chunks(Riff.Data(Riff.Animation(File.ReadAllBytes(ani)), "LIST"), 4).Count);
			Assert.Equal(new[] { "icons.ini", "blue.png", "red.png", "spin.ani" }.OrderBy(n => n),
				Directory.GetFiles(dir.Root).Select(Path.GetFileName).OrderBy(n => n));

			// With no cursor files to date, the animation follows the cursors' artwork instead.
			var written = File.GetLastWriteTimeUtc(ani);
			Assert.True(project.RenderAll(Plain));
			Assert.Equal(written, File.GetLastWriteTimeUtc(ani));
			File.SetLastWriteTimeUtc(dir.At("red.png"), written.AddSeconds(5));
			Assert.True(project.RenderAll(Plain));
			Assert.True(File.GetLastWriteTimeUtc(ani) > written);
		}

		[Fact]
		public void ACursorsOwnOutputWritesItAtItsNameBesideItsIngredientCopy() {
			using var dir = new TempDir();
			Images.WritePng(dir, "red.png", 32, Color.Red);
			var project = ProjectParser.Parse(dir.Write("icons.ini",
				"[a.cur]\noutput=newest\nhot=2,2\n16-true=red.png\n[s.ani]\ningredients=frames\nframe=a.cur\n"));
			Assert.True(project.RenderAll(Plain));
			Assert.Equal(File.ReadAllBytes(dir.At("a.cur")), File.ReadAllBytes(Path.Combine(dir.Root, "frames", "a.cur")));
		}

		[Fact]
		public void AskingByNameForACursorThatIsOnlyAFrameWritesItAtItsName() {
			using var dir = new TempDir();
			Images.WritePng(dir, "red.png", 32, Color.Red);
			var project = ProjectParser.Parse(dir.Write("icons.ini", "[a.cur]\nhot=2,2\n16-true=red.png\n[s.ani]\nframe=a.cur\n"));

			// A full build leaves the frame inside the animation; asking for it by name writes it on its own.
			Assert.True(project.RenderAll(Plain));
			Assert.False(File.Exists(dir.At("a.cur")));
			File.Delete(dir.At("s.ani"));
			var options = new Options { Sections = new(StringComparer.OrdinalIgnoreCase) { "a.cur" } };
			Assert.True(project.RenderAll(options));
			Assert.True(File.Exists(dir.At("a.cur")));
			Assert.False(File.Exists(dir.At("s.ani")));
		}

		[Fact]
		public void ACursorThatFailsIsReportedOnceHoweverManyAnimationsUseIt() {
			using var dir = new TempDir();
			var project = ProjectParser.Parse(dir.Write("icons.ini",
				"[a.cur]\nhot=2,2\n16-true=missing.png\n[s.ani]\ningredients=ing\nframe=a.cur\n[t.ani]\ningredients=ing\nframe=a.cur\n"));
			using var errors = new ErrorCapture();

			Assert.False(project.RenderAll(Plain));
			string text = errors.Text;
			Assert.Single(text.Split('\n'), l => l.Contains("a.cur: 16px frame"));
			Assert.Single(text.Split('\n'), l => l.Contains("IP1003"));
			Assert.Equal(2, text.Split('\n').Count(l => l.Contains("could not be built")));
			Assert.False(File.Exists(dir.At("s.ani")));
			Assert.False(File.Exists(dir.At("t.ani")));
		}

		[Fact]
		public void AnAnimationWhoseCursorIsShortOfAFrameIsWrittenButDatedBack() {
			using var dir = new TempDir();
			Images.WritePng(dir, "red.png", 32, Color.Red);
			var project = ProjectParser.Parse(dir.Write("icons.ini",
				"[a.cur]\nhot=2,2\n32-true=red.png\n16-true=missing.png\n[s.ani]\nframe=a.cur\n"));
			using var errors = new ErrorCapture();

			Assert.False(project.RenderAll(Plain));
			Assert.True(File.Exists(dir.At("s.ani")));
			Assert.Equal(DateTime.UnixEpoch, File.GetLastWriteTimeUtc(dir.At("s.ani")));
		}

		[Fact]
		public void ADeletedIngredientCopyBringsTheAnimationBack() {
			using var dir = new TempDir();
			Images.WritePng(dir, "red.png", 32, Color.Red);
			var project = ProjectParser.Parse(dir.Write("icons.ini", "[a.cur]\nhot=2,2\n16-true=red.png\n[s.ani]\ningredients=frames\nframe=a.cur\n"));
			Assert.True(project.RenderAll(Plain));
			string copy = Path.Combine(dir.Root, "frames", "a.cur");
			File.Delete(copy);

			Assert.True(project.RenderAll(Plain));
			Assert.True(File.Exists(copy));
		}

		[Fact]
		public void AnOutputMayNameASubfolderThatDoesNotExistYet() {
			using var dir = new TempDir();
			Images.WritePng(dir, "red.png", 32, Color.Red);
			var project = ProjectParser.Parse(dir.Write("icons.ini", "[sub/a.ico]\n16-true=red.png\n"));
			Assert.True(project.RenderAll(Plain));
			Assert.True(File.Exists(Path.Combine(dir.Root, "sub", "a.ico")));
		}

		[Fact]
		public void AskingForAnAnimationBuildsTheCursorsItNeedsAndNothingElse() {
			using var dir = new TempDir();
			Images.WritePng(dir, "red.png", 32, Color.Red);
			var project = ProjectParser.Parse(dir.Write("icons.ini",
				"[a.cur]\nhot=2,2\n16-true=red.png\n[other.ico]\n16-true=red.png\n[spin.ani]\ningredients=frames\nframe=a.cur\n"));
			var options = new Options { Sections = new(StringComparer.OrdinalIgnoreCase) { "spin.ani" } };
			Assert.True(project.RenderAll(options));

			Assert.True(File.Exists(dir.At("spin.ani")));
			Assert.True(File.Exists(Path.Combine(dir.Root, "frames", "a.cur")));
			Assert.False(File.Exists(dir.At("other.ico")));
		}

		[Fact]
		public void OverlayIsCompositedOverTheBaseAtItsAnchor() {
			using var dir = new TempDir();
			dir.Write("a.svg",
				"<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:inkscape=\"http://www.inkscape.org/namespaces/inkscape\" width=\"100\" height=\"100\" viewBox=\"0 0 100 100\">" +
				"<rect inkscape:label=\"Base\" x=\"0\" y=\"0\" width=\"100\" height=\"100\" fill=\"#0000ff\"/>" +
				"<rect inkscape:label=\"Badge\" x=\"0\" y=\"0\" width=\"100\" height=\"100\" fill=\"#ff0000\"/></svg>");
			var project = ProjectParser.Parse(dir.Write("icons.ini",
				"[plain.ico]\n32-true=a.svg|use Base\n[badged.ico]\n32-true=a.svg|use Base|overlay Badge 9 50\n"));
			Assert.True(project.RenderAll(Plain));

			// Without the overlay the whole frame is the base colour.
			Assert.Equal(Color.Blue.ToArgb(), Images.FirstFrame(dir.At("plain.ico"))[28, 4]);
			// The overlay, half the frame at position 9, fills the top-right corner and leaves the rest base.
			var badged = Images.FirstFrame(dir.At("badged.ico"));
			Assert.Equal(Color.Red.ToArgb(), badged[28, 4]);
			Assert.Equal(Color.Blue.ToArgb(), badged[4, 28]);
			Assert.Equal(Color.Blue.ToArgb(), badged[4, 4]);
		}

		[Fact]
		public void RendersAnSvgElementOrTheWholePage() {
			using var dir = new TempDir();
			dir.Write("a.svg",
				"<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:inkscape=\"http://www.inkscape.org/namespaces/inkscape\" width=\"20\" height=\"10\" viewBox=\"0 0 20 10\">" +
				"<rect x=\"0\" y=\"0\" width=\"10\" height=\"10\" fill=\"#0000ff\"/>" +
				"<rect inkscape:label=\"Box\" x=\"10\" y=\"0\" width=\"10\" height=\"10\" fill=\"#ff0000\"/></svg>");
			var project = ProjectParser.Parse(dir.Write("icons.ini", "[a.ico]\n32-true=a.svg|use Box\n[b.ico]\n32-true=a.svg\n"));
			Assert.True(project.RenderAll(Plain));

			var box = Images.FirstFrame(dir.At("a.ico"));
			Assert.Equal(Color.Red.ToArgb(), box[2, 16]);
			Assert.Equal(Color.Red.ToArgb(), box[29, 16]);
			// The 2:1 page is fitted to the square frame, so it spans the width and leaves the top clear.
			var page = Images.FirstFrame(dir.At("b.ico"));
			Assert.Equal(Color.Blue.ToArgb(), page[8, 16]);
			Assert.Equal(Color.Red.ToArgb(), page[24, 16]);
			Assert.Equal(0, page[16, 2]);
		}

		[Fact]
		public void AnElementsStrokeAndSpacerCountTowardsItsBounds() {
			using var dir = new TempDir();
			// A 20-unit square stroked 10 wide reaches 5 units past its geometry on each side, 30 across in all. Inside a
			// group with a transparent 60-unit spacer, a 30-unit square takes the middle half of the frame.
			dir.Write("a.svg",
				"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"100\" height=\"100\" viewBox=\"0 0 100 100\">" +
				"<rect id=\"Stroked\" x=\"40\" y=\"40\" width=\"20\" height=\"20\" fill=\"#0000ff\" stroke=\"#ff0000\" stroke-width=\"10\"/>" +
				"<g id=\"Spaced\"><rect x=\"20\" y=\"20\" width=\"60\" height=\"60\" fill=\"none\"/>" +
				"<rect x=\"35\" y=\"35\" width=\"30\" height=\"30\" fill=\"#00ff00\"/></g></svg>");
			var project = ProjectParser.Parse(dir.Write("icons.ini", "[a.ico]\n32-true=a.svg|use Stroked\n[b.ico]\n32-true=a.svg|use Spaced\n"));
			Assert.True(project.RenderAll(Plain));

			// The stroke reaches the frame's edge rather than being cut off by bounds that stop at the geometry.
			var stroked = Images.FirstFrame(dir.At("a.ico"));
			Assert.Equal(Color.Red.ToArgb(), stroked[1, 16]);
			Assert.Equal(Color.Blue.ToArgb(), stroked[16, 16]);
			// The spacer keeps a quarter of the frame clear on every side.
			var spaced = Images.FirstFrame(dir.At("b.ico"));
			Assert.Equal(0, spaced[4, 16]);
			Assert.Equal(Color.Lime.ToArgb(), spaced[16, 16]);
		}

		[Fact]
		public void ColourKeysAndMillimetreSnipsApply() {
			using var dir = new TempDir();
			var art = Images.Solid(8, Color.Red);
			for (int y = 0; y < 8; ++y) for (int x = 0; x < 4; ++x) art[x, y] = Color.Magenta.ToArgb();
			File.WriteAllBytes(dir.At("keyed.png"), art.GetPngData());
			// A 20 mm by 10 mm page, blue on the left half and red on the right.
			dir.Write("page.svg",
				"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"20mm\" height=\"10mm\" viewBox=\"0 0 200 100\">" +
				"<rect x=\"0\" y=\"0\" width=\"100\" height=\"100\" fill=\"#0000ff\"/>" +
				"<rect x=\"100\" y=\"0\" width=\"100\" height=\"100\" fill=\"#ff0000\"/></svg>");
			var project = ProjectParser.Parse(dir.Write("icons.ini",
				"[keyed.ico]\n16-true=keyed.png|mask #ff00ff\n[snip.ico]\n16-true=page.svg|snip 10mm,0,10mm,10mm\n"));
			Assert.True(project.RenderAll(Plain));

			var keyed = Images.FirstFrame(dir.At("keyed.ico"));
			Assert.Equal(0, keyed[2, 8]);
			Assert.Equal(Color.Red.ToArgb(), keyed[13, 8]);
			Assert.Equal(Color.Red.ToArgb(), Images.FirstFrame(dir.At("snip.ico"))[8, 8]);
		}
	}
}
