# Advanced Imaging, Effects, Multi-Frame TIFF/GIF & Metafiles

Many developers assume cross-platform `System.Drawing` replacements only cover basic rectangles and PNGs. **`System.Drawing.Skia`** implements the full enterprise `System.Drawing.Imaging` pipeline in pure SkiaSharp with zero `gdiplus.dll` or `libgdiplus` dependencies, including multi-page TIFFs, animated GIFs, `ImageAttributes`, GDI+ `Effects`, and EMF/WMF `Metafile` recording and playback.

---

## 1. Multi-Page TIFF Creation (`SaveAdd`) & Reading

Create compressed multi-page archival TIFF documents and iterate through frames on Linux, macOS, Windows, mobile, and WebAssembly:

```csharp
using System.Drawing;
using System.Drawing.Imaging;

ImageCodecInfo tiffCodec = ImageCodecInfo.GetImageEncoders()
    .First(static c => c.FormatID == ImageFormat.Tiff.Guid);

using var page1 = new Bitmap(800, 600);
using var page2 = new Bitmap(800, 600);
using (Graphics g1 = Graphics.FromImage(page1))
{
    g1.Clear(Color.White);
    g1.DrawString("Page 1 - Invoice Summary", new Font("Arial", 20f, FontStyle.Bold), Brushes.Black, 40f, 40f);
}

using (Graphics g2 = Graphics.FromImage(page2))
{
    g2.Clear(Color.White);
    g2.DrawString("Page 2 - Line Items", new Font("Arial", 20f, FontStyle.Bold), Brushes.Navy, 40f, 40f);
}

using var saveParams = new EncoderParameters(2);
saveParams.Param[0] = new EncoderParameter(Encoder.SaveFlag, (long)EncoderValue.MultiFrame);
saveParams.Param[1] = new EncoderParameter(Encoder.Compression, (long)EncoderValue.CompressionLZW);
page1.Save("invoice.tiff", tiffCodec, saveParams);

using var addParams = new EncoderParameters(1);
addParams.Param[0] = new EncoderParameter(Encoder.SaveFlag, (long)EncoderValue.FrameDimensionPage);
page1.SaveAdd(page2, addParams);

using var flushParams = new EncoderParameters(1);
flushParams.Param[0] = new EncoderParameter(Encoder.SaveFlag, (long)EncoderValue.Flush);
page1.SaveAdd(flushParams);

// Reading back pages:
using Image loaded = Image.FromFile("invoice.tiff");
int pageCount = loaded.GetFrameCount(FrameDimension.Page);
for (int i = 0; i < pageCount; i++)
{
    loaded.SelectActiveFrame(FrameDimension.Page, i);
    // Render or inspect the active page
}
```

---

## 2. Animated GIFs & `ImageAnimator`

`Image.GetFrameCount(FrameDimension.Time)`, `Image.SelectActiveFrame`, and `ImageAnimator` work identically across platforms:

```csharp
using System.Drawing;
using System.Drawing.Imaging;

using Image gif = Image.FromFile("spinner.gif");
if (ImageAnimator.CanAnimate(gif))
{
    ImageAnimator.Animate(gif, static (_, _) =>
    {
        // Trigger UI repaint when the next frame is ready
    });

    ImageAnimator.UpdateFrames(gif);
    ImageAnimator.StopAnimate(gif, static (_, _) => { });
}
```

---

## 3. `ImageAttributes` Pipeline (`ColorMatrix`, `SetColorKey`, `SetRemapTable`, `WrapMode`)

All `ImageAttributes` operations compose cleanly during `Graphics.DrawImage`:

