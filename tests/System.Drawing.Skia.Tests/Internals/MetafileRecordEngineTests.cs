using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Internals;
using SkiaSharp;
using Xunit;

namespace System.Drawing.Skia.Tests.Internals;

public sealed class MetafileRecordEngineTests
{
    private static byte[] CreateSampleEmfBytes(string? description = "SampleDesc", IReadOnlyList<byte[]>? comments = null, float dpiX = 96f, float dpiY = 96f)
    {
        using var bmp = new SKBitmap(20, 16, SKColorType.Bgra8888, SKAlphaType.Premul);
        using (var canvas = new SKCanvas(bmp))
        {
            canvas.Clear(SKColors.DodgerBlue);
        }

        using var ms = new MemoryStream();
        MetafileRecordEngine.WriteBitmapAsEmf(ms, bmp, dpiX, dpiY, description, comments);
        return ms.ToArray();
    }

    private static byte[] CreateStandardWmfBytes(short mtType = 1, short mtVersion = 0x0300)
    {
        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);

        // Standard WMF header (18 bytes = 9 words)
        bw.Write(mtType);
        bw.Write((short)9);
        bw.Write(mtVersion);
        bw.Write(9 + 7 + 3);
        bw.Write((short)0);
        bw.Write(7);
        bw.Write((short)0);

        // WMF_RECTANGLE
        bw.Write(7u);
        bw.Write((ushort)0x041B);
        bw.Write((short)20);
        bw.Write((short)25);
        bw.Write((short)2);
        bw.Write((short)2);

        // EOF
        bw.Write(3u);
        bw.Write((ushort)0x0000);

