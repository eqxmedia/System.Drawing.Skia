using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Internals;
using SkiaSharp;
using Xunit;

namespace System.Drawing.Skia.Tests.Internals;

public sealed class GradientShaderHelperTests
{
    [Theory]
    [InlineData(WrapMode.Tile, SKShaderTileMode.Repeat)]
    [InlineData(WrapMode.TileFlipX, SKShaderTileMode.Mirror)]
    [InlineData(WrapMode.TileFlipY, SKShaderTileMode.Mirror)]
    [InlineData(WrapMode.TileFlipXY, SKShaderTileMode.Mirror)]
    [InlineData(WrapMode.Clamp, SKShaderTileMode.Clamp)]
    [InlineData((WrapMode)99, SKShaderTileMode.Repeat)]
    public void ToSKShaderTileMode_MapsWrapModes(WrapMode wrapMode, SKShaderTileMode expected)
    {
        Assert.Equal(expected, GradientShaderHelper.ToSKShaderTileMode(wrapMode));
    }

    [Theory]
    [InlineData(WrapMode.Tile, SKShaderTileMode.Repeat, SKShaderTileMode.Repeat)]
    [InlineData(WrapMode.TileFlipX, SKShaderTileMode.Mirror, SKShaderTileMode.Repeat)]
    [InlineData(WrapMode.TileFlipY, SKShaderTileMode.Repeat, SKShaderTileMode.Mirror)]
    [InlineData(WrapMode.TileFlipXY, SKShaderTileMode.Mirror, SKShaderTileMode.Mirror)]
    [InlineData(WrapMode.Clamp, SKShaderTileMode.Decal, SKShaderTileMode.Decal)]
    public void ToSKShaderTileModes_MapsPerAxisModes(WrapMode wrapMode, SKShaderTileMode expectedX, SKShaderTileMode expectedY)
    {
        (SKShaderTileMode tileX, SKShaderTileMode tileY) = GradientShaderHelper.ToSKShaderTileModes(wrapMode, SKShaderTileMode.Decal);
        Assert.Equal(expectedX, tileX);
        Assert.Equal(expectedY, tileY);
    }

    [Fact]
    public void CreateSigmaBellBlend_HandlesBoundaryAndMiddleFocus()
    {
        Blend mid = GradientShaderHelper.CreateSigmaBellBlend(0.5f, 1f);
        Assert.Equal(17, mid.Positions.Length);
        Assert.Equal(0f, mid.Factors[0], 3);
        Assert.Equal(1f, mid.Factors[8], 3);
        Assert.Equal(0f, mid.Factors[16], 3);

        Blend left = GradientShaderHelper.CreateSigmaBellBlend(0f, 0.8f);
        Assert.Equal(0.8f, left.Factors[0], 3);
        Assert.Equal(0f, left.Factors[16], 3);

        Blend right = GradientShaderHelper.CreateSigmaBellBlend(1f, 0.6f);
        Assert.Equal(0f, right.Factors[0], 3);
        Assert.Equal(0.6f, right.Factors[16], 3);
    }

    [Fact]
    public void CreateTriangularBlend_HandlesZeroOneAndMiddleFocus()
    {
        Blend zero = GradientShaderHelper.CreateTriangularBlend(0f, 0.7f);
        Assert.Equal(new float[] { 0f, 1f }, zero.Positions);
        Assert.Equal(new float[] { 0.7f, 0f }, zero.Factors);

        Blend one = GradientShaderHelper.CreateTriangularBlend(1f, 0.9f);
        Assert.Equal(new float[] { 0f, 1f }, one.Positions);
        Assert.Equal(new float[] { 0f, 0.9f }, one.Factors);

        Blend mid = GradientShaderHelper.CreateTriangularBlend(0.3f, 0.5f);
        Assert.Equal(new float[] { 0f, 0.3f, 1f }, mid.Positions);
        Assert.Equal(new float[] { 0f, 0.5f, 0f }, mid.Factors);
    }

