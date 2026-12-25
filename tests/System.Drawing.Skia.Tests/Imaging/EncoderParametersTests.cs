using System.Drawing.Imaging;
using Xunit;

namespace System.Drawing.Skia.Tests.Imaging;

public sealed class EncoderParametersTests
{
    [Fact]
    public void DefaultConstructor_AllocatesSingleSlot()
    {
        using var parameters = new EncoderParameters();

        Assert.NotNull(parameters.Param);
        Assert.Single(parameters.Param);
        Assert.Null(parameters.Param[0]);
    }

    [Fact]
    public void CountConstructor_AllocatesRequestedSlotsAndDisposesChildren()
    {
        var quality = new EncoderParameter(Encoder.Quality, 85L);
        var compression = new EncoderParameter(Encoder.Compression, (long)EncoderValue.CompressionLZW);

        var parameters = new EncoderParameters(2);
        parameters.Param[0] = quality;
        parameters.Param[1] = compression;

        Assert.Equal(2, parameters.Param.Length);
        Assert.Same(quality, parameters.Param[0]);
        Assert.Same(compression, parameters.Param[1]);

        parameters.Dispose();

        // Disposing EncoderParameters disposes its contained EncoderParameter buffers.
        Assert.Null(quality.TryGetIntValue());
        Assert.Null(compression.TryGetIntValue());
    }

    [Fact]
    public void ZeroCountConstructor_CreatesEmptyParamArray()
    {
        using var parameters = new EncoderParameters(0);

        Assert.Empty(parameters.Param);
    }
}
