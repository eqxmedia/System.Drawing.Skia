namespace System.Drawing.Internals;

/// <summary>
/// Cross-platform coarse-band parallel loop helper for CPU scanline and pixel buffer operations.
/// Automatically falls back to sequential execution on single-core hosts, WebAssembly, and small images.
/// </summary>
internal static class ParallelScanlineHelper
{
    public const int DefaultMinPixels = 32_768;
    private const int MinRowsForParallel = 16;
    private const int MinRowsPerBand = 8;
    private const int MinElementsPerChunk = 8_192;

    private static bool IsMultiCoreHost => !OperatingSystem.IsBrowser() && Environment.ProcessorCount > 1;

    /// <summary>
    /// Executes <paramref name="body"/> across contiguous horizontal row bands covering
    /// [<paramref name="startRow"/>, <paramref name="endRow"/>).
    /// </summary>
    public static void ForRowBands(
        int startRow,
        int endRow,
        int rowWidth,
        Action<int, int> body,
        int minPixels = DefaultMinPixels)
    {
        int rowCount = endRow - startRow;
        if (rowCount <= 0)
        {
            return;
        }

        if (!IsMultiCoreHost
            || rowCount < MinRowsForParallel
            || (long)rowCount * rowWidth < minPixels)
        {
            body(startRow, endRow);
            return;
        }

        int bandCount = Math.Min(Environment.ProcessorCount, rowCount / MinRowsPerBand);
        if (bandCount <= 1)
        {
            body(startRow, endRow);
            return;
        }

        Parallel.For(0, bandCount, band =>
        {
            int bandStart = startRow + (int)((long)band * rowCount / bandCount);
            int bandEnd = startRow + (int)((long)(band + 1) * rowCount / bandCount);
            if (bandEnd > bandStart)
            {
                body(bandStart, bandEnd);
            }
        });
    }

    /// <summary>
    /// Executes <paramref name="body"/> across contiguous element chunks covering [0, <paramref name="count"/>).
    /// </summary>
    public static void ForRangeChunks(
        int count,
        Action<int, int> body,
        int minElements = DefaultMinPixels)
    {
        if (count <= 0)
        {
            return;
        }

        if (!IsMultiCoreHost || count < minElements)
        {
            body(0, count);
            return;
        }

        int chunkCount = Math.Min(Environment.ProcessorCount, count / MinElementsPerChunk);
        if (chunkCount <= 1)
        {
            body(0, count);
            return;
        }

        Parallel.For(0, chunkCount, chunk =>
        {
            int start = (int)((long)chunk * count / chunkCount);
            int end = (int)((long)(chunk + 1) * count / chunkCount);
            if (end > start)
            {
                body(start, end);
            }
        });
    }
}
