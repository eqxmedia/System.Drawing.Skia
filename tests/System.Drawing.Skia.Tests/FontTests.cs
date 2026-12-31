using System.Drawing.Interop;
using System.Drawing.Text;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using SkiaSharp;
using Xunit;

namespace System.Drawing.Skia.Tests;

public sealed class FontTests
{
    private const string DefaultFamily = "DejaVu Sans";
    private const string ArialFamily = "Arial";

    [Fact]
    public void Constructors_FamilyNameOverloads_SetExpectedProperties()
    {
        using var f1 = new Font(ArialFamily, 12f);
        Assert.Equal(ArialFamily, f1.Name);
        Assert.Equal(ArialFamily, f1.OriginalFontName);
        Assert.Equal(12f, f1.Size);
        Assert.Equal(12f, f1.SizeInPoints);
        Assert.Equal(FontStyle.Regular, f1.Style);
        Assert.Equal(GraphicsUnit.Point, f1.Unit);
        Assert.Equal((byte)1, f1.GdiCharSet);
        Assert.False(f1.GdiVerticalFont);
        Assert.False(f1.IsSystemFont);
        Assert.Equal(string.Empty, f1.SystemFontName);

        using var f2 = new Font(ArialFamily, 14f, FontStyle.Bold | FontStyle.Italic);
        Assert.True(f2.Bold);
        Assert.True(f2.Italic);
        Assert.False(f2.Underline);
        Assert.False(f2.Strikeout);

        using var f3 = new Font(ArialFamily, 16f, GraphicsUnit.Pixel);
        Assert.Equal(GraphicsUnit.Pixel, f3.Unit);
        Assert.Equal(16f, f3.Size);
        Assert.True(f3.SizeInPoints > 0f);

        using var f4 = new Font(ArialFamily, 10f, FontStyle.Underline, GraphicsUnit.Point);
        Assert.True(f4.Underline);
        Assert.Equal(GraphicsUnit.Point, f4.Unit);

        using var f5 = new Font(ArialFamily, 11f, FontStyle.Strikeout, GraphicsUnit.Point, 128);
        Assert.True(f5.Strikeout);
        Assert.Equal((byte)128, f5.GdiCharSet);

        using var f6 = new Font(ArialFamily, 11f, FontStyle.Regular, GraphicsUnit.Point, 0, true);
        Assert.Equal((byte)0, f6.GdiCharSet);
        Assert.True(f6.GdiVerticalFont);
    }

    [Fact]
    public void Constructors_FontFamilyOverloads_SetExpectedProperties()
    {
        using var family = new FontFamily(DefaultFamily);

        using var f1 = new Font(family, 10f);
        Assert.Equal(DefaultFamily, f1.Name);
        Assert.Null(f1.OriginalFontName);
        Assert.Equal(FontStyle.Regular, f1.Style);
        Assert.Equal(GraphicsUnit.Point, f1.Unit);

        using var f2 = new Font(family, 12f, FontStyle.Bold);
        Assert.True(f2.Bold);

        using var f3 = new Font(family, 20f, GraphicsUnit.Pixel);
        Assert.Equal(GraphicsUnit.Pixel, f3.Unit);

        using var f4 = new Font(family, 14f, FontStyle.Italic, GraphicsUnit.Millimeter);
        Assert.Equal(GraphicsUnit.Millimeter, f4.Unit);
        Assert.True(f4.SizeInPoints > 0f);

        using var f5 = new Font(family, 14f, FontStyle.Underline, GraphicsUnit.Inch, 204);
        Assert.Equal((byte)204, f5.GdiCharSet);
        Assert.True(f5.SizeInPoints > 0f);

        using var f6 = new Font(family, 14f, FontStyle.Strikeout, GraphicsUnit.Document, 2, true);
        Assert.Equal((byte)2, f6.GdiCharSet);
        Assert.True(f6.GdiVerticalFont);

        using var proto = new Font(f6, FontStyle.Bold | FontStyle.Italic);
        Assert.Equal(f6.Name, proto.Name);
        Assert.Equal(f6.Size, proto.Size);
        Assert.Equal(FontStyle.Bold | FontStyle.Italic, proto.Style);
        Assert.Equal(f6.Unit, proto.Unit);
        Assert.Equal(f6.GdiCharSet, proto.GdiCharSet);
        Assert.Equal(f6.GdiVerticalFont, proto.GdiVerticalFont);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(-5f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    public void Constructor_InvalidEmSize_ThrowsArgumentException(float invalidSize)
    {
        using var family = new FontFamily(DefaultFamily);
        Assert.Throws<ArgumentException>(() => new Font(family, invalidSize));
    }

    [Fact]
    public void Constructor_NullArguments_ThrowArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => new Font((FontFamily)null!, 12f));
        Assert.Throws<ArgumentNullException>(() => new Font((Font)null!, FontStyle.Bold));
    }

