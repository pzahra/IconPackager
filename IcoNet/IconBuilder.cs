using System;
using System.Collections.Generic;
using System.IO;

namespace PatTech.IcoNet {
	/// <summary>
	/// Assembles a Windows icon (<c>.ico</c>) or cursor (<c>.cur</c>) from pre-encoded frames and writes it to a stream.
	/// </summary>
	/// <remarks>
	/// Add one frame per size with <see cref="Add(int, byte[])"/> for an icon, or <see cref="Add(int, byte[], int, int)"/>
	/// with its hotspot for a cursor, then call <see cref="Write"/>. Frames are written in the order they were added. A frame is either a complete PNG file (the convention for 256 px frames) or a
	/// device-independent bitmap with an AND mask, as produced by <see cref="BitmapExt.GetBmpData(System.Drawing.Bitmap, int)"/>;
	/// the directory entry's depth and palette size are read from the frame itself. A cursor is built by passing
	/// <see cref="IconType.CUR"/> to the constructor and adding frames with a hotspot.
	/// </remarks>
	public class IconBuilder {
		/// <summary>
		/// The most frames one icon may hold. The file format allows far more, up to 65535, but no real icon
		/// comes close, so this guards against a runaway caller rather than the format.
		/// </summary>
		public const int MaxFrames = 32;

		/// <summary>Number of frames added so far, at most <see cref="MaxFrames"/>. Written to the directory as a 16-bit count.</summary>
		public ushort ImageCount => (ushort)images.Count;

		private readonly List<IconEntry> images = new List<IconEntry>();

		/// <summary>Whether this assembles an icon or a cursor, which decides the header type and the directory entries.</summary>
		public IconType Type { get; }

		/// <summary>Creates a builder for an icon.</summary>
		public IconBuilder() : this(IconType.ICO) { }

		/// <summary>Creates a builder for an icon, or for a cursor when <paramref name="type"/> is <see cref="IconType.CUR"/>.</summary>
		public IconBuilder(IconType type) {
			Type = type;
		}

		/// <summary>Adds a square icon frame.</summary>
		/// <param name="size">Width and height in pixels, from 1 to 256.</param>
		/// <param name="data">The encoded frame: a PNG file, or a DIB from <see cref="BitmapExt.GetBmpData(System.Drawing.Bitmap, int)"/>, of <paramref name="size"/> pixels.</param>
		/// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is outside 1 to 256.</exception>
		/// <exception cref="ArgumentException"><paramref name="data"/> is neither a PNG file nor a DIB, or is not <paramref name="size"/> pixels square.</exception>
		/// <exception cref="InvalidOperationException">This builds a cursor, whose frames need a hotspot, or the icon already holds <see cref="MaxFrames"/> frames.</exception>
		public void Add(int size, byte[] data) {
			if (Type == IconType.CUR) throw new InvalidOperationException("A cursor frame needs a hotspot; use the Add overload that takes one");
			AddFrame(size, data, 0, 0);
		}

		/// <summary>Adds a square cursor frame with its hotspot, in pixels of the frame.</summary>
		/// <param name="size">Width and height in pixels, from 1 to 256.</param>
		/// <param name="data">The encoded frame, of <paramref name="size"/> pixels.</param>
		/// <param name="hotspotX">Hotspot X, from 0 to <paramref name="size"/> minus 1.</param>
		/// <param name="hotspotY">Hotspot Y, from 0 to <paramref name="size"/> minus 1.</param>
		/// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is outside 1 to 256, or a hotspot lies outside the frame.</exception>
		/// <exception cref="ArgumentException"><paramref name="data"/> is neither a PNG file nor a DIB, or is not <paramref name="size"/> pixels square.</exception>
		/// <exception cref="InvalidOperationException">This builds an icon, which has no hotspot, or the cursor already holds <see cref="MaxFrames"/> frames.</exception>
		public void Add(int size, byte[] data, int hotspotX, int hotspotY) {
			if (Type != IconType.CUR) throw new InvalidOperationException("An icon frame has no hotspot; build a cursor to give one");
			AddFrame(size, data, hotspotX, hotspotY);
		}

