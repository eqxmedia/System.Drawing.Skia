using System.Drawing.Internals;
using SkiaSharp;
using Xunit;

namespace System.Drawing.Skia.Tests.Internals;

public sealed class SkiaTextBlobCacheTests
{
    [Fact]
    public void CanCache_EnforcesLengthBounds()
    {
        Assert.False(SkiaTextBlobCache.CanCache(string.Empty));
        Assert.True(SkiaTextBlobCache.CanCache("Chart Label"));
        Assert.True(SkiaTextBlobCache.CanCache(new string('A', 96)));
        Assert.False(SkiaTextBlobCache.CanCache(new string('A', 97)));
    }

    [Fact]
    public void StoreOrWrapAndTryGet_ReusesImmutableBlobAndIsolatesKeys()
    {
        using var font = new SKFont(SKTypeface.Default, 16f);
        SkiaTextBlobCache.BlobKey keyA = SkiaTextBlobCache.CreateKey("Metric 42", advanceMode: 1, drawWidthFactor: 1.03f, tolerancePx: 16f);
        SkiaTextBlobCache.BlobKey keyB = SkiaTextBlobCache.CreateKey("Metric 42", advanceMode: 2, drawWidthFactor: 1.03f, tolerancePx: 16f);
        SkiaTextBlobCache.BlobKey keyEllipsis = SkiaTextBlobCache.CreateKey("Metric 42", advanceMode: 1, drawWidthFactor: 1.03f, tolerancePx: -2f);

        Assert.False(SkiaTextBlobCache.TryGet(font, keyA, out _));

        SKTextBlob blobA = SKTextBlob.Create("Metric 42", font)!;
        SkiaTextBlobCache.Entry storedA = SkiaTextBlobCache.StoreOrWrap(font, keyA, blobA, 68f, out bool cachedA);
        Assert.True(cachedA);
        Assert.Same(blobA, storedA.Blob);
        Assert.Equal(68f, storedA.RenderedWidth);
        Assert.False(storedA.Bounds.IsEmpty);

        Assert.True(SkiaTextBlobCache.TryGet(font, keyA, out SkiaTextBlobCache.Entry? hitA));
        Assert.Same(storedA, hitA);

        // Duplicate insertion for an existing key disposes the redundant blob and returns the existing entry.
        SKTextBlob duplicateBlob = SKTextBlob.Create("Metric 42", font)!;
        SkiaTextBlobCache.Entry dupResult = SkiaTextBlobCache.StoreOrWrap(font, keyA, duplicateBlob, 68f, out bool cachedDup);
        Assert.True(cachedDup);
        Assert.Same(storedA, dupResult);

        // Different AdvanceMode or tolerance misses keyA.
        Assert.False(SkiaTextBlobCache.TryGet(font, keyB, out _));
        Assert.False(SkiaTextBlobCache.TryGet(font, keyEllipsis, out _));
    }

    [Fact]
    public void StoreOrWrap_UncacheableOrNullBlob_ReturnsUncachedWrapper()
    {
        using var font = new SKFont(SKTypeface.Default, 14f);
        string longText = new('X', 120);
        SkiaTextBlobCache.BlobKey longKey = SkiaTextBlobCache.CreateKey(longText, advanceMode: 0, drawWidthFactor: 1f, tolerancePx: 14f);

        Assert.False(SkiaTextBlobCache.TryGet(font, longKey, out _));

        using SKTextBlob longBlob = SKTextBlob.Create(longText, font)!;
        SkiaTextBlobCache.Entry uncached = SkiaTextBlobCache.StoreOrWrap(font, longKey, longBlob, 500f, out bool cachedLong);
        Assert.False(cachedLong);
        Assert.Same(longBlob, uncached.Blob);

        SkiaTextBlobCache.BlobKey validKey = SkiaTextBlobCache.CreateKey("NullBlob", advanceMode: 0, drawWidthFactor: 1f, tolerancePx: 14f);
        SkiaTextBlobCache.Entry nullEntry = SkiaTextBlobCache.StoreOrWrap(font, validKey, builtBlob: null, 0f, out bool cachedNull);
        Assert.False(cachedNull);
        Assert.Null(nullEntry.Blob);
        Assert.Equal(SKRect.Empty, nullEntry.Bounds);
    }
}
