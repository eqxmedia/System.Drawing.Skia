using System.Drawing.Imaging;
using System.Runtime.Serialization;
using Xunit;

namespace System.Drawing.Skia.Tests;

public sealed class ImageTests
{
    [Fact]
    public void SaveAndFromStream_Png_RoundTripsPixelsAndFormat()
    {
        using var source = CreatePatternBitmap(16, 12);
        using var stream = new MemoryStream();

        source.Save(stream, ImageFormat.Png);
        stream.Position = 0;

        using Image loaded = Image.FromStream(stream);
        using var loadedBmp = Assert.IsType<Bitmap>(loaded);

        Assert.Equal(16, loadedBmp.Width);
        Assert.Equal(12, loadedBmp.Height);
        Assert.Equal(ImageFormat.Png, loadedBmp.RawFormat);
        Assert.Equal(Color.Red.ToArgb(), loadedBmp.GetPixel(0, 0).ToArgb());
        Assert.Equal(Color.Blue.ToArgb(), loadedBmp.GetPixel(15, 11).ToArgb());
    }

    [Fact]
    public void SaveAndFromStream_AllFormats_RoundTripDimensions()
    {
        ImageFormat[] formats =
        [
            ImageFormat.Png,
            ImageFormat.Jpeg,
            ImageFormat.Bmp,
            ImageFormat.Gif,
            ImageFormat.Tiff,
            ImageFormat.Webp,
            ImageFormat.Icon,
        ];

        using var source = CreatePatternBitmap(12, 10);

        foreach (ImageFormat format in formats)
        {
            using var stream = new MemoryStream();
            source.Save(stream, format);
            Assert.True(stream.Length > 0);

            stream.Position = 0;
            using Image loaded = Image.FromStream(stream, useEmbeddedColorManagement: false, validateImageData: true);

            Assert.Equal(12, loaded.Width);
            Assert.Equal(10, loaded.Height);
        }
    }

    [Fact]
    public void SaveAndFromFile_PngAndTiff_RoundTripCorrectly()
    {
        string pngPath = Path.Combine(Path.GetTempPath(), $"img_test_{Guid.NewGuid():N}.png");
        string tiffPath = Path.Combine(Path.GetTempPath(), $"img_test_{Guid.NewGuid():N}.tif");

        try
        {
            using (var source = CreatePatternBitmap(10, 8))
            {
                source.Save(pngPath);
                source.Save(tiffPath, ImageFormat.Tiff);
            }

            using Image png = Image.FromFile(pngPath);
            using Image tiff = Image.FromFile(tiffPath, useEmbeddedColorManagement: true);

            Assert.Equal(10, png.Width);
            Assert.Equal(8, png.Height);
            Assert.Equal(ImageFormat.Png, png.RawFormat);

            Assert.Equal(10, tiff.Width);
            Assert.Equal(8, tiff.Height);
            Assert.Equal(ImageFormat.Tiff, tiff.RawFormat);
        }
        finally
        {
            DeleteIfExists(pngPath);
            DeleteIfExists(tiffPath);
        }
    }

    [Theory]
    [InlineData("Png", 150f, 200f)]
    [InlineData("Jpeg", 144f, 144f)]
    [InlineData("Bmp", 120f, 180f)]
    [InlineData("Tiff", 300f, 240f)]
    public void SaveAndFromStream_DpiMetadata_RoundTrips(string formatName, float dpiX, float dpiY)
    {
        ImageFormat format = formatName switch
        {
            "Png" => ImageFormat.Png,
            "Jpeg" => ImageFormat.Jpeg,
            "Bmp" => ImageFormat.Bmp,
            _ => ImageFormat.Tiff,
        };

        using var source = CreatePatternBitmap(8, 8);
        source.SetResolution(dpiX, dpiY);

        using var stream = new MemoryStream();
        source.Save(stream, format);
        stream.Position = 0;

        using Image loaded = Image.FromStream(stream, useEmbeddedColorManagement: false);

        Assert.InRange(loaded.HorizontalResolution, dpiX - 1.5f, dpiX + 1.5f);
        Assert.InRange(loaded.VerticalResolution, dpiY - 1.5f, dpiY + 1.5f);
    }

