#if MACOS || (!BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !WINDOWS)
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace System.Drawing.Internals;

internal static unsafe class MacOsScreenCapture
{
    private static readonly ConcurrentDictionary<long, ScreenCaptureKitState> s_pendingCaptures = new();
    private static long s_nextCaptureId;
    private static readonly BlockDescriptor* s_blockDescriptor = AllocateBlockDescriptor();

    public static SKBitmap Capture(int sourceX, int sourceY, int width, int height)
    {
        // 1. macOS 15.2+ native ScreenCaptureKit in-memory fast path (zero subprocesses / temp files).
        SKBitmap? sckBitmap = TryCaptureScreenCaptureKit(sourceX, sourceY, width, height);
        if (sckBitmap is not null)
        {
            return sckBitmap;
        }

        // 2. macOS 14 and earlier CoreGraphics in-memory fast path.
        SKBitmap? cgBitmap = TryCaptureCoreGraphics(sourceX, sourceY, width, height);
        if (cgBitmap is not null)
        {
            return cgBitmap;
        }

        // 3. Fallback via built-in /usr/sbin/screencapture (e.g. macOS 15.0-15.1).
        return CaptureViaCli(sourceX, sourceY, width, height);
    }

    private static SKBitmap? TryCaptureScreenCaptureKit(int sourceX, int sourceY, int width, int height)
    {
        const string ObjCLib = "/usr/lib/libobjc.A.dylib";
        const string SystemLib = "/usr/lib/libSystem.B.dylib";
        const string ScreenCaptureKitLib = "/System/Library/Frameworks/ScreenCaptureKit.framework/ScreenCaptureKit";
        const string CoreGraphicsLib = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";

        if (!NativeLibrary.TryLoad(ObjCLib, out nint objc)
            || !NativeLibrary.TryLoad(SystemLib, out nint libSystem)
            || !NativeLibrary.TryLoad(ScreenCaptureKitLib, out _)
            || !NativeLibrary.TryLoad(CoreGraphicsLib, out nint cg))
        {
            return null;
        }

        if (!NativeLibrary.TryGetExport(objc, "objc_getClass", out nint getClassPtr)
            || !NativeLibrary.TryGetExport(objc, "sel_registerName", out nint selRegisterPtr)
            || !NativeLibrary.TryGetExport(objc, "objc_msgSend", out nint msgSendPtr)
            || !NativeLibrary.TryGetExport(libSystem, "_NSConcreteStackBlock", out nint stackBlockIsa)
            || !NativeLibrary.TryGetExport(cg, "CGImageRetain", out nint imageRetainPtr)
            || !NativeLibrary.TryGetExport(cg, "CGImageRelease", out nint imageReleasePtr))
        {
            return null;
        }

        var objcGetClass = (delegate* unmanaged[Cdecl]<nint, nint>)getClassPtr;
        var selRegisterName = (delegate* unmanaged[Cdecl]<nint, nint>)selRegisterPtr;
        var msgSendBoolSel = (delegate* unmanaged[Cdecl]<nint, nint, nint, byte>)msgSendPtr;
        var msgSendCaptureRect = (delegate* unmanaged[Cdecl]<nint, nint, CGRect, BlockLiteral*, void>)msgSendPtr;
        var cgImageRetain = (delegate* unmanaged[Cdecl]<nint, nint>)imageRetainPtr;
        var cgImageRelease = (delegate* unmanaged[Cdecl]<nint, void>)imageReleasePtr;

        nint cls = GetObjCClass(objcGetClass, "SCScreenshotManager");
        if (cls == 0)
        {
            return null;
        }

        nint respondsSel = RegisterObjCSelector(selRegisterName, "respondsToSelector:");
        nint captureSel = RegisterObjCSelector(selRegisterName, "captureImageInRect:completionHandler:");
        if (respondsSel == 0 || captureSel == 0 || msgSendBoolSel(cls, respondsSel, captureSel) == 0)
        {
            return null;
        }

        long requestId = Interlocked.Increment(ref s_nextCaptureId);
        using var state = new ScreenCaptureKitState(cgImageRetain);
        s_pendingCaptures[requestId] = state;

        try
        {
            var block = new BlockLiteral
            {
                Isa = stackBlockIsa,
                Flags = 0,
                Reserved = 0,
                Invoke = (nint)(delegate* unmanaged[Cdecl]<BlockLiteral*, nint, nint, void>)&OnScreenCaptureKitComplete,
                Descriptor = s_blockDescriptor,
                RequestId = requestId,
            };

            msgSendCaptureRect(cls, captureSel, new CGRect(sourceX, sourceY, width, height), &block);

            if (!state.Completed.Wait(TimeSpan.FromSeconds(5)))
            {
                s_pendingCaptures.TryRemove(requestId, out _);
                return null;
            }

            nint capturedImage = state.Image;
            if (capturedImage == 0)
            {
                return null;
            }

            try
            {
                return CopyCgImageToSKBitmap(cg, capturedImage, width, height);
            }
            finally
            {
                cgImageRelease(capturedImage);
            }
        }
        finally
        {
            s_pendingCaptures.TryRemove(requestId, out _);
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnScreenCaptureKitComplete(BlockLiteral* block, nint cgImage, nint nsError)
    {
        if (block is null)
        {
            return;
        }

        if (s_pendingCaptures.TryRemove(block->RequestId, out ScreenCaptureKitState? state))
        {
            if (cgImage != 0 && nsError == 0)
            {
                state.Image = state.RetainImage(cgImage);
            }

            state.Completed.Set();
        }
    }

    private static SKBitmap? TryCaptureCoreGraphics(int sourceX, int sourceY, int width, int height)
    {
        const string CoreGraphicsLib = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
        if (!NativeLibrary.TryLoad(CoreGraphicsLib, out nint cg))
        {
            return null;
        }

        if (!NativeLibrary.TryGetExport(cg, "CGMainDisplayID", out nint mainDisplayPtr)
            || !NativeLibrary.TryGetExport(cg, "CGDisplayCreateImageForRect", out nint createImagePtr)
            || !NativeLibrary.TryGetExport(cg, "CGImageRelease", out nint releaseImagePtr))
        {
            return null;
        }

        var cgMainDisplayId = (delegate* unmanaged[Cdecl]<uint>)mainDisplayPtr;
        var cgDisplayCreateImageForRect = (delegate* unmanaged[Cdecl]<uint, CGRect, nint>)createImagePtr;
        var cgImageRelease = (delegate* unmanaged[Cdecl]<nint, void>)releaseImagePtr;

        uint displayId = cgMainDisplayId();
        var srcRect = new CGRect(sourceX, sourceY, width, height);
        nint cgImage = cgDisplayCreateImageForRect(displayId, srcRect);
        if (cgImage == 0)
        {
            return null;
        }

        try
        {
            return CopyCgImageToSKBitmap(cg, cgImage, width, height);
        }
        finally
        {
            cgImageRelease(cgImage);
        }
    }

    private static SKBitmap? CopyCgImageToSKBitmap(nint cg, nint cgImage, int width, int height)
    {
        if (!NativeLibrary.TryGetExport(cg, "CGColorSpaceCreateDeviceRGB", out nint createColorSpacePtr)
            || !NativeLibrary.TryGetExport(cg, "CGBitmapContextCreate", out nint createContextPtr)
            || !NativeLibrary.TryGetExport(cg, "CGContextDrawImage", out nint drawImagePtr)
            || !NativeLibrary.TryGetExport(cg, "CGContextRelease", out nint releaseContextPtr)
            || !NativeLibrary.TryGetExport(cg, "CGColorSpaceRelease", out nint releaseColorSpacePtr))
        {
            return null;
        }

        var cgColorSpaceCreateDeviceRgb = (delegate* unmanaged[Cdecl]<nint>)createColorSpacePtr;
        var cgBitmapContextCreate = (delegate* unmanaged[Cdecl]<nint, nuint, nuint, nuint, nuint, nint, uint, nint>)createContextPtr;
        var cgContextDrawImage = (delegate* unmanaged[Cdecl]<nint, CGRect, nint, void>)drawImagePtr;
        var cgContextRelease = (delegate* unmanaged[Cdecl]<nint, void>)releaseContextPtr;
        var cgColorSpaceRelease = (delegate* unmanaged[Cdecl]<nint, void>)releaseColorSpacePtr;

        nint colorSpace = 0;
        nint context = 0;
        try
        {
            colorSpace = cgColorSpaceCreateDeviceRgb();
            if (colorSpace == 0)
            {
                return null;
            }

            var bitmap = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
            // kCGImageAlphaPremultipliedFirst (2) | kCGBitmapByteOrder32Little (2 << 12) = BGRA8888 premul
            const uint BgraPremulFlags = 2u | (2u << 12);
            context = cgBitmapContextCreate(
                bitmap.GetPixels(),
                (nuint)width,
                (nuint)height,
                8,
                (nuint)bitmap.RowBytes,
                colorSpace,
                BgraPremulFlags);

            if (context == 0)
            {
                bitmap.Dispose();
                return null;
            }

            cgContextDrawImage(context, new CGRect(0, 0, width, height), cgImage);
            return bitmap;
        }
        finally
        {
            if (context != 0)
            {
                cgContextRelease(context);
            }

            if (colorSpace != 0)
            {
                cgColorSpaceRelease(colorSpace);
            }
        }
    }

    private static nint GetObjCClass(delegate* unmanaged[Cdecl]<nint, nint> objcGetClass, string className)
    {
        nint ptr = Marshal.StringToCoTaskMemUTF8(className);
        try
        {
            return objcGetClass(ptr);
        }
        finally
        {
            Marshal.FreeCoTaskMem(ptr);
        }
    }

    private static nint RegisterObjCSelector(delegate* unmanaged[Cdecl]<nint, nint> selRegisterName, string selectorName)
    {
        nint ptr = Marshal.StringToCoTaskMemUTF8(selectorName);
        try
        {
            return selRegisterName(ptr);
        }
        finally
        {
            Marshal.FreeCoTaskMem(ptr);
        }
    }

    private static BlockDescriptor* AllocateBlockDescriptor()
    {
        BlockDescriptor* desc = (BlockDescriptor*)Marshal.AllocHGlobal(sizeof(BlockDescriptor));
        desc->Reserved = 0;
        desc->Size = (nuint)sizeof(BlockLiteral);
        return desc;
    }

    private static SKBitmap CaptureViaCli(int sourceX, int sourceY, int width, int height)
    {
        string tempPath = Path.Combine(Path.GetTempPath(), $"skia_screencap_{Guid.NewGuid():N}.png");
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "/usr/sbin/screencapture",
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            psi.ArgumentList.Add("-x");
            psi.ArgumentList.Add("-t");
            psi.ArgumentList.Add("png");
            psi.ArgumentList.Add("-R");
            psi.ArgumentList.Add($"{sourceX},{sourceY},{width},{height}");
            psi.ArgumentList.Add(tempPath);

            using Process? proc = Process.Start(psi);
            if (proc is null || !proc.WaitForExit(10000) || proc.ExitCode != 0 || !File.Exists(tempPath))
            {
                throw new InvalidOperationException(
                    "macOS screencapture failed. Ensure Screen Recording permission is granted for this application.");
            }

            using SKBitmap? decoded = SKBitmap.Decode(tempPath);
            if (decoded is null)
            {
                throw new InvalidOperationException("Failed to decode macOS screencapture output.");
            }

            if (decoded.Width == width && decoded.Height == height)
            {
                return decoded.Copy();
            }

            var resized = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Opaque);
            using (var canvas = new SKCanvas(resized))
            {
                using var skImg = SKImage.FromBitmap(decoded);
                canvas.DrawImage(skImg, new SKRect(0, 0, width, height), new SKSamplingOptions(SKFilterMode.Linear));
            }

            return resized;
        }
        finally
        {
            try
            {
                if (File.Exists(tempPath))
                {
                    File.Delete(tempPath);
                }
            }
            catch
            {
                // Ignore temporary file cleanup failures.
            }
        }
    }

    private sealed class ScreenCaptureKitState(delegate* unmanaged[Cdecl]<nint, nint> retainImage) : IDisposable
    {
        public readonly delegate* unmanaged[Cdecl]<nint, nint> RetainImage = retainImage;
        public readonly ManualResetEventSlim Completed = new(false);
        public nint Image;

        public void Dispose() => Completed.Dispose();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BlockDescriptor
    {
        public nuint Reserved;
        public nuint Size;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BlockLiteral
    {
        public nint Isa;
        public int Flags;
        public int Reserved;
        public nint Invoke;
        public BlockDescriptor* Descriptor;
        public long RequestId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct CGRect(double x, double y, double width, double height)
    {
        public readonly double X = x;
        public readonly double Y = y;
        public readonly double Width = width;
        public readonly double Height = height;
    }
}
#endif
