# IcoNet Pipeline

Your icons, built with your project.

Add this package and an `icons.ini` next to your artwork, and every build renders the Windows icons (`.ico`),
cursors (`.cur`) and animated cursors (`.ani`) it lists, from PNG, BMP or SVG, before the compiler runs. Change
the artwork and the next build picks it up. Nothing lands in your source tree, nothing is copied to your output,
and nothing flows to the projects that reference yours.

## Get started

```
dotnet add package PatTech.IcoNet.Pipeline
```

Put an `icons.ini` anywhere under the project folder, beside the artwork:

```ini
[app.ico]
pack=logo.svg|use AppIcon
48-true=logo.svg|use AppIcon
32-true=logo.svg|use AppIcon
16-true=logo.svg|use AppIconSmall
```

Each section is a file to build, and each line under it is a frame: its size and depth, then the artwork.
`pack` is the 256 px frame, stored PNG-compressed. `use` renders one element of an SVG, found by its id or
its Inkscape label, so one drawing can hold the art for every size and every icon.

The build writes the icons to `obj\icons\`. Name one to embed it as the application icon:

```xml
<PropertyGroup>
  <IconPackagerApplicationIcon>app.ico</IconPackagerApplicationIcon>
</PropertyGroup>
```

The icons are rebuilt whenever the artwork or `icons.ini` changes, skipped when neither has, and removed by
`dotnet clean`.

## Cursors too

A `.cur` section is an icon with a hotspot, the pixel that points. A `.ani` section plays the project's cursors
in turn, each step for its own time if it needs one:

```ini
[busy-1.cur]
hot=16,16
32-true=busy.svg|use Frame1

[busy-2.cur]
hot=16,16
32-true=busy.svg|use Frame2

[busy.ani]
rate=8
frame=busy-1.cur
frame=busy-2.cur
```

The cursors an animation uses are built into it, not written beside it, unless you ask for them.

## Settings

| In the project file                                                    | Effect                                                            |
| ---------------------------------------------------------------------- | ----------------------------------------------------------------- |
| `<IconPackagerApplicationIcon>app.ico</IconPackagerApplicationIcon>`   | Embed this icon, from the output folder, as the application icon. |
| `<IconPackagerPackageIcon>logo-128.png</IconPackagerPackageIcon>`      | Set `PackageIcon` to this generated PNG and pack it.              |
| `<IconPackagerEmbeddedResource>app.ico</IconPackagerEmbeddedResource>` | Embed this icon as a managed resource named by its file, for code that loads every size of it (WinForms `Form.Icon`). |
| `<IconPackagerSections>a.ico;b.ico</IconPackagerSections>`             | Build only these sections; omit for all.                          |
| `<IconPackagerMontage>true</IconPackagerMontage>`                      | Also write `name.montage.png` beside each icon, showing every frame on one sheet. |
| `<IconPackagerOutputDir>$(MSBuildProjectDirectory)\icons\</IconPackagerOutputDir>` | Write the icons somewhere else.                       |
| `<EnableDefaultIconProjects>false</EnableDefaultIconProjects>`         | Stop picking up `icons.ini` files automatically.                  |
| `<IconProject Include="art\tray.ini" />`                               | Build this project file as well, or instead.                      |

A package icon is one line too: a `[logo-128.png]` section renders a single PNG, and `IconPackagerPackageIcon`
packs it. It works for multi-targeting projects as well.

## When something is wrong

Problems are build errors that name the `icons.ini` line concerned, so they show in the error list and open
the file at that line. An icon missing a frame is still written, but it is rebuilt and the error repeated on
every build until it is fixed.

## Requirements

- **Windows** on the machine that builds the icons, because rendering uses System.Drawing. Elsewhere the
  build stops with `IP0001`. A project that also builds on Linux or macOS can condition its icon projects on
  `$([MSBuild]::IsOSPlatform('Windows'))` and check the icon in.
- **The .NET 10 SDK.** The step runs on the .NET 10 runtime whatever framework your project targets.

## More

- [The project file format](https://github.com/pzahra/IconPackager/blob/main/docs/project-format.md): every
  property and frame option, including `snip`, colour keys for legacy art, overlays and hotspots.
- [PatTech.IcoNet.Builder](https://www.nuget.org/packages/PatTech.IcoNet.Builder): the library underneath, for
  applications that write icons themselves.
- **IconPackager**, the same tool for scripts outside MSBuild and for looking inside an existing icon, is on
  [GitHub Releases](https://github.com/pzahra/IconPackager/releases).
- Source and issues: [github.com/pzahra/IconPackager](https://github.com/pzahra/IconPackager).
