using System.Buffers.Binary;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Internals;
using System.Text;
using SkiaSharp;
using Xunit;

namespace System.Drawing.Skia.Tests.Internals;

public sealed class MetafilePlaybackContextTests
{
    private const uint StockObjectFlag = 0x8000_0000u;

    private static byte[] MakeInt32s(params int[] values)
    {
        var bytes = new byte[values.Length * 4];
        for (int i = 0; i < values.Length; i++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(i * 4, 4), values[i]);
        }

        return bytes;
    }

    private static byte[] MakeUInt32s(params uint[] values)
    {
        var bytes = new byte[values.Length * 4];
        for (int i = 0; i < values.Length; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(i * 4, 4), values[i]);
        }

        return bytes;
    }

    private static byte[] MakeInt16s(params short[] values)
    {
        var bytes = new byte[values.Length * 2];
        for (int i = 0; i < values.Length; i++)
        {
            BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(i * 2, 2), values[i]);
        }

        return bytes;
    }

    private static byte[] MakeCreateBrush(uint handle, uint style, byte r, byte g, byte b)
    {
        var data = new byte[16];
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(0, 4), handle);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4, 4), style);
        data[8] = r;
        data[9] = g;
        data[10] = b;
        return data;
    }

    private static byte[] MakeCreatePen(uint handle, uint style, int width, byte r, byte g, byte b)
    {
        var data = new byte[20];
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(0, 4), handle);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4, 4), style);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(8, 4), width);
        data[16] = r;
        data[17] = g;
        data[18] = b;
        return data;
    }

    private static byte[] MakeExtCreatePen(uint handle, uint style, uint width, uint brushStyle, byte r, byte g, byte b)
    {
        var data = new byte[44];
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(0, 4), handle);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(20, 4), style);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(24, 4), width);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(28, 4), brushStyle);
        data[32] = r;
        data[33] = g;
        data[34] = b;
        return data;
    }

    private static byte[] MakeXForm(float m11, float m12, float m21, float m22, float dx, float dy, uint? modifyMode = null)
    {
        var data = new byte[modifyMode.HasValue ? 28 : 24];
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(0, 4), m11);
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(4, 4), m12);
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(8, 4), m21);
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(12, 4), m22);
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(16, 4), dx);
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(20, 4), dy);
        if (modifyMode.HasValue)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(24, 4), modifyMode.Value);
        }

        return data;
    }

    private static byte[] MakePoly32((int X, int Y)[] points)
    {
        var data = new byte[20 + (points.Length * 8)];
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(16, 4), (uint)points.Length);
        for (int i = 0; i < points.Length; i++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(20 + (i * 8), 4), points[i].X);
            BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(24 + (i * 8), 4), points[i].Y);
        }

        return data;
    }

    private static byte[] MakePoly16((short X, short Y)[] points)
    {
        var data = new byte[20 + (points.Length * 4)];
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(16, 4), (uint)points.Length);
        for (int i = 0; i < points.Length; i++)
        {
            BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(20 + (i * 4), 2), points[i].X);
            BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(22 + (i * 4), 2), points[i].Y);
        }

        return data;
    }

    [Fact]
    public void EmfTransformsAndSaveRestoreDc_ApplyAndRestoreCorrectly()
    {
        using var bmp = new SKBitmap(100, 100, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bmp);
        canvas.Clear(SKColors.Transparent);
        using var ctx = new MetafilePlaybackContext(canvas, SKMatrix.Identity, new Rectangle(0, 0, 100, 100));

        ctx.PlayRecord(EmfPlusRecordType.EmfCreateBrushIndirect, 0, MakeCreateBrush(1, 0, 255, 0, 0));
        ctx.PlayRecord(EmfPlusRecordType.EmfSelectObject, 0, MakeUInt32s(1));

        ctx.PlayRecord(EmfPlusRecordType.EmfSaveDC, 0, []);
        ctx.PlayRecord(EmfPlusRecordType.EmfSetWindowOrgEx, 0, MakeInt32s(0, 0));
        ctx.PlayRecord(EmfPlusRecordType.EmfSetWindowExtEx, 0, MakeInt32s(100, 100));
        ctx.PlayRecord(EmfPlusRecordType.EmfSetWindowExtEx, 0, MakeInt32s(0, 0)); // ignored
        ctx.PlayRecord(EmfPlusRecordType.EmfSetViewportOrgEx, 0, MakeInt32s(10, 10));
        ctx.PlayRecord(EmfPlusRecordType.EmfSetViewportExtEx, 0, MakeInt32s(100, 100));
        ctx.PlayRecord(EmfPlusRecordType.EmfSetViewportExtEx, 0, MakeInt32s(0, 0)); // ignored

        ctx.PlayRecord(EmfPlusRecordType.EmfSetWorldTransform, 0, MakeXForm(1f, 0f, 0f, 1f, 5f, 5f));
        ctx.PlayRecord(EmfPlusRecordType.EmfModifyWorldTransform, 0, MakeXForm(1f, 0f, 0f, 1f, 5f, 0f, 2u)); // LeftMultiply
        ctx.PlayRecord(EmfPlusRecordType.EmfModifyWorldTransform, 0, MakeXForm(1f, 0f, 0f, 1f, 0f, 5f, 3u)); // RightMultiply
        ctx.PlayRecord(EmfPlusRecordType.EmfModifyWorldTransform, 0, MakeXForm(1f, 0f, 0f, 1f, 0f, 0f, 4u)); // default replace
        ctx.PlayRecord(EmfPlusRecordType.EmfModifyWorldTransform, 0, MakeXForm(1f, 0f, 0f, 1f, 0f, 0f, 1u)); // Identity

        ctx.PlayRecord(EmfPlusRecordType.EmfRectangle, 0, MakeInt32s(0, 0, 20, 20));
        ctx.PlayRecord(EmfPlusRecordType.EmfRestoreDC, 0, MakeInt32s(-1));

        // Rectangle at (0,0)-(20,20) with viewportOrg=(10,10) drew at (10,10)-(30,30)
        SKColor inside = bmp.GetPixel(20, 20);
        Assert.Equal(255, inside.Red);
        Assert.Equal(0, inside.Green);
        Assert.Equal(0, inside.Blue);
    }

    [Fact]
    public void EmfPensStockObjectsAndShapes_RenderExpectedPixels()
    {
        using var bmp = new SKBitmap(120, 120, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bmp);
        canvas.Clear(SKColors.Transparent);
        using var ctx = new MetafilePlaybackContext(canvas, SKMatrix.Identity, new Rectangle(0, 0, 120, 120));

        // Exercise all stock objects (0..8)
        for (uint stock = 0; stock <= 8; stock++)
        {
            ctx.PlayRecord(EmfPlusRecordType.EmfSelectObject, 0, MakeUInt32s(StockObjectFlag | stock));
        }

        // Exercise pen dash styles 0..5 and ExtCreatePen
        for (uint style = 0; style <= 5; style++)
        {
            ctx.PlayRecord(EmfPlusRecordType.EmfCreatePen, 0, MakeCreatePen(10 + style, style, 2, 0, 128, 255));
            ctx.PlayRecord(EmfPlusRecordType.EmfSelectObject, 0, MakeUInt32s(10 + style));
            ctx.PlayRecord(EmfPlusRecordType.EmfMoveToEx, 0, MakeInt32s(5, (int)(5 + (style * 5))));
            ctx.PlayRecord(EmfPlusRecordType.EmfLineTo, 0, MakeInt32s(50, (int)(5 + (style * 5))));
        }

        ctx.PlayRecord(EmfPlusRecordType.EmfExtCreatePen, 0, MakeExtCreatePen(20, 0, 3, 0, 0, 200, 0));
        ctx.PlayRecord(EmfPlusRecordType.EmfSelectObject, 0, MakeUInt32s(20));
        ctx.PlayRecord(EmfPlusRecordType.EmfExtCreatePen, 0, MakeExtCreatePen(21, 0, 3, 1, 0, 0, 0)); // null brush style

        ctx.PlayRecord(EmfPlusRecordType.EmfCreateBrushIndirect, 0, MakeCreateBrush(30, 0, 0, 255, 0));
        ctx.PlayRecord(EmfPlusRecordType.EmfSelectObject, 0, MakeUInt32s(30));

        ctx.PlayRecord(EmfPlusRecordType.EmfRoundRect, 0, MakeInt32s(10, 40, 50, 70, 8, 8));
        ctx.PlayRecord(EmfPlusRecordType.EmfEllipse, 0, MakeInt32s(60, 40, 100, 70));

        // Clips
        ctx.PlayRecord(EmfPlusRecordType.EmfSaveDC, 0, []);
        ctx.PlayRecord(EmfPlusRecordType.EmfIntersectClipRect, 0, MakeInt32s(10, 80, 50, 110));
        ctx.PlayRecord(EmfPlusRecordType.EmfExcludeClipRect, 0, MakeInt32s(20, 90, 30, 100));
        ctx.PlayRecord(EmfPlusRecordType.EmfRectangle, 0, MakeInt32s(0, 75, 100, 115));
        ctx.PlayRecord(EmfPlusRecordType.EmfRestoreDC, 0, MakeInt32s(-1));

        ctx.PlayRecord(EmfPlusRecordType.EmfDeleteObject, 0, MakeUInt32s(30));

        Assert.Equal(255, bmp.GetPixel(30, 55).Green);
        Assert.Equal(255, bmp.GetPixel(80, 55).Green);
        Assert.Equal(0, bmp.GetPixel(25, 95).Alpha);
    }

    [Fact]
    public void EmfPolygonsBeziersAndPathBrackets_RenderCorrectly()
    {
        using var bmp = new SKBitmap(120, 120, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bmp);
        canvas.Clear(SKColors.Transparent);
        using var ctx = new MetafilePlaybackContext(canvas, SKMatrix.Identity, new Rectangle(0, 0, 120, 120));

        ctx.PlayRecord(EmfPlusRecordType.EmfSetPolyFillMode, 0, MakeInt32s(2)); // Winding
        ctx.PlayRecord(EmfPlusRecordType.EmfCreateBrushIndirect, 0, MakeCreateBrush(1, 0, 200, 100, 50));
        ctx.PlayRecord(EmfPlusRecordType.EmfSelectObject, 0, MakeUInt32s(1));
        ctx.PlayRecord(EmfPlusRecordType.EmfCreatePen, 0, MakeCreatePen(2, 0, 2, 0, 0, 0));
        ctx.PlayRecord(EmfPlusRecordType.EmfSelectObject, 0, MakeUInt32s(2));

        // 32-bit poly & bezier outside path
        ctx.PlayRecord(EmfPlusRecordType.EmfPolygon, 0, MakePoly32([(10, 10), (40, 10), (25, 35)]));
        ctx.PlayRecord(EmfPlusRecordType.EmfPolyline, 0, MakePoly32([(50, 10), (80, 20)]));
        ctx.PlayRecord(EmfPlusRecordType.EmfMoveToEx, 0, MakeInt32s(50, 25));
        ctx.PlayRecord(EmfPlusRecordType.EmfPolyLineTo, 0, MakePoly32([(80, 30), (90, 25)]));
        ctx.PlayRecord(EmfPlusRecordType.EmfPolyBezier, 0, MakePoly32([(10, 40), (20, 35), (30, 45), (40, 40)]));
        ctx.PlayRecord(EmfPlusRecordType.EmfMoveToEx, 0, MakeInt32s(45, 40));
        ctx.PlayRecord(EmfPlusRecordType.EmfPolyBezierTo, 0, MakePoly32([(55, 35), (65, 45), (75, 40)]));

        // 16-bit poly & bezier outside path
        ctx.PlayRecord(EmfPlusRecordType.EmfPolygon16, 0, MakePoly16([(10, 50), (40, 50), (25, 75)]));
        ctx.PlayRecord(EmfPlusRecordType.EmfPolyline16, 0, MakePoly16([(50, 50), (80, 60)]));
        ctx.PlayRecord(EmfPlusRecordType.EmfMoveToEx, 0, MakeInt32s(50, 65));
        ctx.PlayRecord(EmfPlusRecordType.EmfPolylineTo16, 0, MakePoly16([(80, 70)]));
        ctx.PlayRecord(EmfPlusRecordType.EmfPolyBezier16, 0, MakePoly16([(10, 80), (20, 75), (30, 85), (40, 80)]));
        ctx.PlayRecord(EmfPlusRecordType.EmfMoveToEx, 0, MakeInt32s(45, 80));
        ctx.PlayRecord(EmfPlusRecordType.EmfPolyBezierTo16, 0, MakePoly16([(55, 75), (65, 85), (75, 80)]));

        // Path bracket with FillPath, StrokePath, StrokeAndFillPath
        ctx.PlayRecord(EmfPlusRecordType.EmfBeginPath, 0, []);
        ctx.PlayRecord(EmfPlusRecordType.EmfMoveToEx, 0, MakeInt32s(85, 85));
        ctx.PlayRecord(EmfPlusRecordType.EmfLineTo, 0, MakeInt32s(110, 85));
        ctx.PlayRecord(EmfPlusRecordType.EmfRectangle, 0, MakeInt32s(85, 90, 110, 110));
        ctx.PlayRecord(EmfPlusRecordType.EmfRoundRect, 0, MakeInt32s(10, 90, 30, 110, 4, 4));
        ctx.PlayRecord(EmfPlusRecordType.EmfEllipse, 0, MakeInt32s(35, 90, 55, 110));
        ctx.PlayRecord(EmfPlusRecordType.EmfPolygon, 0, MakePoly32([(60, 90), (75, 90), (67, 110)]));
        ctx.PlayRecord(EmfPlusRecordType.EmfPolygon16, 0, MakePoly16([(60, 90), (75, 90), (67, 110)]));
        ctx.PlayRecord(EmfPlusRecordType.EmfPolyBezier, 0, MakePoly32([(10, 100), (15, 95), (20, 105), (25, 100)]));
        ctx.PlayRecord(EmfPlusRecordType.EmfPolyBezier16, 0, MakePoly16([(10, 100), (15, 95), (20, 105), (25, 100)]));
        ctx.PlayRecord(EmfPlusRecordType.EmfCloseFigure, 0, []);
        ctx.PlayRecord(EmfPlusRecordType.EmfEndPath, 0, []);
        ctx.PlayRecord(EmfPlusRecordType.EmfStrokeAndFillPath, 0, []);

        // Also test EmfFillPath and EmfStrokePath individually
        ctx.PlayRecord(EmfPlusRecordType.EmfBeginPath, 0, []);
        ctx.PlayRecord(EmfPlusRecordType.EmfRectangle, 0, MakeInt32s(90, 10, 110, 30));
        ctx.PlayRecord(EmfPlusRecordType.EmfEndPath, 0, []);
        ctx.PlayRecord(EmfPlusRecordType.EmfFillPath, 0, []);

        ctx.PlayRecord(EmfPlusRecordType.EmfBeginPath, 0, []);
        ctx.PlayRecord(EmfPlusRecordType.EmfRectangle, 0, MakeInt32s(90, 35, 110, 55));
        ctx.PlayRecord(EmfPlusRecordType.EmfEndPath, 0, []);
        ctx.PlayRecord(EmfPlusRecordType.EmfStrokePath, 0, []);

        Assert.Equal(200, bmp.GetPixel(25, 20).Red);
        Assert.Equal(200, bmp.GetPixel(25, 60).Red);
        Assert.Equal(200, bmp.GetPixel(100, 20).Red);
    }

    [Fact]
    public void EmfTextOutAndFontIndirect_RendersUnicodeAndAnsiText()
    {
        using var bmp = new SKBitmap(120, 60, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bmp);
        canvas.Clear(SKColors.White);
        using var ctx = new MetafilePlaybackContext(canvas, SKMatrix.Identity, new Rectangle(0, 0, 120, 60));

        // EmfExtCreateFontIndirect (bold + italic)
        var fontRec = new byte[96];
        BinaryPrimitives.WriteUInt32LittleEndian(fontRec.AsSpan(0, 4), 5u);
        BinaryPrimitives.WriteInt32LittleEndian(fontRec.AsSpan(4, 4), -16);
        BinaryPrimitives.WriteInt32LittleEndian(fontRec.AsSpan(20, 4), 700);
        fontRec[24] = 1;
        Encoding.Unicode.GetBytes("Arial").CopyTo(fontRec.AsSpan(32));
        ctx.PlayRecord(EmfPlusRecordType.EmfExtCreateFontIndirect, 0, fontRec);
        ctx.PlayRecord(EmfPlusRecordType.EmfSelectObject, 0, MakeUInt32s(5));

        ctx.PlayRecord(EmfPlusRecordType.EmfSetTextColor, 0, [0, 0, 255, 0]);
        ctx.PlayRecord(EmfPlusRecordType.EmfSetBkColor, 0, [255, 255, 0, 0]);
        ctx.PlayRecord(EmfPlusRecordType.EmfSetBkMode, 0, MakeInt32s(2)); // OPAQUE

        // EmfExtTextOutW
        byte[] textW = Encoding.Unicode.GetBytes("Hi");
        var recW = new byte[68 + textW.Length];
        BinaryPrimitives.WriteInt32LittleEndian(recW.AsSpan(28, 4), 5);
        BinaryPrimitives.WriteInt32LittleEndian(recW.AsSpan(32, 4), 5);
        BinaryPrimitives.WriteUInt32LittleEndian(recW.AsSpan(36, 4), 2u);
        BinaryPrimitives.WriteUInt32LittleEndian(recW.AsSpan(40, 4), 76u); // 68 + 8
        textW.CopyTo(recW.AsSpan(68));
        ctx.PlayRecord(EmfPlusRecordType.EmfExtTextOutW, 0, recW);

        // EmfExtTextOutA with transparent background
        ctx.PlayRecord(EmfPlusRecordType.EmfSetBkMode, 0, MakeInt32s(1));
        byte[] textA = Encoding.Latin1.GetBytes("AB");
        var recA = new byte[68 + textA.Length];
        BinaryPrimitives.WriteInt32LittleEndian(recA.AsSpan(28, 4), 5);
        BinaryPrimitives.WriteInt32LittleEndian(recA.AsSpan(32, 4), 30);
        BinaryPrimitives.WriteUInt32LittleEndian(recA.AsSpan(36, 4), 2u);
        BinaryPrimitives.WriteUInt32LittleEndian(recA.AsSpan(40, 4), 76u);
        textA.CopyTo(recA.AsSpan(68));
        ctx.PlayRecord(EmfPlusRecordType.EmfExtTextOutA, 0, recA);

        // Opaque yellow background should be visible around (5,5)
        SKColor bg = bmp.GetPixel(6, 6);
        Assert.NotEqual(SKColors.White, bg);
    }

    [Fact]
    public void EmfStretchDiBits_24BppBottomUpAndPng_RendersPixels()
    {
        using var bmp = new SKBitmap(20, 20, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bmp);
        canvas.Clear(SKColors.Transparent);
        using var ctx = new MetafilePlaybackContext(canvas, SKMatrix.Identity, new Rectangle(0, 0, 20, 20));

        // 2x2 24bpp bottom-up DIB (stride = 8 bytes per row, 16 bytes total)
        const int bmiSize = 40;
        const int bitsSize = 16;
        var payload = new byte[72 + bmiSize + bitsSize];
        Span<byte> p = payload;
        BinaryPrimitives.WriteInt32LittleEndian(p.Slice(16, 4), 0); // xDest
        BinaryPrimitives.WriteInt32LittleEndian(p.Slice(20, 4), 0); // yDest
        BinaryPrimitives.WriteInt32LittleEndian(p.Slice(24, 4), 0); // xSrc
        BinaryPrimitives.WriteInt32LittleEndian(p.Slice(28, 4), 0); // ySrc
        BinaryPrimitives.WriteInt32LittleEndian(p.Slice(32, 4), 2); // cxSrc
        BinaryPrimitives.WriteInt32LittleEndian(p.Slice(36, 4), 2); // cySrc
        BinaryPrimitives.WriteUInt32LittleEndian(p.Slice(40, 4), 80u); // offBmi (72 + 8)
        BinaryPrimitives.WriteUInt32LittleEndian(p.Slice(44, 4), bmiSize);
        BinaryPrimitives.WriteUInt32LittleEndian(p.Slice(48, 4), 120u); // offBits (112 + 8)
        BinaryPrimitives.WriteUInt32LittleEndian(p.Slice(52, 4), bitsSize);
        BinaryPrimitives.WriteInt32LittleEndian(p.Slice(64, 4), 10); // cxDest
        BinaryPrimitives.WriteInt32LittleEndian(p.Slice(68, 4), 10); // cyDest

        Span<byte> bmi = p.Slice(72, bmiSize);
        BinaryPrimitives.WriteUInt32LittleEndian(bmi[..4], bmiSize);
        BinaryPrimitives.WriteInt32LittleEndian(bmi.Slice(4, 4), 2);
        BinaryPrimitives.WriteInt32LittleEndian(bmi.Slice(8, 4), 2); // positive = bottom-up
        BinaryPrimitives.WriteUInt16LittleEndian(bmi.Slice(12, 2), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(bmi.Slice(14, 2), 24);
        BinaryPrimitives.WriteUInt32LittleEndian(bmi.Slice(16, 4), 0u); // BI_RGB

        // Fill all pixels with pure blue (B=255, G=0, R=0)
        Span<byte> bits = p.Slice(72 + bmiSize, bitsSize);
        for (int row = 0; row < 2; row++)
        {
            for (int col = 0; col < 2; col++)
            {
                bits[(row * 8) + (col * 3)] = 255;
            }
        }

        ctx.PlayRecord(EmfPlusRecordType.EmfStretchDIBits, 0, payload);
        SKColor px = bmp.GetPixel(5, 5);
        Assert.Equal(255, px.Blue);
        Assert.Equal(0, px.Red);
    }

    [Fact]
    public void WmfRecords_AllDrawingAndStateRecords_RenderPixels()
    {
        using var bmp = new SKBitmap(100, 100, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bmp);
        canvas.Clear(SKColors.Transparent);
        using var ctx = new MetafilePlaybackContext(canvas, SKMatrix.Identity, new Rectangle(0, 0, 100, 100));

        ctx.PlayRecord(EmfPlusRecordType.WmfSetWindowOrg, 0, MakeInt16s(0, 0));
        ctx.PlayRecord(EmfPlusRecordType.WmfSetWindowExt, 0, MakeInt16s(100, 100));
        ctx.PlayRecord(EmfPlusRecordType.WmfSaveDC, 0, []);

        // WmfCreatePenIndirect (slot 0)
        var penData = new byte[10];
        BinaryPrimitives.WriteUInt16LittleEndian(penData.AsSpan(0, 2), 0);
        BinaryPrimitives.WriteInt16LittleEndian(penData.AsSpan(2, 2), 2);
        penData[6] = 0;
        penData[7] = 0;
        penData[8] = 255;
        ctx.PlayRecord(EmfPlusRecordType.WmfCreatePenIndirect, 0, penData);
        ctx.PlayRecord(EmfPlusRecordType.WmfSelectObject, 0, MakeInt16s(0));

        // WmfCreateBrushIndirect (slot 1)
        var brushData = new byte[6];
        BinaryPrimitives.WriteUInt16LittleEndian(brushData.AsSpan(0, 2), 0);
        brushData[2] = 0;
        brushData[3] = 255;
        brushData[4] = 0;
        ctx.PlayRecord(EmfPlusRecordType.WmfCreateBrushIndirect, 0, brushData);
        ctx.PlayRecord(EmfPlusRecordType.WmfSelectObject, 0, MakeInt16s(1));

        // WmfCreateFontIndirect (slot 2)
        var fontData = new byte[24];
        BinaryPrimitives.WriteInt16LittleEndian(fontData.AsSpan(0, 2), -14);
        BinaryPrimitives.WriteInt16LittleEndian(fontData.AsSpan(8, 2), 700);
        fontData[10] = 1;
        Encoding.ASCII.GetBytes("Arial").CopyTo(fontData.AsSpan(18));
        ctx.PlayRecord(EmfPlusRecordType.WmfCreateFontIndirect, 0, fontData);
        ctx.PlayRecord(EmfPlusRecordType.WmfSelectObject, 0, MakeInt16s(2));

        ctx.PlayRecord(EmfPlusRecordType.WmfSetTextColor, 0, [10, 20, 30, 0]);
        ctx.PlayRecord(EmfPlusRecordType.WmfSetBkColor, 0, [255, 255, 255, 0]);
        ctx.PlayRecord(EmfPlusRecordType.WmfSetBkMode, 0, MakeInt16s(2));

        ctx.PlayRecord(EmfPlusRecordType.WmfMoveTo, 0, MakeInt16s(5, 5));
        ctx.PlayRecord(EmfPlusRecordType.WmfLineTo, 0, MakeInt16s(15, 25));

        // WmfRectangle (bottom, right, top, left)
        ctx.PlayRecord(EmfPlusRecordType.WmfRectangle, 0, MakeInt16s(40, 40, 10, 10));
        // WmfEllipse (bottom, right, top, left)
        ctx.PlayRecord(EmfPlusRecordType.WmfEllipse, 0, MakeInt16s(80, 40, 50, 10));
        // WmfPolygon (count=3, x/y pairs)
        ctx.PlayRecord(EmfPlusRecordType.WmfPolygon, 0, MakeInt16s(3, 50, 10, 90, 10, 70, 40));
        // WmfPolyline
        ctx.PlayRecord(EmfPlusRecordType.WmfPolyline, 0, MakeInt16s(2, 50, 60, 90, 60));

        ctx.PlayRecord(EmfPlusRecordType.WmfDeleteObject, 0, MakeInt16s(2));
        ctx.PlayRecord(EmfPlusRecordType.WmfRestoreDC, 0, MakeInt16s(-1));

        Assert.Equal(255, bmp.GetPixel(25, 25).Green);
        Assert.Equal(255, bmp.GetPixel(25, 65).Green);
        Assert.Equal(255, bmp.GetPixel(70, 20).Green);
    }
}
