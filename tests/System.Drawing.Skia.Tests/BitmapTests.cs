using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Imaging.Effects;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using Xunit;

namespace System.Drawing.Skia.Tests;

public sealed class BitmapTests
{
    [Fact]
    public void Constructor_DimensionsAndPixelFormat_CreatesExpectedBitmap()
    {
        using var bitmap = new Bitmap(32, 24, PixelFormat.Format32bppArgb);

        Assert.Equal(32, bitmap.Width);
        Assert.Equal(24, bitmap.Height);
        Assert.Equal(new Size(32, 24), bitmap.Size);
        Assert.Equal(PixelFormat.Format32bppArgb, bitmap.PixelFormat);
        Assert.True(bitmap.HorizontalResolution > 0f);
        Assert.True(bitmap.VerticalResolution > 0f);
    }

    [Fact]
    public void Constructor_WithGraphics_InheritsResolution()
    {
        using var source = new Bitmap(8, 8);
        source.SetResolution(144f, 192f);
        using Graphics g = Graphics.FromImage(source);
        using var bitmap = new Bitmap(16, 12, g);

        Assert.Equal(16, bitmap.Width);
        Assert.Equal(12, bitmap.Height);
        Assert.Equal(144f, bitmap.HorizontalResolution);
        Assert.Equal(192f, bitmap.VerticalResolution);
    }

