# System.Drawing.Skia

**`System.Drawing.Skia`** is a fast, cross-platform, drop-in replacement for `System.Drawing.Common`, powered entirely by [SkiaSharp](https://github.com/mono/SkiaSharp).

Since .NET 6, Microsoft's `System.Drawing.Common` package is only supported on Windows. `System.Drawing.Skia` brings the familiar `System.Drawing` API surface to every modern .NET platform—with **no code changes**, no native `libgdiplus` installation on Linux or macOS, and no platform-specific workarounds.

---

## Why System.Drawing.Skia?

- **Zero-Rewrite Migration** — Uses the exact `System.Drawing` namespaces, types, and method signatures your application or library already relies on. Simply replace the package reference and keep your existing drawing code.
- **Truly Cross-Platform** — Runs consistently across **Windows**, **Linux**, **macOS**, **Android** (phones, tablets, and Android TV / Google TV), **iOS**, and **Browser / WebAssembly**.
- **High Visual Fidelity** — Carefully engineered to match Windows GDI+ layout, anti-aliasing, gradients, pens, and text metrics (**97.5%+ average pixel parity** across 36 graphics, typography, and real-time 2D scenes) so charts, reports, custom UI controls, and games look right everywhere.
- **Modern Performance** — Built for .NET 9 and .NET 10 on top of the Skia 2D graphics engine, rendering **1.5× to 4.3× faster** than native Windows GDI+ across vector, imaging, typography, and 1080p real-time workloads.

---

## What's Included

| Area | Namespace | Capabilities |
| --- | --- | --- |
| **Core Drawing & Images** | `System.Drawing` | `Graphics`, `Bitmap`, `Image`, `Icon`, `Pen`, `Brushes`, `Color`, `Region`, `Font`, `FontFamily`, `StringFormat`, `SystemColors`, `SystemFonts`, `SystemIcons`, `BufferedGraphics` |
| **2D Vector Graphics** | `System.Drawing.Drawing2D` | `GraphicsPath`, `Matrix`, `LinearGradientBrush`, `PathGradientBrush`, `HatchBrush`, `TextureBrush`, custom dash caps, line joins, cardinal splines, Bézier curves, path warping & flattening |
| **Typography & Layout** | `System.Drawing.Text` | `PrivateFontCollection`, `InstalledFontCollection`, all `TextRenderingHint` modes, word wrapping, alignment, ellipsis trimming, tab stops, hotkey prefixes, character range measurement, right-to-left (BiDi), and vertical text |
| **Imaging & Formats** | `System.Drawing.Imaging` | PNG, JPEG, BMP, GIF, TIFF, WebP, and ICO encoding/decoding, `ImageAttributes`, `ColorMatrix`, pixel format conversions, and direct `LockBits` bitmap access |
| **Printing & Previews** | `System.Drawing.Printing` | `PrintDocument`, `PageSettings`, `PrinterSettings`, and cross-platform `PreviewPrintController` page rendering |

---

## Visual Parity & Performance Benchmarks

`System.Drawing.Skia` is continuously validated pixel-by-pixel against Microsoft's Windows GDI+ implementation (`System.Drawing.Common` / `gdiplus.dll`) using identical `System.Drawing` call sequences in Release builds on .NET 9+.

> **Methodology:** Every scene is rendered side-by-side at identical dimensions and DPI by both engines. A pixel is counted as a match when the maximum per-channel RGB delta is within `±12` (out of `255`), accounting only for sub-pixel anti-aliasing coverage and ClearType vs. grayscale filter differences along glyph and curve edges.

### Suite Summary

| Benchmark Suite | Scenes | Avg. Pixel Match (±12) | Peak Scene Match | Mean RGB Δ (0–255) | Speedup vs. Windows GDI+ |
| --- | ---: | ---: | ---: | ---: | ---: |
| **2D Graphics, Vector & Imaging Showcase** | 15 | **97.48%** | 99.68% | 2.07 | **2.07× – 4.31× faster** *(15/15 faster)* |
| **Typography & Text Layout Studio** | 10 | **96.13%** | 98.63% | 3.62 | **1.52× – 3.21× faster** *(10/10 faster)* |
| **Real-Time 2D Game Rendering (1152×680 & 1080p)** | 11 | **98.90%** *(99.25% @ ±24)* | 99.61% | 0.92 | **1.72× – 2.09× faster** *(~289 FPS @ 1080p)* |
| **Combined Total** | **36** | **97.54%** | **99.68%** | **2.15** | **Faster across every suite** |

### 1. 2D Graphics, Vector & Imaging Parity (620×440, 96 DPI)

| Scene | Pixel Match (±12) | Mean RGB Δ | GDI+ (ms) | Skia (ms) | Speedup |
| --- | ---: | ---: | ---: | ---: | ---: |
| Linear & Path Gradient Brushes | **99.68%** | 0.51 | 3.57 | 1.73 | **2.07×** |
| Precision Telemetry Dial & Clock | **98.89%** | 0.46 | 3.65 | 1.51 | **2.42×** |
| Cardinal Splines & Bézier Curves | **98.85%** | 0.52 | 4.34 | 1.28 | **3.40×** |
| 2D Primitives, Pens & Strokes | **98.66%** | 0.54 | 3.60 | 0.93 | **3.86×** |
| Region Boolean Ops & Clipping | **98.53%** | 0.70 | 5.23 | 1.21 | **4.31×** |
| CAD Mechanical Blueprint | **98.52%** | 0.68 | 4.55 | 1.29 | **3.53×** |
| Transforms & Matrix | **98.01%** | 0.76 | 6.49 | 2.02 | **3.21×** |
| Image Effects & `ColorMatrix` | **97.80%** | 1.48 | 20.54 | 7.22 | **2.85×** |
| Hatch & Texture Brushes | **97.37%** | 1.81 | 4.90 | 1.58 | **3.10×** |
| RTL BiDi & Vertical Text | **97.29%** | 3.10 | 5.23 | 1.55 | **3.38×** |
| `GraphicsPath`, Warp & Flatten | **97.23%** | 1.80 | 5.47 | 1.53 | **3.57×** |
| Enterprise Financial Analytics | **96.29%** | 3.60 | 5.19 | 2.34 | **2.21×** |
| Bitmap & Pixel Operations (`LockBits`) | **96.06%** | 2.26 | 9.18 | 2.68 | **3.43×** |
| Typography & Multi-Line Layout | **96.05%** | 5.30 | 5.62 | 2.01 | **2.79×** |
| Print Preview & `BufferedGraphics` | **92.97%** | 7.56 | 738.17 | 1.60 | **461.30×**¹ |
| **Average (15 Scenes)** | **97.48%** | **2.07** | — | — | **0 / 15 slower** |

¹ *`PreviewPrintController` in `System.Drawing.Skia` rasterizes print pages directly in-memory without querying the Windows print spooler.*

### 2. Typography & Text Layout Parity (680×520, Per-Monitor DPI-Aware)

| Specimen | Pixel Match (±12) | Mean RGB Δ | GDI+ (ms) | Skia (ms) | Speedup |
| --- | ---: | ---: | ---: | ---: | ---: |
| Editorial Multi-Column Flow & Wrapping | **98.63%** | 0.61 | 6.15 | 2.89 | **2.13×** |
| Tabular Ledgers & Custom Tab Stops | **97.29%** | 3.64 | 4.58 | 1.48 | **3.11×** |
| Alignment, Ellipsis Trimming & Hotkeys | **97.28%** | 3.44 | 3.87 | 1.50 | **2.57×** |
| Transformed, Rotated & Curved Arc Text | **96.10%** | 1.80 | 6.47 | 2.02 | **3.21×** |
| `GraphicsPath.AddString` & Vector Outlines | **95.95%** | 2.06 | 6.12 | 3.47 | **1.76×** |
| Brush-Filled & Clipped Typography | **95.92%** | 2.33 | 5.75 | 3.58 | **1.61×** |
| Type Specimen & `FontFamily` Anatomy | **95.66%** | 3.47 | 5.42 | 2.23 | **2.43×** |
| International, BiDi RTL & Vertical Scripts | **95.29%** | 8.90 | 5.19 | 2.52 | **2.06×** |
| `MeasureCharacterRanges` & Highlights | **95.16%** | 3.38 | 4.30 | 1.95 | **2.21×** |
| `TextRenderingHint` & Subpixel Hinting | **94.08%** | 6.56 | 4.43 | 2.91 | **1.52×** |
| **Average (10 Specimens)** | **96.13%** | **3.62** | — | — | **0 / 10 slower** |

### 3. Real-Time 2D Rendering Throughput & Parity

Measured across 11 complex 2D side-scroller scenes (layered gradients, parallax mountains, dynamic torchlight & snow effects, vector sprites, and HUD typography) rendered purely through `System.Drawing`:

- **Visual Parity (1152×680, 11 scenes):** **98.90%** average pixel match at `±12` (**99.25%** at `±24`, up to **99.61%** peak scene match, mean RGB channel delta **0.92** / 255).
- **Warm Steady-State Throughput:**
  - **1152×680:** `2.30 ms/frame` (**434.8 FPS**) on `System.Drawing.Skia` vs. `3.97 ms/frame` (**252.1 FPS**) on Windows GDI+ (**1.73× faster**).
  - **1920×1080 (Full HD):** `3.37 – 3.59 ms/frame` (**278 – 297 FPS**) on `System.Drawing.Skia` vs. `6.88 – 7.35 ms/frame` (**136 – 145 FPS**) on Windows GDI+ (**2.00× – 2.09× faster**).

---

## Getting Started

### 1. Install the Package

Replace `System.Drawing.Common` with `System.Drawing.Skia` in your project:

```bash
dotnet remove package System.Drawing.Common
dotnet add package EQXMedia.System.Drawing.Skia
```

### 2. Draw Anywhere

Your existing `System.Drawing` code works out of the box:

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
    "Familiar System.Drawing code — running everywhere .NET runs.",
    subtitleFont,
    Brushes.LightSkyBlue,
    new PointF(48, 102));

