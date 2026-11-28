# IcoNet Builder

Windows icons, cursors and animated cursors, from frames you render yourself.

`IconBuilder` writes `.ico` and `.cur` files, `AnimatedCursorBuilder` writes `.ani` files, and `IconReader` reads
icons and cursors back into their frames. It is the library behind the
[PatTech.IcoNet.Pipeline](https://www.nuget.org/packages/PatTech.IcoNet.Pipeline) build step, for applications
that produce icons at run time or in tools of their own. It targets .NET Standard 2.1 and .NET 10, runs on
every platform, and its namespace is `PatTech.IcoNet`.

## Write an icon

You supply each frame as encoded bytes. Frames below 256 px go in as bitmaps with a transparency mask
(`GetBmpData`, at 32 bits or at 1, 4, 8 or 24 with an optional colour whose pixels invert the screen), and
the 256 px frame goes in as a PNG (`GetPngData`). The builder reads each frame's depth and palette from the
data itself.

```csharp
using System.IO;
using PatTech.IcoNet;

var icon = new IconBuilder();
foreach (var size in new[] { 16, 32, 48 }) {
    var frame = ArgbImage.FromPng(File.ReadAllBytes($"logo-{size}.png"));
    icon.Add(size, frame.GetBmpData());
}
icon.Add(256, File.ReadAllBytes("logo-256.png"));

using var writer = new BinaryWriter(File.Create("app.ico"));
icon.Write(writer);
```

An `ArgbImage` holds a frame's pixels: fill it from whatever imaging library you use, or read a PNG with
`ArgbImage.FromPng`. The library does not resize, so bring each frame at its size. On Windows the
System.Drawing members of `BitmapExt` take a `Bitmap` directly, with `ToArgbImage` and `ToBitmap` between the
two, and a GDI+ `Resize` and `Crop`.

Frames are written in the order they are added. Sizes run from 1 to 256 pixels, and one file holds at most
32 frames.

## Write a cursor and an animated cursor

A cursor is the same builder made with `IconBuilder.IconType.CUR`, whose frames each take a hotspot in that
frame's pixels. An animated cursor is a run of complete cursors: add each one once as a frame, then the steps
that show it, each for its own time in jiffies of 1/60 s if it needs one. Each step keeps its cursor's
hotspot, so the point can move from step to step.

```csharp
byte[] Cursor(ArgbImage art, int hotX, int hotY) {
    var cursor = new IconBuilder(IconBuilder.IconType.CUR);
    cursor.Add(32, art.GetBmpData(), hotX, hotY);
    using var stream = new MemoryStream();
    using (var writer = new BinaryWriter(stream)) cursor.Write(writer);
    return stream.ToArray();
}

var spinner = new AnimatedCursorBuilder { DefaultRate = 10 };
int up = spinner.AddFrame(Cursor(upArt, 16, 2));
int right = spinner.AddFrame(Cursor(rightArt, 29, 16));
spinner.AddStep(up);
spinner.AddStep(right, rate: 20);
spinner.AddStep(up);

using var aniWriter = new BinaryWriter(File.Create("spinner.ani"));
spinner.Write(aniWriter);
```

## Read an icon or cursor

`IconReader.Read` takes a path, a stream or the bytes, and lists the frames in directory order, each with its
size, depth and encoded data. `Decode` turns a frame into an `ArgbImage` the way Windows draws it,
honouring the palette and the mask; pixels that would invert the screen are left transparent or painted a
colour you choose.

```csharp
foreach (var frame in IconReader.Read("app.ico").Frames) {
    File.WriteAllBytes($"app.{frame.Width}-{frame.BitCount}.png", frame.Decode().GetPngData());
}
```

## Platforms

Everything runs on every platform, PNG included through the public-domain stb ports, except the members of
`BitmapExt` that take or make a System.Drawing `Bitmap`, which run on Windows only.

Every public member carries XML documentation, so IntelliSense describes it.

## More

- [PatTech.IcoNet.Pipeline](https://www.nuget.org/packages/PatTech.IcoNet.Pipeline): build icons from PNG,
  BMP and SVG artwork as part of your project's build, described by an `icons.ini`, with no code at all.
- Source and issues: [github.com/pzahra/IconPackager](https://github.com/pzahra/IconPackager).
