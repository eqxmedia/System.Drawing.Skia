#if !BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !WINDOWS && !MACOS
using System.Buffers.Binary;
using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace System.Drawing.Internals;

/// <summary>
/// Pure <c>libxcb.so.1</c> X11/Xwayland screen capture fallback for minimal Linux distributions
/// and FreeBSD environments where <c>libxcb</c> is installed without legacy <c>libX11.so.6</c>.
/// <c>libxcb.so.1</c> has maintained a frozen binary ABI across Linux and BSD distributions since 2006.
/// </summary>
internal static class XcbScreenCapture
{
    private const string XcbLibrary = "__sdskia_xcb";
    private const string LibcLibrary = "__sdskia_xcb_libc";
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
        public nint Data;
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
        if (!TryLoadXcb())
        {
            return false;
        }

        bool hasFree = TryResolveLibcFree();
        nint conn = XcbConnect(0, out _);
        if (conn == 0)
        {
            return false;
        }

        try
        {
            return TryCaptureFromConnection(conn, sourceX, sourceY, width, height, hasFree, out captured);
        }
        finally
        {
            XcbDisconnect(conn);
        }
    }

    private static bool TryLoadXcb()
    {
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

        if (!NativeLibrary.TryGetExport(xcb, "xcb_connect", out _)
            || !NativeLibrary.TryGetExport(xcb, "xcb_connection_has_error", out _)
            || !NativeLibrary.TryGetExport(xcb, "xcb_get_setup", out _)
            || !NativeLibrary.TryGetExport(xcb, "xcb_setup_roots_iterator", out _)
            || !NativeLibrary.TryGetExport(xcb, "xcb_get_image", out _)
            || !NativeLibrary.TryGetExport(xcb, "xcb_get_image_reply", out _)
            || !NativeLibrary.TryGetExport(xcb, "xcb_get_image_data", out _)
            || !NativeLibrary.TryGetExport(xcb, "xcb_get_image_data_length", out _)
            || !NativeLibrary.TryGetExport(xcb, "xcb_disconnect", out _))
        {
            return false;
        }

        UnixDllImportResolver.Register(XcbLibrary, xcb);
        return true;
    }

    private static bool TryResolveLibcFree()
    {
        try
        {
            nint mainHandle = NativeLibrary.GetMainProgramHandle();
            if (mainHandle != 0 && NativeLibrary.TryGetExport(mainHandle, "free", out _))
            {
                UnixDllImportResolver.Register(LibcLibrary, mainHandle);
                return true;
            }
        }
        catch (Exception ex)
        {
            // Fall through to explicit libc probing when main program handle lookup is unsupported.
            Debug.WriteLine($"Main program handle lookup for libc free failed: {ex.Message}");
        }

        ReadOnlySpan<string> libcCandidates =
        [
            "libc.so.7",
            "libc.so.6",
            "libc.so",
        ];

        if (UnixNativeLibraryResolver.TryLoadFirst(libcCandidates, out nint libc)
            && NativeLibrary.TryGetExport(libc, "free", out _))
        {
            UnixDllImportResolver.Register(LibcLibrary, libc);
            return true;
        }

        return false;
    }

    private static bool TryCaptureFromConnection(
        nint conn,
        int sourceX,
        int sourceY,
        int width,
        int height,
        bool hasFree,
        out SKBitmap? captured)
    {
        captured = null;
        if (!TryGetRootScreen(conn, out uint rootWindow, out byte imageByteOrder))
        {
            return false;
        }

        short sx = (short)Math.Clamp(sourceX, short.MinValue, short.MaxValue);
        short sy = (short)Math.Clamp(sourceY, short.MinValue, short.MaxValue);
        ushort uw = (ushort)Math.Clamp(width, 1, ushort.MaxValue);
        ushort uh = (ushort)Math.Clamp(height, 1, ushort.MaxValue);

        XcbGetImageCookie cookie = XcbGetImage(conn, XcbImageFormatZPixmap, rootWindow, sx, sy, uw, uh, uint.MaxValue);
        nint reply = XcbGetImageReply(conn, cookie, out nint genericError);
        if (genericError != 0)
        {
            TryFreeNative(genericError, hasFree);
            TryFreeNative(reply, hasFree);
            return false;
        }

        if (reply == 0)
        {
            return false;
        }

        try
        {
            return TryDecodeImageReply(reply, uw, uh, imageByteOrder, out captured);
        }
        finally
        {
            TryFreeNative(reply, hasFree);
        }
    }

    private static bool TryGetRootScreen(nint conn, out uint rootWindow, out byte imageByteOrder)
    {
        rootWindow = 0;
        imageByteOrder = 0;
        if (XcbConnectionHasError(conn) != 0)
        {
            return false;
        }

        nint setup = XcbGetSetup(conn);
        if (setup == 0)
        {
            return false;
        }

        // xcb_setup_t byte 12 in X11 protocol setup header is image_byte_order (0 = LSBFirst, 1 = MSBFirst).
        imageByteOrder = Marshal.ReadByte(setup, 12);
        XcbScreenIterator iter = XcbSetupRootsIterator(setup);
        if (iter.Rem <= 0 || iter.Data == 0)
        {
            return false;
        }

        XcbScreen screen = Marshal.PtrToStructure<XcbScreen>(iter.Data);
        rootWindow = screen.Root;
        return true;
    }

    private static bool TryDecodeImageReply(nint reply, ushort uw, ushort uh, byte imageByteOrder, out SKBitmap? captured)
    {
        captured = null;

        // xcb_get_image_reply_t byte 1 is depth.
        byte depth = Marshal.ReadByte(reply, 1);
        nint data = XcbGetImageData(reply);
        int dataLen = XcbGetImageDataLength(reply);
        if (data == 0 || dataLen <= 0)
        {
            return false;
        }

        int pixelCount = uw * uh;
        bool bigEndian = imageByteOrder == 1;
        byte[] rawData = new byte[dataLen];
        Marshal.Copy(data, rawData, 0, dataLen);

        var bitmap = new SKBitmap(uw, uh, SKColorType.Bgra8888, SKAlphaType.Opaque);
        Span<uint> dst = MemoryMarshal.Cast<byte, uint>(bitmap.GetPixelSpan());

        if (depth >= 24 && dataLen >= pixelCount * 4)
        {
            DecodeTrueColorPixels(rawData, dst, pixelCount, bigEndian);
        }
        else if (depth == 16 && dataLen >= pixelCount * 2)
        {
            DecodeRgb565Pixels(rawData, dst, pixelCount, bigEndian);
        }
        else
        {
            bitmap.Dispose();
            return false;
        }

        captured = bitmap;
        return true;
    }

    private static void DecodeTrueColorPixels(ReadOnlySpan<byte> rawData, Span<uint> dst, int pixelCount, bool bigEndian)
    {
        for (int i = 0; i < pixelCount; i++)
        {
            ReadOnlySpan<byte> pixelBytes = rawData.Slice(i * 4, 4);
            uint raw = bigEndian
                ? BinaryPrimitives.ReadUInt32BigEndian(pixelBytes)
                : BinaryPrimitives.ReadUInt32LittleEndian(pixelBytes);
            dst[i] = 0xFF00_0000u | (raw & 0x00FF_FFFFu);
        }
    }

    private static void DecodeRgb565Pixels(ReadOnlySpan<byte> rawData, Span<uint> dst, int pixelCount, bool bigEndian)
    {
        for (int i = 0; i < pixelCount; i++)
        {
            ReadOnlySpan<byte> pixelBytes = rawData.Slice(i * 2, 2);
            ushort raw16 = bigEndian
                ? BinaryPrimitives.ReadUInt16BigEndian(pixelBytes)
                : BinaryPrimitives.ReadUInt16LittleEndian(pixelBytes);
            uint r = (uint)((raw16 >> 11) & 0x1F);
            uint g = (uint)((raw16 >> 5) & 0x3F);
            uint b = (uint)(raw16 & 0x1F);
            r = (r * 255u + 15u) / 31u;
            g = (g * 255u + 31u) / 63u;
            b = (b * 255u + 15u) / 31u;
            dst[i] = 0xFF00_0000u | (r << 16) | (g << 8) | b;
        }
    }

    private static void TryFreeNative(nint ptr, bool hasFree)
    {
        if (ptr != 0 && hasFree)
        {
            CFree(ptr);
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

    [DllImport(XcbLibrary, EntryPoint = "xcb_connect", CallingConvention = CallingConvention.Cdecl)]
    private static extern nint XcbConnect(nint displayname, out int screenp);

    [DllImport(XcbLibrary, EntryPoint = "xcb_connection_has_error", CallingConvention = CallingConvention.Cdecl)]
    private static extern int XcbConnectionHasError(nint c);

    [DllImport(XcbLibrary, EntryPoint = "xcb_get_setup", CallingConvention = CallingConvention.Cdecl)]
    private static extern nint XcbGetSetup(nint c);

    [DllImport(XcbLibrary, EntryPoint = "xcb_setup_roots_iterator", CallingConvention = CallingConvention.Cdecl)]
    private static extern XcbScreenIterator XcbSetupRootsIterator(nint r);

    [DllImport(XcbLibrary, EntryPoint = "xcb_get_image", CallingConvention = CallingConvention.Cdecl)]
    private static extern XcbGetImageCookie XcbGetImage(
        nint c,
        byte format,
        uint drawable,
        short x,
        short y,
        ushort width,
        ushort height,
        uint planeMask);

    [DllImport(XcbLibrary, EntryPoint = "xcb_get_image_reply", CallingConvention = CallingConvention.Cdecl)]
    private static extern nint XcbGetImageReply(nint c, XcbGetImageCookie cookie, out nint e);

    [DllImport(XcbLibrary, EntryPoint = "xcb_get_image_data", CallingConvention = CallingConvention.Cdecl)]
    private static extern nint XcbGetImageData(nint r);

    [DllImport(XcbLibrary, EntryPoint = "xcb_get_image_data_length", CallingConvention = CallingConvention.Cdecl)]
    private static extern int XcbGetImageDataLength(nint r);

    [DllImport(XcbLibrary, EntryPoint = "xcb_disconnect", CallingConvention = CallingConvention.Cdecl)]
    private static extern void XcbDisconnect(nint c);

    [DllImport(LibcLibrary, EntryPoint = "free", CallingConvention = CallingConvention.Cdecl)]
    private static extern void CFree(nint ptr);
}
#endif
