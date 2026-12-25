using System.Drawing.Imaging;
using Xunit;

namespace System.Drawing.Skia.Tests.Imaging;

public sealed class FrameDimensionTests
{
    [Fact]
    public void BuiltInDimensions_HaveDistinctGuidsAndExpectedToString()
    {
        Assert.Equal("Time", FrameDimension.Time.ToString());
        Assert.Equal("Resolution", FrameDimension.Resolution.ToString());
        Assert.Equal("Page", FrameDimension.Page.ToString());

        Assert.NotEqual(FrameDimension.Time.Guid, FrameDimension.Page.Guid);
        Assert.NotEqual(FrameDimension.Time.Guid, FrameDimension.Resolution.Guid);
        Assert.NotEqual(FrameDimension.Page.Guid, FrameDimension.Resolution.Guid);
    }

    [Fact]
    public void EqualityAndCustomDimension_WorkByGuid()
    {
        var samePage = new FrameDimension(FrameDimension.Page.Guid);
        Assert.Equal(FrameDimension.Page, samePage);
        Assert.Equal(FrameDimension.Page.GetHashCode(), samePage.GetHashCode());
        Assert.Equal("Page", samePage.ToString());

        Guid customGuid = new("11111111-2222-3333-4444-555555555555");
        var custom1 = new FrameDimension(customGuid);
        var custom2 = new FrameDimension(customGuid);

        Assert.Equal(custom1, custom2);
        Assert.Equal(custom1.GetHashCode(), custom2.GetHashCode());
        Assert.Equal($"[FrameDimension: {customGuid}]", custom1.ToString());
        Assert.NotEqual(FrameDimension.Time, custom1);
        Assert.False(custom1.Equals(null));
    }
}