```csharp
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

using var source = new Bitmap(256, 256);
using var destination = new Bitmap(256, 256);
using var attrs = new ImageAttributes();

// 1. Apply grayscale + 85% opacity via ColorMatrix
var matrix = new ColorMatrix(
[
    [0.299f, 0.299f, 0.299f, 0f, 0f],
    [0.587f, 0.587f, 0.587f, 0f, 0f],
    [0.114f, 0.114f, 0.114f, 0f, 0f],
    [0f,     0f,     0f,     0.85f, 0f],
    [0f,     0f,     0f,     0f, 1f],
]);
attrs.SetColorMatrix(matrix, ColorMatrixFlag.Default, ColorAdjustType.Bitmap);

// 2. Chroma-key magenta pixels to transparent & remap accent color
attrs.SetColorKey(Color.FromArgb(245, 0, 245), Color.FromArgb(255, 10, 255));
attrs.SetRemapTable([new ColorMap { OldColor = Color.Red, NewColor = Color.RoyalBlue }]);
attrs.SetWrapMode(WrapMode.TileFlipXY);

using Graphics g = Graphics.FromImage(destination);
g.DrawImage(source, new Rectangle(0, 0, 256, 256), 0, 0, 256, 256, GraphicsUnit.Pixel, attrs);
```

---

## 4. Built-In GDI+ Image Effects (`Bitmap.ApplyEffect`)

Apply hardware-accelerated and CPU pixel filters directly to any `Bitmap` (full image or clipped `Rectangle` ROI):

```csharp
using System.Drawing;
using System.Drawing.Imaging.Effects;

using var photo = new Bitmap("photo.png");

using var blur = new BlurEffect(radius: 4.5f, expandEdge: true);
photo.ApplyEffect(blur, Rectangle.Empty);

using var contrast = new BrightnessContrastEffect(brightnessLevel: 12, contrastLevel: 18);
photo.ApplyEffect(contrast, new Rectangle(0, 0, photo.Width / 2, photo.Height));

using var sharpen = new SharpenEffect(radius: 2.0f, amount: 40f);
photo.ApplyEffect(sharpen, Rectangle.Empty);
```

Supported effects include `BlurEffect`, `SharpenEffect`, `BrightnessContrastEffect`, `HueSaturationLightnessEffect`, `ColorBalanceEffect`, `LevelsEffect`, `TintEffect`, `ColorMatrixEffect`, `ColorLookupTableEffect`, `GrayScaleEffect`, `InvertEffect`, `SepiaEffect`, `VividEffect`, and all `ColorCurveEffect` subclasses (`ExposureCurveEffect`, `DensityCurveEffect`, `ContrastCurveEffect`, `HighlightCurveEffect`, `ShadowCurveEffect`, `MidtoneCurveEffect`, `BlackSaturationCurveEffect`, `WhiteSaturationCurveEffect`).

---

## 5. EMF & WMF `Metafile` Recording and Playback

Record vector metafiles via `Graphics.FromImage(metafile)` and replay them at arbitrary resolutions or enumerate individual records via `Graphics.EnumerateMetafile`:

```csharp
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

using var emfStream = new MemoryStream();
using (var refBitmap = new Bitmap(1, 1))
using (Graphics refGraphics = Graphics.FromImage(refBitmap))
{
    IntPtr hdc = refGraphics.GetHdc();
    try
    {
        using var metafile = new Metafile(emfStream, hdc, new RectangleF(0, 0, 400, 200), MetafileFrameUnit.Pixel, EmfType.EmfPlusDual);
        using Graphics g = Graphics.FromImage(metafile);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.FillRectangle(Brushes.AliceBlue, 0, 0, 400, 200);
        using var pen = new Pen(Color.RoyalBlue, 3f);
        g.DrawEllipse(pen, 20, 20, 360, 160);
    }
    finally
    {
        refGraphics.ReleaseHdc(hdc);
    }
}

// Replay at 2x resolution onto a bitmap:
emfStream.Position = 0;
using var loadedMetafile = new Metafile(emfStream);
using var output = new Bitmap(800, 400);
using (Graphics g = Graphics.FromImage(output))
{
    g.DrawImage(loadedMetafile, new Rectangle(0, 0, 800, 400));
}
```
