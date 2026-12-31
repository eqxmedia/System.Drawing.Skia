using System.Drawing.Drawing2D;
using SkiaSharp;
using Xunit;

namespace System.Drawing.Skia.Tests.Drawing2D;

public sealed class PathGradientBrushTests
{
    [Fact]
    public void Constructors_InitializeBoundsCenterAndDefaults()
    {
        PointF[] ptsF = [new PointF(0f, 0f), new PointF(20f, 0f), new PointF(20f, 20f), new PointF(0f, 20f)];
        Point[] ptsI = [new Point(0, 0), new Point(20, 0), new Point(20, 20), new Point(0, 20)];

        using var b1 = new PathGradientBrush(ptsF);
        Assert.Equal(new RectangleF(0f, 0f, 20f, 20f), b1.Rectangle);
        Assert.Equal(new PointF(10f, 10f), b1.CenterPoint);
        Assert.Equal(Color.Black, b1.CenterColor);
        Assert.Equal(WrapMode.Clamp, b1.WrapMode);
        Assert.Equal(new[] { Color.White }, b1.SurroundColors);

        using var b2 = new PathGradientBrush(ptsF.AsSpan());
        using var b3 = new PathGradientBrush(ptsF, WrapMode.Tile);
        using var b4 = new PathGradientBrush(WrapMode.TileFlipX, ptsF.AsSpan());
        using var b5 = new PathGradientBrush(ptsI);
        using var b6 = new PathGradientBrush(ptsI.AsSpan());
        using var b7 = new PathGradientBrush(ptsI, WrapMode.TileFlipY);
        using var b8 = new PathGradientBrush(WrapMode.TileFlipXY, ptsI.AsSpan());

        Assert.Equal(WrapMode.Clamp, b2.WrapMode);
        Assert.Equal(WrapMode.Tile, b3.WrapMode);
        Assert.Equal(WrapMode.TileFlipX, b4.WrapMode);
        Assert.Equal(WrapMode.Clamp, b5.WrapMode);
        Assert.Equal(WrapMode.Clamp, b6.WrapMode);
        Assert.Equal(WrapMode.TileFlipY, b7.WrapMode);
        Assert.Equal(WrapMode.TileFlipXY, b8.WrapMode);

        using var polyPath = new GraphicsPath();
        polyPath.AddRectangle(new RectangleF(0f, 0f, 30f, 30f));
        using var fromPoly = new PathGradientBrush(polyPath);
        Assert.Equal(new RectangleF(0f, 0f, 30f, 30f), fromPoly.Rectangle);

        using var ellipsePath = new GraphicsPath();
        ellipsePath.AddEllipse(0f, 0f, 40f, 40f);
        using var fromEllipse = new PathGradientBrush(ellipsePath);
        Assert.Equal(40f, fromEllipse.Rectangle.Width, 2);

        using var emptyPath = new GraphicsPath();
        using var fromEmpty = new PathGradientBrush(emptyPath);
        Assert.Equal(RectangleF.Empty, fromEmpty.Rectangle);

        Assert.Throws<ArgumentNullException>(() => new PathGradientBrush((PointF[])null!));
        Assert.Throws<ArgumentNullException>(() => new PathGradientBrush((Point[])null!));
        Assert.Throws<ArgumentNullException>(() => new PathGradientBrush((GraphicsPath)null!));
        Assert.Throws<ArgumentException>(() => new PathGradientBrush([new PointF(0f, 0f)]));
        Assert.Throws<ArgumentException>(() => new PathGradientBrush([new Point(0, 0)]));
    }

