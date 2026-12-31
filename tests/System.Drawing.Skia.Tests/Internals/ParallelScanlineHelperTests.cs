using System.Drawing.Internals;
using Xunit;

namespace System.Drawing.Skia.Tests.Internals;

public sealed class ParallelScanlineHelperTests
{
    [Fact]
    public void ForRowBands_VisitsEveryRowExactlyOnceForSmallAndLargeInputs()
    {
        int[] smallHits = new int[12];
        ParallelScanlineHelper.ForRowBands(2, 10, 16, (start, end) =>
        {
            for (int y = start; y < end; y++)
            {
                Interlocked.Increment(ref smallHits[y]);
            }
        });

        for (int y = 0; y < smallHits.Length; y++)
        {
            Assert.Equal(y is >= 2 and < 10 ? 1 : 0, smallHits[y]);
        }

        const int Rows = 400;
        int[] largeHits = new int[Rows];
        ParallelScanlineHelper.ForRowBands(0, Rows, 512, (start, end) =>
        {
            for (int y = start; y < end; y++)
            {
                Interlocked.Increment(ref largeHits[y]);
            }
        });

        Assert.All(largeHits, count => Assert.Equal(1, count));
    }

    [Fact]
    public void ForRangeChunks_VisitsEveryElementExactlyOnceAndHandlesEmpty()
    {
        bool called = false;
        ParallelScanlineHelper.ForRangeChunks(0, (_, _) => called = true);
        Assert.False(called);

        const int Count = 100_000;
        int[] values = new int[Count];
        ParallelScanlineHelper.ForRangeChunks(Count, (start, end) =>
        {
            for (int i = start; i < end; i++)
            {
                values[i] = i + 1;
            }
        });

        Assert.Equal(1, values[0]);
        Assert.Equal(Count / 2, values[(Count / 2) - 1]);
        Assert.Equal(Count, values[Count - 1]);
    }
}