    [Fact]
    public void Save_WithJpegCodecAndQualityParameter_Succeeds()
    {
        ImageCodecInfo jpegCodec = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);
        using var source = CreatePatternBitmap(24, 24);
        using var lowQuality = new EncoderParameters(1);
        lowQuality.Param[0] = new EncoderParameter(Encoder.Quality, 20L);
        using var highQuality = new EncoderParameters(1);
        highQuality.Param[0] = new EncoderParameter(Encoder.Quality, 95L);

        using var lowStream = new MemoryStream();
        using var highStream = new MemoryStream();
        source.Save(lowStream, jpegCodec, lowQuality);
        source.Save(highStream, jpegCodec, highQuality);

        Assert.True(lowStream.Length > 0);
        Assert.True(highStream.Length > 0);

        highStream.Position = 0;
        using Image decoded = Image.FromStream(highStream);
        Assert.Equal(ImageFormat.Jpeg, decoded.RawFormat);
        Assert.Equal(24, decoded.Width);
    }

    [Fact]
    public void SaveAndSaveAdd_MultiFrameTiffStream_RoundTripsAllPages()
    {
        ImageCodecInfo tiffCodec = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Tiff.Guid);
        using var page1 = CreateSolidBitmap(6, 6, Color.Red);
        using var page2 = CreateSolidBitmap(6, 6, Color.Green);
        using var page3 = CreateSolidBitmap(6, 6, Color.Blue);
        page1.SetResolution(150f, 150f);

        using var stream = new MemoryStream();
        using (var initParams = new EncoderParameters(2))
        {
            initParams.Param[0] = new EncoderParameter(Encoder.SaveFlag, (long)EncoderValue.MultiFrame);
            initParams.Param[1] = new EncoderParameter(Encoder.Compression, (long)EncoderValue.CompressionNone);
            page1.Save(stream, tiffCodec, initParams);
        }

        using (var addParams = new EncoderParameters(1))
        {
            addParams.Param[0] = new EncoderParameter(Encoder.SaveFlag, (long)EncoderValue.FrameDimensionPage);
            page1.SaveAdd(page2, addParams);
            page1.SaveAdd(page3, addParams);
        }

        using (var flushParams = new EncoderParameters(1))
        {
            flushParams.Param[0] = new EncoderParameter(Encoder.SaveFlag, (long)EncoderValue.Flush);
            page1.SaveAdd(flushParams);
        }

        stream.Position = 0;
        using var loaded = new Bitmap(stream);

        Assert.Equal(ImageFormat.Tiff, loaded.RawFormat);
        Assert.Contains(FrameDimension.Page.Guid, loaded.FrameDimensionsList);
        Assert.Equal(3, loaded.GetFrameCount(FrameDimension.Page));
        Assert.Equal(Color.Red.ToArgb(), loaded.GetPixel(2, 2).ToArgb());

        Assert.Equal(0, loaded.SelectActiveFrame(FrameDimension.Page, 1));
        Assert.Equal(Color.Green.ToArgb(), loaded.GetPixel(2, 2).ToArgb());

        Assert.Equal(0, loaded.SelectActiveFrame(FrameDimension.Page, 2));
        Assert.Equal(Color.Blue.ToArgb(), loaded.GetPixel(2, 2).ToArgb());
    }

    [Fact]
    public void SaveAndSaveAdd_MultiFrameTiffFile_RoundTripsAllPages()
    {
        string path = Path.Combine(Path.GetTempPath(), $"multiframe_{Guid.NewGuid():N}.tif");
        ImageCodecInfo tiffCodec = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Tiff.Guid);

        try
        {
            using var page1 = CreateSolidBitmap(4, 4, Color.Yellow);
            using var page2 = CreateSolidBitmap(4, 4, Color.Cyan);

            using (var initParams = new EncoderParameters(1))
            {
                initParams.Param[0] = new EncoderParameter(Encoder.SaveFlag, (long)EncoderValue.MultiFrame);
                page1.Save(path, tiffCodec, initParams);
            }

            using (var lastParams = new EncoderParameters(1))
            {
                lastParams.Param[0] = new EncoderParameter(Encoder.SaveFlag, (long)EncoderValue.LastFrame);
                page1.SaveAdd(page2, lastParams);
            }

            using Image loaded = Image.FromFile(path);
            Assert.Equal(2, loaded.GetFrameCount(FrameDimension.Page));
        }
        finally
        {
            DeleteIfExists(path);
        }
    }

    [Fact]
    public void SaveAdd_WithoutActiveMultiFrameSession_ThrowsInvalidOperationException()
    {
        using var bmp = CreateSolidBitmap(4, 4, Color.White);
        using var extra = CreateSolidBitmap(4, 4, Color.Black);

        Assert.Throws<InvalidOperationException>(() => bmp.SaveAdd(null));
        Assert.Throws<InvalidOperationException>(() => bmp.SaveAdd(extra, null));
    }

    [Fact]
    public void FromStream_AnimatedGif_DecodesTimeFramesAndDelayProperties()
    {
        byte[] gifBytes = CreateTwoFrameGifBytes();
        using var stream = new MemoryStream(gifBytes);
        using var loaded = (Bitmap)Image.FromStream(stream);

        Assert.Equal(ImageFormat.Gif, loaded.RawFormat);
        Assert.Equal(2, loaded.GetFrameCount(FrameDimension.Time));
        Assert.Contains(FrameDimension.Time.Guid, loaded.FrameDimensionsList);

        PropertyItem delayProp = loaded.GetPropertyItem(0x5100);
        Assert.Equal(8, delayProp.Len);
        Assert.NotNull(delayProp.Value);

        PropertyItem loopProp = loaded.GetPropertyItem(0x5101);
        Assert.Equal(2, loopProp.Len);

        Color frame0Color = loaded.GetPixel(0, 0);
        loaded.SelectActiveFrame(FrameDimension.Time, 1);
        Color frame1Color = loaded.GetPixel(0, 0);

        Assert.NotEqual(frame0Color.ToArgb(), frame1Color.ToArgb());
        Assert.Throws<ArgumentOutOfRangeException>(() => loaded.SelectActiveFrame(FrameDimension.Time, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => loaded.SelectActiveFrame(FrameDimension.Time, -1));
    }

    [Fact]
    public void RotateFlip_RotatesAndFlipsDimensionsAndPixels()
    {
        using var bmp = new Bitmap(4, 2);
        bmp.SetPixel(0, 0, Color.Red);
        bmp.SetPixel(3, 1, Color.Blue);

        bmp.RotateFlip(RotateFlipType.RotateNoneFlipNone);
        Assert.Equal(4, bmp.Width);
        Assert.Equal(2, bmp.Height);

        bmp.RotateFlip(RotateFlipType.Rotate90FlipNone);
        Assert.Equal(2, bmp.Width);
        Assert.Equal(4, bmp.Height);
        Assert.Equal(Color.Red.ToArgb(), bmp.GetPixel(1, 0).ToArgb());

        bmp.RotateFlip(RotateFlipType.RotateNoneFlipX);
        Assert.Equal(Color.Red.ToArgb(), bmp.GetPixel(0, 0).ToArgb());

        bmp.RotateFlip(RotateFlipType.Rotate180FlipNone);
        Assert.Equal(2, bmp.Width);
        Assert.Equal(4, bmp.Height);
    }

    [Fact]
    public void PropertyItems_SetGetRemoveAndClone_WorkAsExpected()
    {
        using var bmp = CreateSolidBitmap(4, 4, Color.White);
        Assert.Empty(bmp.PropertyIdList);
        Assert.Empty(bmp.PropertyItems);

        var item = new PropertyItem
        {
            Id = 0x010E,
            Type = 2,
            Len = 4,
            Value = [65, 66, 67, 0],
        };

        bmp.SetPropertyItem(item);

        Assert.Single(bmp.PropertyIdList);
        Assert.Contains(0x010E, bmp.PropertyIdList);
        Assert.Same(item, bmp.GetPropertyItem(0x010E));

        using var cloned = (Bitmap)bmp.Clone();
        PropertyItem clonedItem = cloned.GetPropertyItem(0x010E);
        Assert.Equal(item.Id, clonedItem.Id);
        Assert.Equal(item.Value, clonedItem.Value);

        bmp.RemovePropertyItem(0x010E);
        Assert.Empty(bmp.PropertyIdList);
        Assert.Throws<ArgumentException>(() => bmp.GetPropertyItem(0x010E));
        Assert.Throws<ArgumentException>(() => bmp.RemovePropertyItem(0x010E));
    }

    [Fact]
    public void MetadataPropertiesAndHelpers_ReturnExpectedValues()
    {
        using var bmp = CreateSolidBitmap(10, 6, Color.Teal);
        bmp.Tag = "sample-tag";

        Assert.Equal("sample-tag", bmp.Tag);
        Assert.Equal(new SizeF(10f, 6f), bmp.PhysicalDimension);
        Assert.NotEqual(0, bmp.Flags);
        Assert.NotNull(bmp.Palette);

        GraphicsUnit unit = GraphicsUnit.Millimeter;
        RectangleF bounds = bmp.GetBounds(ref unit);
        Assert.Equal(GraphicsUnit.Pixel, unit);
        Assert.Equal(new RectangleF(0f, 0f, 10f, 6f), bounds);

        using EncoderParameters encParams = bmp.GetEncoderParameterList(Guid.Empty);
        Assert.Empty(encParams.Param);

        using Image thumb = bmp.GetThumbnailImage(5, 3, null, IntPtr.Zero);
        Assert.Equal(5, thumb.Width);
        Assert.Equal(3, thumb.Height);
    }

    [Fact]
    public void PixelFormatStaticHelpers_ReturnExpectedResults()
    {
        Assert.True(Image.IsAlphaPixelFormat(PixelFormat.Format32bppArgb));
        Assert.False(Image.IsAlphaPixelFormat(PixelFormat.Format24bppRgb));
        Assert.True(Image.IsCanonicalPixelFormat(PixelFormat.Format32bppArgb));
        Assert.True(Image.IsExtendedPixelFormat(PixelFormat.Format64bppArgb));
        Assert.False(Image.IsExtendedPixelFormat(PixelFormat.Format32bppArgb));
        Assert.Equal(32, Image.GetPixelFormatSize(PixelFormat.Format32bppArgb));
        Assert.Equal(24, Image.GetPixelFormatSize(PixelFormat.Format24bppRgb));
        Assert.Equal(8, Image.GetPixelFormatSize(PixelFormat.Format8bppIndexed));
    }

    [Fact]
    public void GetObjectData_PopulatesPngData()
    {
        using var bmp = CreateSolidBitmap(6, 6, Color.Orange);
        var info = new SerializationInfo(typeof(Bitmap), new FormatterConverter());

        ((ISerializable)bmp).GetObjectData(info, default);

        byte[]? data = (byte[]?)info.GetValue("Data", typeof(byte[]));
        Assert.NotNull(data);
        Assert.True(data.Length > 8);
        Assert.Equal(0x89, data[0]);
    }

    [Fact]
    public void InvalidArguments_ThrowExpectedExceptions()
    {
        using var bmp = CreateSolidBitmap(4, 4, Color.White);
        using var ms = new MemoryStream();

        Assert.Throws<ArgumentNullException>(() => Image.FromStream(null!));
        Assert.Throws<ArgumentNullException>(() => Image.FromFile(null!));
        Assert.Throws<ArgumentException>(() => Image.FromFile(" "));
        Assert.Throws<ArgumentNullException>(() => bmp.Save((Stream)null!, ImageFormat.Png));
        Assert.Throws<ArgumentNullException>(() => bmp.Save(ms, (ImageFormat)null!));
        Assert.Throws<ArgumentNullException>(() => bmp.Save(ms, (ImageCodecInfo)null!, null));
    }

    [Fact]
    public void Save_AllRegisteredEncodersAndEmfFormat_WritesNonEmptyStreams()
    {
        using var source = CreatePatternBitmap(8, 8);
        foreach (ImageCodecInfo codec in ImageCodecInfo.GetImageEncoders())
        {
            using var ms = new MemoryStream();
            source.Save(ms, codec, encoderParams: null);
            Assert.True(ms.Length > 0);
        }

        using var emfStream = new MemoryStream();
        source.Save(emfStream, ImageFormat.Emf);
        Assert.True(emfStream.Length > 40);

        using var memBmpStream = new MemoryStream();
        source.Save(memBmpStream, ImageFormat.MemoryBmp);
        Assert.True(memBmpStream.Length > 20);
    }

    [Fact]
    public void SaveAdd_SelfFrameDimensionFlagsAndSingleFileCodecSave_WorkCleanly()
    {
        ImageCodecInfo tiffCodec = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Tiff.Guid);
        ImageCodecInfo pngCodec = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Png.Guid);

        using var page = CreateSolidBitmap(4, 4, Color.Purple);
        using var tiffStream = new MemoryStream();
        using (var startParams = new EncoderParameters(1))
        {
            startParams.Param[0] = new EncoderParameter(Encoder.SaveFlag, (long)EncoderValue.MultiFrame);
            page.Save(tiffStream, tiffCodec, startParams);
        }

        using (var pageFlag = new EncoderParameters(1))
        {
            pageFlag.Param[0] = new EncoderParameter(Encoder.SaveFlag, (long)EncoderValue.FrameDimensionPage);
            page.SaveAdd(pageFlag);
        }

        using (var timeFlag = new EncoderParameters(1))
        {
            timeFlag.Param[0] = new EncoderParameter(Encoder.SaveFlag, (long)EncoderValue.FrameDimensionTime);
            page.SaveAdd(timeFlag);
        }

        using (var resFlag = new EncoderParameters(1))
        {
            resFlag.Param[0] = new EncoderParameter(Encoder.SaveFlag, (long)EncoderValue.FrameDimensionResolution);
            page.SaveAdd(resFlag);
        }

        using (var lastFlag = new EncoderParameters(1))
        {
            lastFlag.Param[0] = new EncoderParameter(Encoder.SaveFlag, (long)EncoderValue.LastFrame);
            page.SaveAdd(lastFlag);
        }

        tiffStream.Position = 0;
        using Image loaded = Image.FromStream(tiffStream);
        Assert.Equal(4, loaded.GetFrameCount(FrameDimension.Page));

        string singleFile = Path.Combine(Path.GetTempPath(), $"codec_single_{Guid.NewGuid():N}.png");
        try
        {
            page.Save(singleFile, pngCodec, null);
            Assert.True(File.Exists(singleFile));
        }
        finally
        {
            DeleteIfExists(singleFile);
        }
    }

    private static Bitmap CreatePatternBitmap(int width, int height)
    {
        var bmp = new Bitmap(width, height);
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                Color c = (x < width / 2 && y < height / 2) ? Color.Red : Color.Blue;
                bmp.SetPixel(x, y, c);
            }
        }

        return bmp;
    }

    private static Bitmap CreateSolidBitmap(int width, int height, Color color)
    {
        var bmp = new Bitmap(width, height);
        using Graphics g = Graphics.FromImage(bmp);
        g.Clear(color);
        return bmp;
    }

    private static byte[] CreateTwoFrameGifBytes()
    {
        // Minimal valid 2x2 GIF89a with 2 frames (frame 0 = red, frame 1 = blue), 100ms delay each, infinite loop.
        return
        [
            0x47, 0x49, 0x46, 0x38, 0x39, 0x61, // GIF89a
            0x02, 0x00, 0x02, 0x00,             // 2x2 logical screen
            0x80, 0x00, 0x00,                   // GCT flag=1, 2 colors
            0xFF, 0x00, 0x00,                   // Color 0: Red
            0x00, 0x00, 0xFF,                   // Color 1: Blue
            // NETSCAPE2.0 application extension (loop forever)
            0x21, 0xFF, 0x0B,
            0x4E, 0x45, 0x54, 0x53, 0x43, 0x41, 0x50, 0x45, 0x32, 0x2E, 0x30,
            0x03, 0x01, 0x00, 0x00, 0x00,
            // Frame 0 GCE (delay = 10 centiseconds = 100ms)
            0x21, 0xF9, 0x04, 0x04, 0x0A, 0x00, 0x00, 0x00,
            // Frame 0 Image Descriptor (2x2)
            0x2C, 0x00, 0x00, 0x00, 0x00, 0x02, 0x00, 0x02, 0x00, 0x00,
            // Frame 0 LZW data (all color index 0 = red)
            0x02, 0x02, 0x84, 0x51, 0x00,
            // Frame 1 GCE (delay = 10 centiseconds = 100ms)
            0x21, 0xF9, 0x04, 0x04, 0x0A, 0x00, 0x00, 0x00,
            // Frame 1 Image Descriptor (2x2)
            0x2C, 0x00, 0x00, 0x00, 0x00, 0x02, 0x00, 0x02, 0x00, 0x00,
            // Frame 1 LZW data (all color index 1 = blue)
            0x02, 0x02, 0x8C, 0x53, 0x00,
            // Trailer
            0x3B,
        ];
    }

    private static void DeleteIfExists(string path)
    {
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }
}