    [Fact]
    public void GetHeight_DefaultDpiCustomDpiAndGraphics_ReturnsPositiveHeights()
    {
        using var ptFont = new Font(ArialFamily, 12f, FontStyle.Regular, GraphicsUnit.Point);
        float hDefault = ptFont.GetHeight();
        float h96 = ptFont.GetHeight(96f);
        float h192 = ptFont.GetHeight(192f);

        Assert.True(hDefault > 0f);
        Assert.True(ptFont.Height >= (int)Math.Ceiling(hDefault));
        Assert.True(h192 > h96);
        Assert.Equal(h96 * 2f, h192, precision: 2);

        using var pxFont = new Font(ArialFamily, 16f, FontStyle.Regular, GraphicsUnit.Pixel);
        float pxH96 = pxFont.GetHeight(96f);
        float pxH192 = pxFont.GetHeight(192f);
        Assert.Equal(pxH96, pxH192, precision: 3);

        using var bmp = new Bitmap(32, 32);
        using Graphics g = Graphics.FromImage(bmp);
        float hGraphics = ptFont.GetHeight(g);
        Assert.True(hGraphics > 0f);
        Assert.Throws<ArgumentNullException>(() => ptFont.GetHeight((Graphics)null!));
    }

    [Fact]
    public void GetHeight_PrivateFontCollection_UsesPrivateTypefaceMetrics()
    {
        byte[]? fontBytes = TryExtractDefaultTypefaceBytes();
        Assert.NotNull(fontBytes);
        Assert.NotEmpty(fontBytes);

        using var collection = new PrivateFontCollection();
        IntPtr ptr = Marshal.AllocHGlobal(fontBytes.Length);
        try
        {
            Marshal.Copy(fontBytes, 0, ptr, fontBytes.Length);
            collection.AddMemoryFont(ptr, fontBytes.Length);
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }

        Assert.NotEmpty(collection.Families);
        using var font = new Font(collection.Families[0], 14f, FontStyle.Bold | FontStyle.Italic, GraphicsUnit.Point);
        float height = font.GetHeight(96f);
        float scaledHeight = font.GetHeight(144f);

        Assert.True(height > 0f);
        Assert.True(scaledHeight > height);
        Assert.NotNull(font.GetSKFont(96f));
        Assert.NotNull(font.GetSKFont(144f));
        Assert.NotNull(font.GetGridFitSKFont(96f));
        Assert.NotNull(font.GetGridFitSKFont(144f));
        Assert.NotNull(font.GetGdiMetricsSKFont(96f));
        Assert.NotNull(font.GetGdiMetricsSKFont(144f));
        Assert.NotNull(font.GetClearTypeMetricsSKFont(96f));
        Assert.NotNull(font.GetClearTypeMetricsSKFont(144f));
        Assert.NotNull(font.GetLinearMetricsSKFont(96f));
        Assert.NotNull(font.GetLinearMetricsSKFont(144f));
        Assert.Null(font.TryGetImmutableRenderSKFont(96f, true, false, SKFontEdging.Antialias, false));
        SKFontMetrics metrics = font.GetSKFontMetrics(144f);
        Assert.True(metrics.Descent >= 0f || metrics.Ascent <= 0f);
    }