    [Fact]
    public void PropertiesBlendInterpolationColorsAndTranslucency_WorkCorrectly()
    {
        PointF[] tri = [new PointF(0f, 0f), new PointF(20f, 0f), new PointF(10f, 20f)];
        using var brush = new PathGradientBrush(tri);

        Assert.False(brush.HasTranslucentColors);
        brush.CenterColor = Color.FromArgb(128, 255, 0, 0);
        Assert.True(brush.HasTranslucentColors);

        brush.CenterColor = Color.Red;
        brush.SurroundColors = [Color.Green, Color.FromArgb(100, 0, 0, 255)];
        Assert.True(brush.HasTranslucentColors);
        Assert.Equal(2, brush.SurroundColors.Length);

        brush.SurroundColors = [Color.Blue];
        Assert.False(brush.HasTranslucentColors);

        brush.FocusScales = new PointF(0.3f, 0.3f);
        Assert.Equal(new PointF(0.3f, 0.3f), brush.FocusScales);

        Assert.Single(brush.Blend.Factors);
        Assert.Single(brush.InterpolationColors.Colors);

        brush.SetSigmaBellShape(0.5f);
        Assert.Equal(17, brush.Blend.Factors.Length);
        brush.SetSigmaBellShape(0.5f, 0.7f);
        Assert.Equal(17, brush.Blend.Factors.Length);

        brush.SetBlendTriangularShape(0.5f);
        Assert.Equal(3, brush.Blend.Factors.Length);
        brush.SetBlendTriangularShape(0.4f, 0.8f);
        Assert.Equal(0.8f, brush.Blend.Factors[1]);

        var cb = new ColorBlend(3)
        {
            Colors = [Color.Red, Color.FromArgb(120, 0, 255, 0), Color.Blue],
            Positions = [0f, 0.5f, 1f],
        };
        brush.InterpolationColors = cb;
        Assert.Same(cb, brush.InterpolationColors);
        Assert.True(brush.HasTranslucentColors);

        brush.InterpolationColors = new ColorBlend(2)
        {
            Colors = [Color.Red, Color.Blue],
            Positions = [0f, 1f],
        };
        Assert.False(brush.HasTranslucentColors);

        Assert.Throws<ArgumentNullException>(() => brush.SurroundColors = null!);
        Assert.Throws<ArgumentNullException>(() => brush.Blend = null!);
        Assert.Throws<ArgumentNullException>(() => brush.InterpolationColors = null!);
    }

    [Fact]
    public void TransformMethodsAndClone_WorkCorrectly()
    {
        PointF[] tri = [new PointF(0f, 0f), new PointF(20f, 0f), new PointF(10f, 20f)];
        using var brush = new PathGradientBrush(tri);

        brush.TranslateTransform(5f, 6f);
        brush.TranslateTransform(1f, 1f, MatrixOrder.Append);
        brush.ScaleTransform(2f, 2f);
        brush.ScaleTransform(0.5f, 0.5f, MatrixOrder.Append);
        brush.RotateTransform(30f);
        brush.RotateTransform(-30f, MatrixOrder.Append);

        using var m = new Matrix();
        m.Translate(2f, 3f);
        brush.MultiplyTransform(m);
        brush.MultiplyTransform(m, MatrixOrder.Append);
        brush.Transform = m;
        using Matrix assigned = brush.Transform;
        Assert.Equal(2f, assigned.OffsetX);

        brush.SetBlendTriangularShape(0.5f, 1f);
        using var cloneBlend = (PathGradientBrush)brush.Clone();
        Assert.Equal(brush.Blend.Factors, cloneBlend.Blend.Factors);

        brush.InterpolationColors = new ColorBlend(2)
        {
            Colors = [Color.White, Color.Black],
            Positions = [0f, 1f],
        };
        using var cloneColorBlend = (PathGradientBrush)brush.Clone();
        Assert.Equal(2, cloneColorBlend.InterpolationColors.Colors.Length);

        brush.ResetTransform();
        using Matrix reset = brush.Transform;
        Assert.True(reset.IsIdentity);

        Assert.Throws<ArgumentNullException>(() => brush.Transform = null!);
    }

    [Fact]
    public void CreateSKPaint_ExercisesEllipticalAndPolygonalPaths()
    {
        // Elliptical fast path (single ellipse, single surround color, uniform FocusScales).
        using var ellipsePath = new GraphicsPath();
        ellipsePath.AddEllipse(0f, 0f, 40f, 40f);
        using var ellipseBrush = new PathGradientBrush(ellipsePath)
        {
            CenterColor = Color.Red,
            SurroundColors = [Color.Blue],
            FocusScales = new PointF(0.2f, 0.2f),
        };
        using SKPaint ellipsePaint = ellipseBrush.CreateSKPaint();
        Assert.NotNull(ellipsePaint.Shader);

        // Elliptical path with non-uniform FocusScales falls back to BuildEllipseBoundary mesh.
        ellipseBrush.FocusScales = new PointF(0.2f, 0.5f);
        using SKPaint fallbackPaint = ellipseBrush.CreateSKPaint();
        Assert.NotNull(fallbackPaint.Shader);

        // Polygonal path renders gradient pixels.
        using var bmp = new Bitmap(32, 32);
        using Graphics g = Graphics.FromImage(bmp);
        PointF[] quad = [new PointF(0f, 0f), new PointF(32f, 0f), new PointF(32f, 32f), new PointF(0f, 32f)];
        using var polyBrush = new PathGradientBrush(quad)
        {
            CenterColor = Color.Red,
            SurroundColors = [Color.Blue, Color.Blue, Color.Blue, Color.Blue],
        };
        g.FillRectangle(polyBrush, 0, 0, 32, 32);

        Color center = bmp.GetPixel(16, 16);
        Color corner = bmp.GetPixel(1, 1);
        Assert.True(center.R > center.B);
        Assert.True(corner.B > corner.R);
    }

