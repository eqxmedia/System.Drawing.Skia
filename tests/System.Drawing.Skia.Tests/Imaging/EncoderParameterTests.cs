using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Xunit;

namespace System.Drawing.Skia.Tests.Imaging;

public sealed class EncoderParameterTests
{
    [Fact]
    public void ScalarConstructors_SetExpectedTypeCountAndValue()
    {
        using var byteParam = new EncoderParameter(Encoder.Quality, (byte)75);
        Assert.Equal(EncoderParameterValueType.ValueTypeByte, byteParam.ValueType);
        Assert.Equal(EncoderParameterValueType.ValueTypeByte, byteParam.Type);
        Assert.Equal(1, byteParam.NumberOfValues);
        Assert.Equal(75, byteParam.TryGetIntValue());

        using var undefParam = new EncoderParameter(Encoder.Quality, (byte)5, undefined: true);
        Assert.Equal(EncoderParameterValueType.ValueTypeUndefined, undefParam.ValueType);

        using var shortParam = new EncoderParameter(Encoder.ColorDepth, (short)24);
        Assert.Equal(EncoderParameterValueType.ValueTypeShort, shortParam.ValueType);
        Assert.Equal(24, shortParam.TryGetIntValue());

        using var longParam = new EncoderParameter(Encoder.Quality, 90L);
        Assert.Equal(EncoderParameterValueType.ValueTypeLong, longParam.ValueType);
        Assert.Equal(90, longParam.TryGetIntValue());

        using var rationalParam = new EncoderParameter(Encoder.Quality, 300, 1);
        Assert.Equal(EncoderParameterValueType.ValueTypeRational, rationalParam.ValueType);
        Assert.Equal(1, rationalParam.NumberOfValues);

        using var longRangeParam = new EncoderParameter(Encoder.Quality, 10L, 100L);
        Assert.Equal(EncoderParameterValueType.ValueTypeLongRange, longRangeParam.ValueType);
        Assert.Equal(1, longRangeParam.NumberOfValues);

        using var rationalRangeParam = new EncoderParameter(Encoder.Quality, 1, 2, 3, 4);
        Assert.Equal(EncoderParameterValueType.ValueTypeRationalRange, rationalRangeParam.ValueType);
        Assert.Equal(1, rationalRangeParam.NumberOfValues);

        using var asciiParam = new EncoderParameter(Encoder.Version, "1.0");
        Assert.Equal(EncoderParameterValueType.ValueTypeAscii, asciiParam.ValueType);
        Assert.Equal(3, asciiParam.NumberOfValues);
    }

    [Fact]
    public void ArrayConstructors_SetExpectedTypeAndCount()
    {
        byte[] byteValues = [1, 2, 3];
        using var bytesParam = new EncoderParameter(Encoder.LuminanceTable, byteValues);
        Assert.Equal(EncoderParameterValueType.ValueTypeByte, bytesParam.ValueType);
        Assert.Equal(3, bytesParam.NumberOfValues);

        byte[] undefValues = [4, 5];
        using var undefBytesParam = new EncoderParameter(Encoder.ChrominanceTable, undefValues, undefined: true);
        Assert.Equal(EncoderParameterValueType.ValueTypeUndefined, undefBytesParam.ValueType);
        Assert.Equal(2, undefBytesParam.NumberOfValues);

        short[] shortValues = [10, 20];
        using var shortsParam = new EncoderParameter(Encoder.LuminanceTable, shortValues);
        Assert.Equal(EncoderParameterValueType.ValueTypeShort, shortsParam.ValueType);
        Assert.Equal(2, shortsParam.NumberOfValues);

        long[] longValues = [1L, 2L, 3L];
        using var longsParam = new EncoderParameter(Encoder.Compression, longValues);
        Assert.Equal(EncoderParameterValueType.ValueTypeLong, longsParam.ValueType);
        Assert.Equal(3, longsParam.NumberOfValues);

        int[] num = [1, 2];
        int[] den = [3, 4];
        using var rationalsParam = new EncoderParameter(Encoder.Quality, num, den);
        Assert.Equal(EncoderParameterValueType.ValueTypeRational, rationalsParam.ValueType);
        Assert.Equal(2, rationalsParam.NumberOfValues);

        long[] rangeBegin = [1L, 5L];
        long[] rangeEnd = [4L, 10L];
        using var longRangesParam = new EncoderParameter(Encoder.Quality, rangeBegin, rangeEnd);
        Assert.Equal(EncoderParameterValueType.ValueTypeLongRange, longRangesParam.ValueType);
        Assert.Equal(2, longRangesParam.NumberOfValues);

        int[] n1 = [1, 2];
        int[] d1 = [3, 4];
        int[] n2 = [5, 6];
        int[] d2 = [7, 8];
        using var rationalRangesParam = new EncoderParameter(Encoder.Quality, n1, d1, n2, d2);
        Assert.Equal(EncoderParameterValueType.ValueTypeRationalRange, rationalRangesParam.ValueType);
        Assert.Equal(2, rationalRangesParam.NumberOfValues);
    }

    [Fact]
    public void PointerConstructors_CopyUnmanagedData()
    {
        IntPtr mem = Marshal.AllocHGlobal(sizeof(int));
        try
        {
            Marshal.WriteInt32(mem, 85);
            using var param = new EncoderParameter(Encoder.Quality, 1, EncoderParameterValueType.ValueTypeLong, mem);

            Assert.Equal(EncoderParameterValueType.ValueTypeLong, param.ValueType);
            Assert.Equal(1, param.NumberOfValues);
            Assert.Equal(85, param.TryGetIntValue());
        }
        finally
        {
            Marshal.FreeHGlobal(mem);
        }

        using var emptyIntPtr = new EncoderParameter(Encoder.Quality, 0, (int)EncoderParameterValueType.ValueTypeByte, 0);
        Assert.Equal(0, emptyIntPtr.NumberOfValues);
        Assert.Null(emptyIntPtr.TryGetIntValue());
    }

    [Fact]
    public void EncoderPropertyAndValidation_WorkAsExpected()
    {
        using var param = new EncoderParameter(Encoder.Quality, 80L);
        Assert.Same(Encoder.Quality, param.Encoder);

        param.Encoder = Encoder.Compression;
        Assert.Same(Encoder.Compression, param.Encoder);

        Assert.Throws<ArgumentNullException>(() => param.Encoder = null!);
        Assert.Throws<ArgumentNullException>(() => new EncoderParameter(null!, 10L));
        Assert.Throws<ArgumentException>(() => new EncoderParameter(Encoder.Quality, new int[] { 1, 2 }, new int[] { 3 }));
        Assert.Throws<ArgumentException>(() => new EncoderParameter(Encoder.Quality, new long[] { 1L }, new long[] { 2L, 3L }));
        Assert.Throws<ArgumentException>(() => new EncoderParameter(Encoder.Quality, new int[] { 1 }, new int[] { 2 }, new int[] { 3, 4 }, new int[] { 5 }));
    }
}
