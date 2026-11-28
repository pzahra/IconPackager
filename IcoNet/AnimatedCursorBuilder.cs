using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace PatTech.IcoNet {
	/// <summary>
	/// Assembles a Windows animated cursor (<c>.ani</c>) from complete cursor files and writes it to a stream.
	/// </summary>
	/// <remarks>
	/// An animated cursor is a RIFF <c>ACON</c> file: a header, then each frame as a complete <c>.cur</c>. A frame may
	/// hold several sizes, each with its own hotspot, and Windows plays the size that suits the pointer. Add the frames
	/// with <see cref="AddFrame"/>, then the steps that show them with <see cref="AddStep"/>. A step may reuse a frame
	/// and may set its own rate; the sequence and the per-step rates are written only when the steps need them.
	/// </remarks>
	public sealed class AnimatedCursorBuilder {
		/// <summary>How long a step shows when it does not set its own rate, in jiffies of 1/60 s. 10 by default.</summary>
		/// <exception cref="ArgumentOutOfRangeException">The value is less than 1.</exception>
		public int DefaultRate {
			get => defaultRate;
			set {
				if (value < 1) throw new ArgumentOutOfRangeException(nameof(value), "A rate is at least one jiffy");
				defaultRate = value;
			}
		}

		/// <summary>Number of frames added so far.</summary>
		public int FrameCount => frames.Count;

		/// <summary>Number of steps added so far.</summary>
		public int StepCount => steps.Count;

		private int defaultRate = 10;
		private readonly List<byte[]> frames = new List<byte[]>();
		private readonly List<(int Frame, int? Rate)> steps = new List<(int Frame, int? Rate)>();

		/// <summary>Adds a frame and returns its index, for <see cref="AddStep"/>. A frame that no step shows is still written.</summary>
		/// <param name="cursor">A complete cursor file, such as <see cref="IconBuilder"/> writes for <see cref="IconBuilder.IconType.CUR"/>. It is copied.</param>
		/// <exception cref="ArgumentNullException"><paramref name="cursor"/> is null.</exception>
		/// <exception cref="ArgumentException"><paramref name="cursor"/> is not a cursor file, or is shorter than its own directory.</exception>
		public int AddFrame(byte[] cursor) {
			if (cursor == null) throw new ArgumentNullException(nameof(cursor));
			if (cursor.Length < 6 + 16 || BitConverter.ToInt16(cursor, 0) != 0
				|| BitConverter.ToInt16(cursor, 2) != (short)IconBuilder.IconType.CUR || BitConverter.ToUInt16(cursor, 4) == 0
				|| cursor.Length < 6 + BitConverter.ToUInt16(cursor, 4) * 16) {
				throw new ArgumentException("Frame is not a cursor file", nameof(cursor));
			}
			// A copy, so that a caller reusing its array afterwards does not change the file.
			frames.Add((byte[])cursor.Clone());
			return frames.Count - 1;
		}

		/// <summary>Adds a step that shows a frame, for its own rate or, when that is null, the <see cref="DefaultRate"/>.</summary>
		/// <param name="frame">The index <see cref="AddFrame"/> returned.</param>
		/// <param name="rate">How long the step shows, in jiffies of 1/60 s, or null for the default.</param>
		/// <exception cref="ArgumentOutOfRangeException"><paramref name="frame"/> is not a frame, or <paramref name="rate"/> is less than 1.</exception>
		public void AddStep(int frame, int? rate = null) {
			if (frame < 0 || frame >= frames.Count) throw new ArgumentOutOfRangeException(nameof(frame), "No such frame");
			if (rate.HasValue && rate.Value < 1) throw new ArgumentOutOfRangeException(nameof(rate), "A rate is at least one jiffy");
			steps.Add((frame, rate));
		}

		/// <summary>Writes the complete animated cursor file.</summary>
		/// <param name="writer">Destination, positioned where the file should begin.</param>
		/// <exception cref="InvalidOperationException">No step has been added.</exception>
		public void Write(BinaryWriter writer) {
			if (steps.Count == 0) throw new InvalidOperationException("An animated cursor needs at least one step");

			// A sequence is needed unless the steps show each frame once, in order; per-step rates only when one differs.
			bool sequenced = steps.Count != frames.Count;
			for (int i = 0; !sequenced && i < steps.Count; ++i) sequenced = steps[i].Frame != i;
			bool timed = false;
			foreach (var step in steps) timed |= step.Rate.HasValue && step.Rate.Value != defaultRate;

			using var body = new MemoryStream();
			using (var w = new BinaryWriter(body, Encoding.ASCII, true)) {
				w.Write(Encoding.ASCII.GetBytes("ACON"));
				WriteChunk(w, "anih", Header(sequenced));
				if (timed) WriteChunk(w, "rate", Dwords(step => step.Rate ?? defaultRate));
				if (sequenced) WriteChunk(w, "seq ", Dwords(step => step.Frame));
				WriteChunk(w, "LIST", FrameList());
			}
			WriteChunk(writer, "RIFF", body.ToArray());
		}

		/// <summary>
		/// The ANIHEADER: size, frame and step counts, four size fields left 0 because each frame carries its own,
		/// the default rate, and the flags. AF_ICON (1) says the frames are icon data; AF_SEQUENCE (2) that a seq chunk follows.
		/// </summary>
		private byte[] Header(bool sequenced) {
			using var header = new MemoryStream();
			using (var w = new BinaryWriter(header)) {
				w.Write(36);
				w.Write(frames.Count);
				w.Write(steps.Count);
				w.Write(0); // width
				w.Write(0); // height
				w.Write(0); // bit count
				w.Write(0); // planes
				w.Write(defaultRate);
				w.Write(1 | (sequenced ? 2 : 0));
			}
			return header.ToArray();
		}

		private byte[] Dwords(Func<(int Frame, int? Rate), int> value) {
			var bytes = new byte[steps.Count * 4];
			for (int i = 0; i < steps.Count; ++i) BitConverter.GetBytes(value(steps[i])).CopyTo(bytes, i * 4);
			return bytes;
		}

		private byte[] FrameList() {
			using var list = new MemoryStream();
			using (var w = new BinaryWriter(list)) {
				w.Write(Encoding.ASCII.GetBytes("fram"));
				foreach (var frame in frames) WriteChunk(w, "icon", frame);
			}
			return list.ToArray();
		}

		/// <summary>A RIFF chunk: a four-character id, the data length, the data, and a pad byte to an even length.</summary>
		private static void WriteChunk(BinaryWriter writer, string id, byte[] data) {
			writer.Write(Encoding.ASCII.GetBytes(id));
			writer.Write(data.Length);
			writer.Write(data);
			if (data.Length % 2 == 1) writer.Write((byte)0);
		}
	}
}