    [Fact]
    public void TryGetCachedShader_CachesAndInvalidatesOnUniformAndNonUniformEllipses()
    {
        using var ellipsePath = new GraphicsPath();
        ellipsePath.AddEllipse(4f, 6f, 48f, 36f);
        Color[] repeatedSurround = new Color[13];
        Array.Fill(repeatedSurround, Color.Blue);

        using var brush = new PathGradientBrush(ellipsePath)
        {
            CenterColor = Color.Yellow,
            SurroundColors = repeatedSurround,
        };

        Assert.True(brush.TryGetCachedShader(compensateHalfPixel: false, out SKShader? s1));
        Assert.NotNull(s1);
        Assert.True(brush.TryGetCachedShader(compensateHalfPixel: true, out SKShader? s2));
        Assert.Same(s1, s2);

        // Mutating SurroundColors to non-uniform values invalidates the cached shader and uses the mesh path.
        repeatedSurround[3] = Color.Red;
        brush.SurroundColors = repeatedSurround;
        Assert.True(brush.TryGetCachedShader(compensateHalfPixel: false, out SKShader? s3));
        Assert.NotNull(s3);
        Assert.NotSame(s1, s3);
    }

    [Fact]
    public void InterpolationColors_DuplicateCenterOffset_PreservesStepTransitionOrder()
    {
        using var path = new GraphicsPath();
        path.AddEllipse(0f, 0f, 40f, 40f);
        using var brush = new PathGradientBrush(path)
        {
            InterpolationColors = new ColorBlend
            {
                Positions = [0f, 0.5f, 1f, 1f],
                Colors = [Color.Black, Color.FromArgb(255, 60, 60, 60), Color.FromArgb(255, 220, 220, 220), Color.Black],
            },
        };

        using var bmp = new Bitmap(40, 40);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.FillEllipse(brush, 0, 0, 40, 40);
        }

        // Near the center (pos -> 1 from below), the active stop must be light grey (220), not black (0).
        Color nearCenter = bmp.GetPixel(21, 20);
        Assert.True(nearCenter.R > 180, $"Expected light silver near center, got R={nearCenter.R}.");
    }

    [Fact]
    public void PolygonalMesh_WithBlendInterpolationColorsFocusScalesAndIdempotentSetters_CreatesValidShaders()
    {
        PointF[] pentagon =
        [
            new PointF(20f, 0f),
            new PointF(40f, 14f),
            new PointF(32f, 38f),
            new PointF(8f, 38f),
            new PointF(0f, 14f),
        ];

        using var brush = new PathGradientBrush(pentagon)
        {
            CenterColor = Color.Gold,
            SurroundColors = [Color.Red, Color.Green, Color.Blue],
            CenterPoint = new PointF(18f, 19f),
            FocusScales = new PointF(0.25f, 0.35f),
            WrapMode = WrapMode.TileFlipXY,
        };

        // Re-assigning identical values exercises equality guard branches without invalidating cached shader.
        Assert.True(brush.TryGetCachedShader(compensateHalfPixel: false, out SKShader? cached1));
        brush.CenterColor = Color.Gold;
        brush.CenterPoint = new PointF(18f, 19f);
        brush.FocusScales = new PointF(0.25f, 0.35f);
        Assert.True(brush.TryGetCachedShader(compensateHalfPixel: false, out SKShader? cached2));
        Assert.Same(cached1, cached2);

        brush.SetBlendTriangularShape(0.5f, 0.9f);
        using SKPaint blendPaint = brush.CreateSKPaint();
        Assert.NotNull(blendPaint.Shader);

        brush.InterpolationColors = new ColorBlend
        {
            Positions = [0f, 0.4f, 1f],
            Colors = [Color.Navy, Color.Cyan, Color.White],
        };
        using SKPaint cbPaint = brush.CreateSKPaint();
        Assert.NotNull(cbPaint.Shader);
    }
}
