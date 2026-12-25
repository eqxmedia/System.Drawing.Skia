using System.Drawing.Printing;
using Xunit;

namespace System.Drawing.Skia.Tests.Printing;

public sealed class PaperSizeTests
{
    [Fact]
    public void DefaultConstructor_SetsCustomKindAndAllowsMutationEvenAfterRawKindChange()
    {
        var paper = new PaperSize();

        Assert.Equal(PaperKind.Custom, paper.Kind);
        Assert.Equal(string.Empty, paper.PaperName);
        Assert.Equal(850, paper.Width);
        Assert.Equal(1100, paper.Height);

        paper.RawKind = (int)PaperKind.A4;
        Assert.Equal(PaperKind.A4, paper.Kind);
        Assert.Equal((int)PaperKind.A4, paper.RawKind);

        // Default-constructed PaperSize permits mutating Width/Height/PaperName
        paper.PaperName = "Custom A4";
        paper.Width = 827;
        paper.Height = 1169;

        Assert.Equal("Custom A4", paper.PaperName);
        Assert.Equal(827, paper.Width);
        Assert.Equal(1169, paper.Height);
    }

    [Fact]
    public void NamedConstructor_SetsCustomPropertiesAndToString()
    {
        var paper = new PaperSize("IndexCard", 300, 500);

        Assert.Equal(PaperKind.Custom, paper.Kind);
        Assert.Equal("IndexCard", paper.PaperName);
        Assert.Equal(300, paper.Width);
        Assert.Equal(500, paper.Height);
        Assert.Equal("[PaperSize IndexCard Kind=Custom Height=500 Width=300]", paper.ToString());
    }

    [Fact]
    public void InternalConstructor_NonCustomKind_RejectsPropertyMutation()
    {
        var letter = new PaperSize(PaperKind.Letter, "Letter", 850, 1100);

        Assert.Equal(PaperKind.Letter, letter.Kind);
        Assert.Throws<ArgumentException>(() => letter.Width = 900);
        Assert.Throws<ArgumentException>(() => letter.Height = 1200);
        Assert.Throws<ArgumentException>(() => letter.PaperName = "Modified");
    }

    [Fact]
    public void RawKind_AboveKnownMaximum_ReportsCustomKind()
    {
        var paper = new PaperSize();
        paper.RawKind = 9999;

        Assert.Equal(9999, paper.RawKind);
        Assert.Equal(PaperKind.Custom, paper.Kind);
    }
}