    [Fact]
    public void BuildStops_HandlesDefaultBlendColorBlendAndInvalidInputs()
    {
        (SKColor[] defColors, float[] defPos) = GradientShaderHelper.BuildStops(Color.Red, Color.Blue, null, null);
        Assert.Equal(2, defColors.Length);
        Assert.Equal(new float[] { 0f, 1f }, defPos);

        var blend = new Blend(3) { Positions = [0f, 0.5f, 1f], Factors = [0f, 0.5f, 1f] };
        (SKColor[] bColors, float[] bPos) = GradientShaderHelper.BuildStops(Color.Black, Color.White, blend, null);
        Assert.Equal(3, bColors.Length);
        Assert.Equal(new float[] { 0f, 0.5f, 1f }, bPos);
        Assert.InRange(bColors[1].Red, (byte)126, (byte)129);

        var colorBlend = new ColorBlend(3)
        {
            Colors = [Color.Red, Color.Green, Color.Blue],
            Positions = [0f, 0.5f, 1f],
        };
        (SKColor[] cbColors, float[] cbPos) = GradientShaderHelper.BuildStops(Color.Black, Color.White, blend, colorBlend);
        Assert.Equal(3, cbColors.Length);
        Assert.Equal(new float[] { 0f, 0.5f, 1f }, cbPos);
        Assert.Equal(Color.Green.ToSKColor(), cbColors[1]);

        // Mismatched lengths fall back to default 2 stops.
        var badBlend = new Blend(2) { Positions = [0f], Factors = [0f, 1f] };
        (SKColor[] fbColors, float[] fbPos) = GradientShaderHelper.BuildStops(Color.Red, Color.Blue, badBlend, null);
        Assert.Equal(2, fbColors.Length);
        Assert.Equal(new float[] { 0f, 1f }, fbPos);
    }

    [Fact]
    public void CreateEllipticalPathGradientShader_SupportsDefaultBlendAndColorBlend()
    {
        var bounds = new RectangleF(0f, 0f, 40f, 20f);
        var center = new PointF(25f, 10f);

        using SKShader s1 = GradientShaderHelper.CreateEllipticalPathGradientShader(
            bounds,
            center,
            Color.Blue,
            0f,
            new GradientShaderHelper.PathGradientStyle(Color.Red, null, null, WrapMode.Clamp, SKMatrix.Identity));
        Assert.NotNull(s1);

        // Partial-range Blend exercises ring clamping at Radius 0 and 1.
        var partialBlend = new Blend(2) { Positions = [0.2f, 0.8f], Factors = [0.2f, 0.8f] };
        using SKShader s2 = GradientShaderHelper.CreateEllipticalPathGradientShader(
            bounds,
            center,
            Color.Blue,
            0.25f,
            new GradientShaderHelper.PathGradientStyle(Color.Red, partialBlend, null, WrapMode.Tile, SKMatrix.Identity));
        Assert.NotNull(s2);

        // Partial-range ColorBlend exercises ring clamping at Radius 0 and 1.
        var partialColorBlend = new ColorBlend(2)
        {
            Positions = [0.2f, 0.8f],
            Colors = [Color.Yellow, Color.Cyan],
        };
        using SKShader s3 = GradientShaderHelper.CreateEllipticalPathGradientShader(
            bounds,
            center,
            Color.Blue,
            0.1f,
            new GradientShaderHelper.PathGradientStyle(Color.Red, null, partialColorBlend, WrapMode.TileFlipXY, SKMatrix.Identity));
        Assert.NotNull(s3);
    }

    [Fact]
    public void CreatePathGradientShader_CoversFallbackFocusAreaClampAndTile()
    {
        var bounds = new RectangleF(0f, 0f, 20f, 20f);
        var center = new PointF(10f, 10f);

        // Fewer than 3 points falls back to radial gradient.
        using SKShader fallback = GradientShaderHelper.CreatePathGradientShader(
            [new PointF(0f, 0f), new PointF(20f, 20f)],
            bounds,
            center,
            [],
            PointF.Empty,
            new GradientShaderHelper.PathGradientStyle(Color.Red, null, null, WrapMode.Clamp, SKMatrix.Identity));
        Assert.NotNull(fallback);

        // Polygon mesh with FocusScales > 0 and Clamp (outer skirt) and empty surroundColors.
        PointF[] quad = [new PointF(0f, 0f), new PointF(20f, 0f), new PointF(20f, 20f), new PointF(0f, 20f)];
        using SKShader focusClamp = GradientShaderHelper.CreatePathGradientShader(
            quad,
            bounds,
            center,
            [Color.Blue, Color.Green],
            new PointF(0.3f, 0.4f),
            new GradientShaderHelper.PathGradientStyle(Color.Red, null, null, WrapMode.Clamp, SKMatrix.Identity));
        Assert.NotNull(focusClamp);

        // Polygon mesh with FocusScales == (0,0), Tile wrap mode, and ColorBlend.
        var cb = new ColorBlend(3)
        {
            Positions = [0f, 0.5f, 1f],
            Colors = [Color.Blue, Color.Green, Color.Red],
        };
        using SKShader tileMesh = GradientShaderHelper.CreatePathGradientShader(
            quad,
            bounds,
            center,
            [],
            PointF.Empty,
            new GradientShaderHelper.PathGradientStyle(Color.Red, null, cb, WrapMode.Tile, SKMatrix.Identity));
        Assert.NotNull(tileMesh);
    }
}
