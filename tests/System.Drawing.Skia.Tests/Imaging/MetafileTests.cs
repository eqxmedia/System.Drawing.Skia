using System.Buffers.Binary;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Internals;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using Xunit;

namespace System.Drawing.Skia.Tests.Imaging;

public sealed class MetafileTests
{
    private static IntPtr GetReferenceHdc(out Bitmap bmp, out Graphics g)
    {
        bmp = new Bitmap(64, 64);
        g = Graphics.FromImage(bmp);
        return g.GetHdc();
    }

    private static byte[] BuildPlaceableWmfBytes(short width, short height)
    {
        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);

        // Placeable WMF header (22 bytes)
        bw.Write(0x9AC6CDD7u); // Key
        bw.Write((short)0);    // Hmf
        bw.Write((short)0);    // Left
        bw.Write((short)0);    // Top
        bw.Write(width);       // Right
        bw.Write(height);      // Bottom
        bw.Write((short)96);   // Inch
        bw.Write(0);           // Reserved
        bw.Write((short)0);    // Checksum

        // Standard WMF header (18 bytes)
        bw.Write((short)1);       // mtType (memory)
        bw.Write((short)9);       // mtHeaderSize (words)
        bw.Write((short)0x0300);  // mtVersion
        bw.Write(9 + 7 + 3);      // mtSize (words)
        bw.Write((short)1);       // mtNoObjects
        bw.Write(7);              // mtMaxRecord
        bw.Write((short)0);       // mtNoParameters

        // WMF_RECTANGLE (size = 7 words = 14 bytes: 4 size + 2 func + 8 params)
        bw.Write(7u);
        bw.Write((ushort)0x041B); // META_RECTANGLE
        bw.Write((short)(height - 2)); // bottom
        bw.Write((short)(width - 2));  // right
        bw.Write((short)2);            // top
        bw.Write((short)2);            // left

        // EOF record (3 words = 6 bytes)
        bw.Write(3u);
        bw.Write((ushort)0x0000);

