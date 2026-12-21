# System.Drawing.Skia Samples

This repository includes three desktop sample applications under [`src/samples/`](src/samples/). They serve two purposes: helping developers see how real `System.Drawing` workloads behave on `System.Drawing.Skia`, and giving architects, team leads, and QA engineers hard numbers and visual side-by-side output before committing to a migration off `System.Drawing.Common`.

Every screenshot below was rendered on Windows in Release mode by running the exact same C# drawing code against both backends: Microsoft's `System.Drawing.Common` (Windows GDI+) on the left, and `System.Drawing.Skia` (SkiaSharp) on the right.

## Summary

| Sample | What It Covers | Views | Avg. Pixel Match (±12 RGB) | Speed vs. Windows GDI+ |
| --- | --- | ---: | ---: | --- |
| [DrawingShowcase](#1-drawingshowcase) | 2D primitives, brushes, paths, regions, transforms, imaging, effects, print preview, and 60 FPS Avalonia interop | 15 scenes + interop demo | 97.45% (peak 99.68%) | 2.09x to 4.24x faster (375x on print preview; 0/15 slower) |
| [TypographyStudio](#2-typographystudio) | Font metrics, hinting modes, multi-column pagination, tab stops, character ranges, vector text paths, BiDi RTL, and vertical scripts | 10 specimens | 96.27% (peak 98.63%) | 1.49x to 3.79x faster (10/10 metadata match; 0/10 slower) |
| [WeatherDashboard](#3-weatherdashboard) | Full interactive weather dashboard UI with Open-Meteo data, adaptive themes, custom hit-testing, and a live split-curtain view | 4 themes (1280x800) | 92.84% | 1.27x to 1.52x faster (0/4 slower) |

## How the Samples Are Structured

All three samples follow the same project layout:

```text
src/samples/<SampleName>/
├── <Sample>.Core (or Abstractions)   Shared interfaces, data models, parameters, and pixel diffing
├── <Sample>.Scenes (or Renderer)     Plain System.Drawing code with no platform #ifs
├── <Sample>.Engine.Common            Compiles the shared drawing files against System.Drawing.Common (Windows GDI+)
├── <Sample>.Engine.Skia              Compiles the exact same files against System.Drawing.Skia
└── <Sample>                          Avalonia desktop app (dual-engine on Windows, Skia-only on Linux and macOS)
```

Both engine projects pull in the same `.cs` files via `<Compile Include="..." />`. There is no separate Skia drawing path and no conditional compilation inside the rendering code. On Windows, the apps load both engines at runtime so you can compare output pixel by pixel. On Linux and macOS, the Windows-only `Engine.Common` project is skipped and the app runs directly on `System.Drawing.Skia` without `libgdiplus`.

For anyone evaluating migration risk, this layout is the main point: if existing drawing code compiles against `System.Drawing.Common`, it compiles against `System.Drawing.Skia` as-is.

## Running the Samples

### Prerequisites

- .NET 9 SDK or .NET 10 SDK ([`Directory.Build.props`](Directory.Build.props) picks the matching target framework automatically).
- Windows 10/11 if you want live GDI+ vs. Skia side-by-side comparison.
- Linux or macOS for running in Skia-only mode.

### Commands

On Windows (dual-engine comparison mode; swap `net9.0-windows` for `net10.0-windows` on .NET 10):

```bash
dotnet run --project src/samples/DrawingShowcase/DrawingShowcase/DrawingShowcase.csproj -c Release -f net9.0-windows
dotnet run --project src/samples/TypographyStudio/TypographyStudio/TypographyStudio.csproj -c Release -f net9.0-windows
dotnet run --project src/samples/WeatherDashboard/WeatherDashboard/WeatherDashboard.csproj -c Release -f net9.0-windows
```

On Linux or macOS (swap `net9.0` for `net10.0` on .NET 10):

```bash
dotnet run --project src/samples/DrawingShowcase/DrawingShowcase/DrawingShowcase.csproj -c Release -f net9.0
dotnet run --project src/samples/TypographyStudio/TypographyStudio/TypographyStudio.csproj -c Release -f net9.0
dotnet run --project src/samples/WeatherDashboard/WeatherDashboard/WeatherDashboard.csproj -c Release -f net9.0
```

---

## 1. DrawingShowcase

Location: [`src/samples/DrawingShowcase/`](src/samples/DrawingShowcase/) | Render size: `620x440` (96 DPI)

`DrawingShowcase` exercises the core API surface across `System.Drawing`, `System.Drawing.Drawing2D`, `System.Drawing.Text`, `System.Drawing.Imaging`, and `System.Drawing.Printing`.

### Why It Is Useful

- **For evaluation and sign-off:** On launch, the app runs all 15 scenes through both engines and summarizes average pixel match, peak match, frame timings, and how many scenes are slower than GDI+ (0 out of 15). A **Copy Markdown Report** button exports the full table if you need to attach benchmark numbers to an architecture review or CI ticket.
- **For day-to-day development:** Each scene supports five view modes (Side-by-Side, Curtain Split, Diff Heatmap, Skia Only, and GDI+ Only), a live RGBA pixel inspector on hover, an adjustable `±RGB` tolerance slider (0 to 40), live scene parameter controls (pen width, spline tension, rotation, scale, dash/hatch styles, effect intensity, fill mode), and a toggleable C# code viewer showing the shared source.
- **Zero-copy Avalonia interop:** The included **Live 60fps Avalonia Interop** page leases Avalonia's active Skia canvas via `ISkiaSharpApiLeaseFeature` and wraps it directly using `skCanvas.ToGraphics()` from `System.Drawing.Skia.SkiaExtensions`, letting existing `System.Drawing` code draw at 60 FPS without allocating an intermediate bitmap.

### Projects

- `DrawingShowcase.Abstractions`: `IDrawingEngine`, `SceneDescriptor`, `SceneParameters`, `RenderedFrame`, `SceneCategory`
- `DrawingShowcase.Scenes`: Shared `System.Drawing` drawing code for all 15 scenes
- `DrawingShowcase.Engine.Common`: Windows GDI+ engine (`System.Drawing.Common`)
- `DrawingShowcase.Engine.Skia`: Skia engine (`System.Drawing.Skia`)
- `DrawingShowcase`: Avalonia desktop UI (`CurtainComparisonControl`, `InspectableImageControl`, `LiveInteropCanvas`, `PixelDiff`)

### Side-by-Side Output

#### Enterprise Financial Analytics (`enterprise-dashboard`)
KPI cards, dashed gridlines, a `LinearGradientBrush` area fill, and a cardinal spline trendline (`DrawCurve`).

![Enterprise Financial Analytics: GDI+ vs System.Drawing.Skia](showcase/DrawingShowcase/enterprise-dashboard.png)

#### Precision Telemetry Dial & Clock (`enterprise-gauge`)
`Matrix` tick rotations, metallic `LinearGradientBrush` bezels, radial `PathGradientBrush` dials, arc zones, and polygon needles.

![Precision Telemetry Dial & Clock: GDI+ vs System.Drawing.Skia](showcase/DrawingShowcase/enterprise-gauge.png)

#### CAD Mechanical Blueprint (`enterprise-blueprint`)
`HatchBrush` cross-sections, `DashDot` centerlines, bolt-hole circle layout, arcs, and dimension callouts.

![CAD Mechanical Blueprint: GDI+ vs System.Drawing.Skia](showcase/DrawingShowcase/enterprise-blueprint.png)

#### Linear & Path Gradient Brushes (`brushes-gradients`)
Multi-stop `ColorBlend`, angled `LinearGradientBrush`, radial `PathGradientBrush`, and polygon `SurroundColors` (99.68% pixel match).

![Linear & Path Gradient Brushes: GDI+ vs System.Drawing.Skia](showcase/DrawingShowcase/brushes-gradients.png)

#### `GraphicsPath`, Warp & Flatten (`paths-studio`)
`FillMode.Alternate` vs. `FillMode.Winding`, `GraphicsPath.Flatten()`, perspective/bilinear `Warp()`, `GetBounds()`, and `GraphicsPathIterator`.

![GraphicsPath, Warp & Flatten: GDI+ vs System.Drawing.Skia](showcase/DrawingShowcase/paths-studio.png)

#### GDI+ Image Effects Studio (`imaging-effects`)
`System.Drawing.Imaging.Effects` filters (Blur, Sharpen, Brightness/Contrast, Levels, Grayscale, Invert, Sepia, Color Balance, and Tint), running 3.09x faster on Skia.

![GDI+ Image Effects Studio: GDI+ vs System.Drawing.Skia](showcase/DrawingShowcase/imaging-effects.png)

<details>
<summary><strong>Show the other 9 DrawingShowcase scenes</strong></summary>

#### 2D Primitives, Pens & Strokes (`primitives-pens`)
Lines, rectangles, ellipses, arcs, pies, polygons, all `DashStyle` patterns, and `LineCap` / `LineJoin` options.

![2D Primitives, Pens & Strokes: GDI+ vs System.Drawing.Skia](showcase/DrawingShowcase/primitives-pens.png)

#### Cardinal Splines & Bézier Curves (`curves-splines`)
`DrawCurve`, `DrawClosedCurve`, `FillClosedCurve`, and cubic Bézier curves with control hulls.

![Cardinal Splines & Bézier Curves: GDI+ vs System.Drawing.Skia](showcase/DrawingShowcase/curves-splines.png)

#### Hatch & Texture Brushes (`brushes-hatch-texture`)
12 `HatchStyle` patterns alongside `TextureBrush` `WrapMode` tiling and flip modes.

![Hatch & Texture Brushes: GDI+ vs System.Drawing.Skia](showcase/DrawingShowcase/brushes-hatch-texture.png)

#### Region Boolean Ops & Clipping (`regions-clipping`)
`Region.Union`, `Intersect`, `Xor`, `Exclude`, `Complement`, `FillRegion`, and `Graphics.SetClip(GraphicsPath)` with `Save`/`Restore`.

![Region Boolean Ops & Clipping: GDI+ vs System.Drawing.Skia](showcase/DrawingShowcase/regions-clipping.png)

#### Affine Transforms & Matrix (`transforms-matrix`)
`RotateTransform`, `Matrix.Shear`, `ScaleTransform`, `MatrixOrder.Prepend` vs. `Append`, and nested transform state.

![Affine Transforms & Matrix: GDI+ vs System.Drawing.Skia](showcase/DrawingShowcase/transforms-matrix.png)

#### Typography, Trimming & Hotkeys (`typography-layout`)
9-point `Alignment` x `LineAlignment`, all 6 `StringTrimming` modes, `HotkeyPrefix` (`Show`/`Hide`/`None`), and `MeasureString` bounds.

![Typography, Trimming & Hotkeys: GDI+ vs System.Drawing.Skia](showcase/DrawingShowcase/typography-layout.png)

#### RTL BiDi & Vertical Text (`typography-bidi-vertical`)
Unicode UAX #9 BiDi reordering (`DirectionRightToLeft`), `DirectionVertical`, and `GenericDefault` vs. `GenericTypographic`.

![RTL BiDi & Vertical Text: GDI+ vs System.Drawing.Skia](showcase/DrawingShowcase/typography-bidi-vertical.png)

#### Bitmap, RotateFlip & SystemIcons (`imaging-bitmap-ops`)
`Bitmap` creation, `DrawImage` scaling, `RotateFlip`, `Bitmap.Clone` cropping, `MakeTransparent`, and `SystemIcons`.

![Bitmap, RotateFlip & SystemIcons: GDI+ vs System.Drawing.Skia](showcase/DrawingShowcase/imaging-bitmap-ops.png)

#### PrintDocument & BufferedGraphics (`printing-buffering`)
Multi-page `PreviewPrintController` rendering and `BufferedGraphicsManager`. Skia renders pages directly in memory without hitting the Windows print spooler (375x faster here).

![PrintDocument & BufferedGraphics: GDI+ vs System.Drawing.Skia](showcase/DrawingShowcase/printing-buffering.png)

</details>

---

## 2. TypographyStudio

Location: [`src/samples/TypographyStudio/`](src/samples/TypographyStudio/) | Render size: `680x520` (Per-Monitor DPI-Aware)

Text layout is usually where GDI+ replacements break down first: slightly different line heights or glyph advances cause clipped labels, shifted columns in invoices, or broken page breaks. `TypographyStudio` tests 10 focused text scenarios against Windows GDI+ to verify both rendered pixels and measured layout values.

### Why It Is Useful

- **Pixel and metadata verification:** Across all 10 specimens, `System.Drawing.Skia` averages 96.27% pixel match (up to 98.63%) and matches GDI+ 10 out of 10 times on runtime layout metadata (`charactersFitted`, `linesFilled`, measured bounds, and `FontFamily` design units), while running 1.49x to 3.79x faster.
- **Broad typography coverage:** Tests `FontFamily` design metrics (`GetEmHeight`, `GetCellAscent`, `GetCellDescent`, `GetLineSpacing`), all 6 `TextRenderingHint` modes, multi-column `MeasureString` overflow, `MeasureCharacterRanges` + `Region.GetBounds`, `StringFormat.SetTabStops`, `StringTrimming` (including `EllipsisPath`), `HotkeyPrefix`, `GraphicsPath.AddString` + `Warp`, brush-filled and path-clipped text, tangential arc and sheared transforms, UAX #9 BiDi RTL, and `DirectionVertical`.
- **Interactive controls:** Change font family, size, angle, column width, stroke width, `GenericTypographic`, `LineLimit`, `RightToLeft`, `VerticalFlow`, and metric guides live, with the same Side-by-Side, Curtain Split, Diff Heatmap, RGBA Pixel Loupe, code viewer, and Markdown export tools as `DrawingShowcase`.

### Projects

- `TypographyStudio.Core`: `ITypographyEngine`, `TypographySceneDescriptor`, `TypographyParameters`, `RenderedTypographyFrame`, `PixelDiffEngine`
- `TypographyStudio.Scenes`: Shared `System.Drawing` implementations for all 10 specimens
- `TypographyStudio.Engine.Common`: Windows GDI+ engine (`System.Drawing.Common`)
- `TypographyStudio.Engine.Skia`: Skia engine (`System.Drawing.Skia`)
- `TypographyStudio`: Avalonia desktop UI with live inspector and suite runner

### Side-by-Side Output

#### Type Specimen & Font Anatomy (`font-anatomy`)
`FontFamily` design metrics (`GetEmHeight`, `GetCellAscent`, `GetCellDescent`, `GetLineSpacing`), baseline and em-box guides, multi-family waterfalls, and `FontStyle` combinations.

![Type Specimen & Font Anatomy: GDI+ vs System.Drawing.Skia](showcase/TypographyStudio/font-anatomy.png)

#### Editorial Multi-Column Flow & Wrapping (`editorial-multicolumn`)
3-column text flow driven by `MeasureString(text, font, layoutArea, sf, out charactersFitted, out linesFilled)` (98.63% pixel match and identical pagination counts).

![Editorial Multi-Column Flow & Wrapping: GDI+ vs System.Drawing.Skia](showcase/TypographyStudio/editorial-multicolumn.png)

#### `GraphicsPath.AddString` & Vector Outlines (`vector-path-typography`)
Glyph contours converted via `AddString` for outlined gradient headlines, drop shadows, `HatchBrush` stencils, and `GraphicsPath.Warp` perspective text.

![GraphicsPath.AddString & Vector Outlines: GDI+ vs System.Drawing.Skia](showcase/TypographyStudio/vector-path-typography.png)

#### Transformed, Rotated & Curved Arc Text (`transformed-curved-text`)
Per-glyph tangential placement around a circular seal, `Matrix.Shear` banners, and rotated watermark tiling (3.79x faster on Skia).

![Transformed, Rotated & Curved Arc Text: GDI+ vs System.Drawing.Skia](showcase/TypographyStudio/transformed-curved-text.png)

#### International, BiDi RTL & Vertical Scripts (`international-bidi-vertical`)
European and Greek diacritics, Unicode UAX #9 BiDi reordering with mixed LTR/RTL numerals and mirrored brackets, and `DirectionVertical` columns.

![International, BiDi RTL & Vertical Scripts: GDI+ vs System.Drawing.Skia](showcase/TypographyStudio/international-bidi-vertical.png)

<details>
<summary><strong>Show the other 5 TypographyStudio specimens</strong></summary>

#### `TextRenderingHint` & Subpixel Hinting (`hinting-rasterization`)
All 6 `TextRenderingHint` modes (`ClearTypeGridFit`, `AntiAliasGridFit`, `AntiAlias`, `SingleBitPerPixelGridFit`, `SingleBitPerPixel`, `SystemDefault`) on light and dark backgrounds at 9pt and 15pt.

![TextRenderingHint & Subpixel Hinting: GDI+ vs System.Drawing.Skia](showcase/TypographyStudio/hinting-rasterization.png)

#### Alignment, Trimming & Hotkeys (`alignment-trimming-hotkeys`)
3x3 `Alignment` x `LineAlignment` grid, all 6 `StringTrimming` modes (including `EllipsisPath`), and `HotkeyPrefix` underlines.

![Alignment, Trimming & Hotkeys: GDI+ vs System.Drawing.Skia](showcase/TypographyStudio/alignment-trimming-hotkeys.png)

#### `MeasureCharacterRanges` & Rich Highlights (`character-ranges`)
`StringFormat.SetMeasurableCharacterRanges` and `Graphics.MeasureCharacterRanges` for multi-line search hits, selections, and inline token highlights.

![MeasureCharacterRanges & Rich Highlights: GDI+ vs System.Drawing.Skia](showcase/TypographyStudio/character-ranges.png)

#### Tabular Ledgers & Custom Tab Stops (`tabular-tabstops`)
`StringFormat.SetTabStops(firstTabOffset, tabStops)` aligning multi-column financial tables in single `DrawString` calls.

![Tabular Ledgers & Custom Tab Stops: GDI+ vs System.Drawing.Skia](showcase/TypographyStudio/tabular-tabstops.png)

#### Brush-Filled & Clipped Typography (`brush-clipped-text`)
`DrawString` with `LinearGradientBrush`, `HatchBrush`, and `TextureBrush`, plus `Graphics.SetClip(textPath)` masking vector artwork inside letterforms.

![Brush-Filled & Clipped Typography: GDI+ vs System.Drawing.Skia](showcase/TypographyStudio/brush-clipped-text.png)

</details>

---

## 3. WeatherDashboard

Location: [`src/samples/WeatherDashboard/`](src/samples/WeatherDashboard/) | Render size: `1280x800`

**ATMOS (`WeatherDashboard`)** is an end-to-end desktop app rather than a test bench. The entire UI is drawn with `System.Drawing`: sky gradients, ambient rain/snow/star particles, translucent cards, vector weather icons, a 24-hour temperature spline and precipitation bar chart, a 7-day range list, wind compass, solar arc, barometer, UV/humidity meters, air quality readout, search bar, preset city pills, and footer telemetry bar.

### Why It Is Useful

- **Real-world application proof:** Shows how a full interactive dashboard behaves on `System.Drawing.Skia`, including live Open-Meteo API requests (with automatic offline fallback via `FallbackWeatherFactory`), 30 FPS ambient animations, and theme changes driven by weather condition and time of day.
- **Live engine switching on Windows:** Click **Skia Shim**, **Native GDI+**, or **Split View** (or press `E`) at runtime to compare both renderers live with a draggable split divider and frame-time HUD. At `1280x800`, `System.Drawing.Skia` renders in 13.0 to 15.4 ms/frame compared to 18.7 to 20.2 ms/frame on Windows GDI+ (1.27x to 1.52x faster).
- **Custom canvas architecture:** Every interactive pill, search input, unit toggle, and forecast row registers a `HitRegion` during painting. `WeatherCanvasControl` handles hover cursors, click dispatch, and 24-hour chart scrubbing directly from those regions, then blits the rendered BGRA buffer into an Avalonia `WriteableBitmap`.
- **Keyboard shortcuts:** `E` cycles engine (`Skia` / `GDI+` / `Split`), `U` toggles °C / °F, `/` focuses city search, `L` auto-locates by IP, `R` refreshes data, and `1` through `5` switch between preset cities (`Amsterdam`, `New York`, `Tokyo`, `Reykjavik`, `Sydney`).

### Projects

- `WeatherDashboard.Core`: `WeatherApiClient` (Open-Meteo forecast, air quality, geocoding, IP location), `FallbackWeatherFactory`, `WmoWeatherCatalog`, `WeatherSnapshot`, `DashboardInteractionState`, `HitRegion`
- `WeatherDashboard.Renderer`: Shared `System.Drawing` renderer split into `WeatherDashboardEngineBase`, `WeatherDashboardRenderer`, `WeatherHeroRenderer`, `WeatherChartsRenderer`, `WeatherGaugesRenderer`, `WeatherIconRenderer`, and `WeatherThemePalette`
- `WeatherDashboard.Engine.Common`: Windows GDI+ engine (`System.Drawing.Common`)
- `WeatherDashboard.Engine.Skia`: Skia engine (`System.Drawing.Skia`)
- `WeatherDashboard`: Avalonia desktop host (`MainWindow` and `WeatherCanvasControl`)

### Side-by-Side Output

#### Clear Sunny Day: Sydney (°C)
Daytime clear-sky theme with upper-left solar bloom, vector sun rays, high UV indicator, and 24-hour spline curve.

![ATMOS Weather: Sydney Clear Sunny Day (GDI+ vs System.Drawing.Skia)](showcase/WeatherDashboard/sydney-clear-day.png)

#### Thunderstorm & Heavy Rain: New York (°F)
Storm palette with falling rain streaks, vector lightning-cloud icon, precipitation bars, and Imperial units (°F, mph, mi).

![ATMOS Weather: New York Thunderstorm (GDI+ vs System.Drawing.Skia)](showcase/WeatherDashboard/newyork-thunderstorm.png)

#### Arctic Snowfall: Reykjavik (°C)
Cold snow palette with drifting snowflakes, low-pressure barometer arc, and wind compass telemetry.

![ATMOS Weather: Reykjavik Arctic Snowfall (GDI+ vs System.Drawing.Skia)](showcase/WeatherDashboard/reykjavik-arctic-snow.png)

#### Clear Starry Night: Tokyo (°C)
Night sky gradient with animated starfield, crescent moon icon, and dark indigo card styling.

![ATMOS Weather: Tokyo Clear Starry Night (GDI+ vs System.Drawing.Skia)](showcase/WeatherDashboard/tokyo-starry-night.png)

---

## Where to Start

- **Checking overall compatibility and exporting benchmark numbers:** Run [`DrawingShowcase`](#1-drawingshowcase) and open the overview suite.
- **Validating reports, invoices, multi-column text, tab stops, or RTL/BiDi:** Run [`TypographyStudio`](#2-typographystudio).
- **Reviewing a complete interactive `System.Drawing` UI with live data:** Run [`WeatherDashboard`](#3-weatherdashboard).
- **Wiring legacy `System.Drawing` code into Avalonia at 60 FPS with zero bitmap copies:** Open the **Live 60fps Avalonia Interop** page inside [`DrawingShowcase`](#1-drawingshowcase).
