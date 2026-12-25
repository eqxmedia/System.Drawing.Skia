# Browser & WebAssembly Development Guide (`netX.0-browser`)

**`System.Drawing.Skia`** ships dedicated WebAssembly target frameworks (`net8.0-browser`, `net9.0-browser`, `net10.0-browser`, and `net11.0-browser`) that automatically pull in `SkiaSharp.NativeAssets.WebAssembly`. You can run existing `System.Drawing` drawing code, charts, reports, multi-page TIFF/PDF generators, and even unmodified third-party `System.Drawing.Common` NuGet packages directly inside **Blazor WebAssembly**, **Avalonia Browser**, and standalone **.NET WebAssembly** apps with zero server round-trips.

---

## Why Run `System.Drawing.Skia` in WebAssembly?

- **100% Client-Side Rendering:** Offload chart generation, image processing, QR/barcode rendering, and PDF print previews from your backend servers directly to the user's browser.
- **Strict CSP Compliance:** All browser DOM interop (printing and screen/canvas capture) uses .NET `[JSImport]` bindings with **zero `eval`**, **zero `new Function`**, and **zero inline `<script>` injection**.
- **WASM Trimming & AOT Ready:** Built with `<IsAotCompatible>true</IsAotCompatible>` and `0` trim/AOT warnings, compatible with `PublishTrimmed` and `<RunAOTCompilation>true</RunAOTCompilation>`.
- **Zero Platform Rewrites:** Share one `System.Drawing` rendering class library across server, desktop, mobile, and WebAssembly.

---

## 1. Prerequisites & Project Setup

Install the .NET WebAssembly build tools workload once per development machine:

```bash
dotnet workload install wasm-tools
```

Add `EQXMedia.System.Drawing.Skia` to your Blazor WebAssembly or `.NET Browser` project:

```xml
<Project Sdk="Microsoft.NET.Sdk.BlazorWebAssembly">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <!-- Optional: enable WASM AOT for maximum client-side rendering throughput -->
    <!-- <RunAOTCompilation>true</RunAOTCompilation> -->
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="EQXMedia.System.Drawing.Skia" Version="1.1.0.1" />
  </ItemGroup>
</Project>
```

> **Automatic TFM Selection:** NuGet automatically selects the `netX.0-browser` asset for Blazor WebAssembly and `browser-wasm` projects and brings in `SkiaSharp.NativeAssets.WebAssembly` transitively.

---

## 2. Fonts in WebAssembly (Important!)

Browsers do **not** expose operating system font directories to WebAssembly sandboxes. As a result, `InstalledFontCollection.Families` is empty in the browser unless you register fonts yourself.

### Recommended Pattern: Load Bundled `.ttf` / `.otf` Fonts via `PrivateFontCollection`

Place your font files under `wwwroot/fonts/` (or embed them as assembly resources) and load them once at startup into a shared `PrivateFontCollection`:

```csharp
using System.Drawing;
using System.Drawing.Text;
using System.Runtime.InteropServices;

public sealed class BrowserFontStore : IDisposable
{
    private readonly PrivateFontCollection _collection = new();
    private readonly List<IntPtr> _pinnedBuffers = [];

    public async Task LoadFontAsync(HttpClient http, string relativeUrl)
    {
        byte[] fontBytes = await http.GetByteArrayAsync(relativeUrl);
        IntPtr buffer = Marshal.AllocHGlobal(fontBytes.Length);
        Marshal.Copy(fontBytes, 0, buffer, fontBytes.Length);
        _pinnedBuffers.Add(buffer);
        _collection.AddMemoryFont(buffer, fontBytes.Length);
    }

    public Font CreateFont(float size, FontStyle style = FontStyle.Regular)
    {
        return new Font(_collection.Families[0], size, style);
    }

    public void Dispose()
    {
        _collection.Dispose();
        foreach (IntPtr ptr in _pinnedBuffers)
        {
            Marshal.FreeHGlobal(ptr);
        }

        _pinnedBuffers.Clear();
    }
}
```

Register `BrowserFontStore` as a singleton in `Program.cs`, preload `fonts/Inter-Regular.ttf` and `fonts/Inter-Bold.ttf`, and pass the resulting `FontFamily` to every `new Font(...)` call.

> **Tip:** Prefer `.ttf` or `.otf` files (not `.woff2`) when calling `PrivateFontCollection.AddMemoryFont`, as Skia's typeface loader reads TrueType/OpenType tables directly.

---

## 3. Displaying Rendered `Bitmap`s in Blazor WebAssembly

### Option A: Simple Data URL (`<img>`) for Charts, Reports & QR Codes

