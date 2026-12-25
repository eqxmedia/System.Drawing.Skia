using Xunit;

namespace System.Drawing.Skia.Tests;

public sealed class SystemIconsTests
{
    [Fact]
    public void StandardIconProperties_Return32x32RenderedIcons()
    {
        Icon[] icons =
        [
            SystemIcons.Application,
            SystemIcons.Asterisk,
            SystemIcons.Error,
            SystemIcons.Exclamation,
            SystemIcons.Hand,
            SystemIcons.Information,
            SystemIcons.Question,
            SystemIcons.Warning,
            SystemIcons.WinLogo,
            SystemIcons.Shield,
        ];

        foreach (Icon icon in icons)
        {
            Assert.NotNull(icon);
            Assert.Equal(32, icon.Width);
            Assert.Equal(32, icon.Height);

            using Bitmap bmp = icon.ToBitmap();
            Assert.True(HasVisiblePixels(bmp));
        }
    }

    [Fact]
    public void AliasProperties_ShareExpectedInstances()
    {
        Assert.Same(SystemIcons.Error, SystemIcons.Hand);
        Assert.Same(SystemIcons.Asterisk, SystemIcons.Information);
        Assert.Same(SystemIcons.Exclamation, SystemIcons.Warning);
        Assert.Same(SystemIcons.Application, SystemIcons.WinLogo);
    }

    [Theory]
    [InlineData(StockIconId.Application)]
    [InlineData(StockIconId.Error)]
    [InlineData(StockIconId.Warning)]
    [InlineData(StockIconId.Info)]
    [InlineData(StockIconId.Help)]
    [InlineData(StockIconId.Shield)]
    [InlineData(StockIconId.Folder)]
    public void GetStockIcon_DefaultAndSmallOptions_ReturnExpectedSizes(StockIconId id)
    {
        using Icon defaultIcon = SystemIcons.GetStockIcon(id, StockIconOptions.Default);
        using Icon smallIcon = SystemIcons.GetStockIcon(id, StockIconOptions.SmallIcon);

        Assert.Equal(32, defaultIcon.Width);
        Assert.Equal(32, defaultIcon.Height);
        Assert.Equal(16, smallIcon.Width);
        Assert.Equal(16, smallIcon.Height);

        using Bitmap defaultBmp = defaultIcon.ToBitmap();
        Assert.True(HasVisiblePixels(defaultBmp));
    }

    [Theory]
    [InlineData(16)]
    [InlineData(24)]
    [InlineData(48)]
    public void GetStockIcon_ExplicitSize_ReturnsRequestedSize(int size)
    {
        using Icon icon = SystemIcons.GetStockIcon(StockIconId.Shield, size);

        Assert.Equal(size, icon.Width);
        Assert.Equal(size, icon.Height);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-8)]
    public void GetStockIcon_NonPositiveSize_ThrowsArgumentOutOfRangeException(int size)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => SystemIcons.GetStockIcon(StockIconId.Application, size));
    }

    private static bool HasVisiblePixels(Bitmap bmp)
    {
        for (int y = 0; y < bmp.Height; y++)
        {
            for (int x = 0; x < bmp.Width; x++)
            {
                if (bmp.GetPixel(x, y).A > 0)
                {
                    return true;
                }
            }
        }

        return false;
    }
}
