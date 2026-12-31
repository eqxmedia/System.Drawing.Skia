using System.Drawing.Imaging;
using System.Drawing.Internals;
using System.Runtime.InteropServices;
using SkiaSharp;
using Xunit;

namespace System.Drawing.Skia.Tests.Internals;

public sealed class BitmapPixelLockHelperTests
{
    [Fact]
    public void LockBits_Format32bppArgb_ReadOnly_UnpremultipliesTranslucentAndZeroCopiesOpaque()
    {
        using var opaqueBmp = new Bitmap(4, 2, PixelFormat.Format32bppArgb);
        opaqueBmp.SetPixel(0, 0, Color.FromArgb(255, 180, 90, 45));
        opaqueBmp.SetPixel(1, 0, Color.Transparent);

        BitmapData opaqueLock = opaqueBmp.LockBits(new Rectangle(0, 0, 4, 2), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var px = new byte[4];
            Marshal.Copy(opaqueLock.Scan0, px, 0, 4);
            Assert.Equal(45, px[0]);
            Assert.Equal(90, px[1]);
            Assert.Equal(180, px[2]);
            Assert.Equal(255, px[3]);
        }
        finally
        {
            opaqueBmp.UnlockBits(opaqueLock);
        }

        using var transBmp = new Bitmap(4, 2, PixelFormat.Format32bppArgb);
        transBmp.SetPixel(0, 0, Color.FromArgb(64, 200, 100, 52));

        BitmapData transLock = transBmp.LockBits(new Rectangle(0, 0, 4, 2), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var px = new byte[4];
            Marshal.Copy(transLock.Scan0, px, 0, 4);
            Assert.Equal(64, px[3]);
            Assert.InRange(px[2], (byte)196, (byte)204);
            Assert.InRange(px[1], (byte)96, (byte)104);
            Assert.InRange(px[0], (byte)48, (byte)56);
        }
        finally
        {
            transBmp.UnlockBits(transLock);
        }

        // Underlying premultiplied bitmap must remain uncorrupted after ReadOnly lock.
        Color preserved = transBmp.GetPixel(0, 0);
        Assert.Equal(64, preserved.A);
        Assert.InRange(preserved.R, (byte)196, (byte)204);
    }

