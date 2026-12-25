using System.Drawing;
using System.Drawing.Drawing2D;
using System.Numerics;
using SkiaSharp;
using Xunit;

namespace System.Drawing.Skia.Tests.Drawing2D;

public sealed class MatrixTests
{
    [Fact]
    public void Constructors_InitializeExpectedElements()
    {
        using var identity = new Matrix();
        Assert.True(identity.IsIdentity);
        Assert.True(identity.IsInvertible);
        Assert.Equal(new float[] { 1f, 0f, 0f, 1f, 0f, 0f }, identity.Elements);
        Assert.Equal(0f, identity.OffsetX);
        Assert.Equal(0f, identity.OffsetY);

        using var custom = new Matrix(2f, 1f, 3f, 4f, 5f, 6f);
        Assert.False(custom.IsIdentity);
        Assert.Equal(new float[] { 2f, 1f, 3f, 4f, 5f, 6f }, custom.Elements);
        Assert.Equal(5f, custom.OffsetX);
        Assert.Equal(6f, custom.OffsetY);

        var m32 = new Matrix3x2(1f, 2f, 3f, 4f, 5f, 6f);
        using var from3x2 = new Matrix(m32);
        Assert.Equal(m32, from3x2.MatrixElements);

        from3x2.MatrixElements = Matrix3x2.Identity;
        Assert.True(from3x2.IsIdentity);
    }

    [Fact]
    public void ParallelogramConstructors_MapRectangleToParallelogram()
    {
        var rectF = new RectangleF(0f, 0f, 10f, 20f);
        PointF[] plgF = [new PointF(5f, 5f), new PointF(25f, 5f), new PointF(5f, 45f)];
        using var mF = new Matrix(rectF, plgF);

        PointF[] testPts = [new PointF(0f, 0f), new PointF(10f, 0f), new PointF(0f, 20f), new PointF(10f, 20f)];
        mF.TransformPoints(testPts);
        Assert.Equal(new PointF(5f, 5f), testPts[0]);
        Assert.Equal(new PointF(25f, 5f), testPts[1]);
        Assert.Equal(new PointF(5f, 45f), testPts[2]);
        Assert.Equal(new PointF(25f, 45f), testPts[3]);

        var rect = new Rectangle(0, 0, 10, 10);
        Point[] plg = [new Point(1, 2), new Point(11, 2), new Point(1, 12)];
        using var mInt = new Matrix(rect, plg);
        Assert.Equal(1f, mInt.OffsetX);
        Assert.Equal(2f, mInt.OffsetY);

        Assert.Throws<ArgumentNullException>(() => new Matrix(rectF, null!));
        Assert.Throws<ArgumentNullException>(() => new Matrix(rect, null!));
        Assert.Throws<ArgumentException>(() => new Matrix(rectF, [new PointF(0f, 0f)]));
        Assert.Throws<ArgumentException>(() => new Matrix(rect, [new Point(0, 0)]));
        Assert.Throws<ArgumentException>(() => new Matrix(new RectangleF(0f, 0f, 0f, 10f), plgF));
    }

    [Fact]
    public void CloneResetEqualsGetHashCode_WorkCorrectly()
    {
        using var m1 = new Matrix(2f, 0f, 0f, 3f, 4f, 5f);
        using Matrix m2 = m1.Clone();

        Assert.NotSame(m1, m2);
        Assert.True(m1.Equals(m2));
        Assert.Equal(m1.GetHashCode(), m2.GetHashCode());
        Assert.False(m1.Equals("not a matrix"));

        m2.Reset();
        Assert.True(m2.IsIdentity);
        Assert.False(m1.Equals(m2));
    }

    [Fact]
    public void Transforms_PrependAndAppendOrders()
    {
        using var prepend = new Matrix();
        prepend.Translate(10f, 0f);
        prepend.Scale(2f, 2f); // Prepend: scale first, then translate
        PointF[] p1 = [new PointF(1f, 1f)];
        prepend.TransformPoints(p1);
        Assert.Equal(12f, p1[0].X, 3);
        Assert.Equal(2f, p1[0].Y, 3);

        using var append = new Matrix();
        append.Translate(10f, 0f);
        append.Scale(2f, 2f, MatrixOrder.Append); // Append: translate first, then scale
        PointF[] p2 = [new PointF(1f, 1f)];
        append.TransformPoints(p2);
        Assert.Equal(22f, p2[0].X, 3);
        Assert.Equal(2f, p2[0].Y, 3);

        using var mult = new Matrix();
        mult.Translate(5f, 5f, MatrixOrder.Append);
        using var other = new Matrix();
        other.Scale(2f, 3f);
        mult.Multiply(other);
        Assert.Equal(5f, mult.OffsetX, 3);
        mult.Multiply(other, MatrixOrder.Append);
        Assert.Equal(10f, mult.OffsetX, 3);

        Assert.Throws<ArgumentNullException>(() => mult.Multiply(null!));
    }