bitmap.Save("banner.png", ImageFormat.Png);
```

---

## SkiaSharp Interoperability (`SkiaExtensions`)

Because `System.Drawing.Skia` is built directly on SkiaSharp, `System.Drawing.SkiaExtensions` provides bidirectional extension methods to convert seamlessly between `System.Drawing` and `SkiaSharp` types—enabling zero-copy rendering onto live `SKCanvas` surfaces (such as Avalonia UI's `ISkiaSharpApiLease`, `SKSurface`, or `SKCanvasView`) and mixing native Skia shaders or filters into existing `System.Drawing` code.

### Conversion Reference

| `System.Drawing` Type | → SkiaSharp | SkiaSharp Type | → `System.Drawing` |
| --- | --- | --- | --- |
| `Graphics` | `graphics.ToSKCanvas()` | `SKCanvas` | `canvas.ToGraphics()` |
| `Bitmap` | `bitmap.ToSKBitmap()` | `SKBitmap` | `skBitmap.ToBitmap()` |
| `Font` | `font.ToSKFont()` | `SKFont` | `skFont.ToFont()` |
| `FontStyle` | `style.ToSKFontStyle()` | `SKFontStyle` | `skStyle.ToDrawingFontStyle()` |
| `Color` | `color.ToSKColor()` | `SKColor` | `skColor.ToDrawingColor()` |
| `Point` / `PointF` | `pt.ToSKPoint()`, `pt.ToSKPointI()` | `SKPoint` / `SKPointI` | `skPt.ToDrawingPoint()`, `skPt.ToDrawingPointF()` |
| `Size` / `SizeF` | `sz.ToSKSize()`, `sz.ToSKSizeI()` | `SKSize` / `SKSizeI` | `skSz.ToDrawingSize()`, `skSz.ToDrawingSizeF()` |
| `Rectangle` / `RectangleF` | `rc.ToSKRect()`, `rc.ToSKRectI()` | `SKRect` / `SKRectI` | `skRc.ToDrawingRectangle()`, `skRc.ToDrawingRectangleF()` |

### 1. Zero-Copy `SKCanvas` ↔ `Graphics` Interop

Wrap any existing `SKCanvas` in a `System.Drawing.Graphics` context with `ToGraphics()`, or drop down to the underlying `SKCanvas` at any point with `ToSKCanvas()`:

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

### 2. Converting `Bitmap` ↔ `SKBitmap` and `Font` ↔ `SKFont`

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

## Supported Platforms & Frameworks

- **.NET 9 & .NET 10** (`net9.0`, `net10.0`) — Windows, Linux (x64, ARM64, musl/Alpine), macOS (Intel & Apple Silicon), Android, and iOS
- **.NET WebAssembly** (`net9.0-browser`, `net10.0-browser`) — Blazor WebAssembly, Avalonia Browser, and standalone WASM apps

---

## Ideal Use Cases

- **Server-Side Image & Document Generation** — Generate thumbnails, dynamic social cards, barcodes, invoices, and print previews inside Linux Docker containers without `libgdiplus`.
- **Cross-Platform UI & 2D Games** — Pair seamlessly with cross-platform frameworks such as Avalonia UI.

---

## License

Copyright © EQX Media B.V. Distributed under the MIT License.
