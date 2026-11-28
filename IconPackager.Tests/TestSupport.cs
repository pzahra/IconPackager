using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.IO;
using System.Text;
using PatTech.IcoNet;
using Xunit;

// The tool reports on Console.Error, which is process-wide, so tests that capture it cannot overlap.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace PatTech.IconPackager.Tests {
	/// <summary>A folder under the system temp folder that goes away with the test.</summary>
	sealed class TempDir : IDisposable {
		public string Root { get; } = Path.Combine(Path.GetTempPath(), "IconPackager.Tests", Guid.NewGuid().ToString("N"));

		public TempDir() {
			Directory.CreateDirectory(Root);
		}

		/// <summary>The full path of a file in the folder.</summary>
		public string At(string name) => Path.Combine(Root, name);

		/// <summary>Writes a text file into the folder and returns its path.</summary>
		public string Write(string name, string text) {
			string path = At(name);
			File.WriteAllText(path, text);
			return path;
		}

		public void Dispose() {
			try {
				Directory.Delete(Root, true);
			}
			catch (IOException) {
				// A file left open by a failed test is not worth failing the cleanup over.
			}
		}
	}

	/// <summary>Collects what the tool reports on standard error while alive.</summary>
	sealed class ErrorCapture : IDisposable {
		readonly TextWriter previous = Console.Error;
		readonly StringWriter writer = new();

		public ErrorCapture() {
			Console.SetError(writer);
		}

		public string Text => writer.ToString();

		public void Dispose() {
			Console.SetError(previous);
			writer.Dispose();
		}
	}

	/// <summary>A fact that runs only on Windows, for the System.Drawing conveniences.</summary>
	sealed class WindowsFactAttribute : FactAttribute {
		public WindowsFactAttribute() {
			if (!OperatingSystem.IsWindows()) Skip = "Windows only";
		}
	}

	/// <summary>Small images and icons for the tests to work on.</summary>
	static class Images {
		/// <summary>A square image filled with one colour.</summary>
		public static ArgbImage Solid(int size, Color colour) {
			var image = new ArgbImage(size, size);
			Array.Fill(image.Pixels, colour.ToArgb());
			return image;
		}

		/// <summary>Writes a solid PNG into the folder and returns its path.</summary>
		public static string WritePng(TempDir dir, string name, int size, Color colour) {
			string path = dir.At(name);
			File.WriteAllBytes(path, Solid(size, colour).GetPngData());
			return path;
		}

		/// <summary>The first frame of an icon or cursor file, decoded.</summary>
		public static ArgbImage FirstFrame(string path) => IconReader.Read(path).Frames[0].Decode();

		/// <summary>The bytes of the icon file <paramref name="icon"/> would write.</summary>
		public static byte[] Bytes(IconBuilder icon) {
			using var stream = new MemoryStream();
			using (var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true)) {
				icon.Write(writer);
			}
			return stream.ToArray();
		}

		/// <summary>The bytes of the animated cursor file <paramref name="animation"/> would write.</summary>
		public static byte[] Bytes(AnimatedCursorBuilder animation) {
			using var stream = new MemoryStream();
			using (var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true)) {
				animation.Write(writer);
			}
			return stream.ToArray();
		}

		/// <summary>A one-frame 16 px cursor file with its hotspot at the top-left.</summary>
		public static byte[] Cursor(Color colour) {
			var art = Solid(16, colour);
			var cursor = new IconBuilder(IconBuilder.IconType.CUR);
			cursor.Add(16, art.GetBmpData(), 0, 0);
			return Bytes(cursor);
		}
	}

	/// <summary>Reads RIFF chunks, enough to check an animated cursor's structure.</summary>
	static class Riff {
		/// <summary>The chunks from <paramref name="start"/> on: after "RIFF", the size and the form type, or after a LIST's type.</summary>
		public static List<(string Id, byte[] Data)> Chunks(byte[] data, int start) {
			var chunks = new List<(string Id, byte[] Data)>();
			for (int p = start; p + 8 <= data.Length;) {
				string id = Encoding.ASCII.GetString(data, p, 4);
				int length = BitConverter.ToInt32(data, p + 4);
				chunks.Add((id, data[(p + 8)..(p + 8 + length)]));
				p += 8 + length + length % 2;
			}
			return chunks;
		}

		/// <summary>The chunks of an ACON file, checking its RIFF header on the way.</summary>
		public static List<(string Id, byte[] Data)> Animation(byte[] file) {
			Assert.Equal("RIFF", Encoding.ASCII.GetString(file, 0, 4));
			Assert.Equal(file.Length - 8, BitConverter.ToInt32(file, 4));
			Assert.Equal("ACON", Encoding.ASCII.GetString(file, 8, 4));
			return Chunks(file, 12);
		}

		/// <summary>The data of the one chunk with this id.</summary>
		public static byte[] Data(List<(string Id, byte[] Data)> chunks, string id) => chunks.Single(c => c.Id == id).Data;

		public static int[] Dwords(byte[] data) => Enumerable.Range(0, data.Length / 4).Select(i => BitConverter.ToInt32(data, i * 4)).ToArray();
	}
}
