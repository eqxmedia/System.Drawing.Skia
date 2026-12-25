#if BROWSER
using System.Runtime.InteropServices.JavaScript;
using SkiaSharp;

namespace System.Drawing.Internals;

internal static partial class BrowserScreenCapture
{
    internal const string ScreenFrameProviderDataKey = "System.Drawing.Skia.Browser.ScreenFrameProvider";
    internal const string ScreenCanvasIdDataKey = "System.Drawing.Skia.Browser.ScreenCanvasId";
    internal const string GlobalVideoPropertyName = "__systemDrawingSkiaScreenVideo";
    internal const string ScreenCanvasAttribute = "data-system-drawing-skia-screen";

    private static JSObject? s_scratchCanvas;
    private static JSObject? s_scratchContext;

    public static SKBitmap Capture(int sourceX, int sourceY, int width, int height)
    {
        // Tier 1: Host-registered frame provider via AppContext.SetData.
        if (TryCaptureFromFrameProvider(sourceX, sourceY, width, height, out SKBitmap? providedBitmap))
        {
            return providedBitmap!;
        }

        // Tier 2: Active getDisplayMedia() <video> element registered on globalThis.__systemDrawingSkiaScreenVideo.
        if (TryCaptureFromDisplayVideo(sourceX, sourceY, width, height, out SKBitmap? videoBitmap))
        {
            return videoBitmap!;
        }

        // Tier 3: Zero-permission capture of the primary visible in-page <canvas> element.
        if (TryCaptureFromPageCanvas(sourceX, sourceY, width, height, out SKBitmap? canvasBitmap))
        {
            return canvasBitmap!;
        }

        throw new InvalidOperationException(
            "No readable screen capture source is available in the browser. "
            + "Register an active getDisplayMedia() <video> on globalThis.__systemDrawingSkiaScreenVideo, "
            + "set AppContext.SetData(\"System.Drawing.Skia.Browser.ScreenFrameProvider\", provider), "
            + "or ensure a visible readable <canvas> element is present in the DOM.");
    }

    private static bool TryCaptureFromFrameProvider(
        int sourceX,
        int sourceY,
        int width,
        int height,
        out SKBitmap? bitmap)
    {
        bitmap = null;
        object? provider = AppContext.GetData(ScreenFrameProviderDataKey);
        if (provider is null)
        {
            return false;
        }

        try
        {
            if (provider is Func<SKBitmap?> bitmapProvider)
            {
                using SKBitmap? fullFrame = bitmapProvider();
                if (fullFrame is null || fullFrame.Width <= 0 || fullFrame.Height <= 0)
                {
                    return false;
                }

                var cropped = new SKBitmap(width, height, SKColorType.Rgba8888, SKAlphaType.Premul);
                using var canvas = new SKCanvas(cropped);
                canvas.Clear(SKColors.Transparent);
                canvas.DrawBitmap(fullFrame, -sourceX, -sourceY);
                bitmap = cropped;
                return true;
            }

            if (provider is Func<(byte[] RgbaPixels, int Width, int Height, int RowBytes)?> rawProvider)
            {
                (byte[] RgbaPixels, int Width, int Height, int RowBytes)? frame = rawProvider();
                if (frame is not { } f || f.RgbaPixels is null || f.Width <= 0 || f.Height <= 0 || f.RowBytes <= 0)
                {
                    return false;
                }

                bitmap = CropRgbaBuffer(f.RgbaPixels, f.Width, f.Height, f.RowBytes, sourceX, sourceY, width, height);
                return true;
            }
        }
        catch
        {
            return false;
        }

        return false;
    }

    private static bool TryCaptureFromDisplayVideo(
        int sourceX,
        int sourceY,
        int width,
        int height,
        out SKBitmap? bitmap)
    {
        bitmap = null;

        try
        {
            using JSObject? video = JSHost.GlobalThis.GetPropertyAsJSObject(GlobalVideoPropertyName);
            if (video is null)
            {
                return false;
            }

            int readyState = video.GetPropertyAsInt32("readyState");
            int videoWidth = video.GetPropertyAsInt32("videoWidth");
            int videoHeight = video.GetPropertyAsInt32("videoHeight");
            if (readyState < 2 || videoWidth <= 0 || videoHeight <= 0)
            {
                return false;
            }

            if (!HasLiveVideoTrack(video))
            {
                return false;
            }

            return TryCaptureDrawableSource(video, videoWidth, videoHeight, sourceX, sourceY, width, height, out bitmap);
        }
        catch
        {
            return false;
        }
    }

