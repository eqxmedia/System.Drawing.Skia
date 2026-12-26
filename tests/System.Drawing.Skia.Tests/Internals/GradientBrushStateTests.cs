using System.Drawing.Drawing2D;
using System.Drawing.Internals;
using SkiaSharp;
using Xunit;

namespace System.Drawing.Skia.Tests.Internals;

public sealed class GradientBrushStateTests
{
    [Fact]
    public void BlendTransformAndShaderInvalidation_WorkAndCopyIndependently()
    {
        using var state = new GradientBrushState(WrapMode.Tile);
        state.CachedShader = SKShader.CreateColor(SKColors.Red);
        Assert.NotNull(state.CachedShader);

        state.TranslateTransform(10f, 20f);
        Assert.Null(state.CachedShader);

        state.CachedShader = SKShader.CreateColor(SKColors.Blue);
        state.ScaleTransform(2f, 2f, MatrixOrder.Append);
        Assert.Null(state.CachedShader);

        state.RotateTransform(15f);
        state.RotateTransform(5f, MatrixOrder.Append);
        using var m = new Matrix();
        m.Translate(1f, 2f);
        state.MultiplyTransform(m);
        state.MultiplyTransform(m, MatrixOrder.Append);

        state.SetSigmaBellShape(0.5f, 1f);
        Assert.NotNull(state.RawBlend);
        Assert.False(state.TryGetInterpolationTranslucency(out _));

        state.InterpolationColors = new ColorBlend(2)
        {
            Colors = [Color.FromArgb(128, 255, 0, 0), Color.Blue],
            Positions = [0f, 1f],
        };
        Assert.True(state.TryGetInterpolationTranslucency(out bool translucent));
        Assert.True(translucent);

        using var copy = new GradientBrushState(WrapMode.Clamp);
        state.CopyTo(copy);
        Assert.Equal(WrapMode.Tile, copy.WrapMode);
        Assert.NotNull(copy.RawInterpolationColors);

        state.SetBlendTriangularShape(0.5f, 1f);
        using var copyBlend = new GradientBrushState(WrapMode.Clamp);
        state.CopyTo(copyBlend);
        Assert.NotNull(copyBlend.RawBlend);

        state.ResetTransform();
        using Matrix identity = state.Transform;
        Assert.True(identity.IsIdentity);

        using SKShader fillShader = SKShader.CreateColor(SKColors.Green);
        using SKPaint fillPaint = GradientBrushState.CreateFillPaint(fillShader);
        Assert.Equal(SKPaintStyle.Fill, fillPaint.Style);
    }
}
