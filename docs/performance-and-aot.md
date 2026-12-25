# Performance, NativeAOT & Trimming Guide

**`System.Drawing.Skia`** is engineered for high-throughput server pipelines, real-time 2D rendering, and trimmed **NativeAOT** deployments, delivering **1.4x to 4.9x faster** rendering than native Windows GDI+ with **zero `unsafe` code** in portable builds and **zero trim/AOT warnings**.

---

## 1. Publishing with NativeAOT & Trimming

`System.Drawing.Skia` ships with `<IsAotCompatible>true</IsAotCompatible>` across `.NET 8`, `.NET 9`, `.NET 10`, and `.NET 11`. Standard NativeAOT publishing works out of the box:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <PublishAot>true</PublishAot>
    <InvariantGlobalization>false</InvariantGlobalization>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="EQXMedia.System.Drawing.Skia" Version="1.1.0.1" />
  </ItemGroup>
</Project>
```

```bash
dotnet publish -c Release -r linux-x64
```

> **Third-Party Packages Under NativeAOT:** If you redirect a third-party `System.Drawing.Common` NuGet package and need NativeAOT support, use **Option 1 (Direct Build-Time Facade)** from the [Third-Party Library Redirection Guide](third-party-redirection.md) rather than runtime `AssemblyLoadContext` hooks.

---

## 2. High-Throughput Rendering Best Practices

### Reuse `Font`, `Pen`, and `SolidBrush` Instances Across Frames
Creating and disposing GDI+ objects per-shape adds allocation pressure. Reuse immutable stock `Brushes.*` / `Pens.*` or cache your `Font` and `Pen` instances for the lifetime of a render loop or worker:

```csharp
using var titleFont = new Font("Arial", 14f, FontStyle.Bold);
using var gridPen = new Pen(Color.FromArgb(40, 148, 163, 184), 1f);
```

### Choose the Right Encoding Format & Quality
- **PNG (`ImageFormat.Png`):** `System.Drawing.Skia` uses fast lossless PNG compression (`Sub` filter, zlib level 1) by default, giving 100% lossless output at a fraction of standard zlib encoding latency.
- **JPEG (`ImageFormat.Jpeg`) & WebP:** For photographic thumbnails or web delivery, pass `Encoder.Quality` (e.g., `80L` to `90L`) for dramatically smaller payloads and faster encoding:

```csharp
using System.Drawing;
using System.Drawing.Imaging;

ImageCodecInfo jpegCodec = ImageCodecInfo.GetImageEncoders()
    .First(static c => c.FormatID == ImageFormat.Jpeg.Guid);

using var encoderParams = new EncoderParameters(1);
encoderParams.Param[0] = new EncoderParameter(Encoder.Quality, 85L);
bitmap.Save(outputStream, jpegCodec, encoderParams);
```

### Zero-Copy Live Surfaces in UI & Games
When rendering into an Avalonia UI control or SkiaSharp host, wrap the live `SKCanvas` with `skCanvas.ToGraphics()` instead of rendering to an offscreen `Bitmap` and encoding/copying pixels every frame. See [Avalonia UI & SkiaSharp Interop](avalonia-and-skiasharp-interop.md).

### Direct Pixel Access via `LockBits`
For bulk pixel transforms (image processing, heatmaps, procedural textures), use `Bitmap.LockBits(..., PixelFormat.Format32bppPArgb)` or `Format32bppArgb` rather than calling `GetPixel`/`SetPixel` in a tight loop.

---

## 3. Continuous CI Parity & Speed Regression Gate

Performance and visual fidelity are enforced automatically on every pull request by `tests/System.Drawing.Skia.ParityGate` on Windows (`Release`), measuring warmed-up median `Skia / GDI+` speed ratios alongside `±12 RGB` pixel parity across **52 views in 7 suites**:

```powershell
# Run the full 52-view parity and speed regression gate locally (Windows):
dotnet run -c Release --project tests/System.Drawing.Skia.ParityGate/System.Drawing.Skia.ParityGate.csproj -- --baselines tests/System.Drawing.Skia.ParityGate/parity-baselines.json
```

See [Samples & Visual Parity Showcase](samples.md) for full per-scene timings and side-by-side visual comparisons.