```razor
@using System.Drawing
@using System.Drawing.Drawing2D
@using System.Drawing.Imaging
@inject BrowserFontStore Fonts

<img src="@_imageDataUrl" width="600" height="300" alt="Rendered by System.Drawing.Skia" />

@code {
    private string _imageDataUrl = string.Empty;

    protected override void OnInitialized()
    {
        using var bitmap = new Bitmap(600, 300);
        using (Graphics g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var rect = new Rectangle(0, 0, 600, 300);
            using var bg = new LinearGradientBrush(rect, Color.MidnightBlue, Color.Indigo, 45f);
            g.FillRectangle(bg, rect);

            using Font font = Fonts.CreateFont(24f, FontStyle.Bold);
            g.DrawString("Rendered 100% in WebAssembly", font, Brushes.White, 32f, 120f);
        }

        using var ms = new MemoryStream();
        bitmap.Save(ms, ImageFormat.Png);
        _imageDataUrl = $"data:image/png;base64,{Convert.ToBase64String(ms.ToArray())}";
    }
}
```

### Option B: High-Frequency Rendering to HTML `<canvas>` (Avoid Base64 Overhead)

For interactive or animated rendering in Blazor WebAssembly, copy the `Bitmap` pixel buffer directly to an HTML `<canvas>` via `LockBits` + a small ES module (`wwwroot/js/canvasBridge.js`), avoiding both PNG re-encoding and base64 string allocations on every frame:

```javascript
// wwwroot/js/canvasBridge.js
export function blitRgbaToCanvas(canvas, width, height, rgbaBytes) {
    if (canvas.width !== width || canvas.height !== height) {
        canvas.width = width;
        canvas.height = height;
    }

    const ctx = canvas.getContext("2d");
    const imageData = new ImageData(new Uint8ClampedArray(rgbaBytes.buffer, rgbaBytes.byteOffset, rgbaBytes.byteLength), width, height);
    ctx.putImageData(imageData, 0, 0);
}
```

```razor
@using System.Drawing
@using System.Drawing.Drawing2D
@using System.Drawing.Imaging
@using System.Runtime.InteropServices
@inject IJSRuntime JS
@inject BrowserFontStore Fonts
@implements IAsyncDisposable

<canvas @ref="_canvasRef" width="600" height="300"></canvas>

@code {
    private ElementReference _canvasRef;
    private IJSObjectReference? _module;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender)
        {
            return;
        }

        _module = await JS.InvokeAsync<IJSObjectReference>("import", "./js/canvasBridge.js");
        await RenderFrameAsync(600, 300);
    }

    private async Task RenderFrameAsync(int width, int height)
    {
        using var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.FromArgb(15, 23, 42));
            using var pen = new Pen(Color.DeepSkyBlue, 3f);
            g.DrawEllipse(pen, 40, 40, width - 80, height - 80);
            using Font font = Fonts.CreateFont(20f, FontStyle.Bold);
            g.DrawString("Zero-Base64 Canvas Blit", font, Brushes.White, 175f, 136f);
        }

        byte[] rgba = ExtractRgbaBytes(bitmap);
        await _module!.InvokeVoidAsync("blitRgbaToCanvas", _canvasRef, width, height, rgba);
    }

    private static byte[] ExtractRgbaBytes(Bitmap bitmap)
    {
        var rect = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
        BitmapData data = bitmap.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            byte[] bgra = new byte[Math.Abs(data.Stride) * bitmap.Height];
            Marshal.Copy(data.Scan0, bgra, 0, bgra.Length);

            // Convert BGRA (System.Drawing) -> RGBA (HTML Canvas ImageData)
            for (int i = 0; i < bgra.Length; i += 4)
            {
                (bgra[i], bgra[i + 2]) = (bgra[i + 2], bgra[i]);
            }

            return bgra;
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_module is not null)
        {
            await _module.DisposeAsync();
        }
    }
}
```

### Option C: Avalonia Browser (Zero-Copy Live Surface)

In **Avalonia Browser** (`Avalonia.Browser`), lease Avalonia's active `SKCanvas` via `ISkiaSharpApiLeaseFeature` and wrap it with `skCanvas.ToGraphics()` inside an `ICustomDrawOperation` for zero-copy 60 FPS rendering directly on the browser's WebGL/Skia surface:

