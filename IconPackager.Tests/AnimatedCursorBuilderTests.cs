using System;
using System.Drawing;
using System.Linq;
using System.Text;
using PatTech.IconPackager.Tests;
using Xunit;

namespace PatTech.IcoNet.Tests {
	public class AnimatedCursorBuilderTests {
		[Fact]
		public void FramesInOrderAtOneRateNeedNoSequenceOrRateChunk() {
			byte[] red = Images.Cursor(Color.Red), blue = Images.Cursor(Color.Blue);
			var animation = new AnimatedCursorBuilder();
			animation.AddStep(animation.AddFrame(red));
			animation.AddStep(animation.AddFrame(blue));
			var chunks = Riff.Animation(Images.Bytes(animation));

			Assert.Equal(new[] { "anih", "LIST" }, chunks.Select(c => c.Id));
			// ANIHEADER: size, frames, steps, four size fields left 0, rate, flags (AF_ICON only).
			Assert.Equal(new[] { 36, 2, 2, 0, 0, 0, 0, 10, 1 }, Riff.Dwords(Riff.Data(chunks, "anih")));
			byte[] list = Riff.Data(chunks, "LIST");
			Assert.Equal("fram", Encoding.ASCII.GetString(list, 0, 4));
			var frames = Riff.Chunks(list, 4);
			Assert.Equal(new[] { "icon", "icon" }, frames.Select(f => f.Id));
			Assert.Equal(red, frames[0].Data);
			Assert.Equal(blue, frames[1].Data);
		}

		[Fact]
		public void ReusedFramesAndOwnRatesWriteASequenceAndARateChunk() {
			var animation = new AnimatedCursorBuilder { DefaultRate = 12 };
			int red = animation.AddFrame(Images.Cursor(Color.Red));
			int blue = animation.AddFrame(Images.Cursor(Color.Blue));
			animation.AddStep(red);
			animation.AddStep(blue, 30);
			animation.AddStep(red);
			var chunks = Riff.Animation(Images.Bytes(animation));

			Assert.Equal(new[] { "anih", "rate", "seq ", "LIST" }, chunks.Select(c => c.Id));
			Assert.Equal(new[] { 36, 2, 3, 0, 0, 0, 0, 12, 3 }, Riff.Dwords(Riff.Data(chunks, "anih"))); // AF_ICON | AF_SEQUENCE
			Assert.Equal(new[] { 12, 30, 12 }, Riff.Dwords(Riff.Data(chunks, "rate")));
			Assert.Equal(new[] { 0, 1, 0 }, Riff.Dwords(Riff.Data(chunks, "seq ")));
			Assert.Equal(2, Riff.Chunks(Riff.Data(chunks, "LIST"), 4).Count); // each frame stored once
		}

		[Fact]
		public void RejectsWhatIsNotACursorOrAStep() {
			using var art = Images.Solid(16, Color.Red);
			var icon = new IconBuilder();
			icon.Add(16, art.GetBmpData());
			var animation = new AnimatedCursorBuilder();
			Assert.Throws<ArgumentException>(() => animation.AddFrame(Images.Bytes(icon)));
			Assert.Throws<ArgumentException>(() => animation.AddFrame(new byte[10]));
			Assert.Throws<ArgumentOutOfRangeException>(() => animation.AddStep(0));
			int frame = animation.AddFrame(Images.Cursor(Color.Red));
			Assert.Throws<ArgumentOutOfRangeException>(() => animation.AddStep(frame, 0));
			Assert.Throws<ArgumentOutOfRangeException>(() => animation.DefaultRate = 0);
			Assert.Throws<InvalidOperationException>(() => Images.Bytes(animation));
		}
	}
}
