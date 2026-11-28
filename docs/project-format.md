# Icon project file format

An icon project is a plain-text `.ini` file that tells IconPackager which icons (`.ico`), cursors (`.cur`)
and animated cursors (`.ani`) to build, which frames to put in each, and which single-image `.png` files to
write alongside them. The `PatTech.IcoNet.Pipeline` build step runs it during a build; by hand, run it with:

```
IconPackager [--out <folder>] [--montage] [--explode] [--section <name>] project.ini [more.ini ...]
```

Each project file is processed in turn, and its outputs are written next to it, or into the `--out`
folder, which is created if need be. `--section <name>` builds only the named section and may be repeated;
a name that no project file has is reported (IP1007). The montage and explode switches picture the icons
built; see [Pictures of an icon](#pictures-of-an-icon).

```ini
; Comments start with a semicolon.
[app.ico]
source=assets
pack=logo.svg|use AppIcon
48-true=logo.svg|use AppIcon
32-true=logo.svg|use AppIcon
16-pal=legacy.bmp|mask #ff00ff

[tray.ico]
source=assets
32-true=tray.svg|snip 0,0,12mm,12mm
16-true=tray.svg|snip 15mm,0,12mm,12mm

[package.png]
source=assets
128-true=logo.svg|use AppIcon
```

## Lines and comments

- The file is read as UTF-8. A byte-order mark is allowed.
- Blank lines are ignored, and so is whitespace at either end of a line.
- A semicolon starts a comment. Everything from the first `;` to the end of the line is dropped, so a `;`
  cannot appear inside a value.

## Sections

A section starts an output file, and its extension says what kind:

- `[name.ico]` builds an icon holding every frame listed in the section.
- `[name.cur]` builds a Windows cursor. It holds frames exactly like an icon, but each frame records a
  hotspot, given by `hot=x,y` or by a frame's own `hot` option. See [Cursors](#cursors).
- `[name.ani]` builds an animated cursor whose `frame=` steps show the project's cursors in turn. See
  [Animated cursors](#animated-cursors).
- `[name.png]` writes a single PNG image, for uses that want one bitmap rather than an icon, such as the
  128 px package icon NuGet recommends. The section takes one frame: a later line at the same size
  replaces the earlier one, and a second size is a parse error. The depth is accepted, but the PNG is
  always 32-bit with alpha.

The name is a path relative to the project file's folder, or to the `--out` folder when one is given, so
`[icons/app.ico]` writes into an `icons` subfolder, created if need be. Two sections that name the same
file, however it is spelt, are a parse error on the second. An icon or cursor holds at most 32 frames, so a
section that defines more is a parse error.

The first line that is not blank or a comment must start a section. A line before it, or a line inside a
section that is not a recognised property, is a parse error. Section names, property names, depths and
option names are matched without regard to case; values keep theirs.

## Properties

| Property | Value | Meaning |
|---|---|---|
| `source` | folder | Where the section's frame files are looked up. Relative to the project file, or absolute. Each section starts at the project file's folder, and repeating `source` appends to the previous folder rather than replacing it. |
| `output` | `newest`, `overwrite` or `none` | When the output is built. See below. The default is `newest`. A cursor that an animation names is written at its own name only when its section gives `output=` itself; see [Animated cursors](#animated-cursors). |
| `hot` | `x,y` | The cursor hotspot, in whole pixels. Required for a `[name.cur]` section unless every frame has its own `hot`, and a parse error in any other. See [Cursors](#cursors). |
| `rate` | jiffies | An animated cursor's default step time, in jiffies of 1/60 s, from 1 to 99999. 10 when omitted. Only in a `[name.ani]` section. |
| `frame` | `name.cur` | One step of an animated cursor, showing that cursor output; `\|rate N` after it sets the step's own time. Only in a `[name.ani]` section. See [Animated cursors](#animated-cursors). |
| `ingredients` | folder | A folder inside the output folder that gets a copy of each of the animation's cursors whenever the animation is built. When omitted, no copies are written. Only in a `[name.ani]` section. |
| `pack` | frame | A 256 × 256 frame, stored PNG-compressed. Equivalent to `256-true`. |
| `<size>-<depth>` | frame | One frame. `size` is 16, 20, 24, 32, 40, 48, 64, 128 or 256; a `.png` output may also be 512. `depth` is `bw`, `pal`, `rgb` or `true`. Not in a `[name.ani]` section, which takes `frame=` steps instead. |

`output` decides whether the section is built at all:

- `newest` renders when the output is missing, or when the project file or any of the section's frame
  files is newer than it. Nothing is rendered, and nothing is reported, when the output is already up to
  date. A frame file that is missing counts as newer, so the error is reported.
- `overwrite` renders on every run.
- `none` skips the section entirely: nothing is rendered, written or checked. Use it to park an output
  without deleting its definition.

An output is written to a temporary file beside its destination and moved into place once complete, so a
failed or interrupted write leaves the previous file untouched rather than half written with a fresh
timestamp.

Frames are written to the icon in the order they appear. Size and depth together identify a frame: a
second line with the same size and depth replaces the first, while two depths at the same size give two
frames of that size.

The depth sets how the frame is stored:

| Depth | Bits per pixel | Colour |
|---|---|---|
| `bw` | 1 | Black or white, decided by each pixel's luminance. |
| `pal` | 8 | A palette of up to 255 colours chosen from the frame by median cut, plus black. Each pixel takes the nearest palette colour; there is no dithering. |
| `rgb` | 24 | Full colour, no alpha channel. |
| `true` | 32 | Full colour with an alpha channel. |

At `bw`, `pal` and `rgb` transparency is a hard edge: pixels less than half opaque are transparent and the
rest are drawn solid. 256 px frames are always stored as 32-bit PNG whatever depth is written.

## Frames

A frame value is a file name followed by zero or more options, separated by `|`:

```
file|option value|option value
```

- `file` is relative to the section's `source` folder. Spaces around each `|` are ignored.
- A file ending in `.svg` (in any case) is rendered as vector artwork. Any other file is opened as a raster
  image, which may be a PNG or a BMP.
- An option is its name, a space, then its value. The value runs to the next `|` or the end of the line,
  so it may contain spaces.
- An unknown option, or an option without a value, is a parse error.

### use

```
logo.svg|use AppIcon
```

SVG files only; ignored for raster files. Names one element of the drawing. Only that element and its
children are rendered, scaled uniformly to fill the frame and centred, with transparent margins along the
shorter side.

The name is matched against element ids first, then against Inkscape labels (the `inkscape:label`
attribute, which is the name shown in Inkscape's Layers and Objects panel). If several elements share a
label, the first in document order wins. A layer can be named, in which case the whole layer is rendered.

Artwork outside the element is hidden, so overlapping shapes elsewhere on the page do not bleed into the
frame. The element's parent layers are made visible, so an element on a hidden layer still renders.
Styles inherited from parents, and gradient or pattern definitions, remain in effect. One limitation: an
Inkscape clone whose original lies outside the element renders blank, because the original is hidden
along with everything else.

A name that matches nothing is a frame error: the frame is reported and skipped.

### snip

```
tray.svg|snip 15mm,0,12mm,12mm
sheet.png|snip 0.5in 0.5in 1in 1in
```

Crops to a region given as x, y, width and height. Numbers may have decimals and are separated by commas
or spaces. Each number takes an optional unit: `mm` (the default), `in`, or `px`, where a `px` is 1/96 of
an inch.

- For SVG files the region is measured on the physical page, as sized by the root element's `width` and
  `height`. A page with unitless or percentage dimensions is treated as 96 dpi pixels, the way browsers do.
- For raster files millimetres are converted to pixels using the image's own resolution (its DPI), then
  the region is scaled to the frame.

When `use` and `snip` are combined, `snip` sets the region and `use` still hides everything outside the
named element.

### mask and invert

```
legacy.bmp|mask #ff00ff|invert #008080
photo.png|mask none
```

Colour keys for artwork that has no transparency of its own, in the style of the classic icon editors.
`mask` names the colour to draw as transparent. `invert` names the colour to draw as screen-inverting
pixels, which show the inverse of whatever lies beneath the icon so that an outline stays visible on any
background. Colours are HTML colours, `#rrggbb`, `#rgb` or a name such as `Magenta`; anything else is a
parse error. The value `none` switches a key off.

- Pixels are matched exactly, on the source pixels before any cropping or scaling, so a key never bleeds
  into the pixels around it.
- When neither option is written, artwork without an alpha channel (a 24-bit BMP or an opaque PNG)
  gets the classic defaults: magenta (`#ff00ff`) is transparent and teal (`#008080`) inverts. Artwork that
  can express transparency itself, such as a 32-bit PNG or an SVG, is left as drawn unless a key is
  written for it.
- Inverting pixels exist only at the `bw`, `pal` and `rgb` depths. Windows blends 32-bit frames by their
  alpha channel and ignores the invert mechanism, so at `true` depth, in 256 px frames and in `.png`
  outputs those pixels are simply transparent.

### overlay

```
icon.svg|use Pool|overlay Badge 9
icon.svg|use Pool|overlay Badge 9 50
```

SVG files only. After the base art is drawn, renders another element over it, scaled into a box and anchored
to the frame. The base still fills the square the usual way; the overlay sits on top without changing how the
base is framed, so an icon and its badged variant share the same base art.

- The position is a single digit on the numpad grid: 7, 8, 9 across the top, 4, 5, 6 the middle, 1, 2, 3 the
  bottom, so 9 is the top-right corner and 5 the centre.
- An optional percentage after the position sets the box as a fraction of the icon; the default is 42, and the
  range is 1 to 100. A centred overlay at full size, `5 100`, covers the frame.
- The element is scaled uniformly to fit its box, so its own bounds set its size and shape. To inset it from the
  edge, give it margins in the drawing, such as a transparent spacer in its group, rather than a separate value.
- `overlay` may be repeated to stack several marks, drawn in the order written. It is ignored for raster sources.

One drawing can hold a base element and the marks that go over it, so a plain icon and its alert icon come from
the same file: `use Pool` for the plain one, `use Pool|overlay Badge 9` for the alert, with no copied artwork.

## How frames are rendered

- **SVG, whole page** (no `use` or `snip`): the page is fitted inside the square frame with its aspect
  ratio preserved, leaving transparent margins.
- **SVG, element or region**: the element's bounds or the `snip` region is fitted the same way.
- **Raster**: the image, or its `snip` region, is resized to the square frame, averaged when shrinking and
  interpolated with a cubic when enlarging. The
  aspect ratio is not preserved, so a non-square image is stretched. Use `snip` to cut a square region
  first.
- The 256 px frame is stored as PNG. All other frames are stored as bitmaps at the requested depth with a
  1-bit transparency mask derived from the alpha channel.

## Cursors

A `[name.cur]` section builds a Windows cursor. A cursor is the same format as an icon with two differences:
the file is marked as a cursor, and each frame records a hotspot, the pixel that points, such as the tip of
an arrow.

```ini
[arrow.cur]
hot=3,2
32-true=arrow.svg|use Pointer
16-true=arrow.svg|use Pointer
```

- `hot=x,y` gives the hotspot in whole pixels, measured in the largest frame. It is a parse error in any
  other kind of section, and so is the `hot` frame option. A hotspot outside the largest frame is a parse error.
- When a cursor holds several sizes, the hotspot is scaled to each frame and kept inside it, so a hotspot
  of `3,2` in a 32 px frame becomes `1,1` in a 16 px frame. For a single-size cursor it is used as written.
  The largest frame is the measure even when it has a hotspot of its own: with `pack=` and `32-true=`, a
  `hot=31,31` is read in the 256 px frame and becomes `3,3` in the 32 px one.
- A frame can give its own hotspot with the `hot x,y` option, in that frame's own pixels. It is used as
  written, not scaled, which is what a smaller frame with different art needs. Windows applies the hotspot
  of whichever frame it picks for the pointer size.
- The section's `hot=` is the default for frames without their own, so it may be left out when every frame
  has one; otherwise it is required. A frame hotspot outside its frame is a parse error.
- Frames, depths and the `use`, `snip`, `mask`, `invert` and `overlay` options all work as they do for an
  icon. The 256 px frame is stored PNG-compressed, which Windows reads from Vista on.

A wand whose small frame is just the sparkle, so the point moves:

```ini
[wand.cur]
32-true=wand.svg|use Wand|hot 24,4
16-true=wand.svg|use Sparkle|hot 7,7
```

## Animated cursors

A `[name.ani]` section builds an animated cursor. An animated cursor is a run of complete cursors shown in
turn, so the section holds no image frames of its own. Each `frame=` line is a step that shows one of the
project's `.cur` outputs.

```ini
[arrow0.cur]
32-true=arrow.svg|use Up|hot 16,2
16-true=arrow.svg|use Up|hot 8,1

[arrow1.cur]
32-true=arrow.svg|use UpRight|hot 26,6
16-true=arrow.svg|use UpRight|hot 13,3

[spinner.ani]
rate=10
ingredients=spinner-frames
frame=arrow0.cur
frame=arrow1.cur|rate 20
frame=arrow0.cur
```

- Each `frame=` line adds one step, played in the order written. It names a `[name.cur]` section of the same
  project file, in any spelling of its path, before or after the animation. An animation needs at least one.
- `rate=N` sets how long each step shows, in jiffies of 1/60 s; the default is 10. A step's own `|rate N`
  overrides it for that step.
- Naming a cursor again reuses it. Each cursor is stored once in the animation, and the steps point at it.
- Every cursor an animation names must hold the same sizes and depths. Windows picks one size for the
  pointer and plays it through every step, so a step without that size would show another size's art scaled.
- Each cursor keeps its own hotspots, and Windows places every step by its own, so the hotspot can move from
  step to step: an arrow that swings around the pointer keeps its tip on the mouse position throughout.
- A cursor an animation names is one of its ingredients. It is always built for the animation, and there
  are two separate ways to have it written as well, both off by default:
  - `ingredients=folder` on the animation writes a copy of each of its cursors into that folder whenever
    the animation is built. The folder must lie inside the output folder and is created if need be.
  - `output=` written on the cursor's own section writes it at its own name, as an ordinary output under
    that policy. Without an explicit `output=`, the cursor is not written at its own name.

  With neither, the cursor exists only inside the animation. A cursor no animation names is an ordinary
  output, as always.
- Asking for a section by name, with `--section` or `IconPackagerSections`, writes it at its own name even
  when it is otherwise only a frame of an animation: it was asked for. Asking for an animation builds the
  cursors it needs as well.
- Animations that share a cursor must agree on where its copy goes, so naming it from two animations with
  different `ingredients` is a parse error.
- An animation is rebuilt when the project file or the artwork of any of its cursors is newer than it, or
  when one of its ingredient copies is missing or older than that artwork.

## Pictures of an icon

Two switches write pictures of an icon beside it, for checking what the depths and masks did to the
artwork. They apply to every icon and cursor a project file writes at its own name, and to any `.ico` or
`.cur` file named on the command line in place of a project file, which is pictured without being rebuilt.
A file named with neither switch gets both. An animated cursor is not pictured; picture the cursors it was
built from, and naming a `.ani` on the command line is an error.

- `--montage` writes `name.montage.png`: every frame in directory order on one sheet, each over a
  checkerboard with its size and depth beneath. Frames up to 128 px are magnified by a whole number so
  that their pixels stay square; the 256 px frame is shown at half size.
- `--explode` writes each frame as `name.<size>-<depth>.png`, `app.32-pal.png` say, with the depth
  written the way a project file would. A PNG-compressed frame, labelled `png`, is copied byte for byte;
  the others are decoded. Two frames of the same size and depth are numbered.

Frames are decoded the way Windows draws them: a 32-bit frame with an alpha channel is blended by it, and
every other frame takes its transparency from the mask. Pixels that would invert the screen are painted
teal (`#008080`), so an exploded frame fed back in with `invert #008080` reproduces them.

The pictures follow the icon's `output` policy in spirit: they are written when missing or older than the
icon, and left alone otherwise. Under `--out` they go to that folder too.

## Errors and exit code

Problems are reported on standard error, one line each, in the format MSBuild and Visual Studio recognise,
so that a build running the tool lists them as errors and opens the project file at the line concerned:

```
C:\src\app\icons.ini(5): error IP1002: app.ico: 48px frame from logo.svg: Element 'AppIcon' not found in logo.svg
```

| Code     | Meaning                                                                                                              |
| -------- | -------------------------------------------------------------------------------------------------------------------- |
| `IP1000` | The command line was not understood: no project or icon file, an unknown switch, or `--out` without a folder. |
| `IP1001` | A project file does not exist, cannot be read, or has an unrecognised line, option, crop or `output` value. None of its outputs are written; the other project files on the command line are still processed. |
| `IP1002` | A frame could not be rendered: missing source file, unknown `use` name, empty region. The frame is skipped and the output is still written with its remaining frames. Also a frame of an existing icon that could not be decoded. |
| `IP1003` | An output had no frames left to write.                                                                               |
| `IP1004` | An output, montage or exploded frame could not be written: missing folder, locked file.                              |
| `IP1005` | The tool failed with an unexpected exception. The stack trace follows the message.                                   |
| `IP1006` | An icon or cursor file named on the command line, or one just built, could not be read or is not an icon or cursor; or an animated cursor was named on the command line, which cannot be pictured. |
| `IP1007` | A section named with `--section` is in none of the project files given.                                              |

An output written without one of its frames is dated back to 1970, so under `output=newest` it never
counts as up to date and the failure is reported again on each run until it is fixed.

The exit code is 0 when every output in every project file was built in full and every icon pictured, 1
when any project file, frame, output or icon failed, 2 when the command line was not understood, and 3
for `IP1005`.