```csharp
using System.Drawing;
using System.Drawing.Drawing2D;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using SkiaSharp;

public sealed class BrowserDrawingSurface : Control
{
    private readonly Font _titleFont;

    public BrowserDrawingSurface(Font titleFont)
    {
        _titleFont = titleFont;
    }

    public override void Render(DrawingContext context)
    {
        context.Custom(new DrawOp(new Rect(Bounds.Size), _titleFont));
    }

    private sealed class DrawOp(Rect bounds, Font titleFont) : ICustomDrawOperation
    {
        public Rect Bounds { get; } = bounds;

        public void Dispose()
        {
        }

        public bool HitTest(Avalonia.Point p) => Bounds.Contains(p);

        public bool Equals(ICustomDrawOperation? other) => false;

        public void Render(ImmediateDrawingContext context)
        {
            ISkiaSharpApiLeaseFeature? leaseFeature = context.TryGetFeature<ISkiaSharpApiLeaseFeature>();
            if (leaseFeature is null)
            {
                return;
            }

            using ISkiaSharpApiLease lease = leaseFeature.Lease();
            SKCanvas skCanvas = lease.SkCanvas;
            int saveCount = skCanvas.Save();
            try
            {
                using Graphics g = skCanvas.ToGraphics();
                g.SmoothingMode = SmoothingMode.AntiAlias;

                var rect = new RectangleF(0f, 0f, (float)Bounds.Width, (float)Bounds.Height);
                using var bg = new LinearGradientBrush(rect, System.Drawing.Color.MidnightBlue, System.Drawing.Color.Indigo, 45f);
                g.FillRectangle(bg, rect);
                g.DrawString("Zero-Copy Avalonia Browser", titleFont, System.Drawing.Brushes.White, 24f, 24f);
            }
            finally
            {
                skCanvas.RestoreToCount(saveCount);
            }
        }
    }
}
```

See [Avalonia UI & SkiaSharp Interop](avalonia-and-skiasharp-interop.md) for hybrid SkiaSharp shader/filter recipes and DPI scaling details.

---

## 4. Printing & Vector PDF Export in the Browser

`System.Drawing.Printing.PrintDocument` works directly in WebAssembly with three tiers:

1. **Tier 1 (Vector PDF Download / Upload Hook):** Register an `Action<byte[], string>` handler on `AppContext`:

```csharp
AppContext.SetData(
    "System.Drawing.Skia.Browser.PrintHandler",
    new Action<byte[], string>((pdfBytes, documentName) =>
    {
        // Trigger a browser file download or upload the multi-page vector PDF
        DownloadPdfToBrowser(pdfBytes, $"{documentName}.pdf");
    }));
```

2. **Tier 2 (Built-In Browser Print Dialog):** When no `PrintHandler` is registered, `StandardPrintController` renders every page to crisp canvases inside a hidden CSP-safe `<iframe>` and invokes `window.print()`, opening the browser's native print / "Save as PDF" dialog automatically.
3. **Tier 3 (In-Memory Print Preview):** `PreviewPrintController` captures every page as an in-memory vector `Metafile` without touching the DOM, ideal for custom Blazor/Avalonia print-preview modals.

For full printing details across all platforms, see the [Cross-Platform Printing & Print Preview Guide](printing.md).

---

## 5. Screen & Canvas Capture (`Graphics.CopyFromScreen`)

`Graphics.CopyFromScreen` is supported synchronously in WebAssembly via a 3-tier pipeline:

- **Tier 1 (Custom Frame Provider):** Register a synchronous pixel provider via `AppContext.SetData("System.Drawing.Skia.Browser.ScreenFrameProvider", provider)`.
- **Tier 2 (`getDisplayMedia()` Tab / Window / Screen Capture):** Start `navigator.mediaDevices.getDisplayMedia()` from a user gesture and attach the playing `<video>` element to `globalThis.__systemDrawingSkiaScreenVideo`:

```javascript
export async function startScreenCapture() {
    const stream = await navigator.mediaDevices.getDisplayMedia({ video: true });
    const video = document.createElement("video");
    video.srcObject = stream;
    video.muted = true;
    await video.play();
    globalThis.__systemDrawingSkiaScreenVideo = video;
}
```

- **Tier 3 (Automatic In-Page `<canvas>` Capture):** If neither Tier 1 nor Tier 2 is active, `CopyFromScreen` captures an in-page `<canvas>` automatically. When multiple canvases exist, pin the target canvas either from C# or in HTML:

```csharp
AppContext.SetData("System.Drawing.Skia.Browser.ScreenCanvasId", "app-surface");
```

```html
<canvas id="app-surface" data-system-drawing-skia-screen></canvas>
```

> **WebGL Note:** If your target `<canvas>` uses WebGL and `CopyFromScreen` is called outside the active animation frame callback, initialize the WebGL context with `{ preserveDrawingBuffer: true }` so the browser does not clear the drawing buffer between frames.