    private static bool HasLiveVideoTrack(JSObject video)
    {
        using JSObject? stream = video.GetPropertyAsJSObject("srcObject");
        if (stream is null)
        {
            // Allow plain <video> elements without MediaStream srcObject if they have live video dimensions.
            return true;
        }

        using JSObject? tracks = GetVideoTracks(stream);
        if (tracks is null)
        {
            return false;
        }

        int count = tracks.GetPropertyAsInt32("length");
        for (int i = 0; i < count; i++)
        {
            using JSObject? track = ReflectGetIndex(tracks, i);
            if (track is not null && string.Equals(track.GetPropertyAsString("readyState"), "live", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static bool TryCaptureFromPageCanvas(
        int sourceX,
        int sourceY,
        int width,
        int height,
        out SKBitmap? bitmap)
    {
        bitmap = null;

        try
        {
            if (AppContext.GetData(ScreenCanvasIdDataKey) is string configuredId && !string.IsNullOrWhiteSpace(configuredId))
            {
                string elementId = configuredId.Trim();
                if (elementId.StartsWith('#'))
                {
                    elementId = elementId[1..];
                }

                if (elementId.Length > 0)
                {
                    using JSObject? byId = GetElementById(elementId);
                    if (byId is not null && !IsScratchCanvas(byId))
                    {
                        int cw = byId.GetPropertyAsInt32("width");
                        int ch = byId.GetPropertyAsInt32("height");
                        if (cw > 0 && ch > 0 && TryCaptureDrawableSource(byId, cw, ch, sourceX, sourceY, width, height, out bitmap))
                        {
                            return true;
                        }
                    }
                }
            }

            using JSObject? tagged = QuerySelector($"canvas[{ScreenCanvasAttribute}]");
            if (tagged is not null && !IsScratchCanvas(tagged))
            {
                int cw = tagged.GetPropertyAsInt32("width");
                int ch = tagged.GetPropertyAsInt32("height");
                if (cw > 0 && ch > 0 && TryCaptureDrawableSource(tagged, cw, ch, sourceX, sourceY, width, height, out bitmap))
                {
                    return true;
                }
            }

            using JSObject? nodeList = QuerySelectorAll("canvas");
            if (nodeList is null)
            {
                return false;
            }

            int count = nodeList.GetPropertyAsInt32("length");
            JSObject? bestCanvas = null;
            long bestArea = 0;
            int bestWidth = 0;
            int bestHeight = 0;

            try
            {
                for (int i = 0; i < count; i++)
                {
                    JSObject? candidate = ReflectGetIndex(nodeList, i);
                    if (candidate is null)
                    {
                        continue;
                    }

                    if (IsScratchCanvas(candidate))
                    {
                        candidate.Dispose();
                        continue;
                    }

                    int cw = candidate.GetPropertyAsInt32("width");
                    int ch = candidate.GetPropertyAsInt32("height");
                    if (cw <= 0 || ch <= 0)
                    {
                        candidate.Dispose();
                        continue;
                    }

                    using JSObject? rect = GetBoundingClientRect(candidate);
                    double rectW = rect?.GetPropertyAsDouble("width") ?? 0;
                    double rectH = rect?.GetPropertyAsDouble("height") ?? 0;
                    if (rectW <= 0 || rectH <= 0)
                    {
                        candidate.Dispose();
                        continue;
                    }

                    long area = (long)cw * ch;
                    if (area > bestArea)
                    {
                        bestCanvas?.Dispose();
                        bestCanvas = candidate;
                        bestArea = area;
                        bestWidth = cw;
                        bestHeight = ch;
                    }
                    else
                    {
                        candidate.Dispose();
                    }
                }

                if (bestCanvas is null)
                {
                    return false;
                }

                return TryCaptureDrawableSource(bestCanvas, bestWidth, bestHeight, sourceX, sourceY, width, height, out bitmap);
            }
            finally
            {
                bestCanvas?.Dispose();
            }
        }
        catch
        {
            return false;
        }
    }

    private static bool TryCaptureDrawableSource(
        JSObject source,
        int sourceWidth,
        int sourceHeight,
        int sourceX,
        int sourceY,
        int width,
        int height,
        out SKBitmap? bitmap)
    {
        bitmap = null;

        EnsureScratchCanvas(width, height);
        JSObject ctx = s_scratchContext!;
        ClearRect(ctx, 0, 0, width, height);

        int srcStartX = Math.Max(0, sourceX);
        int srcStartY = Math.Max(0, sourceY);
        int srcEndX = Math.Min(sourceWidth, sourceX + width);
        int srcEndY = Math.Min(sourceHeight, sourceY + height);
        int copyWidth = srcEndX - srcStartX;
        int copyHeight = srcEndY - srcStartY;

        if (copyWidth > 0 && copyHeight > 0)
        {
            int dstX = srcStartX - sourceX;
            int dstY = srcStartY - sourceY;
            DrawImage(ctx, source, srcStartX, srcStartY, copyWidth, copyHeight, dstX, dstY, copyWidth, copyHeight);
        }

        using JSObject? imageData = GetImageData(ctx, 0, 0, width, height);
        if (imageData is null)
        {
            return false;
        }

        using JSObject? data = imageData.GetPropertyAsJSObject("data");
        if (data is null)
        {
            return false;
        }

        byte[] rgbaBytes = CopyToByteArray(data);
        int expectedBytes = width * height * 4;
        if (rgbaBytes.Length < expectedBytes)
        {
            return false;
        }

        bitmap = CreateUnpremulRgbaBitmap(rgbaBytes, width, height);
        return true;
    }

    private static void EnsureScratchCanvas(int width, int height)
    {
        if (s_scratchCanvas is null || s_scratchContext is null)
        {
            s_scratchCanvas = CreateElement("canvas");
            s_scratchCanvas.SetProperty("width", width);
            s_scratchCanvas.SetProperty("height", height);
            s_scratchContext = GetCanvas2DContext(s_scratchCanvas, "2d")
                ?? throw new InvalidOperationException("Failed to acquire 2D canvas context for browser screen capture.");
            return;
        }

        if (s_scratchCanvas.GetPropertyAsInt32("width") != width)
        {
            s_scratchCanvas.SetProperty("width", width);
        }

        if (s_scratchCanvas.GetPropertyAsInt32("height") != height)
        {
            s_scratchCanvas.SetProperty("height", height);
        }
    }

    private static bool IsScratchCanvas(JSObject candidate)
        => s_scratchCanvas is not null && ObjectIs(candidate, s_scratchCanvas);

    private static unsafe SKBitmap CreateUnpremulRgbaBitmap(byte[] rgbaBytes, int width, int height)
    {
        var bitmap = new SKBitmap(width, height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        int totalBytes = width * height * 4;
        fixed (byte* src = rgbaBytes)
        {
            Buffer.MemoryCopy(src, (void*)bitmap.GetPixels(), totalBytes, totalBytes);
        }

        return bitmap;
    }

    private static unsafe SKBitmap CropRgbaBuffer(
        byte[] sourcePixels,
        int sourceWidth,
        int sourceHeight,
        int sourceRowBytes,
        int sourceX,
        int sourceY,
        int width,
        int height)
    {
        var result = new SKBitmap(width, height, SKColorType.Rgba8888, SKAlphaType.Premul);
        result.Erase(SKColors.Transparent);

        int srcStartX = Math.Max(0, sourceX);
        int srcStartY = Math.Max(0, sourceY);
        int srcEndX = Math.Min(sourceWidth, sourceX + width);
        int srcEndY = Math.Min(sourceHeight, sourceY + height);

        int copyWidth = srcEndX - srcStartX;
        int copyHeight = srcEndY - srcStartY;
        if (copyWidth <= 0 || copyHeight <= 0)
        {
            return result;
        }

        int dstStartX = srcStartX - sourceX;
        int dstStartY = srcStartY - sourceY;
        int dstRowBytes = result.RowBytes;
        int copyBytes = copyWidth * 4;
        byte* dstBase = (byte*)result.GetPixels();

        fixed (byte* srcBase = sourcePixels)
        {
            for (int row = 0; row < copyHeight; row++)
            {
                int srcOffset = ((srcStartY + row) * sourceRowBytes) + (srcStartX * 4);
                if (srcOffset < 0 || srcOffset + copyBytes > sourcePixels.Length)
                {
                    break;
                }

                byte* dstRow = dstBase + ((dstStartY + row) * dstRowBytes) + (dstStartX * 4);
                Buffer.MemoryCopy(srcBase + srcOffset, dstRow, copyBytes, copyBytes);
            }
        }

        return result;
    }

    [JSImport("globalThis.document.createElement")]
    private static partial JSObject CreateElement(string tagName);

    [JSImport("globalThis.document.getElementById")]
    private static partial JSObject? GetElementById(string elementId);

    [JSImport("globalThis.document.querySelector")]
    private static partial JSObject? QuerySelector(string selector);

    [JSImport("globalThis.document.querySelectorAll")]
    private static partial JSObject? QuerySelectorAll(string selector);

    [JSImport("globalThis.Reflect.get")]
    private static partial JSObject? ReflectGetIndex(JSObject target, int index);

    [JSImport("globalThis.Object.is")]
    private static partial bool ObjectIs(JSObject a, JSObject b);

    [JSImport("globalThis.Element.prototype.getBoundingClientRect.call")]
    private static partial JSObject? GetBoundingClientRect(JSObject element);

    [JSImport("globalThis.MediaStream.prototype.getVideoTracks.call")]
    private static partial JSObject? GetVideoTracks(JSObject mediaStream);

    [JSImport("globalThis.HTMLCanvasElement.prototype.getContext.call")]
    private static partial JSObject? GetCanvas2DContext(JSObject canvas, string contextId);

    [JSImport("globalThis.CanvasRenderingContext2D.prototype.clearRect.call")]
    private static partial void ClearRect(JSObject context, double x, double y, double width, double height);

    [JSImport("globalThis.CanvasRenderingContext2D.prototype.drawImage.call")]
    private static partial void DrawImage(
        JSObject context,
        JSObject image,
        double sx,
        double sy,
        double sw,
        double sh,
        double dx,
        double dy,
        double dw,
        double dh);

    [JSImport("globalThis.CanvasRenderingContext2D.prototype.getImageData.call")]
    private static partial JSObject? GetImageData(JSObject context, double sx, double sy, double sw, double sh);

    [JSImport("globalThis.Uint8Array.from")]
    private static partial byte[] CopyToByteArray(JSObject typedArray);
}
#endif
