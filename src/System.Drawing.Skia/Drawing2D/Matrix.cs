using System.Numerics;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace System.Drawing.Drawing2D;

/// <summary>
/// Encapsulates a 3-by-3 affine matrix that represents a geometric transform. This class cannot be inherited.
/// </summary>
public sealed class Matrix : MarshalByRefObject, IDisposable
{
    private const float DegreesToRadians = MathF.PI / 180f;
    private const int ParallelogramPointCount = 3;

    private Matrix3x2 _matrix;
    private bool _disposed;

    /// <summary>Initializes a new instance of the <see cref="Matrix"/> class as the identity matrix.</summary>
    public Matrix()
    {
        _matrix = Matrix3x2.Identity;
        GC.SuppressFinalize(this);
    }

    /// <summary>Initializes a new instance of the <see cref="Matrix"/> class with the specified elements.</summary>
    public Matrix(float m11, float m12, float m21, float m22, float dx, float dy)
    {
        _matrix = new Matrix3x2(m11, m12, m21, m22, dx, dy);
        GC.SuppressFinalize(this);
    }

    /// <summary>Initializes a new instance of the <see cref="Matrix"/> class using the specified <see cref="Matrix3x2"/>.</summary>
    public Matrix(Matrix3x2 matrix)
    {
        _matrix = matrix;
        GC.SuppressFinalize(this);
    }

    /// <summary>Initializes a new instance of the <see cref="Matrix"/> class to the geometric transform defined by the specified rectangle and array of points.</summary>
    public Matrix(RectangleF rect, PointF[] plgpts)
    {
        ArgumentNullException.ThrowIfNull(plgpts);
        if (plgpts.Length != ParallelogramPointCount)
        {
            throw new ArgumentException("Parallelogram must contain exactly 3 points.", nameof(plgpts));
        }

        _matrix = CreateParallelogramMatrix(rect, plgpts[0], plgpts[1], plgpts[2]);
        GC.SuppressFinalize(this);
    }

    /// <summary>Initializes a new instance of the <see cref="Matrix"/> class to the geometric transform defined by the specified rectangle and array of points.</summary>
    public Matrix(Rectangle rect, Point[] plgpts)
    {
        ArgumentNullException.ThrowIfNull(plgpts);
        if (plgpts.Length != ParallelogramPointCount)
        {
            throw new ArgumentException("Parallelogram must contain exactly 3 points.", nameof(plgpts));
        }

        _matrix = CreateParallelogramMatrix(
            rect,
            new PointF(plgpts[0].X, plgpts[0].Y),
            new PointF(plgpts[1].X, plgpts[1].Y),
            new PointF(plgpts[2].X, plgpts[2].Y));
        GC.SuppressFinalize(this);
    }

    /// <summary>Gets an array of floating-point values that represents the elements of this <see cref="Matrix"/>.</summary>
    public float[] Elements
    {
        get
        {
            ThrowIfDisposed();
            return [_matrix.M11, _matrix.M12, _matrix.M21, _matrix.M22, _matrix.M31, _matrix.M32];
        }
    }

    /// <summary>Gets or sets the elements of this <see cref="Matrix"/> as a <see cref="Matrix3x2"/>.</summary>
    public Matrix3x2 MatrixElements
    {
        get
        {
            ThrowIfDisposed();
            return _matrix;
        }
        set
        {
            ThrowIfDisposed();
            _matrix = value;
        }
    }

    /// <summary>Gets the x translation value (the dx value, or the element in the third row and first column) of this <see cref="Matrix"/>.</summary>
    public float OffsetX
    {
        get
        {
            ThrowIfDisposed();
            return _matrix.M31;
        }
    }

    /// <summary>Gets the y translation value (the dy value, or the element in the third row and second column) of this <see cref="Matrix"/>.</summary>
    public float OffsetY
    {
        get
        {
            ThrowIfDisposed();
            return _matrix.M32;
        }
    }

    /// <summary>Gets a value indicating whether this <see cref="Matrix"/> is invertible.</summary>
    public bool IsInvertible
    {
        get
        {
            ThrowIfDisposed();
            return MathF.Abs(_matrix.GetDeterminant()) > float.Epsilon;
        }
    }

    /// <summary>Gets a value indicating whether this <see cref="Matrix"/> is the identity matrix.</summary>
    public bool IsIdentity
    {
        get
        {
            ThrowIfDisposed();
            return _matrix.IsIdentity;
        }
    }

    /// <summary>Creates an exact copy of this <see cref="Matrix"/>.</summary>
    public Matrix Clone()
    {
        ThrowIfDisposed();
        return new Matrix(_matrix);
    }

    /// <summary>Resets this <see cref="Matrix"/> to have the elements of the identity matrix.</summary>
    public void Reset()
    {
        ThrowIfDisposed();
        _matrix = Matrix3x2.Identity;
    }

    /// <summary>Multiplies this <see cref="Matrix"/> by the specified matrix by prepending the specified matrix.</summary>
    public void Multiply(Matrix matrix) => Multiply(matrix, MatrixOrder.Prepend);

