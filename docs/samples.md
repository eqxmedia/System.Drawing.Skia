# System.Drawing.Skia Samples

This repository includes seven desktop sample applications under [`src/samples/`](../src/samples/): three dual-engine `System.Drawing` benchmark suites (`DrawingShowcase`, `TypographyStudio`, and `WeatherDashboard`) plus four unmodified third-party NuGet redirection samples (`ScottPlotRedirectSample`, `SvgRedirectSample`, `HtmlRendererRedirectSample`, and `QrCoderRedirectSample`). They serve two purposes: helping developers see how real `System.Drawing` and third-party `System.Drawing.Common` workloads behave on `System.Drawing.Skia`, and giving architects, team leads, and QA engineers hard numbers and visual side-by-side output before committing to a migration off `System.Drawing.Common`.

Every screenshot below was rendered on Windows in Release mode by running the exact same C# drawing code (or unmodified precompiled NuGet binary) against both backends: Microsoft's `System.Drawing.Common` (Windows GDI+) on the left, and `System.Drawing.Skia` (SkiaSharp) on the right.

## Summary

| Sample | What It Covers | Views | Avg. Pixel Match (±12 RGB) | Match Level | Speed vs. Windows GDI+ |
| --- | --- | ---: | ---: | --- | --- |
| [DrawingShowcase](#1-drawingshowcase) | 2D primitives, brushes, paths, regions, transforms, multi-frame GIF/TIFF, EMF/WMF metafiles, `ImageAttributes`, `HDC`/`HRGN`/`DEVMODE` interop, print preview, and 60 FPS Avalonia interop | 19 scenes + interop demo | 97.11% (peak 99.68%) | Near-Identical / Excellent | 1.14x to 4.74x faster (293x–458x on print/spooler; 0/19 slower) |
| [TypographyStudio](#2-typographystudio) | Font metrics, hinting modes, multi-column pagination, tab stops, character ranges, vector text paths, BiDi RTL, and vertical scripts | 10 specimens | 96.27% (peak 98.63%) | Near-Identical / Excellent | 1.49x to 3.79x faster (10/10 metadata match; 0/10 slower) |
| [WeatherDashboard](#3-weatherdashboard) | Full interactive weather dashboard UI with Open-Meteo data, adaptive themes, custom hit-testing, and a live split-curtain view | 4 themes (1280x800) | 92.84% | High Parity | 1.27x to 1.52x faster (0/4 slower) |
| [ScottPlotRedirectSample](#4-scottplotredirectsample) | Unmodified `ScottPlot 4.1.74` NuGet binary redirected via `System.Drawing.Common` facade (WinForms & Avalonia hosts) | 8 charts (680x440) | 97.08% (peak 98.77%) | Near-Identical / Excellent | Up to 2.38x faster (7/8 faster) |
| [SvgRedirectSample](#5-svgredirectsample) | Unmodified `Svg.NET 3.4.8` NuGet binary redirected to `System.Drawing.Skia` with live SVG editor | 4 scenes + live editor (680x425) | 97.58% (peak 98.17%) | Near-Identical / Excellent | 1.02x to 2.61x faster (4/4 faster) |
| [HtmlRendererRedirectSample](#6-htmlrendererredirectsample) | Unmodified `TheArtOfDev.HtmlRenderer 1.6.1` HTML+CSS layout engine redirected to `System.Drawing.Skia` | 3 documents + live editor (680x460) | 92.05% (peak 93.14%) | High Parity | ~1.0x native throughput (5.9 to 9.5 ms) |
| [QrCoderRedirectSample](#7-qrcoderredirectsample) | Unmodified `QRCoder 1.10.0` (`QRCode` & `ArtQRCode`) redirected to `System.Drawing.Skia` | 4 QR styles (539x539) | 98.12% (peak 100.00%) | Bit-Exact / Near-Identical | 1.50x to 4.87x faster (4/4 faster) |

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

- .NET 9 SDK or .NET 10 SDK ([`Directory.Build.props`](../Directory.Build.props) picks the matching target framework automatically).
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

Location: [`src/samples/DrawingShowcase/`](../src/samples/DrawingShowcase/) | Render size: `620x440` (96 DPI)

`DrawingShowcase` exercises the core API surface across `System.Drawing`, `System.Drawing.Drawing2D`, `System.Drawing.Text`, `System.Drawing.Imaging`, and `System.Drawing.Printing`.

### Why It Is Useful

- **For evaluation and sign-off:** On launch, the app runs all 19 scenes through both engines and summarizes average pixel match, peak match, frame timings, and how many scenes are slower than GDI+ (0 out of 19). A **Copy Markdown Report** button exports the full table if you need to attach benchmark numbers to an architecture review or CI ticket.
- **For day-to-day development:** Each scene supports five view modes (Side-by-Side, Curtain Split, Diff Heatmap, Skia Only, and GDI+ Only), a live RGBA pixel inspector on hover, an adjustable `±RGB` tolerance slider (0 to 40), live scene parameter controls (pen width, spline tension, rotation, scale, dash/hatch styles, effect intensity, fill mode), and a toggleable C# code viewer showing the shared source.
- **Zero-copy Avalonia interop:** The included **Live 60fps Avalonia Interop** page leases Avalonia's active Skia canvas via `ISkiaSharpApiLeaseFeature` and wraps it directly using `skCanvas.ToGraphics()` from `System.Drawing.Skia.SkiaExtensions`, letting existing `System.Drawing` code draw at 60 FPS without allocating an intermediate bitmap.

### Projects

- `DrawingShowcase.Abstractions`: `IDrawingEngine`, `SceneDescriptor`, `SceneParameters`, `RenderedFrame`, `SceneCategory`
- `DrawingShowcase.Scenes`: Shared `System.Drawing` drawing code for all 19 scenes
- `DrawingShowcase.Engine.Common`: Windows GDI+ engine (`System.Drawing.Common`)
- `DrawingShowcase.Engine.Skia`: Skia engine (`System.Drawing.Skia`)
- `DrawingShowcase`: Avalonia desktop UI (`CurtainComparisonControl`, `InspectableImageControl`, `LiveInteropCanvas`, `PixelDiff`)

### Side-by-Side Output

#### Enterprise Financial Analytics (`enterprise-dashboard`)
KPI cards, dashed gridlines, a `LinearGradientBrush` area fill, and a cardinal spline trendline (`DrawCurve`).

![Enterprise Financial Analytics: GDI+ vs System.Drawing.Skia](images/DrawingShowcase/sample-enterprise-dashboard.png)

#### Precision Telemetry Dial & Clock (`enterprise-gauge`)
`Matrix` tick rotations, metallic `LinearGradientBrush` bezels, radial `PathGradientBrush` dials, arc zones, and polygon needles.

![Precision Telemetry Dial & Clock: GDI+ vs System.Drawing.Skia](images/DrawingShowcase/sample-enterprise-gauge.png)

#### CAD Mechanical Blueprint (`enterprise-blueprint`)
`HatchBrush` cross-sections, `DashDot` centerlines, bolt-hole circle layout, arcs, and dimension callouts.

![CAD Mechanical Blueprint: GDI+ vs System.Drawing.Skia](images/DrawingShowcase/sample-enterprise-blueprint.png)

#### Linear & Path Gradient Brushes (`brushes-gradients`)
Multi-stop `ColorBlend`, angled `LinearGradientBrush`, radial `PathGradientBrush`, and polygon `SurroundColors` (99.68% pixel match).

![Linear & Path Gradient Brushes: GDI+ vs System.Drawing.Skia](images/DrawingShowcase/sample-brushes-gradients.png)

#### `GraphicsPath`, Warp & Flatten (`paths-studio`)
`FillMode.Alternate` vs. `FillMode.Winding`, `GraphicsPath.Flatten()`, perspective/bilinear `Warp()`, `GetBounds()`, and `GraphicsPathIterator`.

![GraphicsPath, Warp & Flatten: GDI+ vs System.Drawing.Skia](images/DrawingShowcase/sample-paths-studio.png)

#### GDI+ Image Effects Studio (`imaging-effects`)
`System.Drawing.Imaging.Effects` filters (Blur, Sharpen, Brightness/Contrast, Levels, Grayscale, Invert, Sepia, Color Balance, and Tint), running 3.04x faster on Skia.

![GDI+ Image Effects Studio: GDI+ vs System.Drawing.Skia](images/DrawingShowcase/sample-imaging-effects.png)

#### `ImageAttributes` Filter & Wrap Studio (`imaging-attributes`)
`SetRemapTable` (`ColorMap[]`), `SetColorKey` RGB chroma cutouts, `ColorMatrixFlag.SkipGrays` & `AltGrays`, `SetOutputChannel` CMYK plate separation, `SetGamma`, `SetThreshold`, and `SetWrapMode(WrapMode.TileFlipXY)` (93.17% pixel match, 1.84x faster on Skia).

![ImageAttributes Filter & Wrap Studio: GDI+ vs System.Drawing.Skia](images/DrawingShowcase/sample-imaging-attributes.png)

#### Multi-Frame GIF, `ImageAnimator` & Multi-Page TIFF (`imaging-multiframe-tiff`)
4-frame animated GIF89a decoding (`FrameDimension.Time`, `PropertyTagFrameDelay` `0x5100`, `SelectActiveFrame`, and `ImageAnimator`) alongside a 3-page archival TIFF written with `EncoderValue.MultiFrame` and `Image.SaveAdd` (96.60% pixel match, 100% metadata match).

![Multi-Frame GIF, ImageAnimator & TIFF: GDI+ vs System.Drawing.Skia](images/DrawingShowcase/sample-imaging-multiframe-tiff.png)

#### EMF & WMF `Metafile` Recording & Playback (`imaging-metafiles`)
Live `.emf` stream recording with `Graphics.AddMetafileComment`, record-by-record replay via `Graphics.EnumerateMetafile` + `Metafile.PlayRecord`, and 16-bit Aldus Placeable `.wmf` vector record parsing (94.82% pixel match, 1.67x faster on Skia).

![EMF & WMF Metafile Recording & Playback: GDI+ vs System.Drawing.Skia](images/DrawingShowcase/sample-imaging-metafiles.png)

#### `HDC`, `HRGN`, `DEVMODE` & Buffer Pooling (`printing-interop-hdc`)
`Graphics.GetHdc()` + pooled `BufferedGraphicsContext.Allocate(IntPtr)` + `BufferedGraphics.Render(IntPtr)`, `Region.GetHrgn` / `Region.FromHrgn` / `ReleaseHrgn` CSG round-tripping, and 220-byte Unicode `DEVMODEW` / `DEVNAMES` marshaling (98.32% pixel match, 293x faster on Skia).

![HDC, HRGN, DEVMODE & Buffer Pooling: GDI+ vs System.Drawing.Skia](images/DrawingShowcase/sample-printing-interop-hdc.png)

<details>
<summary><strong>Show the other 9 DrawingShowcase scenes</strong></summary>

#### 2D Primitives, Pens & Strokes (`primitives-pens`)
Lines, rectangles, ellipses, arcs, pies, polygons, all `DashStyle` patterns, and `LineCap` / `LineJoin` options.

![2D Primitives, Pens & Strokes: GDI+ vs System.Drawing.Skia](images/DrawingShowcase/sample-primitives-pens.png)

#### Cardinal Splines & Bézier Curves (`curves-splines`)
`DrawCurve`, `DrawClosedCurve`, `FillClosedCurve`, and cubic Bézier curves with control hulls.

![Cardinal Splines & Bézier Curves: GDI+ vs System.Drawing.Skia](images/DrawingShowcase/sample-curves-splines.png)

#### Hatch & Texture Brushes (`brushes-hatch-texture`)
12 `HatchStyle` patterns alongside `TextureBrush` `WrapMode` tiling and flip modes.

![Hatch & Texture Brushes: GDI+ vs System.Drawing.Skia](images/DrawingShowcase/sample-brushes-hatch-texture.png)

#### Region Boolean Ops & Clipping (`regions-clipping`)
`Region.Union`, `Intersect`, `Xor`, `Exclude`, `Complement`, `FillRegion`, and `Graphics.SetClip(GraphicsPath)` with `Save`/`Restore`.

![Region Boolean Ops & Clipping: GDI+ vs System.Drawing.Skia](images/DrawingShowcase/sample-regions-clipping.png)

#### Affine Transforms & Matrix (`transforms-matrix`)
`RotateTransform`, `Matrix.Shear`, `ScaleTransform`, `MatrixOrder.Prepend` vs. `Append`, and nested transform state.

![Affine Transforms & Matrix: GDI+ vs System.Drawing.Skia](images/DrawingShowcase/sample-transforms-matrix.png)

#### Typography, Trimming & Hotkeys (`typography-layout`)
9-point `Alignment` x `LineAlignment`, all 6 `StringTrimming` modes, `HotkeyPrefix` (`Show`/`Hide`/`None`), and `MeasureString` bounds.

![Typography, Trimming & Hotkeys: GDI+ vs System.Drawing.Skia](images/DrawingShowcase/sample-typography-layout.png)

#### RTL BiDi & Vertical Text (`typography-bidi-vertical`)
Unicode UAX #9 BiDi reordering (`DirectionRightToLeft`), `DirectionVertical`, and `GenericDefault` vs. `GenericTypographic`.

![RTL BiDi & Vertical Text: GDI+ vs System.Drawing.Skia](images/DrawingShowcase/sample-typography-bidi-vertical.png)

#### Bitmap, RotateFlip & SystemIcons (`imaging-bitmap-ops`)
`Bitmap` creation, `DrawImage` scaling, `RotateFlip`, `Bitmap.Clone` cropping, `MakeTransparent`, and `SystemIcons`.

![Bitmap, RotateFlip & SystemIcons: GDI+ vs System.Drawing.Skia](images/DrawingShowcase/sample-imaging-bitmap-ops.png)

#### PrintDocument & BufferedGraphics (`printing-buffering`)
Multi-page `PreviewPrintController` rendering and `BufferedGraphicsManager`. Skia renders pages directly in memory without hitting the Windows print spooler (375x faster here).

![PrintDocument & BufferedGraphics: GDI+ vs System.Drawing.Skia](images/DrawingShowcase/sample-printing-buffering.png)

</details>

---

## 2. TypographyStudio

Location: [`src/samples/TypographyStudio/`](../src/samples/TypographyStudio/) | Render size: `680x520` (Per-Monitor DPI-Aware)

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

![Type Specimen & Font Anatomy: GDI+ vs System.Drawing.Skia](images/TypographyStudio/sample-font-anatomy.png)

#### Editorial Multi-Column Flow & Wrapping (`editorial-multicolumn`)
3-column text flow driven by `MeasureString(text, font, layoutArea, sf, out charactersFitted, out linesFilled)` (98.63% pixel match and identical pagination counts).

![Editorial Multi-Column Flow & Wrapping: GDI+ vs System.Drawing.Skia](images/TypographyStudio/sample-editorial-multicolumn.png)

#### `GraphicsPath.AddString` & Vector Outlines (`vector-path-typography`)
Glyph contours converted via `AddString` for outlined gradient headlines, drop shadows, `HatchBrush` stencils, and `GraphicsPath.Warp` perspective text.

![GraphicsPath.AddString & Vector Outlines: GDI+ vs System.Drawing.Skia](images/TypographyStudio/sample-vector-path-typography.png)

#### Transformed, Rotated & Curved Arc Text (`transformed-curved-text`)
Per-glyph tangential placement around a circular seal, `Matrix.Shear` banners, and rotated watermark tiling (3.79x faster on Skia).

![Transformed, Rotated & Curved Arc Text: GDI+ vs System.Drawing.Skia](images/TypographyStudio/sample-transformed-curved-text.png)

#### International, BiDi RTL & Vertical Scripts (`international-bidi-vertical`)
European and Greek diacritics, Unicode UAX #9 BiDi reordering with mixed LTR/RTL numerals and mirrored brackets, and `DirectionVertical` columns.

![International, BiDi RTL & Vertical Scripts: GDI+ vs System.Drawing.Skia](images/TypographyStudio/sample-international-bidi-vertical.png)

<details>
<summary><strong>Show the other 5 TypographyStudio specimens</strong></summary>

#### `TextRenderingHint` & Subpixel Hinting (`hinting-rasterization`)
All 6 `TextRenderingHint` modes (`ClearTypeGridFit`, `AntiAliasGridFit`, `AntiAlias`, `SingleBitPerPixelGridFit`, `SingleBitPerPixel`, `SystemDefault`) on light and dark backgrounds at 9pt and 15pt.

![TextRenderingHint & Subpixel Hinting: GDI+ vs System.Drawing.Skia](images/TypographyStudio/sample-hinting-rasterization.png)

#### Alignment, Trimming & Hotkeys (`alignment-trimming-hotkeys`)
3x3 `Alignment` x `LineAlignment` grid, all 6 `StringTrimming` modes (including `EllipsisPath`), and `HotkeyPrefix` underlines.

![Alignment, Trimming & Hotkeys: GDI+ vs System.Drawing.Skia](images/TypographyStudio/sample-alignment-trimming-hotkeys.png)

#### `MeasureCharacterRanges` & Rich Highlights (`character-ranges`)
`StringFormat.SetMeasurableCharacterRanges` and `Graphics.MeasureCharacterRanges` for multi-line search hits, selections, and inline token highlights.

![MeasureCharacterRanges & Rich Highlights: GDI+ vs System.Drawing.Skia](images/TypographyStudio/sample-character-ranges.png)

#### Tabular Ledgers & Custom Tab Stops (`tabular-tabstops`)
`StringFormat.SetTabStops(firstTabOffset, tabStops)` aligning multi-column financial tables in single `DrawString` calls.

![Tabular Ledgers & Custom Tab Stops: GDI+ vs System.Drawing.Skia](images/TypographyStudio/sample-tabular-tabstops.png)

#### Brush-Filled & Clipped Typography (`brush-clipped-text`)
`DrawString` with `LinearGradientBrush`, `HatchBrush`, and `TextureBrush`, plus `Graphics.SetClip(textPath)` masking vector artwork inside letterforms.

![Brush-Filled & Clipped Typography: GDI+ vs System.Drawing.Skia](images/TypographyStudio/sample-brush-clipped-text.png)

</details>

---

## 3. WeatherDashboard

Location: [`src/samples/WeatherDashboard/`](../src/samples/WeatherDashboard/) | Render size: `1280x800`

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

![ATMOS Weather: Sydney Clear Sunny Day (GDI+ vs System.Drawing.Skia)](images/WeatherDashboard/sample-sydney-clear-day.png)

#### Thunderstorm & Heavy Rain: New York (°F)
Storm palette with falling rain streaks, vector lightning-cloud icon, precipitation bars, and Imperial units (°F, mph, mi).

![ATMOS Weather: New York Thunderstorm (GDI+ vs System.Drawing.Skia)](images/WeatherDashboard/sample-newyork-thunderstorm.png)

#### Arctic Snowfall: Reykjavik (°C)
Cold snow palette with drifting snowflakes, low-pressure barometer arc, and wind compass telemetry.

![ATMOS Weather: Reykjavik Arctic Snowfall (GDI+ vs System.Drawing.Skia)](images/WeatherDashboard/sample-reykjavik-arctic-snow.png)

#### Clear Starry Night: Tokyo (°C)
Night sky gradient with animated starfield, crescent moon icon, and dark indigo card styling.

![ATMOS Weather: Tokyo Clear Starry Night (GDI+ vs System.Drawing.Skia)](images/WeatherDashboard/sample-tokyo-starry-night.png)

---

## 4. ScottPlotRedirectSample

Location: [`src/samples/RedirectSamples/ScottPlotRedirectSample/`](../src/samples/RedirectSamples/ScottPlotRedirectSample/) | Render size: `680x440`

`ScottPlotRedirectSample` loads the precompiled **`ScottPlot 4.1.74`** NuGet package (compiled strictly against Microsoft's `System.Drawing.Common`) and redirects all `System.Drawing.*` calls at runtime through the `System.Drawing.Common.Facade` type-forwarding assembly into `System.Drawing.Skia`. It includes both a hybrid Windows Forms host (running native GDI+ and redirected Skia side by side in the same process) and a cross-platform Avalonia desktop host.

| Chart | Parity (±12 RGB) | Match Level | Mean Δ | GDI+ (ms) | Skia (ms) | Speed vs. GDI+ |
| --- | ---: | --- | ---: | ---: | ---: | ---: |
| Multi-Axis Radar / Spider Chart | **98.77%** | Near-Identical | 0.51 | 4.54 | 5.42 | 1.19× slower |
| Platform Share Donut / Pie | **98.25%** | Near-Identical | 1.00 | 7.40 | 3.12 | **2.38× faster** |
| Radial KPI Gauges | **97.95%** | Excellent Parity | 1.19 | 6.27 | 5.44 | **1.15× faster** |
| 2D Interference Heatmap & Colorbar | **97.61%** | Excellent Parity | 0.89 | 6.45 | 5.24 | **1.23× faster** |
| Dynamic Quarterly Throughput (Bar) | **97.23%** | Excellent Parity | 0.78 | 4.59 | 2.62 | **1.75× faster** |
| Financial Candlesticks (OHLC) | **96.11%** | Excellent Parity | 0.97 | 5.25 | 3.34 | **1.57× faster** |
| Live Telemetry Scatter & Trend | **95.47%** | Excellent Parity | 1.18 | 5.44 | 4.09 | **1.33× faster** |
| Live Harmonic Signal Comparison | **95.24%** | Excellent Parity | 1.22 | 6.54 | 4.92 | **1.33× faster** |

### Side-by-Side Output

#### Live Harmonic Signal Comparison (`harmonic-signal`)
![ScottPlot 4 Live Harmonic Signal Comparison: GDI+ vs System.Drawing.Skia](images/ScottPlotRedirectSample/sample-harmonic-signal.png)

#### Platform Share Donut / Pie (`platform-donut-pie`)
![ScottPlot 4 Platform Share Donut / Pie: GDI+ vs System.Drawing.Skia](images/ScottPlotRedirectSample/sample-platform-donut-pie.png)

#### 2D Interference Heatmap & Colorbar (`interference-heatmap`)
![ScottPlot 4 2D Interference Heatmap: GDI+ vs System.Drawing.Skia](images/ScottPlotRedirectSample/sample-interference-heatmap.png)

#### Financial Candlesticks (OHLC) (`financial-candlesticks`)
![ScottPlot 4 Financial Candlesticks: GDI+ vs System.Drawing.Skia](images/ScottPlotRedirectSample/sample-financial-candlesticks.png)

<details>
<summary><strong>Show the other 4 ScottPlotRedirectSample charts</strong></summary>

#### Dynamic Quarterly Throughput (`quarterly-bar-chart`)
![ScottPlot 4 Dynamic Quarterly Throughput: GDI+ vs System.Drawing.Skia](images/ScottPlotRedirectSample/sample-quarterly-bar-chart.png)

#### Live Telemetry Scatter & Trend (`telemetry-scatter`)
![ScottPlot 4 Live Telemetry Scatter: GDI+ vs System.Drawing.Skia](images/ScottPlotRedirectSample/sample-telemetry-scatter.png)

#### Multi-Axis Radar / Spider Chart (`multi-axis-radar`)
![ScottPlot 4 Multi-Axis Radar Chart: GDI+ vs System.Drawing.Skia](images/ScottPlotRedirectSample/sample-multi-axis-radar.png)

#### Radial KPI Gauges (`radial-kpi-gauges`)
![ScottPlot 4 Radial KPI Gauges: GDI+ vs System.Drawing.Skia](images/ScottPlotRedirectSample/sample-radial-kpi-gauges.png)

</details>

---

## 5. SvgRedirectSample

Location: [`src/samples/RedirectSamples/SvgRedirectSample/`](../src/samples/RedirectSamples/SvgRedirectSample/) | Render size: `680x425`

`SvgRedirectSample` runs unmodified **`Svg.NET 3.4.8`** (`Svg.dll`) inside an Avalonia desktop app via `System.Drawing.Common` type-forwarding. It exercises hierarchical `<g>` matrix transforms, `viewBox` scaling, `LinearGradientBrush` and `PathGradientBrush` radial stops with `Region.Exclude` outer-ring clipping, `CompositingQuality.HighQuality` 2.2 linear-gamma opacity blending, dashed cubic Bézier curves, and SVG typography, and includes a live editable SVG markup playground.

| SVG Scene | Parity (±12 RGB) | Match Level | Mean Δ | GDI+ (ms) | Skia (ms) | Speed vs. GDI+ |
| --- | ---: | --- | ---: | ---: | ---: | ---: |
| Precision Telemetry Gauge | **98.17%** | Near-Identical | 1.32 | 14.53 | 5.58 | **2.61× faster** |
| Parametric Vector Mandala | **97.70%** | Excellent Parity | 1.56 | 25.62 | 13.14 | **1.95× faster** |
| Architectural CAD Schematic | **97.24%** | Excellent Parity | 2.15 | 15.41 | 15.08 | **1.02× faster** |
| Isometric Cloud Topology | **97.21%** | Excellent Parity | 2.29 | 22.06 | 15.99 | **1.38× faster** |

### Side-by-Side Output

#### Isometric Cloud Topology (`isometric-cloud-topology`)
![Svg.NET Isometric Cloud Topology: GDI+ vs System.Drawing.Skia](images/SvgRedirectSample/sample-isometric-cloud-topology.png)

#### Precision Telemetry Gauge (`precision-telemetry-gauge`)
![Svg.NET Precision Telemetry Gauge: GDI+ vs System.Drawing.Skia](images/SvgRedirectSample/sample-precision-telemetry-gauge.png)

#### Parametric Vector Mandala (`parametric-vector-mandala`)
![Svg.NET Parametric Vector Mandala: GDI+ vs System.Drawing.Skia](images/SvgRedirectSample/sample-parametric-vector-mandala.png)

#### Architectural CAD Schematic (`architectural-cad-schematic`)
![Svg.NET Architectural CAD Schematic: GDI+ vs System.Drawing.Skia](images/SvgRedirectSample/sample-architectural-cad-schematic.png)

---

## 6. HtmlRendererRedirectSample

Location: [`src/samples/RedirectSamples/HtmlRendererRedirectSample/`](../src/samples/RedirectSamples/HtmlRendererRedirectSample/) | Render size: `680x460`

`HtmlRendererRedirectSample` hosts **`TheArtOfDev.HtmlRenderer.WinForms 1.6.1`** (`HtmlRender.RenderGdiPlus`) on `System.Drawing.Skia` inside an Avalonia desktop UI. It measures thousands of individual word runs, lays out HTML tables and CSS box-model borders, margins, and padding, renders bold and italic font families, and supports live HTML + CSS editing without `gdiplus.dll` or `libgdiplus`.

| HTML + CSS Document | Parity (±12 RGB) | Match Level | Mean Δ | GDI+ (ms) | Skia (ms) | Speed vs. GDI+ |
| --- | ---: | --- | ---: | ---: | ---: | ---: |
| Executive Invoice & Ledger | **93.14%** | High Parity | 9.08 | 6.86 | 9.48 | 1.38× slower |
| Developer Release Notes | **92.85%** | High Parity | 11.60 | 5.79 | 5.88 | ~1.00× parity |
| Editorial Article & Quote | **90.17%** | High Parity | 15.46 | 6.14 | 6.48 | 1.06× slower |

### Side-by-Side Output

#### Executive Invoice & Ledger (`executive-invoice-ledger`)
![HtmlRenderer Executive Invoice & Ledger: GDI+ vs System.Drawing.Skia](images/HtmlRendererRedirectSample/sample-executive-invoice-ledger.png)

#### Developer Release Notes (`developer-release-notes`)
![HtmlRenderer Developer Release Notes: GDI+ vs System.Drawing.Skia](images/HtmlRendererRedirectSample/sample-developer-release-notes.png)

#### Editorial Article & Quote (`editorial-article-quote`)
![HtmlRenderer Editorial Article & Quote: GDI+ vs System.Drawing.Skia](images/HtmlRendererRedirectSample/sample-editorial-article-quote.png)

---

## 7. QrCoderRedirectSample

Location: [`src/samples/RedirectSamples/QrCoderRedirectSample/`](../src/samples/RedirectSamples/QrCoderRedirectSample/) | Render size: `539x539`

`QrCoderRedirectSample` redirects **`QRCoder 1.10.0`**'s `System.Drawing.Common`-based `QRCode` and `ArtQRCode` renderers to `System.Drawing.Skia`, achieving **100.00% bit-exact pixel output** on standard high-contrast QR matrices and **up to 4.87× faster** rendering on dotted `ArtQRCode` matrices and custom vector-badged QR codes.

| QR Code Style | Parity (±12 RGB) | Match Level | Mean Δ | GDI+ (ms) | Skia (ms) | Speed vs. GDI+ |
| --- | ---: | --- | ---: | ---: | ---: | ---: |
| Classic High-Contrast QR | **100.00%** | Bit-Exact | 0.00 | 4.57 | 2.65 | **1.73× faster** |
| Branded QR & Vector Logo Badge | **99.46%** | Near-Identical | 0.37 | 5.88 | 3.92 | **1.50× faster** |
| ArtQRCode Dotted Matrix | **97.41%** | Excellent Parity | 5.88 | 19.23 | 3.95 | **4.87× faster** |
| ArtQRCode Custom Rounded Finders | **95.60%** | Excellent Parity | 8.36 | 12.56 | 4.15 | **3.02× faster** |

### Side-by-Side Output

#### Classic High-Contrast QR: 100.00% Bit-Exact (`classic-high-contrast-qr`)
![QRCoder Classic High-Contrast QR: GDI+ vs System.Drawing.Skia](images/QrCoderRedirectSample/sample-classic-high-contrast-qr.png)

#### Branded QR & Vector Logo Badge (`branded-qr-vector-badge`)
![QRCoder Branded QR & Vector Logo Badge: GDI+ vs System.Drawing.Skia](images/QrCoderRedirectSample/sample-branded-qr-vector-badge.png)

#### ArtQRCode Dotted Matrix: 4.87× Faster (`artqrcode-dotted-matrix`)
![QRCoder ArtQRCode Dotted Matrix: GDI+ vs System.Drawing.Skia](images/QrCoderRedirectSample/sample-artqrcode-dotted-matrix.png)

#### ArtQRCode Custom Rounded Finders (`artqrcode-rounded-finders`)
![QRCoder ArtQRCode Custom Rounded Finders: GDI+ vs System.Drawing.Skia](images/QrCoderRedirectSample/sample-artqrcode-rounded-finders.png)

---

## Where to Start

- **Checking overall compatibility and exporting benchmark numbers:** Run [`DrawingShowcase`](#1-drawingshowcase) and open the overview suite.
- **Validating reports, invoices, multi-column text, tab stops, or RTL/BiDi:** Run [`TypographyStudio`](#2-typographystudio).
- **Reviewing a complete interactive `System.Drawing` UI with live data:** Run [`WeatherDashboard`](#3-weatherdashboard).
- **Redirecting precompiled third-party `System.Drawing.Common` NuGet packages (`ScottPlot`, `Svg.NET`, `HtmlRenderer`, `QRCoder`):** Explore [`ScottPlotRedirectSample`](#4-scottplotredirectsample), [`SvgRedirectSample`](#5-svgredirectsample), [`HtmlRendererRedirectSample`](#6-htmlrendererredirectsample), and [`QrCoderRedirectSample`](#7-qrcoderredirectsample).
- **Wiring legacy `System.Drawing` code into Avalonia at 60 FPS with zero bitmap copies:** Open the **Live 60fps Avalonia Interop** page inside [`DrawingShowcase`](#1-drawingshowcase).
