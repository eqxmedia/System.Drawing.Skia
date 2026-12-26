using System.Drawing.Internals;
using SkiaSharp;

namespace System.Drawing;

/// <summary>
/// Provides bidirectional conversion helpers between <see cref="System.Drawing"/> types and SkiaSharp types.
/// </summary>
public static class SkiaExtensions
{
    internal const float DefaultDpi = 96f;
    internal const float PointsPerInch = 72f;
    internal const float MillimetersPerInch = 25.4f;

    /// <summary>Converts a <see cref="Color"/> to an <see cref="SKColor"/>.</summary>
    public static SKColor ToSKColor(this Color color)
        => new(color.R, color.G, color.B, color.A);

    /// <summary>Converts an <see cref="SKColor"/> to a <see cref="Color"/>.</summary>
    public static Color ToDrawingColor(this SKColor color)
        => Color.FromArgb(color.Alpha, color.Red, color.Green, color.Blue);

    /// <summary>Converts a <see cref="Point"/> to an <see cref="SKPoint"/>.</summary>
    public static SKPoint ToSKPoint(this Point point)
        => new(point.X, point.Y);

    /// <summary>Converts a <see cref="PointF"/> to an <see cref="SKPoint"/>.</summary>
    public static SKPoint ToSKPoint(this PointF point)
        => new(point.X, point.Y);

    /// <summary>Converts a <see cref="Point"/> to an <see cref="SKPointI"/>.</summary>
    public static SKPointI ToSKPointI(this Point point)
        => new(point.X, point.Y);

    /// <summary>Converts an <see cref="SKPointI"/> to a <see cref="Point"/>.</summary>
    public static Point ToDrawingPoint(this SKPointI point)
        => new(point.X, point.Y);

    /// <summary>Converts an <see cref="SKPoint"/> to a <see cref="Point"/> by rounding coordinates.</summary>
    public static Point ToDrawingPoint(this SKPoint point)
        => new((int)MathF.Round(point.X), (int)MathF.Round(point.Y));

    /// <summary>Converts an <see cref="SKPoint"/> to a <see cref="PointF"/>.</summary>
    public static PointF ToDrawingPointF(this SKPoint point)
        => new(point.X, point.Y);

    /// <summary>Converts a <see cref="Size"/> to an <see cref="SKSize"/>.</summary>
    public static SKSize ToSKSize(this Size size)
        => new(size.Width, size.Height);

    /// <summary>Converts a <see cref="SizeF"/> to an <see cref="SKSize"/>.</summary>
    public static SKSize ToSKSize(this SizeF size)
        => new(size.Width, size.Height);

    /// <summary>Converts a <see cref="Size"/> to an <see cref="SKSizeI"/>.</summary>
    public static SKSizeI ToSKSizeI(this Size size)
        => new(size.Width, size.Height);

    /// <summary>Converts an <see cref="SKSizeI"/> to a <see cref="Size"/>.</summary>
    public static Size ToDrawingSize(this SKSizeI size)
        => new(size.Width, size.Height);

    /// <summary>Converts an <see cref="SKSize"/> to a <see cref="Size"/> by rounding dimensions.</summary>
    public static Size ToDrawingSize(this SKSize size)
        => new((int)MathF.Round(size.Width), (int)MathF.Round(size.Height));

    /// <summary>Converts an <see cref="SKSize"/> to a <see cref="SizeF"/>.</summary>
    public static SizeF ToDrawingSizeF(this SKSize size)
        => new(size.Width, size.Height);

    /// <summary>Converts a <see cref="Rectangle"/> to an <see cref="SKRect"/>.</summary>
    public static SKRect ToSKRect(this Rectangle rect)
        => new(rect.Left, rect.Top, rect.Right, rect.Bottom);

    /// <summary>Converts a <see cref="RectangleF"/> to an <see cref="SKRect"/>.</summary>
    public static SKRect ToSKRect(this RectangleF rect)
        => new(rect.Left, rect.Top, rect.Right, rect.Bottom);

    /// <summary>Converts a <see cref="Rectangle"/> to an <see cref="SKRectI"/>.</summary>
    public static SKRectI ToSKRectI(this Rectangle rect)
        => new(rect.Left, rect.Top, rect.Right, rect.Bottom);