See [Cross-Platform Screen Capture Guide](screen-capture.md#browser--webassembly-netx0-browser) for complete capture examples.

---

## 6. Using Third-Party `System.Drawing.Common` NuGet Libraries in WASM

To run an unmodified third-party library (such as `ScottPlot 4`, `Svg.NET`, or `QRCoder`) inside WebAssembly, use **Option 1 (Direct Build-Time Facade)**: suppress the transitive `System.Drawing.Common` NuGet asset with `ExcludeAssets="all"` and reference your type-forwarding `System.Drawing.Common.Facade` project directly. Unlike runtime `AssemblyLoadContext` hooks, build-time replacement works seamlessly with WASM trimming and `<RunAOTCompilation>true</RunAOTCompilation>`.

```xml
<!-- MyBlazorApp.csproj -->
<Project Sdk="Microsoft.NET.Sdk.BlazorWebAssembly">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="EQXMedia.System.Drawing.Skia" Version="1.1.0.1" />
    <PackageReference Include="ScottPlot" Version="4.1.74" />

    <!-- Prevent the transitive System.Drawing.Common.dll from overwriting the facade -->
    <PackageReference Include="System.Drawing.Common" Version="9.0.0" ExcludeAssets="all" />

    <!-- Type-forwarding System.Drawing.Common.dll pointing every type to System.Drawing.Skia -->
    <ProjectReference Include="..\System.Drawing.Common.Facade\System.Drawing.Common.Facade.csproj" />
  </ItemGroup>
</Project>
```

```razor
@* Pages/ScottPlotDemo.razor *@
@using System.Drawing
@using System.Drawing.Imaging
@using ScottPlot

<h3>ScottPlot 4 Running in WebAssembly</h3>
<img src="@_chartSrc" width="600" height="360" alt="ScottPlot 4 chart rendered by System.Drawing.Skia" />

@code {
    private string _chartSrc = string.Empty;

    protected override void OnInitialized()
    {
        byte[] pngBytes = RenderChartPngInBrowser();
        _chartSrc = $"data:image/png;base64,{Convert.ToBase64String(pngBytes)}";
    }

    private static byte[] RenderChartPngInBrowser()
    {
        var plt = new Plot(600, 360);
        plt.AddSignal([1.2, 2.8, 2.4, 4.1, 3.9, 5.6, 6.2]);
        plt.Title("ScottPlot 4 Running in WebAssembly");

        using Bitmap bmp = plt.GetBitmap();
        using var ms = new MemoryStream();
        bmp.Save(ms, ImageFormat.Png);
        return ms.ToArray();
    }
}
```

See the [Third-Party Library Redirection Guide](third-party-redirection.md) for the complete `System.Drawing.Common.Facade` setup.

---

## 7. Memory, Threading & CSP Best Practices

- **Dispose `Bitmap`, `Graphics`, `Pen`, `Brush`, and `Font` Promptly:** WebAssembly runs inside a bounded linear memory heap. Always wrap `IDisposable` drawing objects in `using` statements so Skia native memory is reclaimed immediately.
- **Keep the UI Thread Responsive:** Standard browser WASM executes on the browser main thread. For multi-page document generation or heavy batch rendering, call `await Task.Yield()` between pages so browser repaints and user interactions remain fluid.
- **Strict Content-Security-Policy (CSP):** `System.Drawing.Skia` requires no `'unsafe-eval'` or inline `<script>` allowances. A strict CSP header such as `script-src 'self' 'wasm-unsafe-eval'` works out of the box.
- **File I/O (`Image.FromFile` / `Bitmap.Save(string)`):** Browser apps do not have access to the user's local filesystem; prefer `Stream`-based overloads (`Image.FromStream(stream)`, `bitmap.Save(stream, format)`) backed by `MemoryStream` or `HttpClient`.

---

## 8. Browser Configuration Reference

| Mechanism | Key / Attribute | Purpose |
| --- | --- | --- |
| `AppContext.SetData` | `"System.Drawing.Skia.Browser.PrintHandler"` | `Action<byte[], string>` receiving multi-page vector PDF bytes & document name |
| `AppContext.SetData` | `"System.Drawing.Skia.Browser.ScreenFrameProvider"` | Tier 1 custom synchronous RGBA frame provider for `CopyFromScreen` |
| `AppContext.SetData` | `"System.Drawing.Skia.Browser.ScreenCanvasId"` | Pins a specific `<canvas id="...">` for Tier 3 `CopyFromScreen` |
| HTML Attribute | `data-system-drawing-skia-screen` | Marks a `<canvas>` element in HTML for Tier 3 `CopyFromScreen` |
| JS Global | `globalThis.__systemDrawingSkiaScreenVideo` | Active `getDisplayMedia()` `<video>` element for Tier 2 `CopyFromScreen` |
