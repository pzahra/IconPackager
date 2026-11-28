# Plan: cross-platform rendering

## Decision

Make IconPackager render on Linux and macOS, not only Windows, so that a multi-platform project gets a
convenience rather than a constraint. The approach, chosen 2026-09-19, is **two rendering backends behind
one interface**:

- **Windows** keeps System.Drawing (GDI+) and Svg.NET, so its output stays byte-for-byte what it is today.
- **Linux and macOS** use SkiaSharp for raster work and Svg.Skia for SVG.

The backend is chosen once at start-up from `RuntimeInformation.IsOSPlatform`. Both backends are compiled
into the assemblies and shipped together; nothing is conditioned out per RID at build time, so one package
runs everywhere.

This is deliberately not scheduled yet. It is written down now so the code stays shaped for it. IcoNet
already multi-targets `netstandard2.1` for exactly this reason: the library must not bake in a Windows-only
type.

## Why an interface, not a port

Every pixel touches System.Drawing today, in seven places:

| File | System.Drawing use |
| --- | --- |
| `IcoNet/BitmapExt.cs` | Load, resize, crop, PNG encode, `LockBits` pixel access, the DIB/mask/palette encode |
| `IcoNet/IconReader.cs` | Decode a frame to a `Bitmap` via `LockBits`; PNG frame via `Image.FromStream` |
| `IconPackager/Artwork.cs` | `LockBits` passes to apply the colour keys, and `Fit` (crop + scale) |
| `IconPackager/FrameLoader.cs` | `Image.FromFile`, crop, fit |
| `IconPackager/SvgRenderer.cs` | Svg.NET, which itself renders through System.Drawing |
| `IconPackager/Montage.cs` | `Graphics` drawing: checkerboard, frames, labels |
| `IconPackager/IconInspector.cs` | Decodes through `IconReader`, saves PNGs |

Most of the hard logic is already backend-neutral: the DIB header, the AND mask, the 1-bit luminance
threshold, the median-cut palette and the nearest-colour mapping all operate on raw ARGB arrays. Only the
pixels in and out, the resize/crop/compose, the text drawing and the SVG render are System.Drawing-bound.
So the port is an abstraction over those operations, not a rewrite of the encoder.

## The seam

Introduce a small imaging abstraction in IcoNet (so both the library and the tool share it):

```csharp
interface IImage : IDisposable {
    int Width { get; }
    int Height { get; }
    int[] GetArgb();                       // row-major ARGB, top row first
}

interface IImageBackend {
    IImage Load(string path);              // raster file
    IImage Decode(byte[] png);
    IImage FromArgb(int[] pixels, int width, int height);
    IImage Resize(IImage src, int width, int height);   // high-quality
    IImage Crop(IImage src, Rectangle rect);
    IImage Compose(int width, int height, Action<ICanvas> draw); // for Fit and the montage
    byte[] EncodePng(IImage image);
}
```

`ICanvas` needs only what the montage and `Fit` use: fill a rectangle, draw an image into a rectangle, and
draw a text label. Everything else in `BitmapExt`/`IconReader` stays as array math on `GetArgb()`.

The public API of IcoNet changes: `GetBmpData(this Bitmap ...)` and `IconReader.Frame.ToBitmap()` return
or take `IImage` instead of `System.Drawing.Bitmap`. That is a breaking change, but IcoNet is unpublished
at `0.1.0`, so now is the time. A `System.Drawing` extension (`bmp.ToImage()` / `image.ToBitmap()`) can be
offered from the Windows backend for callers who still hold a `Bitmap`.

## SVG is the hard part

`SvgRenderer` does more than render: it finds an element by id or Inkscape label, hides its siblings, makes
its parent layers visible, and reframes the viewBox to the element's bounds. That logic is written against
Svg.NET's object model, and Svg.Skia is a different engine with its own DOM, so it cannot be reused as-is.

Two options, in order of preference:

1. **Do the isolation at the XML level, once, before either renderer.** Load the SVG with `System.Xml`,
   find the element (id, then `inkscape:label`), set `display:none` on everything else, force the ancestor
   layers visible, and hand the resulting SVG string to whichever renderer. This unifies the isolation and
   leaves each backend to do nothing but render a prepared SVG. The catch is reframing: the viewBox must be
   set to the element's bounds, and bounds still need a renderer to measure (GDI+ for Svg.NET, `SKPicture.CullRect`
   for Skia). So bounds stay backend-specific even though isolation does not.
2. **Reimplement the isolation twice**, against each engine's model. More code and more drift; avoid.

Expect non-Windows SVG output to differ slightly from Windows, because Skia and GDI+ rasterize
antialiasing and gradients differently. That is acceptable for icons; note it, and do not assert
byte-equality across platforms in tests.

## Dependencies and packaging

- Add `SkiaSharp` and `Svg.Skia` (both MIT/BSD) to IcoNet and the tool. Keep `System.Drawing.Common` and
  `Svg` for the Windows backend.
- SkiaSharp carries native binaries per RID. The tool is published once and shipped twice: under
  `tools/net10.0/` in the `PatTech.IcoNet.Pipeline` package, where the build step runs it on the consumer's
  machine, which may now be any OS, and as the zip on each `tool/` GitHub release. So the publish must include
  Skia's native assets for win/linux/osx on x64 and arm64. This grows both; measure it. The zip's
  `IconPackager.exe` launcher is Windows-only, but `dotnet IconPackager.dll` runs anywhere, so one
  framework-dependent zip can still serve every OS.
- `PatTech.IcoNet.Builder` consumers on `netstandard2.1` now pull SkiaSharp transitively even on Windows.
  Acceptable, but worth a note in the README.

## Testing

- This cannot be validated from a Windows dev box. Add a CI matrix (windows-latest, ubuntu-latest,
  macos-latest) that runs the suite and builds a sample icon on each.
- The existing tests build `System.Drawing` bitmaps directly (`Images.Solid`). Rework them to go through
  the backend so they run on every OS, and keep the byte-layout assertions (those are platform-independent).
- Add a golden-image test per backend with a tolerance, not exact equality, for the rendered pixels.

## Suggested order (each step keeps Windows green)

1. Add the `IImage`/`IImageBackend` abstraction and a Windows backend that wraps today's code. Move
   `BitmapExt`, `Artwork`, `FrameLoader`, `Montage`, `IconReader`, `IconInspector` onto it. No behaviour
   change; tests stay green. This is the bulk of the work and is safe to do first.
2. Change IcoNet's public surface to `IImage`, with the `System.Drawing` convenience extensions.
3. Add the Skia backend for raster and the montage.
4. Add the XML-level SVG isolation and the Skia SVG path.
5. Select the backend at start-up; add the CI matrix; drop the Windows-only notes from the README and the
   `IP0001` off-Windows error, and replace the TODO in `FrameLoader.cs`.

## Open questions

- Ship one package that carries every RID's Skia natives, or a `dotnet tool` variant per RID? The build
  step needs the natives on the consumer's machine, so the fat package is the simple answer.
- Keep the two-backend split forever, or drop System.Drawing once Skia output is trusted on Windows too?
  Starting with both is lower risk; revisit once the Skia path has real mileage.
