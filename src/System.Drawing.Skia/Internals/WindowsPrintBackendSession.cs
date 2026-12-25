using System.Drawing.Printing;
#if WINDOWS || (!BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !MACOS)
using System.Runtime.InteropServices;
#endif

namespace System.Drawing.Internals;

internal sealed class WindowsPrintBackendSession : IPrintBackendSession
{
#if WINDOWS || (!BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !MACOS)
    private nint _printerDc;
    private bool _docStarted;
#endif
    private Bitmap? _currentPageBitmap;
    private bool _completed;
    private bool _disposed;

    private WindowsPrintBackendSession(nint printerDc)
    {
#if WINDOWS || (!BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !MACOS)
        _printerDc = printerDc;
        _docStarted = true;
#else
        _ = printerDc;
#endif
    }

#if WINDOWS || (!BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !MACOS)
    public static WindowsPrintBackendSession? TryCreate(PrintDocument document, string printerName)
    {
        if (!OperatingSystem.IsWindows() || string.IsNullOrWhiteSpace(printerName))
        {
            return null;
        }

        PrinterSettings settings = document.PrinterSettings;
        nint hDevMode = settings.GetHdevmode(document.DefaultPageSettings);
        nint pDevMode = hDevMode != 0 ? GlobalLock(hDevMode) : 0;
        nint dc;
        try
        {
            dc = CreateDCW("WINSPOOL", printerName, null, pDevMode);
        }
        finally
        {
            if (pDevMode != 0)
            {
                GlobalUnlock(hDevMode);
            }

            if (hDevMode != 0)
            {
                GlobalFree(hDevMode);
            }
        }

        if (dc == 0)
        {
            return null;
        }

        string docName = string.IsNullOrWhiteSpace(document.DocumentName) ? "document" : document.DocumentName;
        string? output = !string.IsNullOrWhiteSpace(settings.PrintFileName) ? settings.PrintFileName : null;

        nint pDocName = Marshal.StringToHGlobalUni(docName);
        nint pOutput = output is not null ? Marshal.StringToHGlobalUni(output) : 0;
        try
        {
            var docInfo = new DocInfoW
            {
                Size = Marshal.SizeOf<DocInfoW>(),
                DocName = pDocName,
                Output = pOutput,
                Datatype = 0,
                Type = 0,
            };

            if (StartDocW(dc, ref docInfo) <= 0)
            {
                DeleteDC(dc);
                return null;
            }

            return new WindowsPrintBackendSession(dc);
        }
        finally
        {
            Marshal.FreeHGlobal(pDocName);
            if (pOutput != 0)
            {
                Marshal.FreeHGlobal(pOutput);
            }
        }
    }
#endif

    public Graphics BeginPage(PrintDocument document, PrintPageEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(e);

        int pageWidth = Math.Max(1, e.PageBounds.Width);
        int pageHeight = Math.Max(1, e.PageBounds.Height);
        int dpiX = Math.Clamp(e.PageSettings.PrinterResolution.X > 0 ? e.PageSettings.PrinterResolution.X : 300, 72, 600);
        int dpiY = Math.Clamp(e.PageSettings.PrinterResolution.Y > 0 ? e.PageSettings.PrinterResolution.Y : dpiX, 72, 600);

        int pixelWidth = Math.Max(1, (int)MathF.Round(pageWidth * dpiX / 100f));
        int pixelHeight = Math.Max(1, (int)MathF.Round(pageHeight * dpiY / 100f));

        _currentPageBitmap?.Dispose();
        _currentPageBitmap = new Bitmap(pixelWidth, pixelHeight);
        _currentPageBitmap.SetResolution(dpiX, dpiY);

        Graphics graphics = Graphics.FromImage(_currentPageBitmap);
        graphics.Clear(Color.White);
        graphics.ScaleTransform(dpiX / 100f, dpiY / 100f);
        if (document.OriginAtMargins)
        {
            graphics.TranslateTransform(e.MarginBounds.Left, e.MarginBounds.Top);
        }

        return graphics;
    }

    public void EndPage(PrintPageEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);

        Bitmap? pageBmp = _currentPageBitmap;
        _currentPageBitmap = null;
        if (pageBmp is null)
        {
            return;
        }

