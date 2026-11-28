using System.Drawing;
using System.IO;
using System.Text;
using PatTech.IconPackager.Tests;
using Xunit;

namespace PatTech.IcoNet.Tests {
	public class IconReaderTests {
		[Fact]
		public void DecodesAPaletteFrameWithItsMaskAndInvertingPixels() {
			var art = new ArgbImage(4, 4);
			for (int y = 0; y < 4; ++y) {
				art[1, y] = Color.Red.ToArgb();
				art[2, y] = Color.Red.ToArgb();
				art[3, y] = Color.Teal.ToArgb();
			}
			var icon = new IconBuilder();
			icon.Add(4, art.GetBmpData(8, Color.Teal));
			var frame = Assert.Single(IconReader.Read(Images.Bytes(icon)).Frames);

			Assert.Equal(4, frame.Width);
			Assert.Equal(8, frame.BitCount);
			Assert.False(frame.IsPng);
			var painted = frame.Decode(Color.Magenta);
			Assert.Equal(0, painted[0, 0]);
			Assert.Equal(Color.Red.ToArgb(), painted[1, 0]);
			Assert.Equal(Color.Magenta.ToArgb(), painted[3, 0]);
			Assert.Equal(0, frame.Decode()[3, 0]);
		}

		[Fact]
		public void ThirtyTwoBitFramesKeepTheirAlpha() {
			var art = new ArgbImage(4, 4);
			art[1, 1] = Color.FromArgb(128, 255, 0, 0).ToArgb();
			art[2, 2] = Color.Blue.ToArgb();
			var icon = new IconBuilder();
			icon.Add(4, art.GetBmpData());
			var frame = IconReader.Read(Images.Bytes(icon)).Frames[0].Decode();

			Assert.Equal(0, frame[0, 0]);
			Assert.Equal(Color.FromArgb(128, 255, 0, 0).ToArgb(), frame[1, 1]);
			Assert.Equal(Color.Blue.ToArgb(), frame[2, 2]);
		}

		[Fact]
		public void DecodesPngFrames() {
			var art = Images.Solid(256, Color.Blue);
			var icon = new IconBuilder();
			icon.Add(256, art.GetPngData());
			var frame = IconReader.Read(Images.Bytes(icon)).Frames[0];

			Assert.True(frame.IsPng);
			Assert.Equal(256, frame.Width);
			var image = frame.Decode();
			Assert.Equal(256, image.Height);
			Assert.Equal(Color.Blue.ToArgb(), image[100, 100]);
		}

		[Fact]
		public void ReadsACursorLikeAnIcon() {
			var frame = Assert.Single(IconReader.Read(Images.Cursor(Color.Red)).Frames);
			Assert.Equal(16, frame.Width);
			Assert.Equal(Color.Red.ToArgb(), frame.Decode()[8, 8]);
		}

		[Fact]
		public void RejectsDataThatIsNotAnIcon() {
			Assert.Throws<InvalidDataException>(() => IconReader.Read(new byte[] { 1, 2, 3 }));
			Assert.Throws<InvalidDataException>(() => IconReader.Read(Encoding.ASCII.GetBytes("[app.ico]\n32-true=a.png\n")));
		}

		[Fact]
		public void RejectsAFrameThatLiesOutsideTheFile() {
			// One entry whose data is said to start at byte 22 and run for 100 bytes, in a 22-byte file.
			byte[] file = { 0, 0, 1, 0, 1, 0, 16, 16, 0, 0, 1, 0, 32, 0, 100, 0, 0, 0, 22, 0, 0, 0 };
			Assert.Throws<InvalidDataException>(() => IconReader.Read(file));
		}
	}
}