    [Fact]
    public void CloneEqualsGetHashCodeToString_BehaveConsistently()
    {
        using var f1 = new Font(ArialFamily, 12f, FontStyle.Bold, GraphicsUnit.Point);
        using var clone = (Font)f1.Clone();
        using var diffSize = new Font(ArialFamily, 14f, FontStyle.Bold, GraphicsUnit.Point);
        using var diffStyle = new Font(ArialFamily, 12f, FontStyle.Italic, GraphicsUnit.Point);

        Assert.Equal(f1, clone);
        Assert.Equal(f1.GetHashCode(), clone.GetHashCode());
        Assert.NotEqual(f1, diffSize);
        Assert.NotEqual(f1, diffStyle);
        Assert.False(f1.Equals(null));
        Assert.False(f1.Equals("not a font"));

        string text = f1.ToString();
        Assert.Contains(ArialFamily, text);
        Assert.Contains("Size=12", text);
    }

    [Fact]
    public void ISerializable_GetObjectData_WritesExpectedFields()
    {
        using var font = new Font(ArialFamily, 13.5f, FontStyle.Bold | FontStyle.Underline, GraphicsUnit.Pixel);
        ISerializable serializable = font;

        Assert.Throws<ArgumentNullException>(() => serializable.GetObjectData(null!, default));

#pragma warning disable SYSLIB0050 // Testing ISerializable binary compatibility contract
        var info = new SerializationInfo(typeof(Font), new FormatterConverter());
        serializable.GetObjectData(info, default);
#pragma warning restore SYSLIB0050

        Assert.Equal(ArialFamily, info.GetString("Name"));
        Assert.Equal(13.5f, info.GetSingle("Size"));
        Assert.Equal(FontStyle.Bold | FontStyle.Underline, (FontStyle)info.GetValue("Style", typeof(FontStyle))!);
        Assert.Equal(GraphicsUnit.Pixel, (GraphicsUnit)info.GetValue("Unit", typeof(GraphicsUnit))!);

        ConstructorInfo? ctor = typeof(Font).GetConstructor(
            BindingFlags.Instance | BindingFlags.NonPublic,
            null,
            [typeof(SerializationInfo), typeof(StreamingContext)],
            null);
        Assert.NotNull(ctor);

        using var restored = (Font)ctor.Invoke([info, default(StreamingContext)]);
        Assert.Equal(ArialFamily, restored.Name);
        Assert.Equal(13.5f, restored.Size);
        Assert.Equal(FontStyle.Bold | FontStyle.Underline, restored.Style);
        Assert.Equal(GraphicsUnit.Pixel, restored.Unit);

#pragma warning disable SYSLIB0050 // Testing ISerializable binary compatibility contract
        var missingName = new SerializationInfo(typeof(Font), new FormatterConverter());
        missingName.AddValue("Name", null, typeof(string));
        missingName.AddValue("Size", 12f);
        missingName.AddValue("Style", FontStyle.Regular);
        missingName.AddValue("Unit", GraphicsUnit.Point);
        TargetInvocationException missingNameEx = Assert.Throws<TargetInvocationException>(() => ctor.Invoke([missingName, default(StreamingContext)]));
        Assert.IsType<SerializationException>(missingNameEx.InnerException);

        var badSize = new SerializationInfo(typeof(Font), new FormatterConverter());
        badSize.AddValue("Name", ArialFamily);
        badSize.AddValue("Size", 0f);
        badSize.AddValue("Style", FontStyle.Regular);
        badSize.AddValue("Unit", GraphicsUnit.Point);
        TargetInvocationException badSizeEx = Assert.Throws<TargetInvocationException>(() => ctor.Invoke([badSize, default(StreamingContext)]));
        Assert.IsType<SerializationException>(badSizeEx.InnerException);

        var missingStyle = new SerializationInfo(typeof(Font), new FormatterConverter());
        missingStyle.AddValue("Name", ArialFamily);
        missingStyle.AddValue("Size", 12f);
        missingStyle.AddValue("Style", null, typeof(object));
        missingStyle.AddValue("Unit", GraphicsUnit.Point);
        TargetInvocationException missingStyleEx = Assert.Throws<TargetInvocationException>(() => ctor.Invoke([missingStyle, default(StreamingContext)]));
        Assert.IsType<SerializationException>(missingStyleEx.InnerException);

        var missingUnit = new SerializationInfo(typeof(Font), new FormatterConverter());
        missingUnit.AddValue("Name", ArialFamily);
        missingUnit.AddValue("Size", 12f);
        missingUnit.AddValue("Style", FontStyle.Regular);
        missingUnit.AddValue("Unit", null, typeof(object));
        TargetInvocationException missingUnitEx = Assert.Throws<TargetInvocationException>(() => ctor.Invoke([missingUnit, default(StreamingContext)]));
        Assert.IsType<SerializationException>(missingUnitEx.InnerException);
#pragma warning restore SYSLIB0050
    }

