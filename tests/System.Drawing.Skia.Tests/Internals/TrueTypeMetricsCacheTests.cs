using System.Drawing.Internals;
using SkiaSharp;
using Xunit;

namespace System.Drawing.Skia.Tests.Internals;

public sealed class TrueTypeMetricsCacheTests
{
    [Fact]
    public void GetMetrics_NullTypeface_ReturnsFallbackDesignMetrics()
    {
        TrueTypeMetricsCache.DesignMetrics fallback = TrueTypeMetricsCache.GetMetrics(null);

        Assert.Equal(2048, fallback.EmHeight);
        Assert.Equal(1854, fallback.CellAscent);
        Assert.Equal(434, fallback.CellDescent);
        Assert.Equal(2355, fallback.LineSpacing);
    }

    [Fact]
    public void GetMetrics_SystemDefaultAndNamedTypefaces_ReturnsCachedPositiveMetrics()
    {
        using SKTypeface defaultTypeface = SKTypeface.Default;
        TrueTypeMetricsCache.DesignMetrics first = TrueTypeMetricsCache.GetMetrics(defaultTypeface);
        TrueTypeMetricsCache.DesignMetrics second = TrueTypeMetricsCache.GetMetrics(defaultTypeface);

        Assert.Same(first, second);
        Assert.True(first.EmHeight > 0);
        Assert.True(first.CellAscent > 0);
        Assert.True(first.CellDescent >= 0);
        Assert.True(first.LineSpacing >= first.CellAscent + first.CellDescent);

        string[] families = ["Arial", "DejaVu Sans", "Courier New", "Liberation Mono"];
        foreach (string family in families)
        {
            using SKTypeface? tf = SKTypeface.FromFamilyName(family);
            if (tf is not null)
            {
                TrueTypeMetricsCache.DesignMetrics metrics = TrueTypeMetricsCache.GetMetrics(tf);
                Assert.True(metrics.EmHeight > 0);
                Assert.True(metrics.LineSpacing > 0);
            }
        }
    }
}
