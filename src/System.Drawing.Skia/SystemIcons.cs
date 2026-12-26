using System.Drawing.Internals;
using SkiaSharp;

namespace System.Drawing;

/// <summary>
/// Each property of the <see cref="SystemIcons"/> class is an <see cref="Icon"/> object for Windows system-wide icons.
/// </summary>
public static class SystemIcons
{
    private const int DefaultIconSize = 32;
    private const int SmallIconSize = 16;

    private static readonly Lazy<Icon> s_application = new(() => RenderStockIcon(StockIconId.Application, DefaultIconSize));
    private static readonly Lazy<Icon> s_asterisk = new(() => RenderStockIcon(StockIconId.Info, DefaultIconSize));
    private static readonly Lazy<Icon> s_error = new(() => RenderStockIcon(StockIconId.Error, DefaultIconSize));
    private static readonly Lazy<Icon> s_exclamation = new(() => RenderStockIcon(StockIconId.Warning, DefaultIconSize));
    private static readonly Lazy<Icon> s_question = new(() => RenderStockIcon(StockIconId.Help, DefaultIconSize));
    private static readonly Lazy<Icon> s_shield = new(() => RenderStockIcon(StockIconId.Shield, DefaultIconSize));

    public static Icon Application => s_application.Value;
    public static Icon Asterisk => s_asterisk.Value;
    public static Icon Error => s_error.Value;
    public static Icon Exclamation => s_exclamation.Value;
    public static Icon Hand => s_error.Value;
    public static Icon Information => s_asterisk.Value;
    public static Icon Question => s_question.Value;
    public static Icon Warning => s_exclamation.Value;
    public static Icon WinLogo => s_application.Value;
    public static Icon Shield => s_shield.Value;

    /// <summary>Gets the specified Windows shell stock icon.</summary>
    public static Icon GetStockIcon(StockIconId stockIcon, StockIconOptions options = StockIconOptions.Default)
    {
        int size = options.HasFlag(StockIconOptions.SmallIcon) ? SmallIconSize : DefaultIconSize;
        return RenderStockIcon(stockIcon, size);
    }

