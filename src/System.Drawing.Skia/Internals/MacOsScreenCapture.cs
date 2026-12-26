#if MACOS || (!BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !WINDOWS)
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace System.Drawing.Internals;

internal static class MacOsScreenCapture
{
    private const string ObjCLib = "/usr/lib/libobjc.A.dylib";
    private const string SystemLib = "/usr/lib/libSystem.B.dylib";
    private const string ScreenCaptureKitLib = "/System/Library/Frameworks/ScreenCaptureKit.framework/ScreenCaptureKit";
    private const string CoreGraphicsLib = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";

    private static readonly ConcurrentDictionary<long, ScreenCaptureKitState> s_pendingCaptures = new();
    private static long s_nextCaptureId;
    private static readonly Lazy<nint> s_blockDescriptor = new(AllocateBlockDescriptor);
    private static readonly ScreenCaptureKitCompletionCallback s_completionCallback = OnScreenCaptureKitComplete;
    private static readonly Lazy<nint> s_completionCallbackPtr = new(static () => Marshal.GetFunctionPointerForDelegate(s_completionCallback));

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
        if (!NativeLibrary.TryLoad(ObjCLib, out nint objc)
            || !NativeLibrary.TryLoad(SystemLib, out nint libSystem)
            || !NativeLibrary.TryLoad(ScreenCaptureKitLib, out _)
            || !NativeLibrary.TryLoad(CoreGraphicsLib, out nint cg))
        {
            return null;
        }

        if (!NativeLibrary.TryGetExport(objc, "objc_getClass", out _)
            || !NativeLibrary.TryGetExport(objc, "sel_registerName", out _)
            || !NativeLibrary.TryGetExport(objc, "objc_msgSend", out _)
            || !NativeLibrary.TryGetExport(libSystem, "_NSConcreteStackBlock", out nint stackBlockIsa)
            || !NativeLibrary.TryGetExport(cg, "CGImageRetain", out _)
            || !NativeLibrary.TryGetExport(cg, "CGImageRelease", out _))
        {
            return null;
        }

        nint cls = GetObjCClass("SCScreenshotManager");
        if (cls == 0)
        {
            return null;
        }

        nint respondsSel = RegisterObjCSelector("respondsToSelector:");
        nint captureSel = RegisterObjCSelector("captureImageInRect:completionHandler:");
        if (respondsSel == 0 || captureSel == 0 || ObjCMsgSendBoolSel(cls, respondsSel, captureSel) == 0)
        {
            return null;
        }

        long requestId = Interlocked.Increment(ref s_nextCaptureId);
        using var state = new ScreenCaptureKitState();
        s_pendingCaptures[requestId] = state;

