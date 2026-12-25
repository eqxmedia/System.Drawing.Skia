using System.Buffers.Binary;
using System.Drawing.Printing;
using System.Runtime.InteropServices;

namespace System.Drawing.Internals;

internal static class DevModeInterop
{
    private const int DevModeWSize = 220;
    private const int CchDeviceName = 32;
    private const int CchFormName = 32;
    private const ushort SpecVersion = 0x0401;

    private const uint DmOrientation = 0x0000_0001;
    private const uint DmPaperSize = 0x0000_0002;
    private const uint DmPaperLength = 0x0000_0004;
    private const uint DmPaperWidth = 0x0000_0008;
    private const uint DmScale = 0x0000_0010;
    private const uint DmCopies = 0x0000_0100;
    private const uint DmDefaultSource = 0x0000_0200;
    private const uint DmPrintQuality = 0x0000_0400;
    private const uint DmColor = 0x0000_0800;
    private const uint DmDuplex = 0x0000_1000;
    private const uint DmYResolution = 0x0000_2000;
    private const uint DmCollate = 0x0000_8000;
    private const uint DmFormName = 0x0001_0000;

    private const short DmOrientPortrait = 1;
    private const short DmOrientLandscape = 2;
    private const short DmColorMonochrome = 1;
    private const short DmColorColor = 2;
    private const short DmDupSimplex = 1;
    private const short DmDupVertical = 2;
    private const short DmDupHorizontal = 3;
    private const ushort DnDefaultPrn = 0x0001;

    public static nint CreateHdevmode(PrinterSettings printer, PageSettings page)
    {
        ArgumentNullException.ThrowIfNull(printer);
        ArgumentNullException.ThrowIfNull(page);

        byte[] buffer = new byte[DevModeWSize];
        Span<byte> span = buffer;

        WriteFixedUtf16(span[..64], printer.PrinterName, CchDeviceName);
        BinaryPrimitives.WriteUInt16LittleEndian(span.Slice(64, 2), SpecVersion);
        BinaryPrimitives.WriteUInt16LittleEndian(span.Slice(66, 2), SpecVersion);
        BinaryPrimitives.WriteUInt16LittleEndian(span.Slice(68, 2), DevModeWSize);
        BinaryPrimitives.WriteUInt16LittleEndian(span.Slice(70, 2), 0);

        uint fields = DmOrientation
            | DmPaperSize
            | DmPaperLength
            | DmPaperWidth
            | DmScale
            | DmCopies
            | DmDefaultSource
            | DmPrintQuality
            | DmColor
            | DmDuplex
            | DmYResolution
            | DmCollate
            | DmFormName;

        BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(72, 4), fields);
        BinaryPrimitives.WriteInt16LittleEndian(span.Slice(84, 2), 100);
        BinaryPrimitives.WriteInt16LittleEndian(span.Slice(86, 2), printer.Copies);
        BinaryPrimitives.WriteInt16LittleEndian(span.Slice(94, 2), MapDuplexToDevMode(printer.Duplex));
        BinaryPrimitives.WriteInt16LittleEndian(span.Slice(100, 2), printer.Collate ? (short)1 : (short)0);

        WritePageSettingsFields(span, page);