    /// <summary>Gets the specified Windows shell stock icon at the requested size.</summary>
    public static Icon GetStockIcon(StockIconId stockIcon, int size)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size);
        return RenderStockIcon(stockIcon, size);
    }

    private static Icon RenderStockIcon(StockIconId stockIcon, int size)
    {
        using var bmp = new SKBitmap(size, size, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bmp);
        canvas.Clear(SKColors.Transparent);

        float cx = size * 0.5f;
        float cy = size * 0.5f;
        float r = size * 0.41f;

        using var fill = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill };
        using var stroke = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, Color = SKColors.White, StrokeWidth = MathF.Max(1.5f, size / 11f), StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round };

        switch (stockIcon)
        {
            case StockIconId.Error:
                DrawGlossyCircle(canvas, cx, cy, r, size, new GlossyCirclePalette(new SKColor(0xE0, 0x52, 0x52), new SKColor(0xA8, 0x0A, 0x0A), new SKColor(0xC8, 0xA8, 0xA8)));
                float d = r * 0.42f;
                stroke.Color = SKColors.White;
                stroke.StrokeWidth = MathF.Max(2f, size / 10f);
                canvas.DrawLine(cx - d, cy - d, cx + d, cy + d, stroke);
                canvas.DrawLine(cx + d, cy - d, cx - d, cy + d, stroke);
                break;

            case StockIconId.Warning:
                using (var tri = new SKPath())
                {
                    tri.MoveTo(cx, size * 0.13f);
                    tri.LineTo(size * 0.89f, size * 0.86f);
                    tri.LineTo(size * 0.11f, size * 0.86f);
                    tri.Close();

                    using var rimPaint = new SKPaint
                    {
                        IsAntialias = true,
                        Style = SKPaintStyle.Stroke,
                        Color = new SKColor(0xB8, 0xB8, 0xBC),
                        StrokeWidth = MathF.Max(2f, size / 11f),
                        StrokeJoin = SKStrokeJoin.Round,
                    };
                    canvas.DrawPath(tri, rimPaint);

                    using var grad = SKShader.CreateLinearGradient(
                        new SKPoint(cx, size * 0.14f),
                        new SKPoint(cx, size * 0.86f),
                        [new SKColor(0xF5, 0xDF, 0x3A), new SKColor(0xE2, 0xAC, 0x06)],
                        SKShaderTileMode.Clamp);
                    fill.Shader = grad;
                    canvas.DrawPath(tri, fill);
                    fill.Shader = null;
                }

                stroke.Color = new SKColor(0x38, 0x38, 0x38);
                stroke.StrokeWidth = MathF.Max(2f, size / 11f);
                canvas.DrawLine(cx, size * 0.37f, cx, size * 0.63f, stroke);
                fill.Color = new SKColor(0x38, 0x38, 0x38);
                canvas.DrawCircle(cx, size * 0.75f, MathF.Max(1.3f, size * 0.055f), fill);
                break;

            case StockIconId.Info:
                DrawGlossyCircle(canvas, cx, cy, r, size, new GlossyCirclePalette(new SKColor(0x52, 0x7D, 0xE0), new SKColor(0x1C, 0x41, 0xB0), new SKColor(0xB8, 0xBC, 0xC6)));
                fill.Color = SKColors.White;
                canvas.DrawCircle(cx, size * 0.29f, MathF.Max(1.4f, size * 0.06f), fill);
                stroke.Color = SKColors.White;
                stroke.StrokeWidth = MathF.Max(2f, size / 10.5f);
                canvas.DrawLine(cx, size * 0.43f, cx, size * 0.73f, stroke);
                break;

            case StockIconId.Help:
                DrawGlossyCircle(canvas, cx, cy, r, size, new GlossyCirclePalette(new SKColor(0x46, 0x70, 0xD4), new SKColor(0x18, 0x40, 0xA2), new SKColor(0xB4, 0xB8, 0xC4)));
                fill.Color = SKColors.White;
                using (SKTypeface tf = SKTypeface.FromFamilyName("Arial", SKFontStyle.Bold) ?? SKTypeface.Default)
                using (var font = new SKFont(tf, size * 0.56f))
                {
                    canvas.DrawText("?", cx, cy + size * 0.21f, SKTextAlign.Center, font, fill);
                }

                break;

            case StockIconId.Shield:
                using (var shield = new SKPath())
                {
                    shield.MoveTo(cx, size * 0.10f);
                    shield.QuadTo(size * 0.70f, size * 0.16f, size * 0.87f, size * 0.21f);
                    shield.CubicTo(size * 0.87f, size * 0.58f, size * 0.72f, size * 0.79f, cx, size * 0.90f);
                    shield.CubicTo(size * 0.28f, size * 0.79f, size * 0.13f, size * 0.58f, size * 0.13f, size * 0.21f);
                    shield.QuadTo(size * 0.30f, size * 0.16f, cx, size * 0.10f);
                    shield.Close();

                    canvas.Save();
                    canvas.ClipPath(shield, SKClipOperation.Intersect, true);
                    // Four-quadrant security shield palette
                    fill.Color = new SKColor(0xDC, 0x58, 0x46);
                    canvas.DrawRect(0, 0, cx, cy, fill);
                    fill.Color = new SKColor(0x74, 0xB8, 0x52);
                    canvas.DrawRect(cx, 0, size - cx, cy, fill);
                    fill.Color = new SKColor(0x42, 0x7E, 0xC4);
                    canvas.DrawRect(0, cy, cx, size - cy, fill);
                    fill.Color = new SKColor(0xF4, 0xD6, 0x62);
                    canvas.DrawRect(cx, cy, size - cx, size - cy, fill);
                    canvas.Restore();

                    using var rimPaint = new SKPaint
                    {
                        IsAntialias = true,
                        Style = SKPaintStyle.Stroke,
                        Color = new SKColor(0xC2, 0xBA, 0x92),
                        StrokeWidth = MathF.Max(1.8f, size / 14f),
                    };
                    canvas.DrawPath(shield, rimPaint);
                }

                break;

            default:
                // Classic application window frame
                var winRect = new SKRect(size * 0.06f, size * 0.14f, size * 0.94f, size * 0.84f);
                fill.Color = new SKColor(0xEC, 0xEB, 0xEA);
                canvas.DrawRect(winRect, fill);

                fill.Color = new SKColor(0xD2, 0xD8, 0xDF);
                canvas.DrawRect(winRect.Left, winRect.Top, winRect.Width, size * 0.11f, fill);

                using (var paneGrad = SKShader.CreateLinearGradient(
                    new SKPoint(size * 0.14f, size * 0.30f),
                    new SKPoint(size * 0.14f, size * 0.76f),
                    [new SKColor(0x4E, 0x86, 0xA8), new SKColor(0x5E, 0xA8, 0x7A)],
                    SKShaderTileMode.Clamp))
                {
                    fill.Shader = paneGrad;
                    canvas.DrawRect(size * 0.13f, size * 0.30f, size * 0.39f, size * 0.44f, fill);
                    fill.Shader = null;
                }

                fill.Color = new SKColor(0xFA, 0xFA, 0xFA);
                canvas.DrawRect(size * 0.56f, size * 0.30f, size * 0.31f, size * 0.44f, fill);

                stroke.Color = new SKColor(0xA4, 0xAA, 0xB2);
                stroke.StrokeWidth = MathF.Max(1f, size / 26f);
                canvas.DrawRect(winRect, stroke);
                break;
        }

        return new Icon(SkiaBitmapCopy.Copy(bmp));
    }

    private readonly record struct GlossyCirclePalette(SKColor TopColor, SKColor BottomColor, SKColor RimColor);

    private static void DrawGlossyCircle(SKCanvas canvas, float cx, float cy, float r, int size, GlossyCirclePalette palette)
    {
        using var rim = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
            Color = palette.RimColor,
        };
        canvas.DrawCircle(cx, cy, r + MathF.Max(1.2f, size * 0.045f), rim);

        using var grad = SKShader.CreateLinearGradient(
            new SKPoint(cx, cy - r),
            new SKPoint(cx, cy + r),
            [palette.TopColor, palette.BottomColor],
            SKShaderTileMode.Clamp);
        using var fill = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
            Shader = grad,
        };
        canvas.DrawCircle(cx, cy, r, fill);
    }
}
