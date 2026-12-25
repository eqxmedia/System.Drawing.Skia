using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using QRCoder;

namespace QrCoderPlugin;

/// <summary>
/// Third-party QR code rendering facade compiled strictly against QRCoder
/// and Microsoft's <c>System.Drawing.Common</c> (zero reference to <c>System.Drawing.Skia</c>).
/// </summary>
public static class QrCodeRenderer
{
    public const int StyleCount = 4;

    private static readonly (Color Dark, Color Light, Color Accent)[] s_palettes =
    [
        (Color.FromArgb(15, 23, 42), Color.White, Color.FromArgb(37, 99, 235)),
        (Color.FromArgb(13, 148, 136), Color.FromArgb(240, 253, 250), Color.FromArgb(15, 118, 110)),
        (Color.FromArgb(109, 40, 217), Color.FromArgb(250, 245, 255), Color.FromArgb(219, 39, 119)),
        (Color.FromArgb(180, 83, 9), Color.FromArgb(255, 251, 235), Color.FromArgb(234, 88, 12))
    ];

    public static byte[] RenderQrPng(
        int styleIndex,
        string payload,
        int eccLevelIndex,
        int pixelsPerModule,
        int paletteSeed,
        out string drawingAssemblyName,
        out double elapsedMs)
    {
        drawingAssemblyName = typeof(Bitmap).Assembly.GetName().Name ?? "Unknown";

        var sw = Stopwatch.StartNew();
        string effectivePayload = string.IsNullOrWhiteSpace(payload)
            ? "https://github.com/eqxmedia/System.Drawing.Skia"
            : payload;

        QRCodeGenerator.ECCLevel ecc = eccLevelIndex switch
        {
            0 => QRCodeGenerator.ECCLevel.L,
            1 => QRCodeGenerator.ECCLevel.M,
            2 => QRCodeGenerator.ECCLevel.Q,
            _ => QRCodeGenerator.ECCLevel.H,
        };

        int ppm = Math.Clamp(pixelsPerModule, 4, 28);
        (Color dark, Color light, Color accent) = s_palettes[Math.Abs(paletteSeed) % s_palettes.Length];

        using var generator = new QRCodeGenerator();
        using QRCodeData qrData = generator.CreateQrCode(effectivePayload, ecc);
        using Bitmap bmp = RenderStyle(styleIndex, qrData, ppm, dark, light, accent);

        using var ms = new MemoryStream();
        bmp.Save(ms, ImageFormat.Png);
        sw.Stop();

        elapsedMs = sw.Elapsed.TotalMilliseconds;
        return ms.ToArray();
    }

    private static Bitmap RenderStyle(int styleIndex, QRCodeData qrData, int ppm, Color dark, Color light, Color accent)
    {
        switch (styleIndex)
        {
            case 1:
                {
                    using var qrCode = new QRCode(qrData);
                    using Bitmap logo = CreateVectorBadge(128, accent, dark);
                    return qrCode.GetGraphic(ppm, dark, light, icon: logo, iconSizePercent: 20, iconBorderWidth: 6, drawQuietZones: true);
                }

            case 2:
                {
                    using var artQr = new ArtQRCode(qrData);
                    return artQr.GetGraphic(
                        ppm,
                        dark,
                        light,
                        light,
                        pixelSizeFactor: 0.78,
                        drawQuietZones: true,
                        quietZoneRenderingStyle: ArtQRCode.QuietZoneStyle.Dotted,
                        backgroundImageStyle: ArtQRCode.BackgroundImageStyle.Fill);
                }

            case 3:
                {
                    using var artQr = new ArtQRCode(qrData);
                    using Bitmap finder = CreateRoundedFinderPattern(ppm * 7, accent, dark, light);
                    return artQr.GetGraphic(
                        ppm,
                        accent,
                        light,
                        light,
                        pixelSizeFactor: 0.82,
                        drawQuietZones: true,
                        quietZoneRenderingStyle: ArtQRCode.QuietZoneStyle.Flat,
                        backgroundImageStyle: ArtQRCode.BackgroundImageStyle.DataAreaOnly,
                        finderPatternImage: finder);
                }

            default:
                {
                    using var qrCode = new QRCode(qrData);
                    return qrCode.GetGraphic(ppm, dark, light, drawQuietZones: true);
                }
        }
    }

    private static Bitmap CreateVectorBadge(int size, Color accent, Color dark)
    {
        var bmp = new Bitmap(size, size);
        using Graphics g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.White);

        var bounds = new Rectangle(8, 8, size - 16, size - 16);
        using var grad = new LinearGradientBrush(bounds, accent, dark, LinearGradientMode.ForwardDiagonal);
        g.FillEllipse(grad, bounds);

        using var ringPen = new Pen(Color.White, 4f);
        g.DrawEllipse(ringPen, 16, 16, size - 32, size - 32);

        using var font = new Font("Arial", size * 0.24f, FontStyle.Bold, GraphicsUnit.Pixel);
        using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString("SKIA", font, Brushes.White, new RectangleF(0, 0, size, size), sf);
        return bmp;
    }

    private static Bitmap CreateRoundedFinderPattern(int size, Color accent, Color dark, Color light)
    {
        int s = Math.Max(28, size);
        var bmp = new Bitmap(s, s);
        using Graphics g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(light);

        float unit = s / 7f;
        using var outerBrush = new SolidBrush(dark);
        using var innerBrush = new SolidBrush(accent);
        using var lightBrush = new SolidBrush(light);

        g.FillRoundedRectangle(outerBrush, new RectangleF(0, 0, s, s), new SizeF(unit * 1.4f, unit * 1.4f));
        g.FillRoundedRectangle(lightBrush, new RectangleF(unit, unit, s - (unit * 2f), s - (unit * 2f)), new SizeF(unit, unit));
        g.FillRoundedRectangle(innerBrush, new RectangleF(unit * 2f, unit * 2f, unit * 3f, unit * 3f), new SizeF(unit * 0.8f, unit * 0.8f));
        return bmp;
    }
}
