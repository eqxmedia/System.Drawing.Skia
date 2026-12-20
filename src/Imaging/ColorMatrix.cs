using SkiaSharp;

namespace System.Drawing.Imaging;

/// <summary>
/// Defines a 5 x 5 matrix that contains the coordinates for the RGBAW space.
/// </summary>
public sealed class ColorMatrix
{
    private const int MatrixSize = 5;
    private readonly float[] _m = new float[MatrixSize * MatrixSize];

    /// <summary>Initializes a new instance of the <see cref="ColorMatrix"/> class as the identity matrix.</summary>
    public ColorMatrix()
    {
        Matrix00 = 1f;
        Matrix11 = 1f;
        Matrix22 = 1f;
        Matrix33 = 1f;
        Matrix44 = 1f;
    }

    /// <summary>Initializes a new instance of the <see cref="ColorMatrix"/> class using the elements in the specified array.</summary>
    public ColorMatrix(float[][] newColorMatrix)
    {
        ArgumentNullException.ThrowIfNull(newColorMatrix);
        if (newColorMatrix.Length < MatrixSize)
        {
            throw new ArgumentException("Matrix must have at least 5 rows.", nameof(newColorMatrix));
        }

        for (int r = 0; r < MatrixSize; r++)
        {
            if (newColorMatrix[r] is null || newColorMatrix[r].Length < MatrixSize)
            {
                throw new ArgumentException("Each matrix row must have at least 5 columns.", nameof(newColorMatrix));
            }

            for (int c = 0; c < MatrixSize; c++)
            {
                _m[r * MatrixSize + c] = newColorMatrix[r][c];
            }
        }
    }

    /// <summary>Initializes a new instance of the <see cref="ColorMatrix"/> class using the elements in the specified span.</summary>
    public ColorMatrix(ReadOnlySpan<float> newColorMatrix)
    {
        if (newColorMatrix.Length < MatrixSize * MatrixSize)
        {
            throw new ArgumentException("Matrix span must contain at least 25 elements.", nameof(newColorMatrix));
        }

        newColorMatrix[..(MatrixSize * MatrixSize)].CopyTo(_m);
    }

    public float Matrix00 { get => _m[0]; set => _m[0] = value; }
    public float Matrix01 { get => _m[1]; set => _m[1] = value; }
    public float Matrix02 { get => _m[2]; set => _m[2] = value; }
    public float Matrix03 { get => _m[3]; set => _m[3] = value; }
    public float Matrix04 { get => _m[4]; set => _m[4] = value; }
    public float Matrix10 { get => _m[5]; set => _m[5] = value; }
    public float Matrix11 { get => _m[6]; set => _m[6] = value; }
    public float Matrix12 { get => _m[7]; set => _m[7] = value; }
    public float Matrix13 { get => _m[8]; set => _m[8] = value; }
    public float Matrix14 { get => _m[9]; set => _m[9] = value; }
    public float Matrix20 { get => _m[10]; set => _m[10] = value; }
    public float Matrix21 { get => _m[11]; set => _m[11] = value; }
    public float Matrix22 { get => _m[12]; set => _m[12] = value; }
    public float Matrix23 { get => _m[13]; set => _m[13] = value; }
    public float Matrix24 { get => _m[14]; set => _m[14] = value; }
    public float Matrix30 { get => _m[15]; set => _m[15] = value; }
    public float Matrix31 { get => _m[16]; set => _m[16] = value; }
    public float Matrix32 { get => _m[17]; set => _m[17] = value; }
    public float Matrix33 { get => _m[18]; set => _m[18] = value; }
    public float Matrix34 { get => _m[19]; set => _m[19] = value; }
    public float Matrix40 { get => _m[20]; set => _m[20] = value; }
    public float Matrix41 { get => _m[21]; set => _m[21] = value; }
    public float Matrix42 { get => _m[22]; set => _m[22] = value; }
    public float Matrix43 { get => _m[23]; set => _m[23] = value; }
    public float Matrix44 { get => _m[24]; set => _m[24] = value; }

    /// <summary>Gets or sets the element at the specified row and column in the <see cref="ColorMatrix"/>.</summary>
    public float this[int row, int column]
    {
        get => _m[row * MatrixSize + column];
        set => _m[row * MatrixSize + column] = value;
    }

    internal float[] ToSkiaColorMatrix()
    {
        // GDI+ multiplies row-vector [R G B A 1] * M; Skia multiplies M_sk * column-vector [R G B A 1]^T
        return
        [
            Matrix00, Matrix10, Matrix20, Matrix30, Matrix40,
            Matrix01, Matrix11, Matrix21, Matrix31, Matrix41,
            Matrix02, Matrix12, Matrix22, Matrix32, Matrix42,
            Matrix03, Matrix13, Matrix23, Matrix33, Matrix43,
        ];
    }

    internal SKColorFilter CreateSKColorFilter() => SKColorFilter.CreateColorMatrix(ToSkiaColorMatrix());

    internal ColorMatrix CloneInternal() => new(_m.AsSpan());
}