		private void AddFrame(int size, byte[] data, int hotspotX, int hotspotY) {
			if (size < 1 || size > 256) throw new ArgumentOutOfRangeException(nameof(size), "Size must be between 1 and 256");
			if (images.Count == MaxFrames) throw new InvalidOperationException($"An icon holds at most {MaxFrames} frames");
			if (hotspotX < 0 || hotspotX >= size) throw new ArgumentOutOfRangeException(nameof(hotspotX), "Hotspot must lie within the frame");
			if (hotspotY < 0 || hotspotY >= size) throw new ArgumentOutOfRangeException(nameof(hotspotY), "Hotspot must lie within the frame");
			byte stored = size == 256 ? (byte)0 : (byte)size;
			images.Add(new IconEntry(this, stored, data, (short)hotspotX, (short)hotspotY));
		}
		/// <summary>Position of <paramref name="icon"/> in the directory, or -1 if it does not belong to this icon.</summary>
		public int IndexOf(IconEntry icon) => images.IndexOf(icon);
		/// <summary>The frame at <paramref name="index"/>, in the order the frames were added.</summary>
		public IconEntry this[int index] => images[index];

		/// <summary>Writes the complete icon file: header, directory, then each frame's data.</summary>
		/// <param name="writer">Destination, positioned where the file should begin.</param>
		public void Write(BinaryWriter writer) {
			writer.Write((short)0);
			writer.Write((short)Type);
			writer.Write(ImageCount);
			foreach (var icon in images) {
				icon.WriteEntry(writer);
			}
			foreach (var icon in images) {
				icon.WriteData(writer);
			}
		}

		/// <summary>Resource type recorded in the file header.</summary>
		public enum IconType : short {
			/// <summary>An icon.</summary>
			ICO = 1,
			/// <summary>A cursor, whose directory records a hotspot per frame in place of the colour planes and depth.</summary>
			CUR = 2,
		}

		/// <summary>One frame of an icon together with its directory entry.</summary>
		public class IconEntry {
			/// <summary>Width in pixels as stored in the directory, where 0 stands for 256.</summary>
			public byte Width => size;
			/// <summary>Height in pixels as stored in the directory, where 0 stands for 256.</summary>
			public byte Height => size;
			/// <summary>Bits per pixel recorded in the directory: 32 for a PNG frame, otherwise the DIB's depth.</summary>
			public short BitCount { get; }
			/// <summary>Palette size recorded in the directory: 2 or 16 for 1- and 4-bit frames, otherwise 0.</summary>
			public byte ColorCount { get; }
			/// <summary>Length of the frame data in bytes.</summary>
			public int Length => data.Length;
			/// <summary>Byte offset of the frame data from the start of the file, given the frames added so far.</summary>
			public int Offset {
				get {
					int index = directory.IndexOf(this);
					int dataLength = 0;
					for (int i = 0; i < index; ++i) {
						dataLength += directory[i].Length;
					}
					return 6 + directory.ImageCount * 16 + dataLength;
				}
			}

			/// <summary>Cursor hotspot X in pixels, written in place of the colour planes for a cursor frame.</summary>
			public short HotspotX { get; }
			/// <summary>Cursor hotspot Y in pixels, written in place of the bit count for a cursor frame.</summary>
			public short HotspotY { get; }

			private readonly IconBuilder directory;
			private readonly byte size;
			private readonly byte[] data;

			/// <summary>An entry with no hotspot, for an icon.</summary>
			public IconEntry(IconBuilder owner, byte size, byte[] data) : this(owner, size, data, 0, 0) { }