    [Fact]
    public void LockBits_Format32bppArgb_ReadWriteAndWriteOnly_PremultipliesAndZerosTransparentRgb()
    {
        using var bmp = new Bitmap(4, 2, PixelFormat.Format32bppArgb);
        bmp.SetPixel(0, 0, Color.FromArgb(64, 200, 100, 52));

        BitmapData rwData = bmp.LockBits(new Rectangle(0, 0, 4, 2), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        try
        {
            var existing = new byte[4];
            Marshal.Copy(rwData.Scan0, existing, 0, 4);
            Assert.Equal(64, existing[3]);
            Assert.InRange(existing[2], (byte)196, (byte)204);

            // Write straight-alpha color (R=100, G=255, B=50, A=64) at (1,0) and dirty transparent (255,255,255,0) at (2,0).
            Marshal.Copy(new byte[] { 50, 255, 100, 64, 255, 255, 255, 0 }, 0, rwData.Scan0 + 4, 8);
        }
        finally
        {
            bmp.UnlockBits(rwData);
        }

        // Verify raw premultiplied storage via Format32bppPArgb lock.
        BitmapData premulCheck = bmp.LockBits(new Rectangle(0, 0, 4, 2), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
        try
        {
            var raw = new byte[12];
            Marshal.Copy(premulCheck.Scan0, raw, 0, 12);
            // Pixel (1,0): premultiplied G must be 64 (not 255!).
            Assert.Equal(64, raw[5]);
            Assert.Equal(64, raw[7]);
            // Pixel (2,0): A == 0 must zero premultiplied RGB channels.
            Assert.Equal(0, raw[8]);
            Assert.Equal(0, raw[9]);
            Assert.Equal(0, raw[10]);
            Assert.Equal(0, raw[11]);
        }
        finally
        {
            bmp.UnlockBits(premulCheck);
        }

        // WriteOnly lock path.
        BitmapData woData = bmp.LockBits(new Rectangle(0, 1, 2, 1), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            Marshal.Copy(new byte[] { 40, 120, 240, 128, 10, 20, 30, 255 }, 0, woData.Scan0, 8);
        }
        finally
        {
            bmp.UnlockBits(woData);
        }

        Color c0 = bmp.GetPixel(0, 1);
        Assert.Equal(128, c0.A);
        Assert.InRange(c0.R, (byte)238, (byte)242);
        Assert.Equal(Color.FromArgb(255, 30, 20, 10).ToArgb(), bmp.GetPixel(1, 1).ToArgb());
    }

    [Fact]
    public void LockBits_Format32bppRgbAndFormat24bppRgb_RoundTripCorrectly()
    {
        using var bmp = new Bitmap(3, 2, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.FromArgb(255, 10, 20, 30));
        }

        // Opaque ReadOnly Format32bppRgb fast path.
        BitmapData roOpaque = bmp.LockBits(new Rectangle(0, 0, 3, 2), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
        bmp.UnlockBits(roOpaque);

        // Translucent ReadOnly Format32bppRgb staging path.
        bmp.SetPixel(0, 0, Color.FromArgb(128, 200, 100, 50));
        BitmapData roTrans = bmp.LockBits(new Rectangle(0, 0, 3, 2), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
        try
        {
            var px = new byte[4];
            Marshal.Copy(roTrans.Scan0, px, 0, 4);
            Assert.Equal(255, px[3]);
            Assert.InRange(px[2], (byte)198, (byte)202);
        }
        finally
        {
            bmp.UnlockBits(roTrans);
        }

        // ReadWrite Format32bppRgb forces alpha to 255 on unlock.
        BitmapData rwRgb32 = bmp.LockBits(new Rectangle(0, 0, 2, 1), ImageLockMode.ReadWrite, PixelFormat.Format32bppRgb);
        try
        {
            Marshal.Copy(new byte[] { 77, 88, 99, 0 }, 0, rwRgb32.Scan0, 4);
        }
        finally
        {
            bmp.UnlockBits(rwRgb32);
        }

        Assert.Equal(Color.FromArgb(255, 99, 88, 77).ToArgb(), bmp.GetPixel(0, 0).ToArgb());

        // Format24bppRgb ReadWrite round-trip (3 pixels wide -> 9 bytes -> 12-byte aligned stride).
        BitmapData rw24 = bmp.LockBits(new Rectangle(0, 0, 3, 2), ImageLockMode.ReadWrite, PixelFormat.Format24bppRgb);
        try
        {
            Assert.Equal(12, rw24.Stride);
            var row = new byte[9];
            Marshal.Copy(rw24.Scan0, row, 0, 9);
            Assert.Equal(77, row[0]);
            Assert.Equal(88, row[1]);
            Assert.Equal(99, row[2]);

            Marshal.Copy(new byte[] { 15, 25, 35 }, 0, rw24.Scan0 + 3, 3);
        }
        finally
        {
            bmp.UnlockBits(rw24);
        }

        Assert.Equal(Color.FromArgb(255, 35, 25, 15).ToArgb(), bmp.GetPixel(1, 0).ToArgb());
    }

    [Fact]
    public void LockBits_UserInputBuffer_AndScan0Constructor_ConvertArgbAndRgb24()
    {
        byte[] initScan = [40, 200, 100, 128, 10, 20, 30, 255];
        GCHandle initHandle = GCHandle.Alloc(initScan, GCHandleType.Pinned);
        try
        {
            using var fromScan = new Bitmap(2, 1, 8, PixelFormat.Format32bppArgb, initHandle.AddrOfPinnedObject());
            Color p0 = fromScan.GetPixel(0, 0);
            Assert.Equal(128, p0.A);
            Assert.InRange(p0.G, (byte)198, (byte)202);

            // UserInputBuffer 32bpp Argb ReadWrite.
            var user32 = new byte[8];
            GCHandle h32 = GCHandle.Alloc(user32, GCHandleType.Pinned);
            try
            {
                var bd32 = new BitmapData
                {
                    Scan0 = h32.AddrOfPinnedObject(),
                    Stride = 8,
                };
                fromScan.LockBits(
                    new Rectangle(0, 0, 2, 1),
                    ImageLockMode.ReadWrite | ImageLockMode.UserInputBuffer,
                    PixelFormat.Format32bppArgb,
                    bd32);
                Assert.Equal(128, user32[3]);
                user32[0] = 60;
                user32[1] = 120;
                user32[2] = 180;
                user32[3] = 255;
                fromScan.UnlockBits(bd32);
            }
            finally
            {
                h32.Free();
            }

            Assert.Equal(Color.FromArgb(255, 180, 120, 60).ToArgb(), fromScan.GetPixel(0, 0).ToArgb());

            // UserInputBuffer 24bpp Rgb ReadWrite.
            var user24 = new byte[8];
            GCHandle h24 = GCHandle.Alloc(user24, GCHandleType.Pinned);
            try
            {
                var bd24 = new BitmapData
                {
                    Scan0 = h24.AddrOfPinnedObject(),
                    Stride = 8,
                };
                fromScan.LockBits(
                    new Rectangle(0, 0, 2, 1),
                    ImageLockMode.ReadWrite | ImageLockMode.UserInputBuffer,
                    PixelFormat.Format24bppRgb,
                    bd24);
                Assert.Equal(60, user24[0]);
                Assert.Equal(120, user24[1]);
                Assert.Equal(180, user24[2]);

                user24[3] = 11;
                user24[4] = 22;
                user24[5] = 33;
                fromScan.UnlockBits(bd24);
            }
            finally
            {
                h24.Free();
            }

            Assert.Equal(Color.FromArgb(255, 33, 22, 11).ToArgb(), fromScan.GetPixel(1, 0).ToArgb());
        }
        finally
        {
            initHandle.Free();
        }
    }

    [Fact]
    public void DirectHelperFallbacks_CoverNonPremulOutOfBoundsAndRgb32UserInput()
    {
        using var bmp = new SKBitmap(new SKImageInfo(4, 2, SKColorType.Bgra8888, SKAlphaType.Premul));
        bmp.Erase(new SKColor(10, 20, 30, 255));

        // Out-of-bounds rectangle falls back to SetDirectPointer.
        BitmapData oob = BitmapPixelLockHelper.Lock(
            bmp,
            new Rectangle(-1, 0, 5, 2),
            ImageLockMode.ReadOnly,
            PixelFormat.Format32bppArgb,
            new BitmapData(),
            out ActiveBitmapLock? oobLock);
        Assert.Null(oobLock);
        Assert.NotEqual(IntPtr.Zero, oob.Scan0);

        // Unhandled indexed format falls back to SetDirectPointer.
        BitmapData indexed = BitmapPixelLockHelper.Lock(
            bmp,
            new Rectangle(0, 0, 2, 2),
            ImageLockMode.ReadOnly,
            PixelFormat.Format8bppIndexed,
            new BitmapData(),
            out ActiveBitmapLock? indexedLock);
        Assert.Null(indexedLock);
        Assert.NotEqual(IntPtr.Zero, indexed.Scan0);

        // CopyScan0ToPremulBitmap non-Format32bppArgb fallback row copy.
        byte[] rawRows = [50, 100, 150, 255, 60, 110, 160, 255];
        GCHandle rawHandle = GCHandle.Alloc(rawRows, GCHandleType.Pinned);
        try
        {
            using var dst = new SKBitmap(new SKImageInfo(2, 1, SKColorType.Bgra8888, SKAlphaType.Premul));
            BitmapPixelLockHelper.CopyScan0ToPremulBitmap(rawHandle.AddrOfPinnedObject(), 8, PixelFormat.Format32bppRgb, dst);
            Assert.Equal(new SKColor(150, 100, 50, 255), dst.GetPixel(0, 0));

            // UserInputBuffer ReadOnly returns null activeLock; WriteOnly with Format32bppRgb forces opaque alpha.
            var readOnlyBd = new BitmapData { Scan0 = rawHandle.AddrOfPinnedObject(), Stride = 8 };
            BitmapPixelLockHelper.Lock(
                dst,
                new Rectangle(0, 0, 2, 1),
                ImageLockMode.ReadOnly | ImageLockMode.UserInputBuffer,
                PixelFormat.Format32bppRgb,
                readOnlyBd,
                out ActiveBitmapLock? roUserLock);
            Assert.Null(roUserLock);

            rawRows[3] = 0;
            var writeRgbBd = new BitmapData { Scan0 = rawHandle.AddrOfPinnedObject(), Stride = 8 };
            BitmapPixelLockHelper.Lock(
                dst,
                new Rectangle(0, 0, 2, 1),
                ImageLockMode.WriteOnly | ImageLockMode.UserInputBuffer,
                PixelFormat.Format32bppRgb,
                writeRgbBd,
                out ActiveBitmapLock? woRgbLock);
            Assert.NotNull(woRgbLock);
            BitmapPixelLockHelper.Unlock(dst, woRgbLock.Value);
            Assert.Equal(255, dst.GetPixel(0, 0).Alpha);

            // UserInputBuffer WriteOnly with Scan0 == IntPtr.Zero is a safe no-op on Unlock.
            var zeroBd = new BitmapData { Scan0 = IntPtr.Zero, Stride = 8 };
            BitmapPixelLockHelper.Lock(
                dst,
                new Rectangle(0, 0, 2, 1),
                ImageLockMode.WriteOnly | ImageLockMode.UserInputBuffer,
                PixelFormat.Format32bppArgb,
                zeroBd,
                out ActiveBitmapLock? zeroLock);
            Assert.NotNull(zeroLock);
            BitmapPixelLockHelper.Unlock(dst, zeroLock.Value);
        }
        finally
        {
            rawHandle.Free();
        }
    }
}
