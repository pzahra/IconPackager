# IconPackager

[![Build](https://github.com/pzahra/IconPackager/actions/workflows/build.yml/badge.svg)](https://github.com/pzahra/IconPackager/actions/workflows/build.yml)
[![PatTech.IcoNet.Pipeline](https://img.shields.io/nuget/v/PatTech.IcoNet.Pipeline?label=PatTech.IcoNet.Pipeline)](https://www.nuget.org/packages/PatTech.IcoNet.Pipeline)
[![PatTech.IcoNet.Builder](https://img.shields.io/nuget/v/PatTech.IcoNet.Builder?label=PatTech.IcoNet.Builder)](https://www.nuget.org/packages/PatTech.IcoNet.Builder)

IconPackager turns PNG, BMP and SVG artwork into multi-resolution Windows icons (`.ico`), cursors (`.cur`)
and animated cursors (`.ani`) at whatever sizes you ask for, driven by a short text project file so that it
can run unattended in a CI/CD pipeline. It exists to replace the aged icon tooling that stopped at
16-colour favicons: modern icons need frames from 16 to 256 pixels with full alpha, and rebuilding them by
hand every time the artwork changes does not scale. You list the frames each icon needs and where the
artwork comes from; the tool renders every frame and packs them into one file. An SVG can supply a single
named element, so one Inkscape drawing can hold the artwork for several icons.

It ships as two NuGet packages, released apart, and as a zipped command-line tool on the GitHub releases:

| Package                   | Kind                                  | Purpose                                                                                   |
| ------------------------- | ------------------------------------- | ----------------------------------------------------------------------------------------- |
| `PatTech.IcoNet.Pipeline` | Build step                            | Builds the icons and cursors named in `icons.ini` before your project compiles. Carries the tool; adds no assembly to your project and copies nothing to its output. |
| `PatTech.IcoNet.Builder`  | .NET Standard 2.1 and .NET 10 library | Assembles `.ico`, `.cur` and `.ani` files from encoded frames, for applications that produce icons themselves. |

Most projects want only the first. The second is there for tools that write icons of their own.

## Status

Active development. Windows only, because rendering uses System.Drawing.

Working today:

- Frames from raster images (`.png`, `.bmp` and anything else System.Drawing opens), resized to each frame size.
- Frames from `.svg` files: the whole page, one element chosen by id or Inkscape label (`use`), or a region of the page (`snip`).
- 256 px frames stored PNG-compressed; smaller frames stored as bitmaps with a transparency mask at 1-bit
  black and white (`bw`), 8-bit palette (`pal`), 24-bit RGB (`rgb`) or 32-bit ARGB (`true`).
- Single PNG images at any frame size from the same sources, for NuGet package icons and the like.
- Windows cursors (`.cur`) from the same frames, with a hotspot for the whole cursor (`hot=x,y`) or for each frame.
- Animated cursors (`.ani`) assembled from those cursors, with a rate per step and frames reused across steps.
- Outputs rebuilt only when the artwork or the project file changed, or on every run, or skipped (`output=`).
- Colour keys for legacy artwork: a transparent colour (`mask`) and a screen-inverting colour (`invert`),
  with the classic magenta and teal defaults for images that have no alpha channel.
- A montage of every frame beside each icon, for checking the result at a glance, and an existing `.ico`
  exploded back into one PNG per frame.

## Requirements

- Windows, on the machine that builds the icons
- .NET 10 SDK. The build step runs on the .NET 10 runtime whatever framework your project targets.
- Visual Studio 2026 or VS Code, if you want an IDE

## Quick start

Add the build step to the project that needs the icon:

```
dotnet add package PatTech.IcoNet.Pipeline
```

Create `icons.ini` anywhere under the project folder, next to your artwork:

```ini
[app.ico]
source=assets
pack=logo.svg|use AppIcon
48-true=logo.svg|use AppIcon
32-true=logo.svg|use AppIcon
16-true=logo.svg|use AppIconSmall
```

Build the project. `app.ico` is written under `obj` before the compiler runs, so the project can embed
it by naming it:

```xml
<PropertyGroup>
  <IconPackagerApplicationIcon>app.ico</IconPackagerApplicationIcon>
</PropertyGroup>
```

Nothing lands in the source tree: the icons are rebuilt whenever the artwork or `icons.ini` changes,
skipped when neither has, and removed by `dotnet clean`.

For a package icon, name a generated PNG the same way. The property sets `PackageIcon` and packs the file,
so the two headline cases are one line each:

```xml
<PropertyGroup>
  <IconPackagerPackageIcon>logo-128.png</IconPackagerPackageIcon>
</PropertyGroup>
```

## The build step

The `PatTech.IcoNet.Pipeline` package is a development dependency: it adds one MSBuild target and nothing else. No
assembly is referenced, nothing is copied to your output folder, and the package does not flow to projects
that reference yours. Before `CoreCompile` in every project that references it, the target:

- builds every file named exactly `icons.ini` under the project folder (not every `.ini`), ignoring `bin`
  and `obj`, into `obj\icons\`;
- reports problems as build errors that name the `icons.ini` line concerned, so they show in the error list
  and jump to the line;
- fails the build when any icon could not be built in full. An icon whose remaining frames rendered is
  still written, but it is rebuilt and the error repeated on every build until it is fixed.

Design-time builds in the IDE skip the step. Besides the tool's own `IP1xxx` errors, the build step reports
`IP0001` when it runs off Windows and `IP0002` when the tool exits with a failure.

| In the project file                                                  | Effect                                                            |
| -------------------------------------------------------------------- | ----------------------------------------------------------------- |
| `<EnableDefaultIconProjects>false</EnableDefaultIconProjects>`       | Stop picking up `icons.ini` files automatically.                  |
| `<IconProject Include="art\tray.ini" />`                             | Build this project file as well, or instead.                      |
| `<IconPackagerApplicationIcon>app.ico</IconPackagerApplicationIcon>` | Embed this icon, from the output folder, as the application icon. |
| `<IconPackagerPackageIcon>logo-128.png</IconPackagerPackageIcon>`    | Set `PackageIcon` to this generated PNG and pack it.             |
| `<IconPackagerEmbeddedResource>app.ico</IconPackagerEmbeddedResource>` | Embed this icon as a managed resource, named by its file, for code that loads a multi-frame icon (WinForms `Form.Icon`). |
| `<IconPackagerSections>a.ico;b.ico</IconPackagerSections>`          | Build only these sections of the project file(s); omit for all.  |
| `<IconPackagerOutputDir>$(MSBuildProjectDirectory)\icons\</IconPackagerOutputDir>` | Write the icons somewhere else.                     |
| `<IconPackagerMontage>true</IconPackagerMontage>`                   | Also write a montage of every frame beside each icon (off by default). |

`IconPackagerOutputDir` is set by the package's targets, after the project file has been read, so a
project can use it inside a target or in a `Directory.Build.targets`, for a `Content` or `EmbeddedResource`
item say, but not in its own body. That is why the application icon and the package icon have properties of
their own. The default, `obj\icons\`, is independent of the configuration and the target framework, so it
resolves the same in the outer build where `dotnet pack` collects files, and a multi-targeting package icon
works without pinning the path.

When one `icons.ini` is shared by several projects, `IconPackagerSections` lets each build only the
sections it needs instead of every consumer rendering the whole file.

Rendering uses System.Drawing, so the step only works on Windows and is an error elsewhere. A project
that also builds on Linux or macOS should condition its `IconProject` items and `EnableDefaultIconProjects`
on `$([MSBuild]::IsOSPlatform('Windows'))`, and check in the icon, or condition `ApplicationIcon` the same way.

The tool can also run by hand, for scripts outside MSBuild or for looking inside an icon. Download the zip
from a [release](https://github.com/pzahra/IconPackager/releases), or build this repository, and run:

```
IconPackager [--out <folder>] [--montage] [--explode] [--section <name>] <icons.ini | app.ico | app.cur> ...
```

Project files are built, with their outputs next to them or in the `--out` folder. `--section <name>`,
which may repeat, builds only the named sections. An `.ico` or `.cur` file is pictured instead: `--montage`
writes `app.montage.png` with every frame on one sheet, `--explode` writes each frame as
`app.<size>-<depth>.png`, and a file named with neither gets both. The montage and explode switches also apply
to the icons and cursors a project file builds. The exit code is 0 only when everything was built, 1 when a project file, frame or
icon failed, 2 when the command line was not understood and 3 when the tool itself failed.

## Project files

A project file has one section per output file: `[name.ico]` for an icon, `[name.cur]` for a cursor,
`[name.ani]` for an animated cursor, or `[name.png]` for a single PNG image such as the 128 px package icon
NuGet recommends. Inside a section:

| Line                   | Meaning                                                                                        |
| ---------------------- | ---------------------------------------------------------------------------------------------- |
| `source=folder`        | Folder the frame files are looked up in, relative to the project file.                         |
| `output=policy`        | When to build the output: `newest` (the default) when it is missing or a source or the project file is newer, `overwrite` every run, `none` skips the section. A cursor an animation names is written at its own name only with an explicit `output=`. |
| `hot=x,y`              | The cursor hotspot, in pixels of the largest frame, scaled to smaller frames. Required for a `.cur` unless every frame has its own `hot`; not allowed elsewhere. |
| `rate=N`               | An animated cursor's default step time, in jiffies of 1/60 s; 10 if omitted. `.ani` only. |
| `frame=name.cur`       | One step of an animated cursor, showing that cursor output of the project; repeat for more steps. `\|rate N` sets the step's own time. `.ani` only. |
| `ingredients=folder`   | Copy an animated cursor's cursors into this folder, inside the output folder, whenever it is built; without it no copies are written. `.ani` only. |
| `pack=frame`           | A 256 px frame, stored PNG-compressed.                                                         |
| `<size>-<depth>=frame` | A frame of that size. Sizes: 16, 20, 24, 32, 40, 48, 64, 128, 256, and 512 for a `.png` output only. Depths: `bw`, `pal`, `rgb`, `true`. |

A frame is a file name followed by options separated by `|`:

| Option   | Example                           | Effect                                                                                 |
| -------- | --------------------------------- | -------------------------------------------------------------------------------------- |
| `use`    | `logo.svg\|use Wordsmith`         | Render only this SVG element, found by id or Inkscape label, scaled to fill the frame. |
| `snip`   | `tray.svg\|snip 15mm,0,12mm,12mm` | Render only this region: x, y, width, height in `mm` (default), `in` or `px`.          |
| `mask`   | `old.bmp\|mask #ff00ff`           | Colour drawn as transparent. Defaults to magenta for artwork without an alpha channel; `none` disables it. |
| `invert` | `old.bmp\|invert #008080`         | Colour drawn as screen-inverting pixels at `bw`, `pal` and `rgb`. Defaults to teal for artwork without an alpha channel; `none` disables it. |
| `overlay`| `app.svg\|use Pool\|overlay Badge 9` | Draw another SVG element over the frame, scaled into a box at a numpad position (7 top-left to 3 bottom-right, 5 centre). An optional percent sets its size; the default is 42, and `5 100` fills the frame. |
| `hot`    | `wand.svg\|use Sparkle\|hot 7,7`  | A cursor frame's own hotspot, in that frame's pixels, used as written instead of the section's scaled `hot=`. For art that differs by size. |

The full format, including rendering rules and error behaviour, is in
[docs/project-format.md](https://github.com/pzahra/IconPackager/blob/main/docs/project-format.md).

## Using the library

For an application that writes icons itself, reference the library instead of the build step:

```
dotnet add package PatTech.IcoNet.Builder
```

The package keeps the assembly and namespace `PatTech.IcoNet`.

`IcoNet` writes the icon; you supply each frame as encoded bytes. Frames below 256 px go in as bitmaps
with a mask (`GetBmpData`, at 32 bits or with a bit count of 1, 4, 8 or 24, and optionally a colour whose
pixels invert the screen), and the 256 px frame goes in as a PNG (`GetPngData`). The builder reads each
frame's depth and palette size from the data itself.

```csharp
using System.Drawing;
using System.IO;
using PatTech.IcoNet;

using var source = (Bitmap)Image.FromFile("logo.png");
var icon = new IconBuilder();

foreach (var size in new[] { 16, 32, 48 }) {
    using var frame = source.Resize(new Size(size, size));
    icon.Add(size, frame.GetBmpData());
}

using var large = source.Resize(new Size(256, 256));
icon.Add(256, large.GetPngData());

using var writer = new BinaryWriter(File.Create("app.ico"));
icon.Write(writer);
```

Frames are written in the order they are added, and sizes run from 1 to 256 pixels. The public types
carry XML documentation, so IntelliSense describes each member.

A cursor is the same builder made with `IconBuilder.IconType.CUR`, whose frames each take a hotspot in that
frame's pixels. `AnimatedCursorBuilder` then packs complete cursor files into an animated `.ani`: add each
cursor once as a frame, then the steps that show it, each with its own rate in jiffies of 1/60 s if it needs one.

```csharp
byte[] Cursor(Bitmap art, int hotX, int hotY) {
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

`IconReader` goes the other way: it reads an `.ico` or `.cur` into its frames, each with its size, depth and
encoded data, and `ToBitmap` decodes a frame to a 32-bit bitmap, honouring the palette and the transparency
mask. Pixels that would invert the screen can be painted a colour of your choice or left transparent.

## Repository layout

| Path                                  | Contents                                                                         |
| ------------------------------------- | -------------------------------------------------------------------------------- |
| `IconPackager/`                       | The command-line tool. `ProjectParser` reads project files, `IconProject` renders and writes the outputs, `FrameLoader`, `Artwork` and `SvgRenderer` produce each frame, and `IconInspector` and `Montage` picture existing icons. Its `readme.md` is the Pipeline package's page on nuget.org. |
| `IconPackager/build/`                 | The `.props` and `.targets` the package adds to a consuming project, with `buildMultiTargeting/` for the outer build of a multi-targeting consumer. |
| `IconPackager/Properties/project.ini` | A sample project file showing the syntax. Its assets are not included.           |
| `IcoNet/`                             | The library: `IconBuilder` writes `.ico` and `.cur` files, `AnimatedCursorBuilder` writes `.ani` files, `IconReader` reads icons, `BitmapExt` prepares frames. Its `readme.md` is the Builder package's page on nuget.org. |
| `IconPackager.Tests/`                 | xunit tests for the parser, rendering, the atomic write and the library.        |
| `Directory.Build.props`               | Author, licence and links shared by both packages.                               |
| `Versions.props`                      | The Builder's and the Pipeline's version numbers, released apart.               |
| `.github/workflows/build.yml`         | The GitHub Actions build: restore, build, test and pack on Windows, and release on `api/` and `tool/` tags. |
| `docs/`                               | The project file format reference, and the design for rendering off Windows.     |
| `eel.svg`                             | A sample Inkscape drawing with a `laughing-eel` element to try `use` on.         |
| `icon/`                               | The project's own icon: `icon.svg`, the `icons.ini` that renders it, and the rendered `icon.png` and `icon.ico` that the packages and the tool embed. |

## Building the packages

Every push to a branch and every pull request is built on GitHub Actions: a Windows runner restores, builds,
tests and packs the solution in Release, and keeps both `.nupkg` files, the zipped tool and the test results
with the run for download. These builds carry a CI suffix, such as `0.3.0-ci.42`, and nothing is published.

The two release streams have a version number each in `Versions.props`, since the library changes less
often than the tool: `BuilderVersion` for the library and `PipelineVersion` for the build step and the tool,
which bundles the library at the library's own number. To release one, set its number there, commit, and
tag that commit with the same number:

| Tag           | Releases                                                                                        |
| ------------- | ----------------------------------------------------------------------------------------------- |
| `api/1.2.3`   | `PatTech.IcoNet.Builder` 1.2.3 to nuget.org.                                                    |
| `tool/1.2.3`  | `PatTech.IcoNet.Pipeline` 1.2.3 to nuget.org, then a GitHub release for the tag with `IconPackager-1.2.3.zip` attached. |

The tag only decides when to publish. A tag whose number `Versions.props` does not carry fails before
anything is built, so a forgotten bump cannot republish the previous release under a green build. A number
with a suffix, such as `1.2.3-beta.1`, makes a prerelease.

The packages reach nuget.org by [Trusted Publishing](https://learn.microsoft.com/nuget/nuget-org/trusted-publishing),
so no API key is stored in the repository: each release run trades its GitHub identity for a short-lived key.
The nuget.org policy names this repository and the workflow file, `.github/workflows/build.yml`, so renaming
that file stops publishing until the policy is updated to match.

To build locally, `dotnet test` runs the suite in `IconPackager.Tests/`. Then:

```
dotnet pack -c Release -o artifacts
```

`PatTech.IcoNet.Builder.<version>.nupkg` is an ordinary library package. `PatTech.IcoNet.Pipeline.<version>.nupkg`
holds the published tool under `tools/net10.0/` and the MSBuild files under `build/`, with no `lib/` folder and
no dependencies, which is what keeps it out of a consuming project's output. Both take their versions
from `Versions.props`. Each carries its own `readme.md`, written for someone using the package rather than
building this repository; when a setting or the project format changes, update those alongside this file.

Both packages carry `icon/icon.png` as their package icon and the tool embeds `icon/icon.ico`. Those two
rendered images are checked in, unlike the icons of a project that uses the build step, because the build
needs them before the tool that renders them exists. After editing `icon/icon.svg` or `icon/icons.ini`,
run the built tool on `icon\icons.ini` and commit the new images with the drawing.

## License

MIT. See [LICENSE.txt](https://github.com/pzahra/IconPackager/blob/main/LICENSE.txt).