        return AllocateGlobalBuffer(buffer);
    }

    public static void CopyPageSettingsToHdevmode(PageSettings page, nint hdevmode)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (hdevmode == 0)
        {
            throw new ArgumentNullException(nameof(hdevmode));
        }

        nint ptr = LockBuffer(hdevmode);
        if (ptr == 0)
        {
            throw new ArgumentException("Invalid HDEVMODE handle.", nameof(hdevmode));
        }

        try
        {
            byte[] buffer = new byte[DevModeWSize];
            Marshal.Copy(ptr, buffer, 0, DevModeWSize);
            Span<byte> span = buffer;
            uint existingFields = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(72, 4));
            existingFields |= DmOrientation
                | DmPaperSize
                | DmPaperLength
                | DmPaperWidth
                | DmDefaultSource
                | DmPrintQuality
                | DmColor
                | DmYResolution
                | DmFormName;
            BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(72, 4), existingFields);
            if (BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(68, 2)) < DevModeWSize)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(span.Slice(68, 2), DevModeWSize);
            }

            WritePageSettingsFields(span, page);
            Marshal.Copy(buffer, 0, ptr, DevModeWSize);
        }
        finally
        {
            UnlockBuffer(hdevmode);
        }
    }

    public static void ApplyHdevmodeToPrinterSettings(nint hdevmode, PrinterSettings printer)
    {
        ArgumentNullException.ThrowIfNull(printer);
        if (hdevmode == 0)
        {
            throw new ArgumentNullException(nameof(hdevmode));
        }

        nint ptr = LockBuffer(hdevmode);
        if (ptr == 0)
        {
            throw new ArgumentException("Invalid HDEVMODE handle.", nameof(hdevmode));
        }

        try
        {
            byte[] buffer = new byte[DevModeWSize];
            Marshal.Copy(ptr, buffer, 0, DevModeWSize);
            ReadOnlySpan<byte> span = buffer;
            string deviceName = ReadFixedUtf16(span[..64]);
            if (!string.IsNullOrEmpty(deviceName))
            {
                printer.PrinterName = deviceName;
            }

            uint fields = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(72, 4));
            if ((fields & DmCopies) != 0)
            {
                short copies = BinaryPrimitives.ReadInt16LittleEndian(span.Slice(86, 2));
                if (copies >= 0)
                {
                    printer.Copies = copies;
                }
            }

            if ((fields & DmDuplex) != 0)
            {
                short duplex = BinaryPrimitives.ReadInt16LittleEndian(span.Slice(94, 2));
                printer.Duplex = duplex switch
                {
                    DmDupSimplex => Duplex.Simplex,
                    DmDupVertical => Duplex.Vertical,
                    DmDupHorizontal => Duplex.Horizontal,
                    _ => Duplex.Default,
                };
            }

            if ((fields & DmCollate) != 0)
            {
                printer.Collate = BinaryPrimitives.ReadInt16LittleEndian(span.Slice(100, 2)) != 0;
            }

            ApplySpanToPageSettings(span, printer.DefaultPageSettings);
        }
        finally
        {
            UnlockBuffer(hdevmode);
        }
    }

    public static void ApplyHdevmodeToPageSettings(nint hdevmode, PageSettings page)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (hdevmode == 0)
        {
            throw new ArgumentNullException(nameof(hdevmode));
        }

        nint ptr = LockBuffer(hdevmode);
        if (ptr == 0)
        {
            throw new ArgumentException("Invalid HDEVMODE handle.", nameof(hdevmode));
        }

        try
        {
            byte[] buffer = new byte[DevModeWSize];
            Marshal.Copy(ptr, buffer, 0, DevModeWSize);
            ApplySpanToPageSettings(buffer, page);
        }
        finally
        {
            UnlockBuffer(hdevmode);
        }
    }

    public static nint CreateHdevnames(PrinterSettings printer)
    {
        ArgumentNullException.ThrowIfNull(printer);

        const string Driver = "WINSPOOL";
        string device = printer.PrinterName ?? string.Empty;
        string output;
        if (!printer.PrintToFile)
        {
            output = "PORTPROMPT:";
        }
        else if (!string.IsNullOrEmpty(printer.PrintFileName))
        {
            output = printer.PrintFileName;
        }
        else
        {
            output = "FILE:";
        }

        int headerChars = 4;
        int driverOffset = headerChars;
        int deviceOffset = driverOffset + Driver.Length + 1;
        int outputOffset = deviceOffset + device.Length + 1;
        int totalChars = outputOffset + output.Length + 1;
        int totalBytes = totalChars * sizeof(char);

        byte[] buffer = new byte[totalBytes];
        Span<byte> span = buffer;
        BinaryPrimitives.WriteUInt16LittleEndian(span.Slice(0, 2), (ushort)driverOffset);
        BinaryPrimitives.WriteUInt16LittleEndian(span.Slice(2, 2), (ushort)deviceOffset);
        BinaryPrimitives.WriteUInt16LittleEndian(span.Slice(4, 2), (ushort)outputOffset);
        BinaryPrimitives.WriteUInt16LittleEndian(span.Slice(6, 2), printer.IsDefaultPrinter ? DnDefaultPrn : (ushort)0);

        WriteNullTerminatedUtf16(span[(driverOffset * 2)..], Driver);
        WriteNullTerminatedUtf16(span[(deviceOffset * 2)..], device);
        WriteNullTerminatedUtf16(span[(outputOffset * 2)..], output);

        return AllocateGlobalBuffer(buffer);
    }

    public static void ApplyHdevnamesToPrinterSettings(nint hdevnames, PrinterSettings printer)
    {
        ArgumentNullException.ThrowIfNull(printer);
        if (hdevnames == 0)
        {
            throw new ArgumentNullException(nameof(hdevnames));
        }

        nint ptr = LockBuffer(hdevnames);
        if (ptr == 0)
        {
            throw new ArgumentException("Invalid HDEVNAMES handle.", nameof(hdevnames));
        }

        try
        {
            byte[] headerBytes = new byte[8];
            Marshal.Copy(ptr, headerBytes, 0, 8);
            ReadOnlySpan<byte> header = headerBytes;
            ushort deviceOffset = BinaryPrimitives.ReadUInt16LittleEndian(header.Slice(2, 2));
            ushort outputOffset = BinaryPrimitives.ReadUInt16LittleEndian(header.Slice(4, 2));

            string device = Marshal.PtrToStringUni(ptr + (deviceOffset * sizeof(char))) ?? string.Empty;
            string output = Marshal.PtrToStringUni(ptr + (outputOffset * sizeof(char))) ?? string.Empty;

            printer.PrinterName = device;
            if (string.Equals(output, "FILE:", StringComparison.OrdinalIgnoreCase))
            {
                printer.PrintToFile = true;
            }
            else if (!string.IsNullOrEmpty(output) && !string.Equals(output, "PORTPROMPT:", StringComparison.OrdinalIgnoreCase))
            {
                printer.PrintFileName = output;
            }
        }
        finally
        {
            UnlockBuffer(hdevnames);
        }
    }

    private static void WritePageSettingsFields(Span<byte> span, PageSettings page)
    {
        BinaryPrimitives.WriteInt16LittleEndian(span.Slice(76, 2), page.Landscape ? DmOrientLandscape : DmOrientPortrait);
        BinaryPrimitives.WriteInt16LittleEndian(span.Slice(78, 2), (short)page.PaperSize.RawKind);
        short lengthTenthsMm = (short)Math.Clamp((int)Math.Round(page.PaperSize.Height * 254.0 / 100.0), 1, short.MaxValue);
        short widthTenthsMm = (short)Math.Clamp((int)Math.Round(page.PaperSize.Width * 254.0 / 100.0), 1, short.MaxValue);
        BinaryPrimitives.WriteInt16LittleEndian(span.Slice(80, 2), lengthTenthsMm);
        BinaryPrimitives.WriteInt16LittleEndian(span.Slice(82, 2), widthTenthsMm);
        BinaryPrimitives.WriteInt16LittleEndian(span.Slice(88, 2), (short)page.PaperSource.RawKind);

        short printQuality = page.PrinterResolution.Kind == PrinterResolutionKind.Custom && page.PrinterResolution.X > 0
            ? (short)Math.Clamp(page.PrinterResolution.X, 1, short.MaxValue)
            : (short)page.PrinterResolution.Kind;
        short yResolution = (short)Math.Clamp(page.PrinterResolution.Y, 0, short.MaxValue);
        BinaryPrimitives.WriteInt16LittleEndian(span.Slice(90, 2), printQuality);
        BinaryPrimitives.WriteInt16LittleEndian(span.Slice(92, 2), page.Color ? DmColorColor : DmColorMonochrome);
        BinaryPrimitives.WriteInt16LittleEndian(span.Slice(96, 2), yResolution);

        span.Slice(102, 64).Clear();
        WriteFixedUtf16(span.Slice(102, 64), page.PaperSize.PaperName, CchFormName);
    }

    private static void ApplySpanToPageSettings(ReadOnlySpan<byte> span, PageSettings page)
    {
        uint fields = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(72, 4));

        if ((fields & DmOrientation) != 0)
        {
            short orient = BinaryPrimitives.ReadInt16LittleEndian(span.Slice(76, 2));
            page.Landscape = orient == DmOrientLandscape;
        }

        if ((fields & DmColor) != 0)
        {
            short color = BinaryPrimitives.ReadInt16LittleEndian(span.Slice(92, 2));
            page.Color = color != DmColorMonochrome;
        }

        if ((fields & (DmPaperSize | DmPaperLength | DmPaperWidth | DmFormName)) != 0)
        {
            ApplyPaperSizeFromSpan(span, fields, page);
        }

        if ((fields & DmDefaultSource) != 0)
        {
            short rawSource = BinaryPrimitives.ReadInt16LittleEndian(span.Slice(88, 2));
            var sourceKind = (PaperSourceKind)rawSource;
            page.PaperSource = new PaperSource(sourceKind, sourceKind.ToString());
        }

        if ((fields & (DmPrintQuality | DmYResolution)) != 0)
        {
            ApplyResolutionFromSpan(span, page);
        }
    }

    private static void ApplyPaperSizeFromSpan(ReadOnlySpan<byte> span, uint fields, PageSettings page)
    {
        short rawKind = (fields & DmPaperSize) != 0
            ? BinaryPrimitives.ReadInt16LittleEndian(span.Slice(78, 2))
            : (short)page.PaperSize.RawKind;
        int height = (fields & DmPaperLength) != 0
            ? Math.Max(1, (int)Math.Round(BinaryPrimitives.ReadInt16LittleEndian(span.Slice(80, 2)) * 100.0 / 254.0))
            : page.PaperSize.Height;
        int width = (fields & DmPaperWidth) != 0
            ? Math.Max(1, (int)Math.Round(BinaryPrimitives.ReadInt16LittleEndian(span.Slice(82, 2)) * 100.0 / 254.0))
            : page.PaperSize.Width;
        string formName = (fields & DmFormName) != 0
            ? ReadFixedUtf16(span.Slice(102, 64))
            : page.PaperSize.PaperName;
        if (string.IsNullOrEmpty(formName))
        {
            formName = ((PaperKind)rawKind).ToString();
        }

        page.PaperSize = new PaperSize((PaperKind)rawKind, formName, width, height);
    }

    private static void ApplyResolutionFromSpan(ReadOnlySpan<byte> span, PageSettings page)
    {
        short quality = BinaryPrimitives.ReadInt16LittleEndian(span.Slice(90, 2));
        short yRes = BinaryPrimitives.ReadInt16LittleEndian(span.Slice(96, 2));
        if (quality < 0)
        {
            var resKind = (PrinterResolutionKind)quality;
            int dpi = MapResolutionKindToDpi(resKind, yRes);
            page.PrinterResolution = new PrinterResolution(resKind, dpi, yRes > 0 ? yRes : dpi);
        }
        else if (quality > 0 || yRes > 0)
        {
            int xDpi = quality > 0 ? quality : yRes;
            int yDpi = yRes > 0 ? yRes : xDpi;
            page.PrinterResolution = new PrinterResolution(PrinterResolutionKind.Custom, xDpi, yDpi);
        }
    }

    private static int MapResolutionKindToDpi(PrinterResolutionKind resKind, short yRes) => resKind switch
    {
        PrinterResolutionKind.High => 600,
        PrinterResolutionKind.Medium => 300,
        PrinterResolutionKind.Low => 150,
        PrinterResolutionKind.Draft => 72,
        _ => yRes > 0 ? yRes : 300,
    };

    private static short MapDuplexToDevMode(Duplex duplex) => duplex switch
    {
        Duplex.Vertical => DmDupVertical,
        Duplex.Horizontal => DmDupHorizontal,
        _ => DmDupSimplex,
    };

    private static void WriteFixedUtf16(Span<byte> target, string? value, int maxChars)
    {
        target.Clear();
        if (string.IsNullOrEmpty(value))
        {
            return;
        }

        int count = Math.Min(value.Length, maxChars - 1);
        for (int i = 0; i < count; i++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(target.Slice(i * 2, 2), value[i]);
        }
    }

    private static void WriteNullTerminatedUtf16(Span<byte> target, string value)
    {
        for (int i = 0; i < value.Length; i++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(target.Slice(i * 2, 2), value[i]);
        }

        BinaryPrimitives.WriteUInt16LittleEndian(target.Slice(value.Length * 2, 2), 0);
    }

    private static string ReadFixedUtf16(ReadOnlySpan<byte> source)
    {
        int charCount = source.Length / 2;
        Span<char> chars = stackalloc char[charCount];
        int length = 0;
        for (int i = 0; i < charCount; i++)
        {
            char c = (char)BinaryPrimitives.ReadUInt16LittleEndian(source.Slice(i * 2, 2));
            if (c == '\0')
            {
                break;
            }

            chars[length++] = c;
        }

        return length == 0 ? string.Empty : new string(chars[..length]);
    }

    private static nint AllocateGlobalBuffer(byte[] data)
    {
#if WINDOWS || (!BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !MACOS)
        if (OperatingSystem.IsWindows())
        {
            const uint GmemMoveableZeroInit = 0x0042;
            nint hGlobal = GlobalAlloc(GmemMoveableZeroInit, (nuint)data.Length);
            if (hGlobal == 0)
            {
                throw new InvalidOperationException("GlobalAlloc failed.");
            }

            nint locked = GlobalLock(hGlobal);
            if (locked == 0)
            {
                GlobalFree(hGlobal);
                throw new InvalidOperationException("GlobalLock failed.");
            }

            try
            {
                Marshal.Copy(data, 0, locked, data.Length);
            }
            finally
            {
                GlobalUnlock(hGlobal);
            }

            return hGlobal;
        }
#endif

        nint mem = Marshal.AllocHGlobal(data.Length);
        Marshal.Copy(data, 0, mem, data.Length);
        return mem;
    }

    private static nint LockBuffer(nint handle)
    {
#if WINDOWS || (!BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !MACOS)
        if (OperatingSystem.IsWindows())
        {
            nint locked = GlobalLock(handle);
            return locked != 0 ? locked : handle;
        }
#endif

        return handle;
    }

    private static void UnlockBuffer(nint handle)
    {
#if WINDOWS || (!BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !MACOS)
        if (OperatingSystem.IsWindows())
        {
            GlobalUnlock(handle);
        }
#endif
    }

#if WINDOWS || (!BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !MACOS)
    [DllImport("kernel32.dll")]
    private static extern nint GlobalAlloc(uint uFlags, nuint dwBytes);

    [DllImport("kernel32.dll")]
    private static extern nint GlobalLock(nint hMem);

    [DllImport("kernel32.dll")]
    private static extern bool GlobalUnlock(nint hMem);

    [DllImport("kernel32.dll")]
    private static extern nint GlobalFree(nint hMem);
#endif
}