        return ms.ToArray();
    }

    [Fact]
    public void RecordToStream_AllDrawingPrimitives_RoundTripsAndPlaysBack()
    {
        using var stream = new MemoryStream();
        IntPtr hdc = GetReferenceHdc(out Bitmap refBmp, out Graphics refG);
        try
        {
            using (var metafile = new Metafile(
                stream,
                hdc,
                new RectangleF(0f, 0f, 160f, 120f),
                MetafileFrameUnit.Pixel,
                EmfType.EmfPlusDual,
                "TestDescription"))
            {
                using (Graphics g = Graphics.FromImage(metafile))
                {
                    g.Clear(Color.White);
                    g.AddMetafileComment([1, 2, 3, 4]);

                    // Lines, rects, ellipses, arcs, pies, polygons
                    using var pen = new Pen(Color.Navy, 2f);
                    g.DrawLine(pen, 5, 5, 40, 25);
                    g.DrawRectangle(pen, 10, 10, 30, 20);
                    g.DrawEllipse(pen, 50, 10, 30, 20);
                    g.DrawArc(pen, 90, 10, 30, 20, 0f, 180f);
                    g.DrawPie(pen, 125, 10, 25, 25, 45f, 270f);
                    g.DrawPolygon(pen, [new Point(10, 40), new Point(30, 40), new Point(20, 60)]);

                    // Paths, gradients, hatches, textures
                    using var path = new GraphicsPath();
                    path.AddRectangle(new Rectangle(40, 40, 25, 20));
                    path.AddEllipse(new Rectangle(45, 45, 15, 10));
                    using var gradBrush = new LinearGradientBrush(
                        new Rectangle(40, 40, 25, 20),
                        Color.Red,
                        Color.Blue,
                        LinearGradientMode.Horizontal);
                    g.FillPath(gradBrush, path);

                    using var hatchBrush = new HatchBrush(HatchStyle.Cross, Color.Green, Color.Yellow);
                    g.FillRectangle(hatchBrush, 70, 40, 25, 20);

                    using var texBmp = new Bitmap(8, 8);
                    using (Graphics tg = Graphics.FromImage(texBmp))
                    {
                        tg.Clear(Color.Orange);
                    }

                    using var texBrush = new TextureBrush(texBmp);
                    g.FillEllipse(texBrush, 100, 40, 25, 20);

                    // Image draw
                    g.DrawImage(texBmp, 130, 40, 16, 16);

                    // Save/Restore, transforms, clips, text
                    GraphicsState state = g.Save();
                    g.SetClip(new Rectangle(5, 70, 150, 40));
                    g.TranslateTransform(10f, 75f);
                    g.RotateTransform(5f);
                    g.ScaleTransform(1.1f, 1.1f);
                    using var font = new Font("Arial", 10f);
                    g.DrawString("Hello EMF", font, Brushes.Black, 0f, 0f);
                    g.Restore(state);
                    g.ResetClip();
                }

                MetafileHeader header = metafile.GetMetafileHeader();
                Assert.Equal(MetafileType.EmfPlusDual, header.Type);
                Assert.True(header.IsEmfPlusDual());
                Assert.True(header.IsEmfPlus());
                Assert.True(header.IsEmfOrEmfPlus());
                Assert.True(header.IsDisplay());
                Assert.False(header.IsWmf());
                Assert.True(header.MetafileSize > 0);
            }
        }
        finally
        {
            refG.ReleaseHdc(hdc);
            refG.Dispose();
            refBmp.Dispose();
        }

        Assert.True(stream.Length > 0);
        stream.Position = 0;

        // Verify GetMetafileHeader(Stream) preserves stream position
        MetafileHeader streamHeader = Metafile.GetMetafileHeader(stream);
        Assert.Equal(0, stream.Position);
        Assert.True(streamHeader.IsEmf());
        Assert.Equal(160, streamHeader.Bounds.Width);
        Assert.Equal(120, streamHeader.Bounds.Height);

        // Reload and play back via DrawImage and EnumerateMetafile
        using var loaded = new Metafile(stream);
        Assert.Equal(ImageFormat.Emf, loaded.RawFormat);
        Assert.Equal(160, loaded.Width);
        Assert.Equal(120, loaded.Height);
        Assert.True(loaded.PhysicalDimension.Width > 0f);
        Assert.True(loaded.PhysicalDimension.Height > 0f);

        using var target = new Bitmap(160, 120);
        using (Graphics tg = Graphics.FromImage(target))
        {
            tg.Clear(Color.Magenta);
            tg.DrawImage(loaded, new Rectangle(0, 0, 160, 120));
        }

        // White background from recorded metafile should have overwritten Magenta
        Color pixel = target.GetPixel(2, 2);
        Assert.Equal(255, pixel.R);
        Assert.Equal(255, pixel.G);
        Assert.Equal(255, pixel.B);

        // EnumerateMetafile and play records back
        var recordTypes = new List<EmfPlusRecordType>();
        using var enumTarget = new Bitmap(160, 120);
        using (Graphics eg = Graphics.FromImage(enumTarget))
        {
            eg.Clear(Color.Magenta);
            eg.EnumerateMetafile(
                loaded,
                new Rectangle(0, 0, 160, 120),
                (recordType, flags, dataSize, data, callbackData) =>
                {
                    recordTypes.Add(recordType);
                    byte[]? managed = null;
                    if (dataSize > 0 && data != IntPtr.Zero)
                    {
                        managed = new byte[dataSize];
                        Marshal.Copy(data, managed, 0, dataSize);
                    }

                    loaded.PlayRecord(recordType, flags, dataSize, managed);
                    return true;
                });
        }

        Assert.Contains(EmfPlusRecordType.EmfHeader, recordTypes);
        Assert.Contains(EmfPlusRecordType.EmfGdiComment, recordTypes);
        Assert.Contains(EmfPlusRecordType.EmfStretchDIBits, recordTypes);
        Assert.Contains(EmfPlusRecordType.EmfEof, recordTypes);
        Color enumPixel = enumTarget.GetPixel(2, 2);
        Assert.Equal(255, enumPixel.R);
        Assert.Equal(255, enumPixel.G);
        Assert.Equal(255, enumPixel.B);
    }

    [Fact]
    public void EnumerateMetafile_ParallelogramAndEarlyStop_StopsEnumerating()
    {
        using var stream = new MemoryStream();
        IntPtr hdc = GetReferenceHdc(out Bitmap refBmp, out Graphics refG);
        try
        {
            using var mf = new Metafile(stream, hdc, new Rectangle(0, 0, 40, 30), MetafileFrameUnit.Pixel);
            using Graphics g = Graphics.FromImage(mf);
            g.Clear(Color.CornflowerBlue);
        }
        finally
        {
            refG.ReleaseHdc(hdc);
            refG.Dispose();
            refBmp.Dispose();
        }

        stream.Position = 0;
        using var loaded = new Metafile(stream);
        int count = 0;
        using var dest = new Bitmap(60, 60);
        using Graphics dg = Graphics.FromImage(dest);
        using var attrs = new ImageAttributes();
        dg.EnumerateMetafile(
            loaded,
            [new PointF(0f, 0f), new PointF(40f, 0f), new PointF(0f, 30f)],
            new RectangleF(0f, 0f, 40f, 30f),
            GraphicsUnit.Pixel,
            (_, _, _, _, _) =>
            {
                count++;
                return false;
            },
            IntPtr.Zero,
            attrs);

        Assert.Equal(1, count);
    }

    [Fact]
    public void RecordToFile_AndReloadFromFile_WorksAndCleansUp()
    {
        string tempPath = Path.Combine(Path.GetTempPath(), $"metafile_test_{Guid.NewGuid():N}.emf");
        IntPtr hdc = GetReferenceHdc(out Bitmap refBmp, out Graphics refG);
        try
        {
            using (var mf = new Metafile(tempPath, hdc, new Rectangle(0, 0, 50, 40), MetafileFrameUnit.Pixel, EmfType.EmfOnly, "FileDesc"))
            {
                using Graphics g = Graphics.FromImage(mf);
                g.Clear(Color.LightGreen);
                g.FillRectangle(Brushes.Red, 5, 5, 20, 20);
            }

            Assert.True(File.Exists(tempPath));
            MetafileHeader fileHeader = Metafile.GetMetafileHeader(tempPath);
            Assert.Equal(50, fileHeader.Bounds.Width);
            Assert.Equal(40, fileHeader.Bounds.Height);

            using var loaded = new Metafile(tempPath);
            Assert.Equal(50, loaded.Width);
            Assert.Equal(40, loaded.Height);
            Assert.Equal(ImageFormat.Emf, loaded.RawFormat);
        }
        finally
        {
            refG.ReleaseHdc(hdc);
            refG.Dispose();
            refBmp.Dispose();
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
    }

    [Theory]
    [InlineData(MetafileFrameUnit.Pixel)]
    [InlineData(MetafileFrameUnit.Point)]
    [InlineData(MetafileFrameUnit.Inch)]
    [InlineData(MetafileFrameUnit.Document)]
    [InlineData(MetafileFrameUnit.Millimeter)]
    [InlineData(MetafileFrameUnit.GdiCompatible)]
    public void RecordingConstructors_AllFrameUnitsAndEmfTypes_CreateValidDimensions(MetafileFrameUnit unit)
    {
        IntPtr hdc = GetReferenceHdc(out Bitmap refBmp, out Graphics refG);
        try
        {
            using var mf = new Metafile(hdc, new RectangleF(0f, 0f, 100f, 100f), unit, EmfType.EmfPlusOnly, "UnitTest");
            Assert.True(mf.Width >= 1);
            Assert.True(mf.Height >= 1);
            Assert.True(mf.GetMetafileHeader().IsEmfPlusOnly());
        }
        finally
        {
            refG.ReleaseHdc(hdc);
            refG.Dispose();
            refBmp.Dispose();
        }
    }

    [Fact]
    public void RecordingConstructors_AllOverloads_InitializeCorrectly()
    {
        string tempPath = Path.Combine(Path.GetTempPath(), $"metafile_overloads_{Guid.NewGuid():N}.emf");
        IntPtr hdc = GetReferenceHdc(out Bitmap refBmp, out Graphics refG);
        try
        {
            using var m1 = new Metafile(hdc, new Rectangle(0, 0, 20, 20));
            using var m2 = new Metafile(hdc, EmfType.EmfOnly);
            using var m3 = new Metafile(hdc, EmfType.EmfPlusDual, "desc");
            using var m4 = new Metafile(hdc, new RectangleF(0f, 0f, 20f, 20f));
            using var m5 = new Metafile(hdc, new RectangleF(0f, 0f, 20f, 20f), MetafileFrameUnit.Pixel);
            using var m6 = new Metafile(hdc, new RectangleF(0f, 0f, 20f, 20f), MetafileFrameUnit.Pixel, EmfType.EmfPlusOnly);
            using var m7 = new Metafile(hdc, new Rectangle(0, 0, 20, 20), MetafileFrameUnit.Pixel);
            using var m8 = new Metafile(hdc, new Rectangle(0, 0, 20, 20), MetafileFrameUnit.Pixel, EmfType.EmfOnly);
            using var m9 = new Metafile(hdc, new Rectangle(0, 0, 20, 20), MetafileFrameUnit.Pixel, EmfType.EmfOnly, "desc");

            Assert.Equal(512, m2.Width);
            Assert.Equal(512, m3.Height);
            Assert.Equal(20, m5.Width);
            Assert.Equal(20, m9.Height);

            using var s1 = new MemoryStream();
            using var ms1 = new Metafile(s1, hdc);
            using var ms2 = new Metafile(s1, hdc, EmfType.EmfOnly);
            using var ms3 = new Metafile(s1, hdc, EmfType.EmfOnly, "d");
            using var ms4 = new Metafile(s1, hdc, new RectangleF(0f, 0f, 16f, 16f));
            using var ms5 = new Metafile(s1, hdc, new RectangleF(0f, 0f, 16f, 16f), MetafileFrameUnit.Pixel);
            using var ms6 = new Metafile(s1, hdc, new RectangleF(0f, 0f, 16f, 16f), MetafileFrameUnit.Pixel, EmfType.EmfPlusOnly);
            using var ms7 = new Metafile(s1, hdc, new Rectangle(0, 0, 16, 16));
            using var ms8 = new Metafile(s1, hdc, new Rectangle(0, 0, 16, 16), MetafileFrameUnit.Pixel);
            using var ms9 = new Metafile(s1, hdc, new Rectangle(0, 0, 16, 16), MetafileFrameUnit.Pixel, EmfType.EmfOnly);
            using var ms10 = new Metafile(s1, hdc, new Rectangle(0, 0, 16, 16), MetafileFrameUnit.Pixel, EmfType.EmfOnly, "d");
            Assert.Equal(16, ms10.Width);

            using var f1 = new Metafile(tempPath, hdc);
            using var f2 = new Metafile(tempPath, hdc, EmfType.EmfOnly);
            using var f3 = new Metafile(tempPath, hdc, EmfType.EmfOnly, "d");
            using var f4 = new Metafile(tempPath, hdc, new RectangleF(0f, 0f, 12f, 12f));
            using var f5 = new Metafile(tempPath, hdc, new RectangleF(0f, 0f, 12f, 12f), MetafileFrameUnit.Pixel);
            using var f6 = new Metafile(tempPath, hdc, new RectangleF(0f, 0f, 12f, 12f), MetafileFrameUnit.Pixel, EmfType.EmfOnly);
            using var f7 = new Metafile(tempPath, hdc, new RectangleF(0f, 0f, 12f, 12f), MetafileFrameUnit.Pixel, "desc");
            using var f8 = new Metafile(tempPath, hdc, new Rectangle(0, 0, 12, 12));
            using var f9 = new Metafile(tempPath, hdc, new Rectangle(0, 0, 12, 12), MetafileFrameUnit.Pixel);
            using var f10 = new Metafile(tempPath, hdc, new Rectangle(0, 0, 12, 12), MetafileFrameUnit.Pixel, EmfType.EmfOnly);
            using var f11 = new Metafile(tempPath, hdc, new Rectangle(0, 0, 12, 12), MetafileFrameUnit.Pixel, "desc");
            Assert.Equal(12, f11.Width);
        }
        finally
        {
            refG.ReleaseHdc(hdc);
            refG.Dispose();
            refBmp.Dispose();
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
    }

    [Fact]
    public void GetHenhmetafile_AndHandleConstructors_RoundTripEmf()
    {
        IntPtr hdc = GetReferenceHdc(out Bitmap refBmp, out Graphics refG);
        try
        {
            using var source = new Metafile(hdc, new Rectangle(0, 0, 32, 24), MetafileFrameUnit.Pixel);
            using (Graphics g = Graphics.FromImage(source))
            {
                g.Clear(Color.Coral);
            }

            IntPtr handle = source.GetHenhmetafile();
            Assert.NotEqual(IntPtr.Zero, handle);
            Assert.Equal(handle, source.GetHenhmetafile());

            MetafileHeader hdr = Metafile.GetMetafileHeader(handle);
            Assert.Equal(32, hdr.Bounds.Width);
            Assert.Equal(24, hdr.Bounds.Height);

            using var fromHandle = new Metafile(handle, deleteEmf: true);
            Assert.Equal(32, fromHandle.Width);
            Assert.Equal(24, fromHandle.Height);
        }
        finally
        {
            refG.ReleaseHdc(hdc);
            refG.Dispose();
            refBmp.Dispose();
        }
    }

    [Fact]
    public void HandleConstructors_ZeroHandles_CreateFallbackMetafiles()
    {
        var wmfHeader = new WmfPlaceableFileHeader
        {
            BboxLeft = 0,
            BboxTop = 0,
            BboxRight = 64,
            BboxBottom = 48,
            Inch = 96,
        };

        using var fromZeroWmf = new Metafile(IntPtr.Zero, wmfHeader);
        Assert.Equal(64, fromZeroWmf.Width);
        Assert.Equal(48, fromZeroWmf.Height);
        Assert.True(fromZeroWmf.GetMetafileHeader().IsWmfPlaceable());

        using var fromZeroWmfDelete = new Metafile(IntPtr.Zero, wmfHeader, deleteWmf: true);
        Assert.Equal(64, fromZeroWmfDelete.Width);

        using var fromZeroEmf = new Metafile(IntPtr.Zero, deleteEmf: false);
        Assert.Equal(1, fromZeroEmf.Width);
        Assert.True(fromZeroEmf.GetMetafileHeader().IsEmf());

        MetafileHeader hdrWmf = Metafile.GetMetafileHeader(IntPtr.Zero, wmfHeader);
        Assert.Equal(new Rectangle(0, 0, 64, 48), hdrWmf.Bounds);

        MetafileHeader hdrEmf = Metafile.GetMetafileHeader(IntPtr.Zero);
        Assert.True(hdrEmf.IsEmf());
    }

    [Fact]
    public void LoadPlaceableWmfStream_SetsWmfFormatAndHeader()
    {
        byte[] wmf = BuildPlaceableWmfBytes(40, 30);
        using var ms = new MemoryStream(wmf);
        using var mf = new Metafile(ms);

        Assert.Equal(ImageFormat.Wmf, mf.RawFormat);
        Assert.Equal(40, mf.Width);
        Assert.Equal(30, mf.Height);
        Assert.True(mf.GetMetafileHeader().IsWmf());
        Assert.True(mf.GetMetafileHeader().IsWmfPlaceable());
    }

    [Fact]
    public void PlayRecord_Standalone_RendersDirectlyToBackingBitmap()
    {
        IntPtr hdc = GetReferenceHdc(out Bitmap refBmp, out Graphics refG);
        try
        {
            using var mf = new Metafile(hdc, new Rectangle(0, 0, 40, 40), MetafileFrameUnit.Pixel);
            // Create a solid red brush (ihBrush = 1, style = 0, color = RGB(255,0,0))
            byte[] createBrush = new byte[16];
            BinaryPrimitives.WriteUInt32LittleEndian(createBrush.AsSpan(0, 4), 1u);
            BinaryPrimitives.WriteUInt32LittleEndian(createBrush.AsSpan(4, 4), 0u);
            createBrush[8] = 255;
            createBrush[9] = 0;
            createBrush[10] = 0;

            byte[] selectBrush = new byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(selectBrush, 1u);

            byte[] rectPayload = new byte[16];
            BinaryPrimitives.WriteInt32LittleEndian(rectPayload.AsSpan(0, 4), 0);
            BinaryPrimitives.WriteInt32LittleEndian(rectPayload.AsSpan(4, 4), 0);
            BinaryPrimitives.WriteInt32LittleEndian(rectPayload.AsSpan(8, 4), 40);
            BinaryPrimitives.WriteInt32LittleEndian(rectPayload.AsSpan(12, 4), 40);

            mf.PlayRecord(EmfPlusRecordType.EmfCreateBrushIndirect, 0, createBrush.Length, createBrush);
            mf.PlayRecord(EmfPlusRecordType.EmfSelectObject, 0, selectBrush.Length, selectBrush);
            mf.PlayRecord(EmfPlusRecordType.EmfRectangle, 0, rectPayload.Length, rectPayload);

            using var dest = new Bitmap(40, 40);
            using (Graphics g = Graphics.FromImage(dest))
            {
                g.DrawImage(mf, 0, 0);
            }

            Color c = dest.GetPixel(20, 20);
            Assert.True(c.R > 200 || c.A > 0);
        }
        finally
        {
            refG.ReleaseHdc(hdc);
            refG.Dispose();
            refBmp.Dispose();
        }
    }

    [Fact]
    public void Clone_CreatesIndependentCopy()
    {
        IntPtr hdc = GetReferenceHdc(out Bitmap refBmp, out Graphics refG);
        try
        {
            using var mf = new Metafile(hdc, new Rectangle(0, 0, 24, 18), MetafileFrameUnit.Pixel);
            using (Graphics g = Graphics.FromImage(mf))
            {
                g.Clear(Color.Teal);
            }

            using var clone = Assert.IsType<Metafile>(mf.Clone());
            Assert.NotSame(mf, clone);
            Assert.Equal(mf.Width, clone.Width);
            Assert.Equal(mf.Height, clone.Height);
        }
        finally
        {
            refG.ReleaseHdc(hdc);
            refG.Dispose();
            refBmp.Dispose();
        }
    }

    [Fact]
    public void NullArguments_ThrowArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => new Metafile((string)null!));
        Assert.Throws<ArgumentNullException>(() => new Metafile((Stream)null!));
        Assert.Throws<ArgumentNullException>(() => Metafile.GetMetafileHeader((string)null!));
        Assert.Throws<ArgumentNullException>(() => Metafile.GetMetafileHeader((Stream)null!));
        Assert.Throws<ArgumentNullException>(() => new Metafile((string)null!, IntPtr.Zero));
        Assert.Throws<ArgumentNullException>(() => new Metafile((Stream)null!, IntPtr.Zero));
    }

    [Fact]
    public void ISerializable_GetObjectDataAndConstructor_RoundTripAndValidate()
    {
        ConstructorInfo? ctor = typeof(Metafile).GetConstructor(
            BindingFlags.Instance | BindingFlags.NonPublic,
            null,
            [typeof(SerializationInfo), typeof(StreamingContext)],
            null);
        Assert.NotNull(ctor);

        IntPtr hdc = GetReferenceHdc(out Bitmap refBmp, out Graphics refG);
        try
        {
            using var original = new Metafile(hdc, new Rectangle(0, 0, 28, 22), MetafileFrameUnit.Pixel);
            using (Graphics g = Graphics.FromImage(original))
            {
                g.Clear(Color.SteelBlue);
            }

            ISerializable serializable = original;
            Assert.Throws<ArgumentNullException>(() => serializable.GetObjectData(null!, default));

#pragma warning disable SYSLIB0050 // Testing ISerializable binary compatibility contract
            var info = new SerializationInfo(typeof(Metafile), new FormatterConverter());
            serializable.GetObjectData(info, default);

            using var restored = (Metafile)ctor.Invoke([info, default(StreamingContext)]);
            Assert.Equal(28, restored.Width);
            Assert.Equal(22, restored.Height);

            var emptyInfo = new SerializationInfo(typeof(Metafile), new FormatterConverter());
            emptyInfo.AddValue("Data", Array.Empty<byte>(), typeof(byte[]));
            TargetInvocationException emptyEx = Assert.Throws<TargetInvocationException>(() => ctor.Invoke([emptyInfo, default(StreamingContext)]));
            Assert.IsType<SerializationException>(emptyEx.InnerException);
#pragma warning restore SYSLIB0050
        }
        finally
        {
            refG.ReleaseHdc(hdc);
            refG.Dispose();
            refBmp.Dispose();
        }
    }

    [Fact]
    public void WmfAndEmfHandleConstructors_HandleSyntheticAndUnrecognizedHandles()
    {
        var placeableHeader = new WmfPlaceableFileHeader
        {
            BboxLeft = 0,
            BboxTop = 0,
            BboxRight = 24,
            BboxBottom = 18,
            Inch = 96,
        };

        // Zero / unrecognized handles initialize safe fallback backing bitmaps.
        using var zeroWmf = new Metafile(IntPtr.Zero, placeableHeader);
        Assert.Equal(24, zeroWmf.Width);
        Assert.Equal(18, zeroWmf.Height);

        using var nullHdrWmf = new Metafile(IntPtr.Zero, null!, deleteWmf: true);
        Assert.Equal(1, nullHdrWmf.Width);
        Assert.Equal(1, nullHdrWmf.Height);

        using var zeroEmf = new Metafile(IntPtr.Zero, deleteEmf: false);
        Assert.Equal(1, zeroEmf.Width);
        Assert.Equal(1, zeroEmf.Height);

        // Synthetic WMF handle round-trips through TryReadWmfHandleBytes and DeleteNativeWmf.
        byte[] wmfBytes =
        [
            0x01, 0x00, 0x09, 0x00, 0x00, 0x03, 0x0C, 0x00, 0x00, 0x00,
            0x00, 0x00, 0x03, 0x00, 0x00, 0x00, 0x00, 0x00,
            0x03, 0x00, 0x00, 0x00, 0x00, 0x00,
        ];
        nint syntheticWmf = MetafileRecordEngine.RegisterEnhMetafileBytes(wmfBytes);
        using var loadedWmf = new Metafile(syntheticWmf, placeableHeader, deleteWmf: true);
        Assert.Equal(24, loadedWmf.Width);
        Assert.Equal(18, loadedWmf.Height);
    }
}