        try
        {
            var block = new BlockLiteral
            {
                Isa = stackBlockIsa,
                Flags = 0,
                Reserved = 0,
                Invoke = s_completionCallbackPtr.Value,
                Descriptor = s_blockDescriptor.Value,
                RequestId = requestId,
            };

            ObjCMsgSendCaptureRect(cls, captureSel, new CGRect(sourceX, sourceY, width, height), ref block);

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
                CGImageRelease(capturedImage);
            }
        }
        finally
        {
            s_pendingCaptures.TryRemove(requestId, out _);
        }
    }

    private static void OnScreenCaptureKitComplete(nint blockPtr, nint cgImage, nint nsError)
    {
        if (blockPtr == 0)
        {
            return;
        }

        long requestId = Marshal.PtrToStructure<BlockLiteral>(blockPtr).RequestId;
        if (s_pendingCaptures.TryRemove(requestId, out ScreenCaptureKitState? state))
        {
            if (cgImage != 0 && nsError == 0)
            {
                state.Image = CGImageRetain(cgImage);
            }

            state.Completed.Set();
        }
    }

    private static SKBitmap? TryCaptureCoreGraphics(int sourceX, int sourceY, int width, int height)
    {
        if (!NativeLibrary.TryLoad(CoreGraphicsLib, out nint cg))
        {
            return null;
        }

        if (!NativeLibrary.TryGetExport(cg, "CGMainDisplayID", out _)
            || !NativeLibrary.TryGetExport(cg, "CGDisplayCreateImageForRect", out _)
            || !NativeLibrary.TryGetExport(cg, "CGImageRelease", out _))
        {
            return null;
        }

        uint displayId = CGMainDisplayID();
        var srcRect = new CGRect(sourceX, sourceY, width, height);
        nint cgImage = CGDisplayCreateImageForRect(displayId, srcRect);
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
            CGImageRelease(cgImage);
        }
    }

    private static SKBitmap? CopyCgImageToSKBitmap(nint cg, nint cgImage, int width, int height)
    {
        if (!NativeLibrary.TryGetExport(cg, "CGColorSpaceCreateDeviceRGB", out _)
            || !NativeLibrary.TryGetExport(cg, "CGBitmapContextCreate", out _)
            || !NativeLibrary.TryGetExport(cg, "CGContextDrawImage", out _)
            || !NativeLibrary.TryGetExport(cg, "CGContextRelease", out _)
            || !NativeLibrary.TryGetExport(cg, "CGColorSpaceRelease", out _))
        {
            return null;
        }

        nint colorSpace = 0;
        nint context = 0;
        try
        {
            colorSpace = CGColorSpaceCreateDeviceRGB();
            if (colorSpace == 0)
            {
                return null;
            }

            var bitmap = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
            // kCGImageAlphaPremultipliedFirst (2) | kCGBitmapByteOrder32Little (2 << 12) = BGRA8888 premul
            const uint BgraPremulFlags = 2u | (2u << 12);
            context = CGBitmapContextCreate(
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

            CGContextDrawImage(context, new CGRect(0, 0, width, height), cgImage);
            return bitmap;
        }
        finally
        {
            if (context != 0)
            {
                CGContextRelease(context);
            }

            if (colorSpace != 0)
            {
                CGColorSpaceRelease(colorSpace);
            }
        }
    }

    private static nint GetObjCClass(string className)
    {
        nint ptr = Marshal.StringToCoTaskMemUTF8(className);
        try
        {
            return ObjCGetClass(ptr);
        }
        finally
        {
            Marshal.FreeCoTaskMem(ptr);
        }
    }

    private static nint RegisterObjCSelector(string selectorName)
    {
        nint ptr = Marshal.StringToCoTaskMemUTF8(selectorName);
        try
        {
            return SelRegisterName(ptr);
        }
        finally
        {
            Marshal.FreeCoTaskMem(ptr);
        }
    }

    private static nint AllocateBlockDescriptor()
    {
        var descriptor = new BlockDescriptor
        {
            Reserved = 0,
            Size = (nuint)Marshal.SizeOf<BlockLiteral>(),
        };

        nint ptr = Marshal.AllocHGlobal(Marshal.SizeOf<BlockDescriptor>());
        Marshal.StructureToPtr(descriptor, ptr, fDeleteOld: false);
        return ptr;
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
                return SkiaBitmapCopy.Copy(decoded);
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

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void ScreenCaptureKitCompletionCallback(nint block, nint cgImage, nint nsError);

    private sealed class ScreenCaptureKitState : IDisposable
    {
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
        public nint Descriptor;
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

    [DllImport(ObjCLib, EntryPoint = "objc_getClass", CallingConvention = CallingConvention.Cdecl)]
    private static extern nint ObjCGetClass(nint name);

    [DllImport(ObjCLib, EntryPoint = "sel_registerName", CallingConvention = CallingConvention.Cdecl)]
    private static extern nint SelRegisterName(nint name);

    [DllImport(ObjCLib, EntryPoint = "objc_msgSend", CallingConvention = CallingConvention.Cdecl)]
    private static extern byte ObjCMsgSendBoolSel(nint receiver, nint selector, nint arg);

    [DllImport(ObjCLib, EntryPoint = "objc_msgSend", CallingConvention = CallingConvention.Cdecl)]
    private static extern void ObjCMsgSendCaptureRect(nint receiver, nint selector, CGRect rect, ref BlockLiteral completionHandler);

    [DllImport(CoreGraphicsLib, CallingConvention = CallingConvention.Cdecl)]
    private static extern uint CGMainDisplayID();

    [DllImport(CoreGraphicsLib, CallingConvention = CallingConvention.Cdecl)]
    private static extern nint CGDisplayCreateImageForRect(uint display, CGRect rect);

    [DllImport(CoreGraphicsLib, CallingConvention = CallingConvention.Cdecl)]
    private static extern nint CGImageRetain(nint image);

    [DllImport(CoreGraphicsLib, CallingConvention = CallingConvention.Cdecl)]
    private static extern void CGImageRelease(nint image);

    [DllImport(CoreGraphicsLib, CallingConvention = CallingConvention.Cdecl)]
    private static extern nint CGColorSpaceCreateDeviceRGB();

    [DllImport(CoreGraphicsLib, CallingConvention = CallingConvention.Cdecl)]
    private static extern void CGColorSpaceRelease(nint space);

    [DllImport(CoreGraphicsLib, CallingConvention = CallingConvention.Cdecl)]
    private static extern nint CGBitmapContextCreate(
        nint data,
        nuint width,
        nuint height,
        nuint bitsPerComponent,
        nuint bytesPerRow,
        nint space,
        uint bitmapInfo);

    [DllImport(CoreGraphicsLib, CallingConvention = CallingConvention.Cdecl)]
    private static extern void CGContextDrawImage(nint context, CGRect rect, nint image);

    [DllImport(CoreGraphicsLib, CallingConvention = CallingConvention.Cdecl)]
    private static extern void CGContextRelease(nint context);
}
#endif