    [Fact]
    public void ToLogFontAndFromLogFont_ObjectOverloads_RoundTripAttributes()
    {
        using var original = new Font(
            ArialFamily,
            15f,
            FontStyle.Bold | FontStyle.Italic | FontStyle.Underline | FontStyle.Strikeout,
            GraphicsUnit.Point,
            1,
            gdiVerticalFont: true);

        var managedLf = new ManagedLogFont();
        original.ToLogFont(managedLf);

        Assert.True(managedLf.lfHeight < 0);
        Assert.Equal(700, managedLf.lfWeight);
        Assert.Equal((byte)1, managedLf.lfItalic);
        Assert.True(managedLf.lfUnderline);
        Assert.Equal((byte)1, managedLf.lfStrikeOut);
        Assert.Equal((byte)1, managedLf.lfCharSet);
        Assert.Equal("@" + ArialFamily, managedLf.lfFaceName);

        using Font restored = Font.FromLogFont(managedLf);
        Assert.Equal(ArialFamily, restored.Name);
        Assert.True(restored.Bold);
        Assert.True(restored.Italic);
        Assert.True(restored.Underline);
        Assert.True(restored.Strikeout);
        Assert.True(restored.GdiVerticalFont);
        Assert.Equal((byte)1, restored.GdiCharSet);

        using var bmp = new Bitmap(16, 16);
        using Graphics g = Graphics.FromImage(bmp);
        var managedLf2 = new ManagedLogFont();
        original.ToLogFont(managedLf2, g);
        Assert.True(managedLf2.lfHeight < 0);

        Assert.Throws<ArgumentNullException>(() => original.ToLogFont((object)null!));
        Assert.Throws<ArgumentNullException>(() => Font.FromLogFont((object)null!));
    }

    [Fact]
    public void ToLogFontAndFromLogFont_StructOverloads_RoundTripAttributes()
    {
        using var original = new Font(
            ArialFamily,
            18f,
            FontStyle.Bold | FontStyle.Italic | FontStyle.Underline | FontStyle.Strikeout,
            GraphicsUnit.Pixel,
            2);

        original.ToLogFont(out LOGFONT lf);
        Assert.Equal(-18, lf.lfHeight);
        Assert.Equal(700, lf.lfWeight);
        Assert.Equal((byte)1, lf.lfItalic);
        Assert.Equal((byte)1, lf.lfUnderline);
        Assert.Equal((byte)1, lf.lfStrikeOut);
        Assert.Equal((byte)2, lf.lfCharSet);

        using Font restored = Font.FromLogFont(in lf);
        Assert.Equal(ArialFamily, restored.Name);
        Assert.Equal(18f, restored.Size);
        Assert.Equal(GraphicsUnit.Pixel, restored.Unit);
        Assert.True(restored.Bold);
        Assert.True(restored.Italic);
        Assert.True(restored.Underline);
        Assert.True(restored.Strikeout);

        LOGFONT emptyLf = default;
        emptyLf.lfHeight = 0;
        using Font fallbackFont = Font.FromLogFont(in emptyLf);
        Assert.Equal(FontFamily.GenericSansSerif.Name, fallbackFont.Name);
        Assert.Equal(1f, fallbackFont.Size);
    }