    [Fact]
    public void Constructor_WithNullGraphics_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => new Bitmap(8, 8, (Graphics)null!));
    }

    [Fact]
    public void Constructor_FromScan0_Format32bppPArgb_WrapsBufferDirectly()
    {
        const int width = 4;
        const int height = 4;
        const int stride = width * 4;
        IntPtr buffer = Marshal.AllocHGlobal(stride * height);
        try
        {
            byte[] pixels = new byte[stride * height];
            // Pixel (0, 0): BGRA = (200, 100, 50, 255)
            pixels[0] = 200;
            pixels[1] = 100;
            pixels[2] = 50;
            pixels[3] = 255;
            Marshal.Copy(pixels, 0, buffer, pixels.Length);

            using var bitmap = new Bitmap(width, height, stride, PixelFormat.Format32bppPArgb, buffer);
            Color pixel = bitmap.GetPixel(0, 0);

            Assert.Equal(255, pixel.A);
            Assert.Equal(50, pixel.R);
            Assert.Equal(100, pixel.G);
            Assert.Equal(200, pixel.B);
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    [Fact]
    public void Constructor_FromScan0_Format32bppArgb_CopiesPixels()
    {
        const int width = 4;
        const int height = 4;
        const int stride = width * 4;
        IntPtr buffer = Marshal.AllocHGlobal(stride * height);
        try
        {
            byte[] pixels = new byte[stride * height];
            pixels[0] = 180;
            pixels[1] = 90;
            pixels[2] = 45;
            pixels[3] = 255;
            Marshal.Copy(pixels, 0, buffer, pixels.Length);

            using var bitmap = new Bitmap(width, height, stride, PixelFormat.Format32bppArgb, buffer);
            Color pixel = bitmap.GetPixel(0, 0);

            Assert.Equal(255, pixel.A);
            Assert.Equal(45, pixel.R);
            Assert.Equal(90, pixel.G);
            Assert.Equal(180, pixel.B);
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    [Fact]
    public void Constructor_FromScan0_ZeroPointer_CreatesEmptyBitmap()
    {
        using var bitmap = new Bitmap(4, 4, 16, PixelFormat.Format32bppArgb, IntPtr.Zero);

        Assert.Equal(4, bitmap.Width);
        Assert.Equal(4, bitmap.Height);
    }

    [Fact]
    public void Constructor_FromScan0_InvalidDimensions_ThrowsArgumentOutOfRangeException()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Bitmap(0, 4, 16, PixelFormat.Format32bppArgb, IntPtr.Zero));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Bitmap(4, 0, 16, PixelFormat.Format32bppArgb, IntPtr.Zero));
    }

    [Fact]
    public void Constructor_FromFile_LoadsSavedBitmap()
    {
        string tempPath = Path.Combine(Path.GetTempPath(), $"sds_bmp_{Guid.NewGuid():N}.png");
        try
        {
            using (var original = new Bitmap(10, 8))
            {
                original.SetPixel(2, 3, Color.Teal);
                original.Save(tempPath, ImageFormat.Png);
            }

            using var loaded = new Bitmap(tempPath);
            using var loadedIcm = new Bitmap(tempPath, useIcm: true);

            Assert.Equal(10, loaded.Width);
            Assert.Equal(8, loaded.Height);
            Assert.Equal(Color.Teal.ToArgb(), loaded.GetPixel(2, 3).ToArgb());
            Assert.Equal(10, loadedIcm.Width);
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
    }

    [Fact]
    public void Constructor_FromInvalidFile_ThrowsExpectedException()
    {
        Assert.Throws<ArgumentException>(() => new Bitmap("   "));
        Assert.Throws<FileNotFoundException>(() => new Bitmap(Path.Combine(Path.GetTempPath(), $"missing_{Guid.NewGuid():N}.png")));
    }

    [Fact]
    public void Constructor_FromStreamAndImage_Works()
    {
        using var original = new Bitmap(12, 10);
        original.SetPixel(2, 3, Color.Navy);

        using var ms = new MemoryStream();
        original.Save(ms, ImageFormat.Png);
        ms.Position = 0;

        using var fromStream = new Bitmap(ms);
        Assert.Equal(12, fromStream.Width);
        Assert.Equal(10, fromStream.Height);
        Assert.Equal(Color.Navy.ToArgb(), fromStream.GetPixel(2, 3).ToArgb());

        ms.Position = 0;
        using var fromStreamIcm = new Bitmap(ms, useIcm: true);
        Assert.Equal(12, fromStreamIcm.Width);

        using var copy = new Bitmap(original);
        Assert.Equal(12, copy.Width);
        Assert.Equal(10, copy.Height);
        Assert.Equal(Color.Navy.ToArgb(), copy.GetPixel(2, 3).ToArgb());

        using var resized = new Bitmap(original, 24, 20);
        Assert.Equal(24, resized.Width);
        Assert.Equal(20, resized.Height);

        using var resizedSize = new Bitmap(original, new Size(6, 5));
        Assert.Equal(6, resizedSize.Width);
        Assert.Equal(5, resizedSize.Height);
    }

    [Fact]
    public void Constructor_FromInvalidStreamOrResourceOrImage_ThrowsExpectedException()
    {
        Assert.Throws<ArgumentNullException>(() => new Bitmap((Stream)null!));
        using var badStream = new MemoryStream([1, 2, 3, 4]);
        Assert.Throws<ArgumentException>(() => new Bitmap(badStream));

        Assert.Throws<ArgumentNullException>(() => new Bitmap((Type)null!, "res"));
        Assert.Throws<ArgumentNullException>(() => new Bitmap(typeof(BitmapTests), null!));
        Assert.Throws<ArgumentException>(() => new Bitmap(typeof(BitmapTests), "NonExistent.png"));

        Assert.Throws<ArgumentNullException>(() => new Bitmap((Image)null!, 4, 4));
        using var original = new Bitmap(4, 4);
        Assert.Throws<ArgumentOutOfRangeException>(() => new Bitmap(original, 0, 4));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Bitmap(original, 4, -1));
    }

    [Fact]
    public void SetPixelAndGetPixel_RoundTripsColor()
    {
        using var bitmap = new Bitmap(8, 8);
        Color expected = Color.FromArgb(255, 12, 134, 210);

        bitmap.SetPixel(3, 5, expected);
        Color actual = bitmap.GetPixel(3, 5);

        Assert.Equal(expected.ToArgb(), actual.ToArgb());
    }

    [Fact]
    public void MakeTransparent_ClearsMatchingPixels()
    {
        using var bitmap = new Bitmap(4, 4);
        using (Graphics g = Graphics.FromImage(bitmap))
        {
            g.Clear(Color.Magenta);
        }

        bitmap.SetPixel(1, 1, Color.Blue);
        bitmap.MakeTransparent(Color.Magenta);

        Assert.Equal(0, bitmap.GetPixel(0, 0).A);
        Assert.Equal(255, bitmap.GetPixel(1, 1).A);
        Assert.Equal(Color.Blue.B, bitmap.GetPixel(1, 1).B);
    }

    [Fact]
    public void MakeTransparent_DefaultUsesBottomLeftPixel()
    {
        using var bitmap = new Bitmap(4, 4);
        using (Graphics g = Graphics.FromImage(bitmap))
        {
            g.Clear(Color.Lime);
        }

        bitmap.SetPixel(2, 2, Color.Red);
        bitmap.MakeTransparent();

        Assert.Equal(0, bitmap.GetPixel(0, 3).A);
        Assert.Equal(255, bitmap.GetPixel(2, 2).A);
    }

    [Fact]
    public void SetResolution_UpdatesDpiValues()
    {
        using var bitmap = new Bitmap(16, 16);
        bitmap.SetResolution(144f, 192f);

        Assert.Equal(144f, bitmap.HorizontalResolution);
        Assert.Equal(192f, bitmap.VerticalResolution);
    }

    [Fact]
    public void SetResolution_InvalidValues_ThrowsArgumentOutOfRangeException()
    {
        using var bitmap = new Bitmap(8, 8);

        Assert.Throws<ArgumentOutOfRangeException>(() => bitmap.SetResolution(0f, 96f));
        Assert.Throws<ArgumentOutOfRangeException>(() => bitmap.SetResolution(96f, -1f));
    }

    [Fact]
    public void Clone_ObjectOverride_CreatesIndependentCopy()
    {
        using var source = new Bitmap(8, 6);
        source.SetResolution(120f, 120f);
        source.SetPixel(2, 3, Color.Orange);

        using var clone = (Bitmap)source.Clone();

        Assert.Equal(8, clone.Width);
        Assert.Equal(6, clone.Height);
        Assert.Equal(120f, clone.HorizontalResolution);
        Assert.Equal(Color.Orange.ToArgb(), clone.GetPixel(2, 3).ToArgb());

        clone.SetPixel(2, 3, Color.Purple);
        Assert.Equal(Color.Orange.ToArgb(), source.GetPixel(2, 3).ToArgb());
    }

    [Fact]
    public void Clone_Rectangle_CropsSubRegion()
    {
        using var source = new Bitmap(16, 16);
        using (Graphics g = Graphics.FromImage(source))
        {
            g.Clear(Color.White);
            using var brush = new SolidBrush(Color.Red);
            g.FillRectangle(brush, 4, 4, 8, 8);
        }

        using Bitmap cropped = source.Clone(new Rectangle(4, 4, 8, 8), PixelFormat.Format32bppArgb);

        Assert.Equal(8, cropped.Width);
        Assert.Equal(8, cropped.Height);
        Assert.Equal(Color.Red.ToArgb(), cropped.GetPixel(2, 2).ToArgb());
    }

    [Fact]
    public void Clone_RectangleF_CropsSubRegion()
    {
        using var source = new Bitmap(16, 16);
        source.SetPixel(6, 6, Color.Green);

        using Bitmap cropped = source.Clone(new RectangleF(4f, 4f, 6f, 6f), PixelFormat.Format32bppArgb);

        Assert.Equal(6, cropped.Width);
        Assert.Equal(6, cropped.Height);
        Assert.Equal(Color.Green.ToArgb(), cropped.GetPixel(2, 2).ToArgb());
    }

    [Fact]
    public void LockBitsAndUnlockBits_ReadWrite_UpdatesPixels()
    {
        using var bitmap = new Bitmap(8, 8, PixelFormat.Format32bppArgb);
        BitmapData data = bitmap.LockBits(
            new Rectangle(0, 0, 8, 8),
            ImageLockMode.ReadWrite,
            PixelFormat.Format32bppArgb);

        try
        {
            Assert.Equal(8, data.Width);
            Assert.Equal(8, data.Height);
            Assert.True(data.Stride >= 32);
            Assert.NotEqual(IntPtr.Zero, data.Scan0);

            unsafe
            {
                byte* ptr = (byte*)data.Scan0;
                ptr[0] = 200; // B
                ptr[1] = 100; // G
                ptr[2] = 50;  // R
                ptr[3] = 255; // A
            }
        }
        finally
        {
            bitmap.UnlockBits(data);
        }

        Color pixel = bitmap.GetPixel(0, 0);
        Assert.Equal(255, pixel.A);
        Assert.Equal(50, pixel.R);
        Assert.Equal(100, pixel.G);
        Assert.Equal(200, pixel.B);
    }

    [Fact]
    public void LockBitsAndUnlockBits_NullBitmapData_ThrowsArgumentNullException()
    {
        using var bitmap = new Bitmap(4, 4);

        Assert.Throws<ArgumentNullException>(() => bitmap.LockBits(new Rectangle(0, 0, 4, 4), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb, null!));
        Assert.Throws<ArgumentNullException>(() => bitmap.UnlockBits(null!));
    }

    [Fact]
    public void ApplyEffect_AppliesEffectAndValidatesNull()
    {
        using var bitmap = new Bitmap(8, 8);
        using (Graphics g = Graphics.FromImage(bitmap))
        {
            g.Clear(Color.FromArgb(255, 100, 100, 100));
        }

        using var effect = new BrightnessContrastEffect(100, 0);
        bitmap.ApplyEffect(effect);

        Color pixel = bitmap.GetPixel(4, 4);
        Assert.True(pixel.R > 100);
        Assert.Throws<ArgumentNullException>(() => bitmap.ApplyEffect(null!));
    }

    [Theory]
    [InlineData(PixelFormat.Format16bppRgb565)]
    [InlineData(PixelFormat.Format32bppRgb)]
    [InlineData(PixelFormat.Format32bppPArgb)]
    [InlineData(PixelFormat.Format32bppArgb)]
    [InlineData(PixelFormat.Format24bppRgb)]
    public void ConvertFormat_VariousFormats_PreservesDimensions(PixelFormat format)
    {
        using var bitmap = new Bitmap(6, 6);
        bitmap.SetPixel(1, 1, Color.Red);

        bitmap.ConvertFormat(format);

        Assert.Equal(6, bitmap.Width);
        Assert.Equal(6, bitmap.Height);
    }

    [Fact]
    public void ConvertFormat_WithPalette_QuantizesPixelsAndAppliesAlphaThreshold()
    {
        using var bitmap = new Bitmap(4, 2);
        bitmap.SetPixel(0, 0, Color.FromArgb(255, 250, 10, 10));
        bitmap.SetPixel(1, 0, Color.FromArgb(255, 10, 10, 250));
        bitmap.SetPixel(2, 0, Color.FromArgb(20, 10, 250, 10));

        var palette = new ColorPalette([Color.Red, Color.Blue]);

        bitmap.ConvertFormat(PixelFormat.Format32bppArgb, DitherType.None, PaletteType.Custom, palette, 50f);

        Assert.Equal(Color.Red.R, bitmap.GetPixel(0, 0).R);
        Assert.Equal(Color.Blue.B, bitmap.GetPixel(1, 0).B);
        Assert.Equal(0, bitmap.GetPixel(2, 0).A);
    }

    [Fact]
    public void MakeTransparent_TranslucentPremulAndRgb565Fallback_ClearsMatchingPixels()
    {
        using var premulBmp = new Bitmap(4, 1, PixelFormat.Format32bppPArgb);
        premulBmp.SetPixel(0, 0, Color.Transparent);
        premulBmp.SetPixel(1, 0, Color.FromArgb(128, 255, 0, 255));
        premulBmp.SetPixel(2, 0, Color.FromArgb(128, 0, 255, 0));
        premulBmp.SetPixel(3, 0, Color.FromArgb(255, 255, 0, 255));

        premulBmp.MakeTransparent(Color.FromArgb(255, 255, 0, 255));

        Assert.Equal(0, premulBmp.GetPixel(0, 0).A);
        Assert.Equal(0, premulBmp.GetPixel(1, 0).A);
        Assert.Equal(128, premulBmp.GetPixel(2, 0).A);
        Assert.Equal(0, premulBmp.GetPixel(3, 0).A);

        using var rgb565Bmp = new Bitmap(3, 2);
        rgb565Bmp.ConvertFormat(PixelFormat.Format16bppRgb565);
        rgb565Bmp.SetPixel(0, 0, Color.Black);
        rgb565Bmp.SetPixel(1, 0, Color.White);
        Color target565 = rgb565Bmp.GetPixel(0, 0);

        rgb565Bmp.MakeTransparent(target565);
        Assert.NotEqual(0, rgb565Bmp.GetPixel(1, 0).R);
    }

    [Fact]
    public void ConvertFormat_PremulTranslucentAndRgb565WithPalette_ExercisesAllQuantizationPaths()
    {
        using var premul = new Bitmap(4, 1, PixelFormat.Format32bppPArgb);
        premul.SetPixel(0, 0, Color.FromArgb(128, 240, 20, 20));
        premul.SetPixel(1, 0, Color.FromArgb(128, 20, 20, 240));
        premul.SetPixel(2, 0, Color.FromArgb(10, 20, 240, 20));
        premul.SetPixel(3, 0, Color.FromArgb(200, 0, 0, 0));

        var premulPalette = new ColorPalette(
        [
            Color.FromArgb(180, 255, 0, 0),
            Color.FromArgb(255, 0, 0, 255),
            Color.FromArgb(0, 0, 0, 0),
        ]);
        premul.ConvertFormat(PixelFormat.Format32bppPArgb, DitherType.None, PaletteType.Custom, premulPalette, 20f);

        Assert.Equal(180, premul.GetPixel(0, 0).A);
        Assert.Equal(255, premul.GetPixel(1, 0).B);
        Assert.Equal(0, premul.GetPixel(2, 0).A);
        Assert.Equal(0, premul.GetPixel(3, 0).A);

        using var rgb565 = new Bitmap(3, 1);
        rgb565.SetPixel(0, 0, Color.FromArgb(255, 250, 10, 10));
        rgb565.SetPixel(1, 0, Color.FromArgb(255, 10, 250, 10));
        var palette565 = new ColorPalette([Color.Red, Color.Lime]);
        rgb565.ConvertFormat(PixelFormat.Format16bppRgb565, DitherType.None, PaletteType.Custom, palette565, 10f);

        Assert.True(rgb565.GetPixel(0, 0).R > 200);
        Assert.True(rgb565.GetPixel(1, 0).G > 200);
    }

    [Fact]
    public void GetHbitmapAndFromHbitmap_RoundTrips()
    {
        using var original = new Bitmap(8, 8);
        original.SetPixel(1, 2, Color.Coral);

        IntPtr hBitmap = original.GetHbitmap();
        Assert.NotEqual(IntPtr.Zero, hBitmap);

        using Bitmap restored = Image.FromHbitmap(hBitmap);
        Assert.Equal(8, restored.Width);
        Assert.Equal(8, restored.Height);
        Assert.Equal(Color.Coral.ToArgb(), restored.GetPixel(1, 2).ToArgb());
    }

    [Fact]
    public void GetHiconAndFromHicon_RoundTrips()
    {
        using var original = new Bitmap(16, 16);
        original.SetPixel(4, 4, Color.Gold);

        IntPtr hIcon = original.GetHicon();
        Assert.NotEqual(IntPtr.Zero, hIcon);

        using Bitmap restored = Bitmap.FromHicon(hIcon);
        Assert.Equal(16, restored.Width);
        Assert.Equal(16, restored.Height);
    }

    [Fact]
    public void Constructor_InvalidDimensions_ThrowsArgumentOutOfRangeException()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Bitmap(0, 10));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Bitmap(10, -1));
    }

    [Fact]
    public void DisposedBitmap_ThrowsObjectDisposedException()
    {
        var bitmap = new Bitmap(4, 4);
        bitmap.Dispose();

        Assert.Throws<ObjectDisposedException>(() => bitmap.GetPixel(0, 0));
        Assert.Throws<ObjectDisposedException>(() => bitmap.SetPixel(0, 0, Color.Red));
        Assert.Throws<ObjectDisposedException>(() => bitmap.MakeTransparent());
        Assert.Throws<ObjectDisposedException>(() => bitmap.MakeTransparent(Color.Red));
        Assert.Throws<ObjectDisposedException>(() => bitmap.GetHbitmap());
        Assert.Throws<ObjectDisposedException>(() => bitmap.GetHicon());
        Assert.Throws<ObjectDisposedException>(() => bitmap.LockBits(new Rectangle(0, 0, 2, 2), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb));
        Assert.Throws<ObjectDisposedException>(() => bitmap.ConvertFormat(PixelFormat.Format32bppArgb));
        Assert.Throws<ObjectDisposedException>(() => bitmap.Clone(new Rectangle(0, 0, 2, 2), PixelFormat.Format32bppArgb));
        Assert.Throws<ObjectDisposedException>(() => bitmap.Clone());
    }

    [Fact]
    public void SerializationConstructor_RoundTripsAndValidatesData()
    {
        ConstructorInfo? ctor = typeof(Bitmap).GetConstructor(
            BindingFlags.Instance | BindingFlags.NonPublic,
            null,
            [typeof(SerializationInfo), typeof(StreamingContext)],
            null);
        Assert.NotNull(ctor);

        using var original = new Bitmap(6, 5);
        original.SetPixel(2, 3, Color.Crimson);

#pragma warning disable SYSLIB0050 // Testing ISerializable binary compatibility contract
        var info = new SerializationInfo(typeof(Bitmap), new FormatterConverter());
        ((ISerializable)original).GetObjectData(info, default);

        using var restored = (Bitmap)ctor.Invoke([info, default(StreamingContext)]);
        Assert.Equal(6, restored.Width);
        Assert.Equal(5, restored.Height);
        Assert.Equal(Color.Crimson.ToArgb(), restored.GetPixel(2, 3).ToArgb());

        var emptyInfo = new SerializationInfo(typeof(Bitmap), new FormatterConverter());
        emptyInfo.AddValue("Data", Array.Empty<byte>(), typeof(byte[]));
        TargetInvocationException emptyEx = Assert.Throws<TargetInvocationException>(() => ctor.Invoke([emptyInfo, default(StreamingContext)]));
        Assert.IsType<SerializationException>(emptyEx.InnerException);

        var corruptInfo = new SerializationInfo(typeof(Bitmap), new FormatterConverter());
        corruptInfo.AddValue("Data", new byte[] { 1, 2, 3, 4 }, typeof(byte[]));
        TargetInvocationException corruptEx = Assert.Throws<TargetInvocationException>(() => ctor.Invoke([corruptInfo, default(StreamingContext)]));
        Assert.IsType<SerializationException>(corruptEx.InnerException);
#pragma warning restore SYSLIB0050
    }
}