    /// <summary>Converts an <see cref="SKRectI"/> to a <see cref="Rectangle"/>.</summary>
    public static Rectangle ToDrawingRectangle(this SKRectI rect)
        => Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);

    /// <summary>Converts an <see cref="SKRect"/> to a <see cref="Rectangle"/> by rounding edges.</summary>
    public static Rectangle ToDrawingRectangle(this SKRect rect)
        => Rectangle.FromLTRB(
            (int)MathF.Round(rect.Left),
            (int)MathF.Round(rect.Top),
            (int)MathF.Round(rect.Right),
            (int)MathF.Round(rect.Bottom));

    /// <summary>Converts an <see cref="SKRect"/> to a <see cref="RectangleF"/>.</summary>
    public static RectangleF ToDrawingRectangleF(this SKRect rect)
        => RectangleF.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);

    /// <summary>Converts a <see cref="FontStyle"/> to an <see cref="SKFontStyle"/>.</summary>
    public static SKFontStyle ToSKFontStyle(this FontStyle style)
    {
        SKFontStyleWeight weight = style.HasFlag(FontStyle.Bold) ? SKFontStyleWeight.Bold : SKFontStyleWeight.Normal;
        SKFontStyleSlant slant = style.HasFlag(FontStyle.Italic) ? SKFontStyleSlant.Italic : SKFontStyleSlant.Upright;
        return new SKFontStyle(weight, SKFontStyleWidth.Normal, slant);
    }

    /// <summary>Converts an <see cref="SKFontStyle"/> to a <see cref="FontStyle"/>.</summary>
    public static FontStyle ToDrawingFontStyle(this SKFontStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        FontStyle result = FontStyle.Regular;
        if (style.Weight >= (int)SKFontStyleWeight.SemiBold)
        {
            result |= FontStyle.Bold;
        }
        if (style.Slant != SKFontStyleSlant.Upright)
        {
            result |= FontStyle.Italic;
        }
        return result;
    }

    /// <summary>Gets the underlying <see cref="SKBitmap"/> for a <see cref="Bitmap"/>.</summary>
    public static SKBitmap ToSKBitmap(this Bitmap bitmap)
    {
        ArgumentNullException.ThrowIfNull(bitmap);
        return bitmap.GetSKBitmap();
    }

    /// <summary>Creates a <see cref="Bitmap"/> copied from an <see cref="SKBitmap"/>.</summary>
    public static Bitmap ToBitmap(this SKBitmap bitmap)
    {
        ArgumentNullException.ThrowIfNull(bitmap);
        return new Bitmap(SkiaBitmapCopy.Copy(bitmap));
    }

    /// <summary>Gets the underlying <see cref="SKFont"/> for a <see cref="Font"/>.</summary>
    public static SKFont ToSKFont(this Font font)
    {
        ArgumentNullException.ThrowIfNull(font);
        return font.GetSKFont();
    }

    /// <summary>Creates a <see cref="Font"/> from an <see cref="SKFont"/>.</summary>
    public static Font ToFont(this SKFont font)
    {
        ArgumentNullException.ThrowIfNull(font);
        string familyName = string.IsNullOrWhiteSpace(font.Typeface?.FamilyName)
            ? FontFamily.GenericSansSerif.Name
            : font.Typeface.FamilyName;
        FontStyle style = font.Typeface?.FontStyle is { } skStyle
            ? skStyle.ToDrawingFontStyle()
            : FontStyle.Regular;
        float size = font.Size > 0f ? font.Size : 12f;
        return new Font(familyName, size, style, GraphicsUnit.Pixel);
    }

    /// <summary>Creates a <see cref="Graphics"/> wrapper around an existing <see cref="SKCanvas"/>.</summary>
    public static Graphics ToGraphics(this SKCanvas canvas)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        return Graphics.FromSKCanvas(canvas);
    }

    /// <summary>Gets the underlying <see cref="SKCanvas"/> for a <see cref="Graphics"/>.</summary>
    public static SKCanvas ToSKCanvas(this Graphics graphics)
    {
        ArgumentNullException.ThrowIfNull(graphics);
        return graphics.GetSKCanvas();
    }

    /// <summary>
    /// Converts a font size from the specified <see cref="GraphicsUnit"/> to pixels at the given DPI.
    /// </summary>
    internal static float ToPixels(float size, GraphicsUnit unit, float dpi = DefaultDpi) => unit switch
    {
        GraphicsUnit.Pixel => size,
        GraphicsUnit.Point => size * dpi / PointsPerInch,
        GraphicsUnit.Inch => size * dpi,
        GraphicsUnit.Millimeter => size * dpi / MillimetersPerInch,
        GraphicsUnit.Display => size * dpi / DefaultDpi,
        GraphicsUnit.Document => size * dpi / 300f,
        _ => size
    };
}
