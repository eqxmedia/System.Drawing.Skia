# Avalonia UI & SkiaSharp Interoperability Guide

Because **`System.Drawing.Skia`** is powered directly by SkiaSharp, you never have to choose between preserving existing `System.Drawing` rendering code and adopting modern Skia-based UI frameworks like **Avalonia UI**. `System.Drawing.SkiaExtensions` bridges both worlds with **zero intermediate bitmap copies**.

---

## Why Use Zero-Copy `SKCanvas` Interop?

- **60+ FPS Live Rendering:** Lease Avalonia's active `SKCanvas` directly and wrap it with `skCanvas.ToGraphics()` so existing `System.Drawing` controls, charts, CAD viewports, and 2D games render directly onto the GPU/software surface with zero per-frame `Bitmap` allocations or PNG round-trips.
- **Incremental Modernization:** Drop down to `graphics.ToSKCanvas()` inside any `System.Drawing` method whenever you want native SkiaSharp shaders, runtime effects, or blend modes.
- **Runs Everywhere Avalonia Runs:** Desktop (Windows, Linux, macOS, FreeBSD), Mobile (Android, iOS), and Browser (WebAssembly).

---

## 1. Zero-Copy 60 FPS Avalonia Control

Implement a custom Avalonia `ICustomDrawOperation` that leases `ISkiaSharpApiLeaseFeature` and hands a `System.Drawing.Graphics` instance directly to your existing drawing code:

```csharp
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using SkiaSharp;

public sealed class LegacyDrawingCanvas : Control
{
    public override void Render(DrawingContext context)
    {
        double scale = VisualRoot?.RenderScaling ?? 1.0;
        context.Custom(new SystemDrawingDrawOperation(new Rect(Bounds.Size), scale));
    }

    private sealed class SystemDrawingDrawOperation : ICustomDrawOperation
    {
        private readonly double _scale;

        public SystemDrawingDrawOperation(Rect bounds, double scale)
        {
            Bounds = bounds;
            _scale = scale;
        }

        public Rect Bounds { get; }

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
                // Wrap Avalonia's active SKCanvas with zero bitmap copies:
                using Graphics g = skCanvas.ToGraphics();
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAlias;

                var rect = new RectangleF(16f, 16f, (float)Bounds.Width - 32f, (float)Bounds.Height - 32f);
                using var bg = new LinearGradientBrush(
                    rect,
                    System.Drawing.Color.FromArgb(15, 23, 42),
                    System.Drawing.Color.FromArgb(30, 58, 138),
                    LinearGradientMode.ForwardDiagonal);
                g.FillRectangle(bg, rect);

                using var font = new Font("Arial", 16f, FontStyle.Bold);
                g.DrawString($"Zero-Copy System.Drawing in Avalonia ({_scale:F2}x DPI)", font, System.Drawing.Brushes.White, 32f, 32f);
            }
            finally
            {
                skCanvas.RestoreToCount(saveCount);
            }
        }
    }
}
```

> **Working Sample:** Open the **Live 60fps Avalonia Interop** page inside [`src/samples/DrawingShowcase/`](../src/samples/DrawingShowcase/) to see this pattern running live.

---

## 2. Mixing Native SkiaSharp Effects Inside `System.Drawing`

Need a Skia-only feature (such as an `SKShader` noise/Perlin texture, `SKImageFilter.CreateDropShadow`, or custom `SKRuntimeEffect`) inside an existing `System.Drawing` method? Call `g.ToSKCanvas()`:

```csharp
using System.Drawing;
using System.Drawing.Drawing2D;
using SkiaSharp;

public static void DrawHybridCard(Graphics g, RectangleF bounds)
{
    // 1. Standard System.Drawing background
    using var gradient = new LinearGradientBrush(bounds, Color.MidnightBlue, Color.Indigo, 45f);
    g.FillRectangle(gradient, bounds);

    // 2. Drop down to SKCanvas for a native Skia drop shadow
    SKCanvas skCanvas = g.ToSKCanvas();
    using var shadowFilter = SKImageFilter.CreateDropShadow(0f, 6f, 10f, 10f, new SKColor(0, 0, 0, 120));
    using var skPaint = new SKPaint
    {
        Color = Color.DeepSkyBlue.ToSKColor(),
        IsAntialias = true,
        ImageFilter = shadowFilter,
    };
    skCanvas.DrawRoundRect(new SKRoundRect(new SKRect(bounds.X + 24, bounds.Y + 24, bounds.Right - 24, bounds.Bottom - 24), 12f), skPaint);

    // 3. Continue drawing with System.Drawing typography
    using var font = new Font("Arial", 14f, FontStyle.Bold);
    g.DrawString("Hybrid System.Drawing + SkiaSharp", font, Brushes.White, bounds.X + 40f, bounds.Y + 40f);
}
```

---

## 3. Bridging `Bitmap` / `SKBitmap` and `Font` / `SKFont`

Use the bidirectional `SkiaExtensions` methods whenever you exchange images, fonts, colors, or geometry between `System.Drawing` and SkiaSharp APIs:

```csharp
using System.Drawing;
using SkiaSharp;

using var bitmap = new Bitmap(512, 512);
SKBitmap underlyingSkBitmap = bitmap.ToSKBitmap(); // Zero-copy access to backing SKBitmap
using Bitmap independentCopy = underlyingSkBitmap.ToBitmap();

using var font = new Font("Arial", 16f, FontStyle.Bold | FontStyle.Italic);
SKFont skFont = font.ToSKFont();
using Font roundTrippedFont = skFont.ToFont();

SKColor skColor = Color.FromArgb(200, 56, 189, 248).ToSKColor();
SKRect skRect = new RectangleF(10f, 20f, 300f, 150f).ToSKRect();
```

---

## 4. Avoiding Namespace Ambiguity in Avalonia Projects

Both `Avalonia` and `System.Drawing` define `Point`, `Size`, `Color`, `Brush`, `Pen`, and `FontStyle`. Two clean patterns keep your code readable:

- **Keep rendering in a dedicated class library** (such as `MyApp.Rendering`) that references only `EQXMedia.System.Drawing.Skia`, and reference it from your Avalonia UI project.
- Or use explicit aliases in files that touch both APIs:

```csharp
using SdColor = System.Drawing.Color;
using SdPen = System.Drawing.Pen;
```
