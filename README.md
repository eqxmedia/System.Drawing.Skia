# System.Drawing.Skia

![System.Drawing.Skia Hero Banner (rendered 100% by System.Drawing.Skia)](https://raw.githubusercontent.com/eqxmedia/System.Drawing.Skia/v1.1.2/docs/images/readme-banner.png)

[![.NET (master)](https://github.com/eqxmedia/System.Drawing.Skia/actions/workflows/ci.yml/badge.svg?branch=master)](https://github.com/eqxmedia/System.Drawing.Skia/actions/workflows/ci.yml?query=branch%3Amaster) [![.NET (dev)](https://github.com/eqxmedia/System.Drawing.Skia/actions/workflows/ci.yml/badge.svg?branch=dev)](https://github.com/eqxmedia/System.Drawing.Skia/actions/workflows/ci.yml?query=branch%3Adev) [![Quality Gate Status](https://sonarcloud.io/api/project_badges/measure?project=eqxmedianl_System.Drawing.Skia&metric=alert_status)](https://sonarcloud.io/summary/new_code?id=eqxmedianl_System.Drawing.Skia) [![NuGet Version](https://img.shields.io/nuget/v/EQXMedia.System.Drawing.Skia.svg)](https://www.nuget.org/packages/EQXMedia.System.Drawing.Skia/) [![NuGet Downloads](https://img.shields.io/nuget/dt/EQXMedia.System.Drawing.Skia.svg)](https://www.nuget.org/packages/EQXMedia.System.Drawing.Skia/) [![License](https://img.shields.io/github/license/eqxmedia/System.Drawing.Skia.svg)](https://github.com/eqxmedia/System.Drawing.Skia/blob/v1.1.2/LICENSE)

**Keep your `System.Drawing` code. Ship it everywhere .NET runs. Run faster than Windows GDI+.**

**`System.Drawing.Skia`** is a drop-in replacement for Microsoft's Windows-only `System.Drawing.Common`, built purely on [SkiaSharp](https://github.com/mono/SkiaSharp) with zero dependency on `gdiplus.dll` or `libgdiplus`.

| 100% API Parity | 10+ Platforms | 97.3%+ GDI+ Parity | 1.4x - 4.9x Faster | NativeAOT Ready | Production Hardened |
| :---: | :---: | :---: | :---: | :---: | :---: |
| All **182** exported types, `0` stubs | Desktop, Server, Mobile & WASM | CI-gated across **52 views** (up to **100% bit-exact**) | Faster than Windows GDI+ on every suite | `<IsAotCompatible>true</IsAotCompatible>`, `0` warnings | **750+ tests**, >85% coverage, `0` `unsafe` in portable builds |

---

## Why Engineering Teams Choose System.Drawing.Skia

- **Eliminate Multi-Month Rewrite Risk:** Exact `System.Drawing.Common` namespaces, signatures, and binary contracts let you keep existing rendering, charting, and reporting code untouched.
- **Rescue Windows-Only & WinForms NuGet Dependencies:** Type-forwarding redirection lets unmodified precompiled third-party libraries (even legacy WinForms packages) run off Windows without waiting for upstream rewrites.
- **Lower Infrastructure Cost:** Move Windows-bound workloads to slim Linux containers and cloud functions with no native `libgdiplus` setup or cross-distro rendering drift.
- **Automated Visual & Speed Guarantees:** Every push is gated in CI against Windows GDI+ for pixel parity, match level, and relative throughput alongside SonarQube static analysis.

---

## Quick Start (2-Minute Migration)

### 1. Swap the Package Reference

```bash
dotnet remove package System.Drawing.Common
dotnet add package EQXMedia.System.Drawing.Skia
```

### 2. Run Your Existing Code Anywhere

```csharp
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

using var bitmap = new Bitmap(600, 320);
using var g = Graphics.FromImage(bitmap);

g.SmoothingMode = SmoothingMode.AntiAlias;
g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

var cardRect = new Rectangle(24, 24, 552, 272);
using var background = new LinearGradientBrush(
    cardRect,
    Color.FromArgb(15, 23, 42),
    Color.FromArgb(30, 58, 138),
    LinearGradientMode.ForwardDiagonal);

g.FillRectangle(background, cardRect);

using var titleFont = new Font("Arial", 22, FontStyle.Bold);
using var subtitleFont = new Font("Arial", 12, FontStyle.Regular);

g.DrawString("System.Drawing.Skia", titleFont, Brushes.White, new PointF(48, 56));
g.DrawString(
    "Familiar System.Drawing code, running everywhere .NET runs.",
    subtitleFont,
    Brushes.LightSkyBlue,
    new PointF(48, 102));

bitmap.Save("banner.png", ImageFormat.Png);
```

---

## Ideal Use Cases

- **Legacy `.NET Framework` & WinForms Modernization:** Port custom controls, complex typography, and EMF/WMF metafile pipelines to modern .NET without rewriting rendering logic.
- **Unblocking Third-Party Dependencies:** Keep precompiled WinForms-era charting, HTML, SVG, QR/barcode, and reporting packages working on Linux, macOS, and Avalonia hosts.
- **Containerized & Serverless Document Pipelines:** Generate charts, invoices, thumbnails, multi-page TIFFs, and vector PDFs inside Alpine (`musl`) containers or NativeAOT microservices.
- **Cross-Platform Desktop, Mobile, WebAssembly & 2D Games:** Drive live 60 FPS UI canvases in Avalonia or Blazor WASM and high-FPS 2D render loops from a single `System.Drawing` codebase.
- **Enterprise Printing & Diagnostics:** Reuse `PrintDocument` printing/previews and `Graphics.CopyFromScreen` capture workflows consistently across operating systems.

---

## Third-Party & WinForms NuGet Redirection

When an application depends on a precompiled NuGet package built against `System.Drawing` or `System.Drawing.Common` (including Windows-only WinForms packages), .NET's `AssemblyLoadContext` requires any resolved assembly to share the `System.Drawing.Common` simple name.

Pairing the [`EQXMedia.System.Drawing.Skia.Facade`](https://www.nuget.org/packages/EQXMedia.System.Drawing.Skia.Facade/) NuGet package (a lightweight type-forwarding `System.Drawing.Common.dll` facade) with build-time replacement or a scoped `AssemblyLoadContext` redirects those binaries straight to `System.Drawing.Skia` with no recompilation. See the [Third-Party Library Redirection Guide](https://github.com/eqxmedia/System.Drawing.Skia/blob/v1.1.2/docs/third-party-redirection.md) for `.csproj` snippets, C# code, and trade-offs.

### Verified Unmodified Packages (GDI+ vs. `System.Drawing.Skia`)

Full working WinForms and Avalonia samples plus 19 side-by-side visual cards are documented in [`docs/samples.md`](https://github.com/eqxmedia/System.Drawing.Skia/blob/v1.1.2/docs/samples.md):

| Precompiled NuGet Package | Sample | Scenes | Avg. Parity (±12) | Match Level | Speed vs. Windows GDI+ |
| --- | --- | ---: | ---: | --- | --- |
| **`ScottPlot 4.1.74`** | [`ScottPlotRedirectSample`](https://github.com/eqxmedia/System.Drawing.Skia/blob/v1.1.2/docs/samples.md#4-scottplotredirectsample) | 8 charts | **97.08%** *(peak 98.77%)* | Near-Identical / Excellent | **Up to 2.38x faster** |
| **`Svg.NET 3.4.8`** | [`SvgRedirectSample`](https://github.com/eqxmedia/System.Drawing.Skia/blob/v1.1.2/docs/samples.md#5-svgredirectsample) | 4 vector scenes | **97.58%** *(peak 98.17%)* | Near-Identical / Excellent | **1.02x - 2.61x faster** |
| **`HtmlRenderer.WinForms 1.6.1`** | [`HtmlRendererRedirectSample`](https://github.com/eqxmedia/System.Drawing.Skia/blob/v1.1.2/docs/samples.md#6-htmlrendererredirectsample) | 3 HTML+CSS docs | **92.05%** *(peak 93.14%)* | High Parity | **~1.0x native throughput** |
| **`QRCoder 1.10.0`** | [`QrCoderRedirectSample`](https://github.com/eqxmedia/System.Drawing.Skia/blob/v1.1.2/docs/samples.md#7-qrcoderredirectsample) | 4 QR styles | **98.12%** *(peak 100.00%)* | Bit-Exact / Near-Identical | **1.50x - 4.87x faster** |

---

## Capabilities, Platforms & Guides

### API Coverage

| Area | Namespace | Capabilities |
| --- | --- | --- |
| **Core Drawing & Images** | `System.Drawing` | `Graphics` (including [Screen Capture](https://github.com/eqxmedia/System.Drawing.Skia/blob/v1.1.2/docs/screen-capture.md) and [GDI Handle Interop](https://github.com/eqxmedia/System.Drawing.Skia/blob/v1.1.2/docs/gdi-handle-interop.md)), `Bitmap`, `Image`, `Icon`, `Pen`, `Brushes`, `Color`, `Region`, `Font`, `FontFamily`, `StringFormat`, `SystemColors`, `SystemFonts`, `SystemIcons`, `BufferedGraphics` |
| **2D Vector Graphics** | `System.Drawing.Drawing2D` | `GraphicsPath`, `Matrix`, `LinearGradientBrush`, `PathGradientBrush`, `HatchBrush`, `TextureBrush`, custom dash caps, line joins, cardinal splines, Bézier curves, path warping & flattening |
| **Typography & Layout** | `System.Drawing.Text` | `PrivateFontCollection`, `InstalledFontCollection`, all `TextRenderingHint` modes, word wrapping, alignment, ellipsis trimming, tab stops, hotkey prefixes, character range measurement, BiDi RTL, and vertical text |
| **Imaging & Formats** | `System.Drawing.Imaging` | PNG, JPEG, BMP, multi-frame animated GIF & WebP, multi-page TIFF (`SaveAdd`), EMF & WMF `Metafile` recording/playback, ICO, `ImageAnimator`, full `ImageAttributes` pipeline, and `LockBits` |
| **Printing & Previews** | `System.Drawing.Printing` | `PrintDocument`, `PageSettings`, `PrinterSettings` (`InstalledPrinters`, `DEVMODE`/`DEVNAMES`), `StandardPrintController` ([WinSpool, CUPS, PrintManager, AirPrint, Browser & Vector PDF](https://github.com/eqxmedia/System.Drawing.Skia/blob/v1.1.2/docs/printing.md)), and `PreviewPrintController` |

### Supported Targets

- **Desktop & Server** (`net8.0`, `net9.0`, `net10.0`, `net11.0`): Windows, Linux (`x64`, `ARM64`, `musl`/Alpine), FreeBSD, and macOS (Intel & Apple Silicon)
- **Mobile & Apple UIKit** (`netX.0-android`, `netX.0-ios`, `netX.0-maccatalyst`, `netX.0-tvos`): Android phones/tablets/TV, iOS, Mac Catalyst, and tvOS
- **WebAssembly** (`net8.0-browser`, `net9.0-browser`, `net10.0-browser`, `net11.0-browser`): Blazor WebAssembly, Avalonia Browser, and standalone WASM apps

### Documentation

- [Migration Guide (`System.Drawing.Common` & `libgdiplus`)](https://github.com/eqxmedia/System.Drawing.Skia/blob/v1.1.2/docs/migration-guide.md): Step-by-step migration playbook, slim Docker/Alpine Dockerfiles, container fonts, and rollout checklist
- [Samples & Visual Parity Showcase](https://github.com/eqxmedia/System.Drawing.Skia/blob/v1.1.2/docs/samples.md): 7 sample apps and 52 side-by-side GDI+ vs. Skia comparisons
- [Third-Party Library Redirection Guide](https://github.com/eqxmedia/System.Drawing.Skia/blob/v1.1.2/docs/third-party-redirection.md): Facade setup, build-time replacement, and `AssemblyLoadContext` examples
- [Avalonia UI & SkiaSharp Interop Guide](https://github.com/eqxmedia/System.Drawing.Skia/blob/v1.1.2/docs/avalonia-and-skiasharp-interop.md): Zero-copy 60 FPS `ISkiaSharpApiLeaseFeature` + `ToGraphics()` and hybrid SkiaSharp recipes
- [Advanced Imaging, Effects & Metafiles Guide](https://github.com/eqxmedia/System.Drawing.Skia/blob/v1.1.2/docs/imaging-and-metafiles.md): Multi-page TIFF (`SaveAdd`), animated GIF, `ImageAttributes`, `Imaging.Effects`, and EMF/WMF `Metafile`
- [Performance, NativeAOT & Trimming Guide](https://github.com/eqxmedia/System.Drawing.Skia/blob/v1.1.2/docs/performance-and-aot.md): NativeAOT publishing, throughput tuning, and the 52-view CI parity & speed gate
- [Browser & WebAssembly Development Guide](https://github.com/eqxmedia/System.Drawing.Skia/blob/v1.1.2/docs/browser-webassembly.md): Blazor WebAssembly & Avalonia Browser setup, font loading, CSP-safe printing, canvas/screen capture, and WASM best practices
- [Cross-Platform & TFM Support Guide](https://github.com/eqxmedia/System.Drawing.Skia/blob/v1.1.2/docs/platform-support.md): TFM matrix, OS particularities, workloads, and source builds
- [Cross-Platform Printing & Print Preview Guide](https://github.com/eqxmedia/System.Drawing.Skia/blob/v1.1.2/docs/printing.md): Native OS spoolers, AirPrint, Browser printing, and vector PDF export
- [Cross-Platform Screen Capture Guide](https://github.com/eqxmedia/System.Drawing.Skia/blob/v1.1.2/docs/screen-capture.md): `Graphics.CopyFromScreen` across Windows, X11/XCB, Wayland, macOS, Android, iOS, and Browser
- [Cross-Platform GDI Handle Interop Guide](https://github.com/eqxmedia/System.Drawing.Skia/blob/v1.1.2/docs/gdi-handle-interop.md): `HBITMAP`, `HICON`, `HFONT`, `HDC`, `HWND`, and `HPALETTE`

---

## Visual Parity & Performance Benchmarks

Every scene below is rendered side-by-side in Release builds against Windows GDI+ (`System.Drawing.Common` / `gdiplus.dll`) using identical `System.Drawing` call sequences. A pixel matches when its maximum per-channel RGB delta is within `±12` (out of `255`), accounting only for sub-pixel anti-aliasing and ClearType vs. grayscale edge filtering.

| Benchmark Suite | Scenes | Avg. Pixel Match (±12) | Peak Scene Match | Mean RGB Δ (0-255) | Speedup vs. Windows GDI+ |
| --- | ---: | ---: | ---: | ---: | ---: |
| **2D Graphics, Vector & Imaging Showcase** | 19 | **97.11%** | 99.68% | 2.24 | **1.14x - 4.74x faster** *(19/19 faster)* |
| **Typography & Text Layout Studio** | 10 | **96.13%** | 98.63% | 3.62 | **1.52x - 3.21x faster** *(10/10 faster)* |
| **Real-Time 2D Game Rendering (1152x680 & 1080p)** | 11 | **98.90%** *(99.25% @ ±24)* | 99.61% | 0.92 | **1.72x - 2.09x faster** *(~289 FPS @ 1080p)* |
| **Combined Total** | **40** | **97.36%** | **99.68%** | **2.22** | **Faster across every suite** |

<details>
<summary><strong>1. 2D Graphics, Vector & Imaging Parity (19 Scenes, 620x440, 96 DPI)</strong></summary>

| Scene | Pixel Match (±12) | Mean RGB Δ | GDI+ (ms) | Skia (ms) | Speedup |
| --- | ---: | ---: | ---: | ---: | ---: |
| Linear & Path Gradient Brushes | **99.68%** | 0.51 | 3.57 | 1.73 | **2.07x** |
| Precision Telemetry Dial & Clock | **98.89%** | 0.46 | 3.65 | 1.51 | **2.42x** |
| Cardinal Splines & Bézier Curves | **98.85%** | 0.52 | 4.34 | 1.28 | **3.40x** |
| 2D Primitives, Pens & Strokes | **98.66%** | 0.54 | 3.60 | 0.93 | **3.86x** |
| Region Boolean Ops & Clipping | **98.53%** | 0.70 | 3.25 | 0.80 | **4.08x** |
| CAD Mechanical Blueprint | **98.52%** | 0.68 | 2.99 | 0.85 | **3.52x** |
| `HDC`, `HRGN`, `DEVMODE` & Buffer Pooling | **98.32%** | 2.15 | 828.88 | 2.83 | **293.04x**¹ |
| Transforms & Matrix | **98.01%** | 0.76 | 4.00 | 1.21 | **3.29x** |
| Image Effects & `ColorMatrix` | **97.80%** | 1.48 | 11.05 | 3.63 | **3.04x** |
| Hatch & Texture Brushes | **97.37%** | 1.81 | 3.25 | 1.04 | **3.11x** |
| RTL BiDi & Vertical Text | **97.29%** | 3.10 | 2.69 | 0.87 | **3.09x** |
| `GraphicsPath`, Warp & Flatten | **97.23%** | 1.80 | 2.91 | 0.72 | **4.03x** |
| Multi-Frame GIF, `ImageAnimator` & TIFF `SaveAdd` | **96.60%** | 2.95 | 7.68 | 6.75 | **1.14x** |
| Enterprise Financial Analytics | **96.29%** | 3.60 | 3.56 | 1.64 | **2.17x** |
| Bitmap & Pixel Operations (`LockBits`) | **96.06%** | 2.26 | 5.20 | 1.33 | **3.91x** |
| Typography & Multi-Line Layout | **96.05%** | 5.30 | 2.60 | 0.99 | **2.61x** |
| EMF & WMF `Metafile` Recording & Playback | **94.82%** | 3.66 | 6.04 | 3.63 | **1.67x** |
| `ImageAttributes` Filter & Wrap Studio | **93.17%** | 2.69 | 9.48 | 5.16 | **1.84x** |
| Print Preview & `BufferedGraphics` | **92.97%** | 7.53 | 477.86 | 1.04 | **458.73x**¹ |
| **Average (19 Scenes)** | **97.11%** | **2.24** | N/A | N/A | **0 / 19 slower** |

¹ *`PreviewPrintController` in `System.Drawing.Skia` rasterizes print pages directly in-memory without querying the Windows print spooler.*

</details>

<details>
<summary><strong>2. Typography & Text Layout Parity (10 Specimens, 680x520, Per-Monitor DPI-Aware)</strong></summary>

| Specimen | Pixel Match (±12) | Mean RGB Δ | GDI+ (ms) | Skia (ms) | Speedup |
| --- | ---: | ---: | ---: | ---: | ---: |
| Editorial Multi-Column Flow & Wrapping | **98.63%** | 0.61 | 6.15 | 2.89 | **2.13x** |
| Tabular Ledgers & Custom Tab Stops | **97.29%** | 3.64 | 4.58 | 1.48 | **3.11x** |
| Alignment, Ellipsis Trimming & Hotkeys | **97.28%** | 3.44 | 3.87 | 1.50 | **2.57x** |
| Transformed, Rotated & Curved Arc Text | **96.10%** | 1.80 | 6.47 | 2.02 | **3.21x** |
| `GraphicsPath.AddString` & Vector Outlines | **95.95%** | 2.06 | 6.12 | 3.47 | **1.76x** |
| Brush-Filled & Clipped Typography | **95.92%** | 2.33 | 5.75 | 3.58 | **1.61x** |
| Type Specimen & `FontFamily` Anatomy | **95.66%** | 3.47 | 5.42 | 2.23 | **2.43x** |
| International, BiDi RTL & Vertical Scripts | **95.29%** | 8.90 | 5.19 | 2.52 | **2.06x** |
| `MeasureCharacterRanges` & Highlights | **95.16%** | 3.38 | 4.30 | 1.95 | **2.21x** |
| `TextRenderingHint` & Subpixel Hinting | **94.08%** | 6.56 | 4.43 | 2.91 | **1.52x** |
| **Average (10 Specimens)** | **96.13%** | **3.62** | N/A | N/A | **0 / 10 slower** |

</details>

<details>
<summary><strong>3. Real-Time 2D Rendering Throughput & Parity (11 Scenes, 1152x680 & 1080p)</strong></summary>

Measured across 11 complex 2D side-scroller scenes (layered gradients, parallax mountains, dynamic torchlight & snow effects, vector sprites, and HUD typography) rendered purely through `System.Drawing`:

- **Visual Parity (1152x680, 11 scenes):** **98.90%** average pixel match at `±12` (**99.25%** at `±24`, up to **99.61%** peak scene match, mean RGB channel delta **0.92** / 255).
- **Warm Steady-State Throughput:**
  - **1152x680:** `2.30 ms/frame` (**434.8 FPS**) on `System.Drawing.Skia` vs. `3.97 ms/frame` (**252.1 FPS**) on Windows GDI+ (**1.73x faster**).
  - **1920x1080 (Full HD):** `3.37 - 3.59 ms/frame` (**278 - 297 FPS**) on `System.Drawing.Skia` vs. `6.88 - 7.35 ms/frame` (**136 - 145 FPS**) on Windows GDI+ (**2.00x - 2.09x faster**).

</details>

---

## SkiaSharp Interoperability (`SkiaExtensions`)

`System.Drawing.SkiaExtensions` provides bidirectional conversions between `System.Drawing` and `SkiaSharp` types, enabling zero-copy rendering onto live `SKCanvas` surfaces (such as Avalonia UI's `ISkiaSharpApiLease`, `SKSurface`, or `SKCanvasView`) and seamless mixing of native Skia shaders or filters into existing `System.Drawing` code.

| `System.Drawing` Type | -> SkiaSharp | SkiaSharp Type | -> `System.Drawing` |
| --- | --- | --- | --- |
| `Graphics` | `graphics.ToSKCanvas()` | `SKCanvas` | `canvas.ToGraphics()` |
| `Bitmap` | `bitmap.ToSKBitmap()` | `SKBitmap` | `skBitmap.ToBitmap()` |
| `Font` | `font.ToSKFont()` | `SKFont` | `skFont.ToFont()` |
| `FontStyle` | `style.ToSKFontStyle()` | `SKFontStyle` | `skStyle.ToDrawingFontStyle()` |
| `Color` | `color.ToSKColor()` | `SKColor` | `skColor.ToDrawingColor()` |
| `Point` / `PointF` | `pt.ToSKPoint()`, `pt.ToSKPointI()` | `SKPoint` / `SKPointI` | `skPt.ToDrawingPoint()`, `skPt.ToDrawingPointF()` |
| `Size` / `SizeF` | `sz.ToSKSize()`, `sz.ToSKSizeI()` | `SKSize` / `SKSizeI` | `skSz.ToDrawingSize()`, `skSz.ToDrawingSizeF()` |
| `Rectangle` / `RectangleF` | `rc.ToSKRect()`, `rc.ToSKRectI()` | `SKRect` / `SKRectI` | `skRc.ToDrawingRectangle()`, `skRc.ToDrawingRectangleF()` |

### 1. Zero-Copy `SKCanvas` <-> `Graphics` Interop

```csharp
using System.Drawing;
using System.Drawing.Drawing2D;
using SkiaSharp;

using var surface = SKSurface.Create(new SKImageInfo(800, 450));
SKCanvas skCanvas = surface.Canvas;

// Wrap an existing SKCanvas (e.g. from SKSurface or Avalonia ISkiaSharpApiLease) with zero copies:
using (Graphics g = skCanvas.ToGraphics())
{
    g.SmoothingMode = SmoothingMode.AntiAlias;

    using var pen = new Pen(Color.RoyalBlue, 3f);
    g.DrawEllipse(pen, new RectangleF(40, 40, 200, 120));

    // Access the underlying SKCanvas directly when you want native SkiaSharp features:
    SKCanvas underlyingCanvas = g.ToSKCanvas();
    using var skPaint = new SKPaint
    {
        Color = Color.Coral.ToSKColor(),
        IsAntialias = true,
    };
    underlyingCanvas.DrawCircle(140, 100, 24, skPaint);
}
```

### 2. Converting `Bitmap` <-> `SKBitmap` and `Font` <-> `SKFont`

```csharp
using System.Drawing;
using SkiaSharp;

// System.Drawing.Bitmap -> SKBitmap (accesses the underlying SKBitmap)
using var drawingBitmap = new Bitmap(256, 256);
SKBitmap skBitmap = drawingBitmap.ToSKBitmap();

// SKBitmap -> System.Drawing.Bitmap (creates an independent Bitmap copy)
using var importedBitmap = skBitmap.ToBitmap();

// System.Drawing.Font / FontStyle -> SKFont / SKFontStyle
using var drawingFont = new Font("Arial", 16f, FontStyle.Bold | FontStyle.Italic);
SKFont skFont = drawingFont.ToSKFont();
SKFontStyle skStyle = (FontStyle.Bold | FontStyle.Italic).ToSKFontStyle();

// SKFont / SKFontStyle -> System.Drawing.Font / FontStyle
using Font roundTrippedFont = skFont.ToFont();
FontStyle drawingStyle = skStyle.ToDrawingFontStyle();
```

### 3. Converting Colors & Geometry Primitives

```csharp
using System.Drawing;
using SkiaSharp;

// Color <-> SKColor
SKColor skColor = Color.FromArgb(200, 56, 189, 248).ToSKColor();
Color drawingColor = skColor.ToDrawingColor();

// Point / PointF <-> SKPoint / SKPointI
SKPoint skPoint = new PointF(12.5f, 34.25f).ToSKPoint();
SKPointI skPointI = new Point(12, 34).ToSKPointI();
Point roundedPoint = skPoint.ToDrawingPoint();
Point exactPoint = skPointI.ToDrawingPoint();
PointF floatPoint = skPoint.ToDrawingPointF();

// Size / SizeF <-> SKSize / SKSizeI
SKSize skSize = new SizeF(320.5f, 180.5f).ToSKSize();
SKSizeI skSizeI = new Size(320, 180).ToSKSizeI();
Size drawingSize = skSizeI.ToDrawingSize();
SizeF drawingSizeF = skSize.ToDrawingSizeF();

// Rectangle / RectangleF <-> SKRect / SKRectI
SKRect skRect = new RectangleF(10f, 20f, 300f, 150f).ToSKRect();
SKRectI skRectI = new Rectangle(10, 20, 300, 150).ToSKRectI();
Rectangle drawingRect = skRectI.ToDrawingRectangle();
RectangleF drawingRectF = skRect.ToDrawingRectangleF();
```

---

## License

Copyright © EQX Media B.V. Distributed under the MIT License.