        return ms.ToArray();
    }

    private static byte[] CreatePlaceableWmfBytes()
    {
        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);

        // Placeable header (22 bytes)
        bw.Write(0x9AC6CDD7u);
        bw.Write((short)0);
        bw.Write((short)0);
        bw.Write((short)0);
        bw.Write((short)32);
        bw.Write((short)24);
        bw.Write((short)144);
        bw.Write(0);
        bw.Write((short)0);

        bw.Write(CreateStandardWmfBytes());
        return ms.ToArray();
    }

    [Fact]
    public void IsMetafileBytes_DetectsEmfPlaceableWmfStandardWmfAndRejectsOthers()
    {
        byte[] emf = CreateSampleEmfBytes();
        byte[] placeableWmf = CreatePlaceableWmfBytes();
        byte[] stdWmf1 = CreateStandardWmfBytes(mtType: 1, mtVersion: 0x0100);
        byte[] stdWmf2 = CreateStandardWmfBytes(mtType: 2, mtVersion: 0x0300);

        Assert.True(MetafileRecordEngine.IsMetafileBytes(emf));
        Assert.True(MetafileRecordEngine.IsMetafileBytes(placeableWmf));
        Assert.True(MetafileRecordEngine.IsMetafileBytes(stdWmf1));
        Assert.True(MetafileRecordEngine.IsMetafileBytes(stdWmf2));

        Assert.False(MetafileRecordEngine.IsMetafileBytes([]));
        Assert.False(MetafileRecordEngine.IsMetafileBytes([1, 2, 3, 4]));
        Assert.False(MetafileRecordEngine.IsMetafileBytes(new byte[64]));
    }

    [Fact]
    public void IsMetafileFile_ReturnsExpectedForExistingAndMissingFiles()
    {
        string missingPath = Path.Combine(Path.GetTempPath(), $"missing_{Guid.NewGuid():N}.emf");
        Assert.False(MetafileRecordEngine.IsMetafileFile(missingPath));

        string emfPath = Path.Combine(Path.GetTempPath(), $"engine_test_{Guid.NewGuid():N}.emf");
        string txtPath = Path.Combine(Path.GetTempPath(), $"engine_test_{Guid.NewGuid():N}.txt");
        try
        {
            File.WriteAllBytes(emfPath, CreateSampleEmfBytes());
            File.WriteAllText(txtPath, "not a metafile at all");

            Assert.True(MetafileRecordEngine.IsMetafileFile(emfPath));
            Assert.False(MetafileRecordEngine.IsMetafileFile(txtPath));
        }
        finally
        {
            if (File.Exists(emfPath))
            {
                File.Delete(emfPath);
            }

            if (File.Exists(txtPath))
            {
                File.Delete(txtPath);
            }
        }
    }

    [Fact]
    public void WriteBitmapAsEmf_AndLoadFromBytes_RoundTripsPixelsAndComments()
    {
        byte[] comment = [10, 20, 30, 40, 50];
        byte[] emfBytes = CreateSampleEmfBytes("RoundTrip", [comment, null!], dpiX: 0f, dpiY: 0f);

        MetafileHeader headerOnly = MetafileRecordEngine.ParseHeaderOnly(emfBytes);
        Assert.Equal(MetafileType.Emf, headerOnly.Type);
        Assert.Equal(20, headerOnly.Bounds.Width);
        Assert.Equal(16, headerOnly.Bounds.Height);
        Assert.True(headerOnly.MetafileSize > 0);

        ParsedMetafileData parsed = MetafileRecordEngine.LoadFromBytes(emfBytes);
        using (parsed.Bitmap)
        using (parsed.Picture)
        {
            Assert.Equal(20, parsed.Bitmap.Width);
            Assert.Equal(16, parsed.Bitmap.Height);
            Assert.NotNull(parsed.Picture);
            Assert.Contains(parsed.Records, r => r.RecordType == EmfPlusRecordType.EmfHeader);
            Assert.Contains(parsed.Records, r => r.RecordType == EmfPlusRecordType.EmfGdiComment);
            Assert.Contains(parsed.Records, r => r.RecordType == EmfPlusRecordType.EmfStretchDIBits);
            Assert.Contains(parsed.Records, r => r.RecordType == EmfPlusRecordType.EmfEof);

            SKColor px = parsed.Bitmap.GetPixel(10, 8);
            Assert.Equal(SKColors.DodgerBlue.Red, px.Red);
            Assert.Equal(SKColors.DodgerBlue.Green, px.Green);
            Assert.Equal(SKColors.DodgerBlue.Blue, px.Blue);
        }
    }

    [Fact]
    public void ParseHeaderOnly_AndLoadFromBytes_HandlePlaceableAndExternalWmf()
    {
        byte[] placeable = CreatePlaceableWmfBytes();
        MetafileHeader hdr = MetafileRecordEngine.ParseHeaderOnly(placeable);
        Assert.Equal(MetafileType.WmfPlaceable, hdr.Type);
        Assert.Equal(32, hdr.Bounds.Width);
        Assert.Equal(24, hdr.Bounds.Height);
        Assert.Equal(144f, hdr.DpiX);

        ParsedMetafileData parsedPlaceable = MetafileRecordEngine.LoadFromBytes(placeable);
        using (parsedPlaceable.Bitmap)
        using (parsedPlaceable.Picture)
        {
            Assert.Equal(32, parsedPlaceable.Bitmap.Width);
            Assert.Equal(24, parsedPlaceable.Bitmap.Height);
            Assert.NotEmpty(parsedPlaceable.Records);
        }

        byte[] standardWmf = CreateStandardWmfBytes();
        var externalPlaceable = new WmfPlaceableFileHeader
        {
            BboxLeft = 0,
            BboxTop = 0,
            BboxRight = 40,
            BboxBottom = 30,
            Inch = 120,
        };
        ParsedMetafileData parsedExternal = MetafileRecordEngine.LoadFromBytes(standardWmf, externalPlaceable);
        using (parsedExternal.Bitmap)
        using (parsedExternal.Picture)
        {
            Assert.Equal(MetafileType.WmfPlaceable, parsedExternal.Header.Type);
            Assert.Equal(40, parsedExternal.Bitmap.Width);
            Assert.Equal(30, parsedExternal.Bitmap.Height);
            Assert.Equal(120f, parsedExternal.Header.DpiX);
        }
    }

    [Fact]
    public void LoadFromBytes_RasterPngBytes_WrapsIntoEmf()
    {
        byte[] pngBytes;
        using (var bmp = new Bitmap(12, 10))
        {
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Crimson);
            }

            using var ms = new MemoryStream();
            bmp.Save(ms, ImageFormat.Png);
            pngBytes = ms.ToArray();
        }

        ParsedMetafileData parsed = MetafileRecordEngine.LoadFromBytes(pngBytes);
        using (parsed.Bitmap)
        using (parsed.Picture)
        {
            Assert.Equal(12, parsed.Bitmap.Width);
            Assert.Equal(10, parsed.Bitmap.Height);
            Assert.Contains(parsed.Records, r => r.RecordType == EmfPlusRecordType.EmfStretchDIBits);
        }
    }

    [Fact]
    public void LoadFromBytes_AndParseHeaderOnly_InvalidBytes_ReturnFallback()
    {
        byte[] garbage = [0xDE, 0xAD, 0xBE, 0xEF];
        MetafileHeader hdr = MetafileRecordEngine.ParseHeaderOnly(garbage);
        Assert.Equal(MetafileType.EmfPlusDual, hdr.Type);
        Assert.Equal(new Rectangle(0, 0, 1, 1), hdr.Bounds);

        ParsedMetafileData parsed = MetafileRecordEngine.LoadFromBytes(garbage);
        using (parsed.Bitmap)
        {
            Assert.Equal(1, parsed.Bitmap.Width);
            Assert.Equal(1, parsed.Bitmap.Height);
            Assert.Empty(parsed.Records);
        }
    }

    [Fact]
    public void HandleInterop_RegisterReadDelete_RoundTripsAndHandlesZero()
    {
        Assert.Null(MetafileRecordEngine.TryReadEnhMetafileBytes(0));
        Assert.Null(MetafileRecordEngine.TryReadWmfHandleBytes(0));
        MetafileRecordEngine.DeleteNativeEnhMetafile(0);
        MetafileRecordEngine.DeleteNativeWmf(0);

        byte[] emf = CreateSampleEmfBytes();
        nint handle = MetafileRecordEngine.RegisterEnhMetafileBytes(emf);
        Assert.NotEqual(0, handle);
        try
        {
            byte[]? roundTripped = MetafileRecordEngine.TryReadEnhMetafileBytes(handle);
            Assert.NotNull(roundTripped);
            Assert.True(MetafileRecordEngine.IsMetafileBytes(roundTripped));
        }
        finally
        {
            MetafileRecordEngine.DeleteNativeEnhMetafile(handle);
        }
    }
}