    [Fact]
    public void ToHfontAndFromHfont_RoundTripAndValidation()
    {
        using var font = new Font(ArialFamily, 12f, FontStyle.Bold | FontStyle.Italic);
        IntPtr hfont = font.ToHfont();
        Assert.NotEqual(IntPtr.Zero, hfont);

        using Font restored = Font.FromHfont(hfont);
        Assert.NotNull(restored);
        Assert.True(restored.SizeInPoints > 0f);

        Assert.Throws<ArgumentException>(() => Font.FromHfont(IntPtr.Zero));
        Assert.Throws<ArgumentException>(() => Font.FromHdc(IntPtr.Zero));
    }

    [Fact]
    public void FromHdc_WithLeasedHdc_ReturnsValidFont()
    {
        using var bmp = new Bitmap(32, 32);
        using Graphics g = Graphics.FromImage(bmp);
        IntPtr hdc = g.GetHdc();
        try
        {
            using Font font = Font.FromHdc(hdc);
            Assert.NotNull(font);
            Assert.True(font.Size > 0f);
        }
        finally
        {
            g.ReleaseHdc(hdc);
        }
    }

    [Fact]
    public void InternalSkiaFontAccessors_DefaultAndScaledDpi_AndDisposal()
    {
        using var font = new Font(ArialFamily, 12f, FontStyle.Bold | FontStyle.Italic, GraphicsUnit.Point);
        SKFont exact96 = font.GetSKFont();
        SKFont exact144 = font.GetSKFont(144f);
        SKFont grid96 = font.GetGridFitSKFont();
        SKFont gdi96 = font.GetGdiMetricsSKFont();
        SKFont ct144 = font.GetClearTypeMetricsSKFont(144f);
        SKFont lin144 = font.GetLinearMetricsSKFont(144f);
        SKFont? immutable = font.TryGetImmutableRenderSKFont(96f, true, false, SKFontEdging.SubpixelAntialias, false);
        SKFontMetrics m96 = font.GetSKFontMetrics();
        SKFontMetrics m144 = font.GetSKFontMetrics(144f);

        Assert.True(exact144.Size > exact96.Size);
        Assert.True(grid96.Size >= 1f);
        Assert.Equal(SKFontEdging.Alias, gdi96.Edging);
        Assert.Equal(SKFontEdging.SubpixelAntialias, ct144.Edging);
        Assert.True(lin144.LinearMetrics);
        Assert.NotNull(immutable);
        Assert.True(m144.Ascent <= m96.Ascent);

        font.Dispose();
        font.Dispose();

        Assert.Throws<ObjectDisposedException>(() => font.GetSKFont());
        Assert.Throws<ObjectDisposedException>(() => font.ToHfont());
    }

    private static byte[]? TryExtractDefaultTypefaceBytes()
    {
        using SKStreamAsset? stream = SKTypeface.Default.OpenStream();
        if (stream is null || stream.Length <= 0)
        {
            return null;
        }

        byte[] buffer = new byte[stream.Length];
        int read = stream.Read(buffer, buffer.Length);
        return read == buffer.Length ? buffer : null;
    }

    private sealed class ManagedLogFont
    {
        public int lfHeight = 0;
        public int lfWidth = 0;
        public int lfEscapement = 0;
        public int lfOrientation = 0;
        public int lfWeight = 0;
        public byte lfItalic = 0;
        public bool lfUnderline = false;
        public byte lfStrikeOut = 0;
        public byte lfCharSet = 0;
        public string lfFaceName = string.Empty;
    }
}
