# System.Drawing.Skia

[![.NET (master)](https://github.com/eqxmedia/System.Drawing.Skia/actions/workflows/ci.yml/badge.svg?branch=master)](https://github.com/eqxmedia/System.Drawing.Skia/actions/workflows/ci.yml?query=branch%3Amaster) [![.NET (dev)](https://github.com/eqxmedia/System.Drawing.Skia/actions/workflows/ci.yml/badge.svg?branch=dev)](https://github.com/eqxmedia/System.Drawing.Skia/actions/workflows/ci.yml?query=branch%3Adev) [![Quality Gate Status](https://sonarcloud.io/api/project_badges/measure?project=eqxmedianl_System.Drawing.Skia&metric=alert_status)](https://sonarcloud.io/summary/new_code?id=eqxmedianl_System.Drawing.Skia) [![NuGet Version](https://img.shields.io/nuget/v/EQXMedia.System.Drawing.Skia.svg)](https://www.nuget.org/packages/EQXMedia.System.Drawing.Skia/) [![NuGet Downloads](https://img.shields.io/nuget/dt/EQXMedia.System.Drawing.Skia.svg)](https://www.nuget.org/packages/EQXMedia.System.Drawing.Skia/) [![License](https://img.shields.io/github/license/eqxmedia/System.Drawing.Skia.svg)](https://github.com/eqxmedia/System.Drawing.Skia/blob/master/LICENSE)

**`System.Drawing.Skia`** is a fast, cross-platform, drop-in replacement for `System.Drawing.Common`, powered entirely by [SkiaSharp](https://github.com/mono/SkiaSharp).

Since .NET 6, Microsoft's `System.Drawing.Common` package is only supported on Windows. `System.Drawing.Skia` brings the familiar `System.Drawing` API surface to every modern .NET platform with **no code changes**, no native `libgdiplus` installation on Linux or macOS, and no platform-specific workarounds.

---

## Why System.Drawing.Skia?

- **Zero-Rewrite Migration:** Uses the exact `System.Drawing` namespaces, types, and method signatures your application or library already relies on. Simply replace the package reference and keep your existing drawing code.
- **Truly Cross-Platform:** Runs consistently across **Windows**, **Linux**, **FreeBSD**, **macOS**, **Android** (phones, tablets, and Android TV / Google TV), **iOS**, **Mac Catalyst**, **tvOS**, and **Browser / WebAssembly**.
- **High Visual Fidelity:** Carefully engineered to match Windows GDI+ layout, anti-aliasing, gradients, pens, and text metrics (**97.3%+ average pixel parity** across 40 graphics, typography, and real-time 2D scenes) so charts, reports, custom UI controls, and games look right everywhere.
- **Modern Performance & NativeAOT Ready:** Built for .NET 8, .NET 9, .NET 10, and .NET 11 with `<IsAotCompatible>true</IsAotCompatible>` (0 trim/AOT/single-file warnings) on top of the Skia 2D graphics engine, rendering **1.5× to 4.3× faster** than native Windows GDI+ across vector, imaging, typography, and 1080p real-time workloads.

---

## What's Included

| Area | Namespace | Capabilities |
| --- | --- | --- |
| **Core Drawing & Images** | `System.Drawing` | `Graphics` (including cross-platform [Screen Capture](docs/screen-capture.md) and [GDI Handle Interop](docs/gdi-handle-interop.md)), `Bitmap`, `Image`, `Icon`, `Pen`, `Brushes`, `Color`, `Region`, `Font`, `FontFamily`, `StringFormat`, `SystemColors`, `SystemFonts`, `SystemIcons`, `BufferedGraphics` |
| **2D Vector Graphics** | `System.Drawing.Drawing2D` | `GraphicsPath`, `Matrix`, `LinearGradientBrush`, `PathGradientBrush`, `HatchBrush`, `TextureBrush`, custom dash caps, line joins, cardinal splines, Bézier curves, path warping & flattening |
| **Typography & Layout** | `System.Drawing.Text` | `PrivateFontCollection`, `InstalledFontCollection`, all `TextRenderingHint` modes, word wrapping, alignment, ellipsis trimming, tab stops, hotkey prefixes, character range measurement, right-to-left (BiDi), and vertical text |
| **Imaging & Formats** | `System.Drawing.Imaging` | PNG, JPEG, BMP, multi-frame animated GIF & WebP, multi-page TIFF (`SaveAdd`), EMF & WMF `Metafile` recording/playback, ICO, `ImageAnimator`, full `ImageAttributes` pipeline, and `LockBits` |
| **Printing & Previews** | `System.Drawing.Printing` | `PrintDocument`, `PageSettings`, `PrinterSettings` (`InstalledPrinters`, `DEVMODE`/`DEVNAMES`), `StandardPrintController` ([WinSpool, CUPS, PrintManager, AirPrint, Browser & Vector PDF](docs/printing.md)), and `PreviewPrintController` |

---

## Visual Parity & Performance Benchmarks

`System.Drawing.Skia` is continuously validated pixel-by-pixel against Microsoft's Windows GDI+ implementation (`System.Drawing.Common` / `gdiplus.dll`) using identical `System.Drawing` call sequences in Release builds on .NET 9+.

> **Methodology:** Every scene is rendered side-by-side at identical dimensions and DPI by both engines. A pixel is counted as a match when the maximum per-channel RGB delta is within `±12` (out of `255`), accounting only for sub-pixel anti-aliasing coverage and ClearType vs. grayscale filter differences along glyph and curve edges.

### Suite Summary

| Benchmark Suite | Scenes | Avg. Pixel Match (±12) | Peak Scene Match | Mean RGB Δ (0–255) | Speedup vs. Windows GDI+ |
| --- | ---: | ---: | ---: | ---: | ---: |
| **2D Graphics, Vector & Imaging Showcase** | 19 | **97.11%** | 99.68% | 2.24 | **1.14× – 4.74× faster** *(19/19 faster)* |
| **Typography & Text Layout Studio** | 10 | **96.13%** | 98.63% | 3.62 | **1.52× – 3.21× faster** *(10/10 faster)* |
| **Real-Time 2D Game Rendering (1152×680 & 1080p)** | 11 | **98.90%** *(99.25% @ ±24)* | 99.61% | 0.92 | **1.72× – 2.09× faster** *(~289 FPS @ 1080p)* |
| **Combined Total** | **40** | **97.36%** | **99.68%** | **2.22** | **Faster across every suite** |

### 1. 2D Graphics, Vector & Imaging Parity (620×440, 96 DPI)

| Scene | Pixel Match (±12) | Mean RGB Δ | GDI+ (ms) | Skia (ms) | Speedup |
| --- | ---: | ---: | ---: | ---: | ---: |
| Linear & Path Gradient Brushes | **99.68%** | 0.51 | 3.57 | 1.73 | **2.07×** |
| Precision Telemetry Dial & Clock | **98.89%** | 0.46 | 3.65 | 1.51 | **2.42×** |
| Cardinal Splines & Bézier Curves | **98.85%** | 0.52 | 4.34 | 1.28 | **3.40×** |
| 2D Primitives, Pens & Strokes | **98.66%** | 0.54 | 3.60 | 0.93 | **3.86×** |
| Region Boolean Ops & Clipping | **98.53%** | 0.70 | 3.25 | 0.80 | **4.08×** |
| CAD Mechanical Blueprint | **98.52%** | 0.68 | 2.99 | 0.85 | **3.52×** |
| `HDC`, `HRGN`, `DEVMODE` & Buffer Pooling | **98.32%** | 2.15 | 828.88 | 2.83 | **293.04×**¹ |
| Transforms & Matrix | **98.01%** | 0.76 | 4.00 | 1.21 | **3.29×** |
| Image Effects & `ColorMatrix` | **97.80%** | 1.48 | 11.05 | 3.63 | **3.04×** |
| Hatch & Texture Brushes | **97.37%** | 1.81 | 3.25 | 1.04 | **3.11×** |
| RTL BiDi & Vertical Text | **97.29%** | 3.10 | 2.69 | 0.87 | **3.09×** |
| `GraphicsPath`, Warp & Flatten | **97.23%** | 1.80 | 2.91 | 0.72 | **4.03×** |
| Multi-Frame GIF, `ImageAnimator` & TIFF `SaveAdd` | **96.60%** | 2.95 | 7.68 | 6.75 | **1.14×** |
| Enterprise Financial Analytics | **96.29%** | 3.60 | 3.56 | 1.64 | **2.17×** |
| Bitmap & Pixel Operations (`LockBits`) | **96.06%** | 2.26 | 5.20 | 1.33 | **3.91×** |
| Typography & Multi-Line Layout | **96.05%** | 5.30 | 2.60 | 0.99 | **2.61×** |
| EMF & WMF `Metafile` Recording & Playback | **94.82%** | 3.66 | 6.04 | 3.63 | **1.67×** |
| `ImageAttributes` Filter & Wrap Studio | **93.17%** | 2.69 | 9.48 | 5.16 | **1.84×** |
| Print Preview & `BufferedGraphics` | **92.97%** | 7.53 | 477.86 | 1.04 | **458.73×**¹ |
| **Average (19 Scenes)** | **97.11%** | **2.24** | N/A | N/A | **0 / 19 slower** |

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
| **Average (10 Specimens)** | **96.13%** | **3.62** | N/A | N/A | **0 / 10 slower** |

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
    "Familiar System.Drawing code, running everywhere .NET runs.",
    subtitleFont,
    Brushes.LightSkyBlue,
    new PointF(48, 102));

bitmap.Save("banner.png", ImageFormat.Png);
```

---

## SkiaSharp Interoperability (`SkiaExtensions`)

Because `System.Drawing.Skia` is built directly on SkiaSharp, `System.Drawing.SkiaExtensions` provides bidirectional extension methods to convert seamlessly between `System.Drawing` and `SkiaSharp` types. This enables zero-copy rendering onto live `SKCanvas` surfaces (such as Avalonia UI's `ISkiaSharpApiLease`, `SKSurface`, or `SKCanvasView`) and makes it easy to mix native Skia shaders or filters into existing `System.Drawing` code.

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

## Using System.Drawing.Skia with Third-Party Libraries

When your application depends on a precompiled third-party NuGet package (such as `ScottPlot` 4.x, `QRCoder`, or a reporting/PDF library) that was built against `System.Drawing.Common`, .NET's `AssemblyLoadContext` enforces that any resolved assembly must have the **same simple name** (`System.Drawing.Common`) as the requested assembly (returning `System.Drawing.Skia.dll` directly from `AssemblyLoadContext.Load` or `Resolving` throws `InvalidOperationException: Resolved assembly's simple name must be the same as of the requested assembly`).

To satisfy that rule cleanly, you pair a lightweight **type-forwarding facade assembly** named `System.Drawing.Common.dll` (which forwards all `System.Drawing.*` types to `System.Drawing.Skia` via `[assembly: TypeForwardedTo(...)]`) with one of the three wiring approaches below.

### Prerequisite: The Type-Forwarding Facade (`System.Drawing.Common.dll`)

Create a small class library project with `<AssemblyName>System.Drawing.Common</AssemblyName>` referencing `EQXMedia.System.Drawing.Skia`:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <AssemblyName>System.Drawing.Common</AssemblyName>
    <Version>10.0.0</Version>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="EQXMedia.System.Drawing.Skia" Version="1.0.0" />
  </ItemGroup>
</Project>
```

```csharp
using System.Runtime.CompilerServices;

[assembly: TypeForwardedTo(typeof(global::System.Drawing.Bitmap))]
[assembly: TypeForwardedTo(typeof(global::System.Drawing.Graphics))]
[assembly: TypeForwardedTo(typeof(global::System.Drawing.Font))]
[assembly: TypeForwardedTo(typeof(global::System.Drawing.Pen))]
[assembly: TypeForwardedTo(typeof(global::System.Drawing.SolidBrush))]
// Forward any additional System.Drawing.* types used by the third-party library.
```

### Option 1: Direct Build-Time Replacement (Recommended for Cross-Platform / NativeAOT)

Reference the facade project directly from your application and suppress the transitive NuGet `System.Drawing.Common` binary with `ExcludeAssets="all"`:

```xml
<ItemGroup>
  <PackageReference Include="EQXMedia.System.Drawing.Skia" Version="1.0.0" />
  <PackageReference Include="ScottPlot" Version="4.1.74" />

  <!-- Prevent the transitive System.Drawing.Common.dll from overwriting the facade -->
  <PackageReference Include="System.Drawing.Common" Version="9.0.0" ExcludeAssets="all" />

  <!-- Provides System.Drawing.Common.dll forwarding every type to System.Drawing.Skia -->
  <ProjectReference Include="..\System.Drawing.Common.Facade\System.Drawing.Common.Facade.csproj" />
</ItemGroup>
```

- **Pros:** Zero runtime hooks; works across Linux, macOS, Windows, Android, iOS, and WebAssembly; fully compatible with NativeAOT, trimming, and single-file publishing; no type-identity boundary issues between your app and the third-party library.
- **Cons:** Replaces `System.Drawing.Common` app-wide (cannot be used directly inside a Windows Forms app where `Microsoft.WindowsDesktop.App` provides its own `System.Drawing.Common.dll` in the shared framework); requires maintaining the facade project.

### Option 2: App-Wide Runtime Redirection with `AssemblyLoadContext.Default.Resolving`

If you want to keep `System.Drawing.Common.dll` (the facade) in a subfolder (such as `facade/System.Drawing.Common.dll`) and resolve it on demand at startup, exclude the transitive NuGet asset and register a `[ModuleInitializer]`:

```csharp
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

internal static class SystemDrawingSkiaRedirect
{
    private static readonly string s_facadePath =
        Path.Combine(AppContext.BaseDirectory, "facade", "System.Drawing.Common.dll");

    [ModuleInitializer]
    internal static void Initialize()
    {
        AssemblyLoadContext.Default.Resolving += static (context, assemblyName) =>
        {
            if (string.Equals(assemblyName.Name, "System.Drawing.Common", StringComparison.OrdinalIgnoreCase))
            {
                return context.LoadFromAssemblyPath(s_facadePath);
            }

            return null;
        };
    }
}
```

- **Pros:** Keeps the facade assembly out of the root output directory; applies automatically across all third-party libraries in the process without custom plugin loading code.
- **Cons:** Relies on runtime `AssemblyLoadContext` resolution (not supported under NativeAOT); requires `ExcludeAssets="all"` on `System.Drawing.Common` (and will not fire if `System.Drawing.Common.dll` is already provided by the `Microsoft.WindowsDesktop.App` shared framework).

### Option 3: Scoped Redirection with a Custom `AssemblyLoadContext` (Hybrid Windows Forms / Plugin Hosts)

When your application already uses Microsoft's `System.Drawing.Common` in the default context (for example, a native Windows `System.Windows.Forms` app or a plugin host) and you want a specific third-party library to render through `System.Drawing.Skia`, load that library inside a dedicated `AssemblyLoadContext` that returns the type-forwarding facade. See the working WinForms (`ScottPlotRedirectSample.WinForms`) and cross-platform Avalonia (`ScottPlotRedirectSample.Avalonia`) samples in `src/samples/RedirectSamples/ScottPlotRedirectSample/`.

```csharp
extern alias SkiaShim;

using System.Reflection;
using System.Runtime.Loader;

internal sealed class SkiaDrawingLoadContext : AssemblyLoadContext
{
    private static readonly Assembly s_skiaAssembly = typeof(SkiaShim::System.Drawing.Bitmap).Assembly;
    private readonly AssemblyDependencyResolver _resolver;
    private readonly string _facadeAssemblyPath;
    private Assembly? _facadeAssembly;

    public SkiaDrawingLoadContext(string pluginAssemblyPath, string facadeAssemblyPath)
        : base(nameof(SkiaDrawingLoadContext), isCollectible: false)
    {
        _resolver = new AssemblyDependencyResolver(pluginAssemblyPath);
        _facadeAssemblyPath = facadeAssemblyPath;
    }

    protected override Assembly? Load(AssemblyName assemblyName)
    {
        if (string.Equals(assemblyName.Name, "System.Drawing.Common", StringComparison.OrdinalIgnoreCase))
        {
            return _facadeAssembly ??= LoadFromAssemblyPath(_facadeAssemblyPath);
        }

        if (string.Equals(assemblyName.Name, "System.Drawing.Skia", StringComparison.OrdinalIgnoreCase))
        {
            return s_skiaAssembly;
        }

        string? assemblyPath = _resolver.ResolveAssemblyToPath(assemblyName);
        return assemblyPath is not null ? LoadFromAssemblyPath(assemblyPath) : null;
    }
}
```

- **Pros:** Works even inside native Windows Forms (`Microsoft.WindowsDesktop.App`) apps where `System.Drawing.Common.dll` is part of the shared framework; isolates redirection to a single library or plugin so both engines can coexist side by side; supports collectible/unloadable plugins.
- **Cons:** Requires loading the third-party library through the custom `AssemblyLoadContext` and passing primitive/serialized data (such as PNG `byte[]`) across the context boundary; not supported under NativeAOT.

### Comparison Summary

| Approach | Setup Effort | NativeAOT / Trimming | Works in WinForms (`WindowsDesktop.App`) | Isolated per Library | Best For |
| --- | --- | --- | --- | --- | --- |
| **1. Direct Build-Time Facade** | Low | Yes | No | No (app-wide) | Cross-platform server, Avalonia, mobile, and NativeAOT apps |
| **2. `AssemblyLoadContext.Default.Resolving` + Facade** | Low | No | No | No (app-wide) | Dynamic resolution without placing the facade in the root output folder |
| **3. Custom `AssemblyLoadContext` + Facade** | Medium | No | Yes | Yes | Hybrid Windows Forms apps and isolated plugin hosts |

### Verified Third-Party Redirection Showcase (GDI+ vs. `System.Drawing.Skia`)

Full working redirection samples and 19 side-by-side GDI+ vs. Skia comparison cards (with parity %, match levels, and Release frame timings) are included in [`docs/samples.md`](docs/samples.md):

| Precompiled NuGet Package | Sample | Scenes | Avg. Parity (±12) | Match Level | Speed vs. Windows GDI+ |
| --- | --- | ---: | ---: | --- | --- |
| **`ScottPlot 4.1.74`** | [`ScottPlotRedirectSample`](docs/samples.md#4-scottplotredirectsample) | 8 charts | **97.08%** *(peak 98.77%)* | Near-Identical / Excellent | **Up to 2.38× faster** |
| **`Svg.NET 3.4.8`** | [`SvgRedirectSample`](docs/samples.md#5-svgredirectsample) | 4 vector scenes | **97.58%** *(peak 98.17%)* | Near-Identical / Excellent | **1.02× – 2.61× faster** |
| **`HtmlRenderer.WinForms 1.6.1`** | [`HtmlRendererRedirectSample`](docs/samples.md#6-htmlrendererredirectsample) | 3 HTML+CSS docs | **92.05%** *(peak 93.14%)* | High Parity | **~1.0× native throughput** |
| **`QRCoder 1.10.0`** | [`QrCoderRedirectSample`](docs/samples.md#7-qrcoderredirectsample) | 4 QR styles | **98.12%** *(peak 100.00%)* | Bit-Exact / Near-Identical | **1.50× – 4.87× faster** |

---

## Supported Platforms & Frameworks

- **.NET 8, .NET 9, .NET 10 & .NET 11** (`net8.0`, `net9.0`, `net10.0`, `net11.0`): Windows, Linux (x64, ARM64, musl/Alpine), FreeBSD, and macOS (Intel & Apple Silicon)
- **Mobile & Apple UIKit** (`netX.0-android`, `netX.0-ios`, `netX.0-maccatalyst`, `netX.0-tvos`): Android phones, tablets, Android TV / Google TV, iOS, Mac Catalyst, and tvOS
- **.NET WebAssembly** (`net8.0-browser`, `net9.0-browser`, `net10.0-browser`, `net11.0-browser`): Blazor WebAssembly, Avalonia Browser, and standalone WASM apps

For platform-specific guides and code examples, see:
- [Samples & Visual Parity Showcase](docs/samples.md) (7 desktop sample apps and 52 side-by-side GDI+ vs. Skia comparisons)
- [Cross-Platform & TFM Support Guide](docs/platform-support.md) (TFM matrix, OS particularities, workloads & source builds)
- [Cross-Platform Printing & Print Preview Guide](docs/printing.md) (`PrintDocument`, WinSpool, CUPS, `PrintManager`, AirPrint, Browser & Vector PDF)
- [Cross-Platform Screen Capture Guide](docs/screen-capture.md) (`Graphics.CopyFromScreen`)
- [Cross-Platform GDI Handle Interop Guide](docs/gdi-handle-interop.md) (`HBITMAP`, `HICON`, `HFONT`, `HDC`, `HWND`, `HPALETTE`)

---

## Ideal Use Cases

- **Server-Side Image & Document Generation:** Generate thumbnails, dynamic social cards, barcodes, invoices, and print previews inside Linux Docker containers without `libgdiplus`.
- **Cross-Platform UI & 2D Games:** Pair seamlessly with cross-platform frameworks such as Avalonia UI.

---

## License

Copyright © EQX Media B.V. Distributed under the MIT License.
