using System.Drawing.Printing;
using Xunit;

namespace System.Drawing.Skia.Tests.Printing;

public sealed class PrinterResolutionTests
{
    [Fact]
    public void DefaultConstructor_SetsCustomKindAndFormatsXY()
    {
        var resolution = new PrinterResolution();

        Assert.Equal(PrinterResolutionKind.Custom, resolution.Kind);
        Assert.Equal(0, resolution.X);
        Assert.Equal(0, resolution.Y);

        resolution.X = 1200;
        resolution.Y = 600;
        Assert.Equal("[PrinterResolution X=1200 Y=600]", resolution.ToString());
    }

    [Fact]
    public void StandardKind_FormatsKindInToString()
    {
        var resolution = new PrinterResolution(PrinterResolutionKind.High, 600, 600);

        Assert.Equal(PrinterResolutionKind.High, resolution.Kind);
        Assert.Equal(600, resolution.X);
        Assert.Equal(600, resolution.Y);
        Assert.Equal("[PrinterResolution High]", resolution.ToString());
    }
}
