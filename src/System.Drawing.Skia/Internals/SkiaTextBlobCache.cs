using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using SkiaSharp;

namespace System.Drawing.Internals;

/// <summary>
/// Bounded per-<see cref="SKFont"/> cache of position-independent immutable <see cref="SKTextBlob"/> runs
/// built at origin <c>(0, 0)</c> along with their pre-fetched <see cref="SKTextBlob.Bounds"/> and advance width.
/// Reusing immutable text blobs across repeated draws of chart labels, HUD strings, and UI text eliminates
/// per-call glyph positioning, <see cref="SKTextBlobBuilder"/> P/Invokes, native <c>SkTextBlob</c> heap churn,
/// and <c>HandleDictionary</c> lock contention.
/// </summary>
internal static class SkiaTextBlobCache
{
    private const int MaxCachedStringLength = 96;
    private const int MaxBlobsPerFont = 384;

    private static readonly ConditionalWeakTable<SKFont, ConcurrentDictionary<BlobKey, Entry>> s_cache = new();

    internal readonly record struct BlobKey(string Text, int AdvanceMode, int QuantizedWidthFactor, int QuantizedTolerance);

    internal sealed class Entry(SKTextBlob? blob, SKRect bounds, float renderedWidth)
    {
        public SKTextBlob? Blob { get; } = blob;
        public SKRect Bounds { get; } = bounds;
        public float RenderedWidth { get; } = renderedWidth;
    }

    public static bool CanCache(string text)
        => text.Length is > 0 and <= MaxCachedStringLength;

    public static BlobKey CreateKey(string text, int advanceMode, float drawWidthFactor, float tolerancePx)
        => new(text, advanceMode, QuantizeFactor(drawWidthFactor), QuantizeFactor(tolerancePx));

    public static bool TryGet(
        SKFont renderFont,
        BlobKey key,
        out Entry? entry)
    {
        if (!CanCache(key.Text))
        {
            entry = null;
            return false;
        }

        if (s_cache.TryGetValue(renderFont, out ConcurrentDictionary<BlobKey, Entry>? fontMap))
        {
            return fontMap.TryGetValue(key, out entry);
        }

        entry = null;
        return false;
    }

    public static Entry StoreOrWrap(
        SKFont renderFont,
        BlobKey key,
        SKTextBlob? builtBlob,
        float renderedWidth,
        out bool cachedInTable)
    {
        SKRect bounds = builtBlob?.Bounds ?? SKRect.Empty;
        var created = new Entry(builtBlob, bounds, renderedWidth);
        if (!CanCache(key.Text) || builtBlob is null)
        {
            cachedInTable = false;
            return created;
        }

        ConcurrentDictionary<BlobKey, Entry> fontMap = s_cache.GetOrCreateValue(renderFont);
        if (fontMap.TryGetValue(key, out Entry? existing))
        {
            builtBlob.Dispose();
            cachedInTable = true;
            return existing;
        }

        if (fontMap.Count >= MaxBlobsPerFont)
        {
            cachedInTable = false;
            return created;
        }

        if (fontMap.TryAdd(key, created))
        {
            cachedInTable = true;
            return created;
        }

        builtBlob.Dispose();
        cachedInTable = true;
        return fontMap[key];
    }

    private static int QuantizeFactor(float factor)
        => (int)MathF.Round(factor * 16384f);
}