    [Fact]
    public void RotateRotateAtShearInvert_ProduceExpectedCoordinates()
    {
        using var rot = new Matrix();
        rot.Rotate(90f);
        PointF[] rp = [new PointF(1f, 0f)];
        rot.TransformPoints(rp);
        Assert.Equal(0f, rp[0].X, 3);
        Assert.Equal(1f, rp[0].Y, 3);

        using var rotAt = new Matrix();
        rotAt.RotateAt(90f, new PointF(10f, 10f));
        PointF[] rap = [new PointF(11f, 10f)];
        rotAt.TransformPoints(rap);
        Assert.Equal(10f, rap[0].X, 3);
        Assert.Equal(11f, rap[0].Y, 3);

        rotAt.Rotate(90f, MatrixOrder.Append);
        rotAt.RotateAt(-90f, new PointF(10f, 10f), MatrixOrder.Append);
        Assert.True(rotAt.IsInvertible);

        using var shear = new Matrix();
        shear.Shear(2f, 0f);
        PointF[] sp = [new PointF(1f, 3f)];
        shear.TransformPoints(sp);
        Assert.Equal(7f, sp[0].X, 3);
        Assert.Equal(3f, sp[0].Y, 3);

        shear.Shear(0f, 1f, MatrixOrder.Append);
        Assert.True(shear.IsInvertible);

        // Invert roundtrip.
        using var m = new Matrix(2f, 0f, 0f, 4f, 10f, 20f);
        using Matrix inv = m.Clone();
        inv.Invert();
        m.Multiply(inv);
        Assert.Equal(1f, m.Elements[0], 3);
        Assert.Equal(0f, m.Elements[1], 3);
        Assert.Equal(0f, m.Elements[2], 3);
        Assert.Equal(1f, m.Elements[3], 3);
        Assert.Equal(0f, m.OffsetX, 3);
        Assert.Equal(0f, m.OffsetY, 3);

        // Singular matrix is not invertible.
        using var singular = new Matrix(0f, 0f, 0f, 0f, 0f, 0f);
        Assert.False(singular.IsInvertible);
        Assert.Throws<ArgumentException>(() => singular.Invert());
    }

    [Fact]
    public void TransformPointsAndVectors_AllOverloads()
    {
        using var m = new Matrix(2f, 0f, 0f, 3f, 10f, 20f);

        PointF[] ptF = [new PointF(1f, 2f)];
        m.TransformPoints(ptF);
        Assert.Equal(new PointF(12f, 26f), ptF[0]);

        Point[] ptI = [new Point(1, 2)];
        m.TransformPoints(ptI);
        Assert.Equal(new Point(12, 26), ptI[0]);

        PointF[] vecF = [new PointF(1f, 2f)];
        m.TransformVectors(vecF);
        Assert.Equal(new PointF(2f, 6f), vecF[0]);

        Point[] vecI = [new Point(1, 2)];
        m.TransformVectors(vecI);
        Assert.Equal(new Point(2, 6), vecI[0]);

        Point[] vecPts = [new Point(1, 2)];
        m.VectorTransformPoints(vecPts);
        Assert.Equal(new Point(2, 6), vecPts[0]);

        Point[] vecSpan = [new Point(2, 3)];
        m.VectorTransformPoints(vecSpan.AsSpan());
        Assert.Equal(new Point(4, 9), vecSpan[0]);

        Assert.Throws<ArgumentNullException>(() => m.TransformPoints((PointF[])null!));
        Assert.Throws<ArgumentNullException>(() => m.TransformPoints((Point[])null!));
        Assert.Throws<ArgumentNullException>(() => m.TransformVectors((PointF[])null!));
        Assert.Throws<ArgumentNullException>(() => m.TransformVectors((Point[])null!));
    }

    [Fact]
    public void ToSKMatrixAndFromSKMatrix_RoundTrip()
    {
        using var original = new Matrix(1.5f, 0.25f, -0.5f, 2f, 12f, -8f);
        SKMatrix sk = original.ToSKMatrix();
        using Matrix rebuilt = Matrix.FromSKMatrix(sk);

        Assert.Equal(original.Elements, rebuilt.Elements);
    }

    [Fact]
    public void DisposedMatrix_ThrowsObjectDisposedException()
    {
        var m = new Matrix();
        m.Dispose();
        m.Dispose();

        Assert.Throws<ObjectDisposedException>(() => _ = m.Elements);
        Assert.Throws<ObjectDisposedException>(() => _ = m.MatrixElements);
        Assert.Throws<ObjectDisposedException>(() => m.MatrixElements = Matrix3x2.Identity);
        Assert.Throws<ObjectDisposedException>(() => _ = m.OffsetX);
        Assert.Throws<ObjectDisposedException>(() => _ = m.OffsetY);
        Assert.Throws<ObjectDisposedException>(() => _ = m.IsInvertible);
        Assert.Throws<ObjectDisposedException>(() => _ = m.IsIdentity);
        Assert.Throws<ObjectDisposedException>(() => m.Clone());
        Assert.Throws<ObjectDisposedException>(() => m.Reset());
        Assert.Throws<ObjectDisposedException>(() => m.Translate(1f, 1f));
        Assert.Throws<ObjectDisposedException>(() => m.Invert());
    }
}