			/// <summary>Creates an entry owned by <paramref name="owner"/>. Normally reached through <see cref="IconBuilder.Add(int, byte[], int, int)"/>.</summary>
			/// <param name="owner">The icon the entry belongs to; used to compute <see cref="Offset"/>.</param>
			/// <param name="size">Width and height in pixels, with 0 standing for 256.</param>
			/// <param name="data">The encoded frame, a PNG file or a DIB.</param>
			/// <param name="hotspotX">Cursor hotspot X, inside the frame; written only for a cursor.</param>
			/// <param name="hotspotY">Cursor hotspot Y, inside the frame; written only for a cursor.</param>
			/// <exception cref="ArgumentOutOfRangeException">A hotspot lies outside the frame.</exception>
			/// <exception cref="ArgumentException"><paramref name="data"/> is neither a PNG file nor a DIB, or is not <paramref name="size"/> pixels square.</exception>
			public IconEntry(IconBuilder owner, byte size, byte[] data, short hotspotX, short hotspotY) {
				directory = owner;
				this.size = size;
				this.data = data;
				int pixels = size == 0 ? 256 : size;
				if (hotspotX < 0 || hotspotX >= pixels) throw new ArgumentOutOfRangeException(nameof(hotspotX), "Hotspot must lie within the frame");
				if (hotspotY < 0 || hotspotY >= pixels) throw new ArgumentOutOfRangeException(nameof(hotspotY), "Hotspot must lie within the frame");
				HotspotX = hotspotX;
				HotspotY = hotspotY;
				if (IsPng(data)) {
					CheckPng(data, pixels);
					BitCount = 32;
				}
				else {
					BitCount = CheckDib(data, pixels);
					ColorCount = BitCount < 8 ? (byte)(1 << BitCount) : (byte)0; // 256 does not fit a byte, so 8-bit frames record 0
				}
			}

			private static bool IsPng(byte[] data) =>
				data.Length >= 8 && data[0] == 0x89 && data[1] == 0x50 && data[2] == 0x4E && data[3] == 0x47
					&& data[4] == 0x0D && data[5] == 0x0A && data[6] == 0x1A && data[7] == 0x0A;

			/// <summary>A PNG file opens with an IHDR chunk; its dimensions must be the frame's.</summary>
			private static void CheckPng(byte[] data, int pixels) {
				if (data.Length < 24 || data[12] != 'I' || data[13] != 'H' || data[14] != 'D' || data[15] != 'R') {
					throw new ArgumentException("PNG frame has no IHDR chunk", nameof(data));
				}
				int width = data[16] << 24 | data[17] << 16 | data[18] << 8 | data[19];
				int height = data[20] << 24 | data[21] << 16 | data[22] << 8 | data[23];
				if (width != pixels || height != pixels) {
					throw new ArgumentException($"PNG frame is {width}x{height}, not {pixels}x{pixels}", nameof(data));
				}
			}

			/// <summary>
			/// A DIB frame carries a BITMAPINFOHEADER whose height covers the pixel rows and the mask, at one
			/// of the icon depths, followed by enough data for both. Returns the depth.
			/// </summary>
			private static short CheckDib(byte[] data, int pixels) {
				if (data.Length < 40 || BitConverter.ToInt32(data, 0) != 40) {
					throw new ArgumentException("Frame data is neither a PNG file nor a DIB with a BITMAPINFOHEADER", nameof(data));
				}
				int width = BitConverter.ToInt32(data, 4), height = BitConverter.ToInt32(data, 8);
				short bitCount = BitConverter.ToInt16(data, 14);
				if (width != pixels || height != 2 * pixels) {
					throw new ArgumentException($"DIB frame is {width}x{height / 2}, not {pixels}x{pixels}", nameof(data));
				}
				if (bitCount != 1 && bitCount != 4 && bitCount != 8 && bitCount != 24 && bitCount != 32) {
					throw new ArgumentException($"DIB frame is {bitCount} bits per pixel; icons take 1, 4, 8, 24 or 32", nameof(data));
				}
				int coloursUsed = BitConverter.ToInt32(data, 32);
				int palette = bitCount > 8 ? 0 : coloursUsed > 0 ? Math.Min(coloursUsed, 1 << bitCount) : 1 << bitCount;
				int rows = ((width * bitCount + 31) / 32 * 4 + (width + 31) / 32 * 4) * pixels;
				if (data.Length < 40 + palette * 4 + rows) {
					throw new ArgumentException("DIB frame is shorter than its pixel rows and mask", nameof(data));
				}
				return bitCount;
			}

			internal void WriteEntry(BinaryWriter writer) {
				writer.Write(Width);
				writer.Write(Height);
				writer.Write(ColorCount);
				writer.Write((byte)0); // reserved
				if (directory.Type == IconType.CUR) {
					writer.Write(HotspotX); // a cursor records the hotspot where an icon records
					writer.Write(HotspotY); // the colour planes and bit count
				}
				else {
					writer.Write((short)1); // colour planes
					writer.Write(BitCount);
				}
				writer.Write(Length);
				writer.Write(Offset);
			}

			internal void WriteData(BinaryWriter writer) {
				writer.Write(data);
			}
		}
	}
}
