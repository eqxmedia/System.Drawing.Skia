#if !BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !WINDOWS && !MACOS
using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace System.Drawing.Internals;

/// <summary>
/// Pure <c>libxcb.so.1</c> X11/Xwayland screen capture fallback for minimal Linux distributions
/// and FreeBSD environments where <c>libxcb</c> is installed without legacy <c>libX11.so.6</c>.
/// <c>libxcb.so.1</c> has maintained a frozen binary ABI across Linux and BSD distributions since 2006.
/// </summary>
internal static unsafe class XcbScreenCapture
{
    private const byte XcbImageFormatZPixmap = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct XcbScreen
    {
        public uint Root;
        public uint DefaultColormap;
        public uint WhitePixel;
        public uint BlackPixel;
        public uint CurrentInputMasks;
        public ushort WidthInPixels;
        public ushort HeightInPixels;
        public ushort WidthInMillimeters;
        public ushort HeightInMillimeters;
        public ushort MinInstalledMaps;
        public ushort MaxInstalledMaps;
        public uint RootVisual;
        public byte BackingStores;
        public byte SaveUnders;
        public byte RootDepth;
        public byte AllowedDepthsLen;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XcbScreenIterator
    {
        public XcbScreen* Data;
        public int Rem;
        public int Index;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XcbGetImageCookie
    {
        public uint Sequence;
    }

    public static bool TryCapture(int sourceX, int sourceY, int width, int height, out SKBitmap? captured)
    {
        captured = null;
        ReadOnlySpan<string> candidates =
        [
            "libxcb.so.1",
            "libxcb.so.1.1.0",
            "libxcb.so",
        ];

        if (!UnixNativeLibraryResolver.TryLoadFirst(candidates, out nint xcb))
        {
            return false;
        }

        if (!NativeLibrary.TryGetExport(xcb, "xcb_connect", out nint pConnect)
            || !NativeLibrary.TryGetExport(xcb, "xcb_connection_has_error", out nint pHasError)
            || !NativeLibrary.TryGetExport(xcb, "xcb_get_setup", out nint pGetSetup)
            || !NativeLibrary.TryGetExport(xcb, "xcb_setup_roots_iterator", out nint pRootsIter)
            || !NativeLibrary.TryGetExport(xcb, "xcb_get_image", out nint pGetImage)
            || !NativeLibrary.TryGetExport(xcb, "xcb_get_image_reply", out nint pGetImageReply)
            || !NativeLibrary.TryGetExport(xcb, "xcb_get_image_data", out nint pGetImageData)
            || !NativeLibrary.TryGetExport(xcb, "xcb_get_image_data_length", out nint pGetImageDataLen)
            || !NativeLibrary.TryGetExport(xcb, "xcb_disconnect", out nint pDisconnect))
        {
            return false;
        }

        var xcbConnect = (delegate* unmanaged[Cdecl]<nint, int*, nint>)pConnect;
        var xcbHasError = (delegate* unmanaged[Cdecl]<nint, int>)pHasError;
        var xcbGetSetup = (delegate* unmanaged[Cdecl]<nint, nint>)pGetSetup;
        var xcbRootsIter = (delegate* unmanaged[Cdecl]<nint, XcbScreenIterator>)pRootsIter;
        var xcbGetImage = (delegate* unmanaged[Cdecl]<nint, byte, uint, short, short, ushort, ushort, uint, XcbGetImageCookie>)pGetImage;
        var xcbGetImageReply = (delegate* unmanaged[Cdecl]<nint, XcbGetImageCookie, nint*, nint>)pGetImageReply;
        var xcbGetImageData = (delegate* unmanaged[Cdecl]<nint, byte*>)pGetImageData;
        var xcbGetImageDataLen = (delegate* unmanaged[Cdecl]<nint, int>)pGetImageDataLen;
        var xcbDisconnect = (delegate* unmanaged[Cdecl]<nint, void>)pDisconnect;

        UnixNativeLibraryResolver.TryGetCFunction("free", out nint pFree);
        var cFree = pFree != 0 ? (delegate* unmanaged[Cdecl]<nint, void>)pFree : null;

        int preferredScreen = 0;
        nint conn = xcbConnect(0, &preferredScreen);
        if (conn == 0)
        {
            return false;
        }

        try
        {
            if (xcbHasError(conn) != 0)
            {
                return false;
            }

            nint setup = xcbGetSetup(conn);
            if (setup == 0)
            {
                return false;
            }

            // xcb_setup_t byte 12 in X11 protocol setup header is image_byte_order (0 = LSBFirst, 1 = MSBFirst).
            byte imageByteOrder = *((byte*)setup + 12);

            XcbScreenIterator iter = xcbRootsIter(setup);
            if (iter.Rem <= 0 || iter.Data is null)
            {
                return false;
            }

            XcbScreen* screen = iter.Data;
            short sx = (short)Math.Clamp(sourceX, short.MinValue, short.MaxValue);
            short sy = (short)Math.Clamp(sourceY, short.MinValue, short.MaxValue);
            ushort uw = (ushort)Math.Clamp(width, 1, ushort.MaxValue);
            ushort uh = (ushort)Math.Clamp(height, 1, ushort.MaxValue);

            XcbGetImageCookie cookie = xcbGetImage(conn, XcbImageFormatZPixmap, screen->Root, sx, sy, uw, uh, uint.MaxValue);
            nint genericError = 0;
            nint reply = xcbGetImageReply(conn, cookie, &genericError);
            if (genericError != 0)
            {
                if (cFree is not null)
                {
                    cFree(genericError);
                }

                if (reply != 0 && cFree is not null)
                {
                    cFree(reply);
                }

                return false;
            }

            if (reply == 0)
            {
                return false;
            }

            try
            {
                // xcb_get_image_reply_t byte 1 is depth.
                byte depth = *((byte*)reply + 1);
                byte* data = xcbGetImageData(reply);
                int dataLen = xcbGetImageDataLen(reply);
                if (data is null || dataLen <= 0)
                {
                    return false;
                }

                var bitmap = new SKBitmap(uw, uh, SKColorType.Bgra8888, SKAlphaType.Opaque);
                uint* dst = (uint*)bitmap.GetPixels();
                int pixelCount = uw * uh;
                bool bigEndian = imageByteOrder == 1;

                if (depth >= 24 && dataLen >= pixelCount * 4)
                {
                    uint* src32 = (uint*)data;
                    for (int i = 0; i < pixelCount; i++)
                    {
                        uint raw = bigEndian
                            ? BinaryPrimitives.ReadUInt32BigEndian(new ReadOnlySpan<byte>(data + (i * 4), 4))
                            : src32[i];
                        dst[i] = 0xFF00_0000u | (raw & 0x00FF_FFFFu);
                    }
                }
                else if (depth == 16 && dataLen >= pixelCount * 2)
                {
                    for (int i = 0; i < pixelCount; i++)
                    {
                        ushort raw16 = bigEndian
                            ? BinaryPrimitives.ReadUInt16BigEndian(new ReadOnlySpan<byte>(data + (i * 2), 2))
                            : *((ushort*)(data + (i * 2)));
                        uint r = (uint)((raw16 >> 11) & 0x1F);
                        uint g = (uint)((raw16 >> 5) & 0x3F);
                        uint b = (uint)(raw16 & 0x1F);
                        r = (r * 255u + 15u) / 31u;
                        g = (g * 255u + 31u) / 63u;
                        b = (b * 255u + 15u) / 31u;
                        dst[i] = 0xFF00_0000u | (r << 16) | (g << 8) | b;
                    }
                }
                else
                {
                    bitmap.Dispose();
                    return false;
                }

                captured = bitmap;
                return true;
            }
            finally
            {
                if (cFree is not null)
                {
                    cFree(reply);
                }
            }
        }
        finally
        {
            xcbDisconnect(conn);
        }
    }

    internal static uint PackTrueColorPixel(nuint pixel, nuint redMask, nuint greenMask, nuint blueMask)
    {
        if (redMask == 0x00FF_0000u && greenMask == 0x0000_FF00u && blueMask == 0x0000_00FFu)
        {
            return 0xFF00_0000u | (uint)(pixel & 0x00FF_FFFFu);
        }

        if (redMask == 0 || greenMask == 0 || blueMask == 0)
        {
            return 0xFF00_0000u | (uint)(pixel & 0x00FF_FFFFu);
        }

        uint r = ExtractMaskedChannel(pixel, redMask);
        uint g = ExtractMaskedChannel(pixel, greenMask);
        uint b = ExtractMaskedChannel(pixel, blueMask);
        return 0xFF00_0000u | (r << 16) | (g << 8) | b;
    }

    private static uint ExtractMaskedChannel(nuint pixel, nuint mask)
    {
        ulong masked = (ulong)(pixel & mask);
        int shift = BitOperations.TrailingZeroCount((ulong)mask);
        ulong maxVal = (ulong)mask >> shift;
        if (maxVal == 0)
        {
            return 0;
        }

        ulong value = masked >> shift;
        return maxVal == 255ul ? (uint)value : (uint)((value * 255ul + (maxVal >> 1)) / maxVal);
    }
}
#endif
