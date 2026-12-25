using System.Drawing.Imaging;
using Xunit;

namespace System.Drawing.Skia.Tests.Imaging;

public sealed class ColorMatrixTests
{
    [Fact]
    public void DefaultConstructor_CreatesIdentityMatrix()
    {
        var matrix = new ColorMatrix();

        for (int r = 0; r < 5; r++)
        {
            for (int c = 0; c < 5; c++)
            {
                float expected = r == c ? 1f : 0f;
                Assert.Equal(expected, matrix[r, c]);
            }
        }
    }

    [Fact]
    public void JaggedArrayConstructor_CopiesValuesAndValidatesInput()
    {
        float[][] elements =
        [
            [1f, 2f, 3f, 4f, 5f],
            [6f, 7f, 8f, 9f, 10f],
            [11f, 12f, 13f, 14f, 15f],
            [16f, 17f, 18f, 19f, 20f],
            [21f, 22f, 23f, 24f, 25f],
        ];

        var matrix = new ColorMatrix(elements);

        Assert.Equal(1f, matrix.Matrix00);
        Assert.Equal(5f, matrix.Matrix04);
        Assert.Equal(13f, matrix.Matrix22);
        Assert.Equal(21f, matrix.Matrix40);
        Assert.Equal(25f, matrix.Matrix44);

        Assert.Throws<ArgumentNullException>(() => new ColorMatrix((float[][])null!));
        Assert.Throws<ArgumentException>(() => new ColorMatrix(new float[4][]));
        Assert.Throws<ArgumentException>(() => new ColorMatrix([[1f, 2f], [0f], [0f], [0f], [0f]]));
    }

    [Fact]
    public void SpanConstructor_CopiesValuesAndValidatesLength()
    {
        float[] values = new float[25];
        for (int i = 0; i < 25; i++)
        {
            values[i] = i + 0.5f;
        }

        var matrix = new ColorMatrix(values.AsSpan());

        Assert.Equal(0.5f, matrix[0, 0]);
        Assert.Equal(12.5f, matrix[2, 2]);
        Assert.Equal(24.5f, matrix[4, 4]);

        Assert.Throws<ArgumentException>(() => new ColorMatrix(new float[24].AsSpan()));
    }

    [Fact]
    public void NamedPropertiesAndIndexer_UpdateUnderlyingCells()
    {
        var matrix = new ColorMatrix
        {
            Matrix00 = 0.1f, Matrix01 = 0.2f, Matrix02 = 0.3f, Matrix03 = 0.4f, Matrix04 = 0.5f,
            Matrix10 = 1.1f, Matrix11 = 1.2f, Matrix12 = 1.3f, Matrix13 = 1.4f, Matrix14 = 1.5f,
            Matrix20 = 2.1f, Matrix21 = 2.2f, Matrix22 = 2.3f, Matrix23 = 2.4f, Matrix24 = 2.5f,
            Matrix30 = 3.1f, Matrix31 = 3.2f, Matrix32 = 3.3f, Matrix33 = 3.4f, Matrix34 = 3.5f,
            Matrix40 = 4.1f, Matrix41 = 4.2f, Matrix42 = 4.3f, Matrix43 = 4.4f, Matrix44 = 4.5f,
        };

        Assert.Equal(0.1f, matrix[0, 0]);
        Assert.Equal(1.3f, matrix[1, 2]);
        Assert.Equal(2.4f, matrix[2, 3]);
        Assert.Equal(3.5f, matrix[3, 4]);
        Assert.Equal(4.2f, matrix[4, 1]);

        matrix[3, 1] = 9.5f;
        Assert.Equal(9.5f, matrix.Matrix31);
    }

    [Fact]
    public void ToSkiaColorMatrix_TransposesToColumnVectorOrder()
    {
        var matrix = new ColorMatrix
        {
            Matrix00 = 2f,
            Matrix10 = 0.5f,
            Matrix40 = 0.25f,
            Matrix43 = 0.75f,
        };

        float[] skia = matrix.ToSkiaColorMatrix();

        Assert.Equal(20, skia.Length);
        Assert.Equal(2f, skia[0]);
        Assert.Equal(0.5f, skia[1]);
        Assert.Equal(0.25f, skia[4]);
        Assert.Equal(0.75f, skia[19]);
    }
}
