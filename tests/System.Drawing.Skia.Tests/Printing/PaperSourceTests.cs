using System.Drawing.Printing;
using Xunit;

namespace System.Drawing.Skia.Tests.Printing;

public sealed class PaperSourceTests
{
    [Fact]
    public void DefaultConstructor_SetsCustomKindAndEmptyName()
    {
        var source = new PaperSource();

        Assert.Equal(PaperSourceKind.Custom, source.Kind);
        Assert.Equal((int)PaperSourceKind.Custom, source.RawKind);
        Assert.Equal(string.Empty, source.SourceName);
    }

    [Fact]
    public void Properties_RoundTripAndFormatToString()
    {
        var source = new PaperSource(PaperSourceKind.Upper, "Upper Tray");

        Assert.Equal(PaperSourceKind.Upper, source.Kind);
        Assert.Equal((int)PaperSourceKind.Upper, source.RawKind);
        Assert.Equal("Upper Tray", source.SourceName);
        Assert.Equal("[PaperSource Upper Tray Kind=Upper]", source.ToString());

        source.SourceName = "Manual Tray";
        source.RawKind = (int)PaperSourceKind.Manual;
        Assert.Equal(PaperSourceKind.Manual, source.Kind);
        Assert.Equal("Manual Tray", source.SourceName);
    }

    [Fact]
    public void RawKind_AtOrAboveCustom_ReportsCustomKind()
    {
        var source = new PaperSource
        {
            RawKind = (int)PaperSourceKind.Custom + 42,
        };

        Assert.Equal((int)PaperSourceKind.Custom + 42, source.RawKind);
        Assert.Equal(PaperSourceKind.Custom, source.Kind);
    }
}