        try
        {
            if (e.Cancel)
            {
                return;
            }

#if WINDOWS || (!BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !MACOS)
            if (OperatingSystem.IsWindows() && _printerDc != 0 && _docStarted)
            {
                BlitPageToDeviceContext(pageBmp);
            }
#endif
        }
        finally
        {
            pageBmp.Dispose();
        }
    }

    public void CompleteJob(bool cancelled)
    {
        if (_completed)
        {
            return;
        }

        _completed = true;
        _currentPageBitmap?.Dispose();
        _currentPageBitmap = null;

#if WINDOWS || (!BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !MACOS)
        if (OperatingSystem.IsWindows() && _printerDc != 0)
        {
            if (_docStarted)
            {
                if (cancelled)
                {
                    AbortDoc(_printerDc);
                }
                else
                {
                    EndDoc(_printerDc);
                }

                _docStarted = false;
            }

            DeleteDC(_printerDc);
            _printerDc = 0;
        }
#endif
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        CompleteJob(cancelled: true);
    }

#if WINDOWS || (!BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !MACOS)
    private void BlitPageToDeviceContext(Bitmap pageBmp)
    {
        if (_printerDc == 0 || pageBmp.NativeBitmap is not { } skBmp)
        {
            return;
        }

        if (StartPage(_printerDc) <= 0)
        {
            return;
        }

        try
        {
            const int HorzRes = 8;
            const int VertRes = 10;
            int destW = Math.Max(1, GetDeviceCaps(_printerDc, HorzRes));
            int destH = Math.Max(1, GetDeviceCaps(_printerDc, VertRes));

            var bmi = new BitmapInfoHeader
            {
                Size = (uint)Marshal.SizeOf<BitmapInfoHeader>(),
                Width = skBmp.Width,
                Height = -skBmp.Height,
                Planes = 1,
                BitCount = 32,
                Compression = 0,
            };

            const uint SrcCopy = 0x00CC_0020;
            StretchDIBits(
                _printerDc,
                0,
                0,
                destW,
                destH,
                0,
                0,
                skBmp.Width,
                skBmp.Height,
                skBmp.GetPixels(),
                ref bmi,
                0,
                SrcCopy);
        }
        finally
        {
            EndPage(_printerDc);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DocInfoW
    {
        public int Size;
        public nint DocName;
        public nint Output;
        public nint Datatype;
        public uint Type;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfoHeader
    {
        public uint Size;
        public int Width;
        public int Height;
        public ushort Planes;
        public ushort BitCount;
        public uint Compression;
        public uint SizeImage;
        public int XPelsPerMeter;
        public int YPelsPerMeter;
        public uint ClrUsed;
        public uint ClrImportant;
    }

    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
    private static extern nint CreateDCW(string? pwszDriver, string pwszDevice, string? pszPort, nint pdm);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(nint hdc);

    [DllImport("gdi32.dll")]
    private static extern int StartDocW(nint hdc, ref DocInfoW lpdi);

    [DllImport("gdi32.dll")]
    private static extern int EndDoc(nint hdc);

    [DllImport("gdi32.dll")]
    private static extern int AbortDoc(nint hdc);

    [DllImport("gdi32.dll")]
    private static extern int StartPage(nint hdc);

    [DllImport("gdi32.dll")]
    private static extern int EndPage(nint hdc);

    [DllImport("gdi32.dll")]
    private static extern int GetDeviceCaps(nint hdc, int index);

    [DllImport("gdi32.dll")]
    private static extern int StretchDIBits(
        nint hdc,
        int xDest,
        int yDest,
        int destWidth,
        int destHeight,
        int xSrc,
        int ySrc,
        int srcWidth,
        int srcHeight,
        nint lpBits,
        ref BitmapInfoHeader lpbmi,
        uint iUsage,
        uint rop);

    [DllImport("kernel32.dll")]
    private static extern nint GlobalLock(nint hMem);

    [DllImport("kernel32.dll")]
    private static extern bool GlobalUnlock(nint hMem);

    [DllImport("kernel32.dll")]
    private static extern nint GlobalFree(nint hMem);
#endif
}