    /// <summary>Multiplies this <see cref="Matrix"/> by the specified matrix in the specified order.</summary>
    public void Multiply(Matrix matrix, MatrixOrder order)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(matrix);
        matrix.ThrowIfDisposed();
        ApplyTransform(matrix._matrix, order);
    }

    /// <summary>Applies the specified translation vector to this <see cref="Matrix"/> by prepending the translation vector.</summary>
    public void Translate(float offsetX, float offsetY) => Translate(offsetX, offsetY, MatrixOrder.Prepend);

    /// <summary>Applies the specified translation vector to this <see cref="Matrix"/> in the specified order.</summary>
    public void Translate(float offsetX, float offsetY, MatrixOrder order)
    {
        ThrowIfDisposed();
        ApplyTransform(Matrix3x2.CreateTranslation(offsetX, offsetY), order);
    }

    /// <summary>Applies the specified scale vector to this <see cref="Matrix"/> by prepending the scale vector.</summary>
    public void Scale(float scaleX, float scaleY) => Scale(scaleX, scaleY, MatrixOrder.Prepend);

    /// <summary>Applies the specified scale vector to this <see cref="Matrix"/> using the specified order.</summary>
    public void Scale(float scaleX, float scaleY, MatrixOrder order)
    {
        ThrowIfDisposed();
        ApplyTransform(Matrix3x2.CreateScale(scaleX, scaleY), order);
    }

    /// <summary>Prepend to this <see cref="Matrix"/> a clockwise rotation, around the origin and by the specified angle.</summary>
    public void Rotate(float angle) => Rotate(angle, MatrixOrder.Prepend);

    /// <summary>Applies a clockwise rotation of an amount specified in the <paramref name="angle"/> parameter, around the origin, to this <see cref="Matrix"/>.</summary>
    public void Rotate(float angle, MatrixOrder order)
    {
        ThrowIfDisposed();
        ApplyTransform(Matrix3x2.CreateRotation(angle * DegreesToRadians), order);
    }

    /// <summary>Applies a clockwise rotation about the specified point to this <see cref="Matrix"/> by prepending the rotation.</summary>
    public void RotateAt(float angle, PointF point) => RotateAt(angle, point, MatrixOrder.Prepend);

    /// <summary>Applies a clockwise rotation about the specified point to this <see cref="Matrix"/> in the specified order.</summary>
    public void RotateAt(float angle, PointF point, MatrixOrder order)
    {
        ThrowIfDisposed();
        var center = new Vector2(point.X, point.Y);
        ApplyTransform(Matrix3x2.CreateRotation(angle * DegreesToRadians, center), order);
    }

    /// <summary>Applies the specified shear vector to this <see cref="Matrix"/> by prepending the shear transformation.</summary>
    public void Shear(float shearX, float shearY) => Shear(shearX, shearY, MatrixOrder.Prepend);

    /// <summary>Applies the specified shear vector to this <see cref="Matrix"/> in the specified order.</summary>
    public void Shear(float shearX, float shearY, MatrixOrder order)
    {
        ThrowIfDisposed();
        ApplyTransform(new Matrix3x2(1f, shearY, shearX, 1f, 0f, 0f), order);
    }

    /// <summary>Inverts this <see cref="Matrix"/>, if it is invertible.</summary>
    public void Invert()
    {
        ThrowIfDisposed();
        if (!Matrix3x2.Invert(_matrix, out Matrix3x2 inverted))
        {
            throw new ArgumentException("Matrix is not invertible.");
        }

        _matrix = inverted;
    }

    /// <summary>Applies the geometric transform represented by this <see cref="Matrix"/> to a specified array of points.</summary>
    public void TransformPoints(PointF[] pts)
    {
        ArgumentNullException.ThrowIfNull(pts);
        TransformPoints(pts.AsSpan());
    }

    /// <summary>Applies the geometric transform represented by this <see cref="Matrix"/> to a specified span of points.</summary>
    public void TransformPoints(ReadOnlySpan<PointF> pts)
    {
        ThrowIfDisposed();
        Span<PointF> mutable = MemoryMarshal.CreateSpan(ref MemoryMarshal.GetReference(pts), pts.Length);
        for (int i = 0; i < mutable.Length; i++)
        {
            PointF pt = mutable[i];
            float x = pt.X * _matrix.M11 + pt.Y * _matrix.M21 + _matrix.M31;
            float y = pt.X * _matrix.M12 + pt.Y * _matrix.M22 + _matrix.M32;
            mutable[i] = new PointF(x, y);
        }
    }

    /// <summary>Applies the geometric transform represented by this <see cref="Matrix"/> to a specified array of points.</summary>
    public void TransformPoints(Point[] pts)
    {
        ArgumentNullException.ThrowIfNull(pts);
        TransformPoints(pts.AsSpan());
    }

    /// <summary>Applies the geometric transform represented by this <see cref="Matrix"/> to a specified span of points.</summary>
    public void TransformPoints(ReadOnlySpan<Point> pts)
    {
        ThrowIfDisposed();
        Span<Point> mutable = MemoryMarshal.CreateSpan(ref MemoryMarshal.GetReference(pts), pts.Length);
        for (int i = 0; i < mutable.Length; i++)
        {
            Point pt = mutable[i];
            float x = pt.X * _matrix.M11 + pt.Y * _matrix.M21 + _matrix.M31;
            float y = pt.X * _matrix.M12 + pt.Y * _matrix.M22 + _matrix.M32;
            mutable[i] = new Point((int)MathF.Round(x), (int)MathF.Round(y));
        }
    }

    /// <summary>Applies only the scale and rotate components of this <see cref="Matrix"/> to the specified array of points.</summary>
    public void TransformVectors(PointF[] pts)
    {
        ArgumentNullException.ThrowIfNull(pts);
        TransformVectors(pts.AsSpan());
    }

    /// <summary>Applies only the scale and rotate components of this <see cref="Matrix"/> to the specified span of points.</summary>
    public void TransformVectors(ReadOnlySpan<PointF> pts)
    {
        ThrowIfDisposed();
        Span<PointF> mutable = MemoryMarshal.CreateSpan(ref MemoryMarshal.GetReference(pts), pts.Length);
        for (int i = 0; i < mutable.Length; i++)
        {
            PointF pt = mutable[i];
            float x = pt.X * _matrix.M11 + pt.Y * _matrix.M21;
            float y = pt.X * _matrix.M12 + pt.Y * _matrix.M22;
            mutable[i] = new PointF(x, y);
        }
    }

    /// <summary>Applies only the scale and rotate components of this <see cref="Matrix"/> to the specified array of points.</summary>
    public void TransformVectors(Point[] pts)
    {
        ArgumentNullException.ThrowIfNull(pts);
        TransformVectors(pts.AsSpan());
    }

    /// <summary>Applies only the scale and rotate components of this <see cref="Matrix"/> to the specified span of points.</summary>
    public void TransformVectors(ReadOnlySpan<Point> pts)
    {
        ThrowIfDisposed();
        Span<Point> mutable = MemoryMarshal.CreateSpan(ref MemoryMarshal.GetReference(pts), pts.Length);
        for (int i = 0; i < mutable.Length; i++)
        {
            Point pt = mutable[i];
            float x = pt.X * _matrix.M11 + pt.Y * _matrix.M21;
            float y = pt.X * _matrix.M12 + pt.Y * _matrix.M22;
            mutable[i] = new Point((int)MathF.Round(x), (int)MathF.Round(y));
        }
    }

    /// <summary>Multiplies each vector in an array by the matrix. The translation elements of this matrix are ignored.</summary>
    public void VectorTransformPoints(Point[] pts) => TransformVectors(pts);

    /// <summary>Multiplies each vector in a span by the matrix. The translation elements of this matrix are ignored.</summary>
    public void VectorTransformPoints(ReadOnlySpan<Point> pts) => TransformVectors(pts);

    internal SKMatrix ToSKMatrix()
    {
        ThrowIfDisposed();
        return new SKMatrix(
            _matrix.M11, _matrix.M21, _matrix.M31,
            _matrix.M12, _matrix.M22, _matrix.M32,
            0f, 0f, 1f);
    }

    internal static Matrix FromSKMatrix(SKMatrix sk)
        => new(sk.ScaleX, sk.SkewY, sk.SkewX, sk.ScaleY, sk.TransX, sk.TransY);

    /// <inheritdoc/>
    public override bool Equals(object? obj)
        => obj is Matrix other && _matrix.Equals(other._matrix);

    /// <inheritdoc/>
    public override int GetHashCode() => _matrix.GetHashCode();

    /// <summary>Releases all resources used by this <see cref="Matrix"/>.</summary>
    public void Dispose()
    {
        _disposed = true;
        GC.SuppressFinalize(this);
    }

    /// <summary>Allows an object to try to free resources before it is reclaimed by garbage collection.</summary>
    ~Matrix() => _disposed = true;

    private void ApplyTransform(Matrix3x2 transform, MatrixOrder order)
    {
        _matrix = order == MatrixOrder.Append
            ? _matrix * transform
            : transform * _matrix;
    }

    private static Matrix3x2 CreateParallelogramMatrix(RectangleF rect, PointF p0, PointF p1, PointF p2)
    {
        if (rect.Width == 0f || rect.Height == 0f)
        {
            throw new ArgumentException("Rectangle must have non-zero width and height.", nameof(rect));
        }

        float m11 = (p1.X - p0.X) / rect.Width;
        float m12 = (p1.Y - p0.Y) / rect.Width;
        float m21 = (p2.X - p0.X) / rect.Height;
        float m22 = (p2.Y - p0.Y) / rect.Height;
        float dx = p0.X - rect.X * m11 - rect.Y * m21;
        float dy = p0.Y - rect.X * m12 - rect.Y * m22;
        return new Matrix3x2(m11, m12, m21, m22, dx, dy);
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);
}
