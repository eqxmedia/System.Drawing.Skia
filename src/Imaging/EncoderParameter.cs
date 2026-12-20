using System.Runtime.InteropServices;
using System.Text;

namespace System.Drawing.Imaging;

/// <summary>
/// Used to pass a value, or an array of values, to an image encoder.
/// </summary>
public sealed class EncoderParameter : IDisposable
{
    private Encoder _encoder;
    private byte[]? _buffer;
    private bool _disposed;

    public EncoderParameter(Encoder encoder, byte value)
        : this(encoder, value, undefined: false)
    {
    }

    public EncoderParameter(Encoder encoder, byte value, bool undefined)
    {
        _encoder = encoder ?? throw new ArgumentNullException(nameof(encoder));
        ValueType = undefined ? EncoderParameterValueType.ValueTypeUndefined : EncoderParameterValueType.ValueTypeByte;
        NumberOfValues = 1;
        _buffer = [value];
    }

    public EncoderParameter(Encoder encoder, short value)
    {
        _encoder = encoder ?? throw new ArgumentNullException(nameof(encoder));
        ValueType = EncoderParameterValueType.ValueTypeShort;
        NumberOfValues = 1;
        _buffer = BitConverter.GetBytes(value);
    }

    public EncoderParameter(Encoder encoder, long value)
    {
        _encoder = encoder ?? throw new ArgumentNullException(nameof(encoder));
        ValueType = EncoderParameterValueType.ValueTypeLong;
        NumberOfValues = 1;
        _buffer = BitConverter.GetBytes((int)value);
    }

    public EncoderParameter(Encoder encoder, int numerator, int denominator)
    {
        _encoder = encoder ?? throw new ArgumentNullException(nameof(encoder));
        ValueType = EncoderParameterValueType.ValueTypeRational;
        NumberOfValues = 1;
        _buffer = [.. BitConverter.GetBytes(numerator), .. BitConverter.GetBytes(denominator)];
    }

    public EncoderParameter(Encoder encoder, long rangebegin, long rangeend)
    {
        _encoder = encoder ?? throw new ArgumentNullException(nameof(encoder));
        ValueType = EncoderParameterValueType.ValueTypeLongRange;
        NumberOfValues = 1;
        _buffer = [.. BitConverter.GetBytes((int)rangebegin), .. BitConverter.GetBytes((int)rangeend)];
    }

    public EncoderParameter(Encoder encoder, int numerator1, int demoninator1, int numerator2, int demoninator2)
    {
        _encoder = encoder ?? throw new ArgumentNullException(nameof(encoder));
        ValueType = EncoderParameterValueType.ValueTypeRationalRange;
        NumberOfValues = 1;
        _buffer =
        [
            .. BitConverter.GetBytes(numerator1),
            .. BitConverter.GetBytes(demoninator1),
            .. BitConverter.GetBytes(numerator2),
            .. BitConverter.GetBytes(demoninator2),
        ];
    }

    public EncoderParameter(Encoder encoder, string value)
    {
        _encoder = encoder ?? throw new ArgumentNullException(nameof(encoder));
        ArgumentNullException.ThrowIfNull(value);
        ValueType = EncoderParameterValueType.ValueTypeAscii;
        _buffer = Encoding.ASCII.GetBytes(value);
        NumberOfValues = _buffer.Length;
    }

    public EncoderParameter(Encoder encoder, byte[] value)
        : this(encoder, value, undefined: false)
    {
    }

    public EncoderParameter(Encoder encoder, byte[] value, bool undefined)
    {
        _encoder = encoder ?? throw new ArgumentNullException(nameof(encoder));
        ArgumentNullException.ThrowIfNull(value);
        ValueType = undefined ? EncoderParameterValueType.ValueTypeUndefined : EncoderParameterValueType.ValueTypeByte;
        NumberOfValues = value.Length;
        _buffer = (byte[])value.Clone();
    }

    public EncoderParameter(Encoder encoder, short[] value)
    {
        _encoder = encoder ?? throw new ArgumentNullException(nameof(encoder));
        ArgumentNullException.ThrowIfNull(value);
        ValueType = EncoderParameterValueType.ValueTypeShort;
        NumberOfValues = value.Length;
        _buffer = new byte[value.Length * sizeof(short)];
        Buffer.BlockCopy(value, 0, _buffer, 0, _buffer.Length);
    }

    public EncoderParameter(Encoder encoder, long[] value)
    {
        _encoder = encoder ?? throw new ArgumentNullException(nameof(encoder));
        ArgumentNullException.ThrowIfNull(value);
        ValueType = EncoderParameterValueType.ValueTypeLong;
        NumberOfValues = value.Length;
        _buffer = new byte[value.Length * sizeof(int)];
        for (int i = 0; i < value.Length; i++)
        {
            BitConverter.GetBytes((int)value[i]).CopyTo(_buffer, i * sizeof(int));
        }
    }

    public EncoderParameter(Encoder encoder, int[] numerator, int[] denominator)
    {
        _encoder = encoder ?? throw new ArgumentNullException(nameof(encoder));
        ArgumentNullException.ThrowIfNull(numerator);
        ArgumentNullException.ThrowIfNull(denominator);
        if (numerator.Length != denominator.Length)
        {
            throw new ArgumentException("Numerator and denominator arrays must have the same length.");
        }

        ValueType = EncoderParameterValueType.ValueTypeRational;
        NumberOfValues = numerator.Length;
        _buffer = new byte[numerator.Length * 2 * sizeof(int)];
        for (int i = 0; i < numerator.Length; i++)
        {
            BitConverter.GetBytes(numerator[i]).CopyTo(_buffer, i * 8);
            BitConverter.GetBytes(denominator[i]).CopyTo(_buffer, i * 8 + 4);
        }
    }

    public EncoderParameter(Encoder encoder, long[] rangebegin, long[] rangeend)
    {
        _encoder = encoder ?? throw new ArgumentNullException(nameof(encoder));
        ArgumentNullException.ThrowIfNull(rangebegin);
        ArgumentNullException.ThrowIfNull(rangeend);
        if (rangebegin.Length != rangeend.Length)
        {
            throw new ArgumentException("Range arrays must have the same length.");
        }

        ValueType = EncoderParameterValueType.ValueTypeLongRange;
        NumberOfValues = rangebegin.Length;
        _buffer = new byte[rangebegin.Length * 2 * sizeof(int)];
        for (int i = 0; i < rangebegin.Length; i++)
        {
            BitConverter.GetBytes((int)rangebegin[i]).CopyTo(_buffer, i * 8);
            BitConverter.GetBytes((int)rangeend[i]).CopyTo(_buffer, i * 8 + 4);
        }
    }

    public EncoderParameter(Encoder encoder, int[] numerator1, int[] denominator1, int[] numerator2, int[] denominator2)
    {
        _encoder = encoder ?? throw new ArgumentNullException(nameof(encoder));
        ArgumentNullException.ThrowIfNull(numerator1);
        ArgumentNullException.ThrowIfNull(denominator1);
        ArgumentNullException.ThrowIfNull(numerator2);
        ArgumentNullException.ThrowIfNull(denominator2);
        if (numerator1.Length != denominator1.Length || numerator1.Length != numerator2.Length || numerator1.Length != denominator2.Length)
        {
            throw new ArgumentException("All arrays must have the same length.");
        }

        ValueType = EncoderParameterValueType.ValueTypeRationalRange;
        NumberOfValues = numerator1.Length;
        _buffer = new byte[numerator1.Length * 4 * sizeof(int)];
        for (int i = 0; i < numerator1.Length; i++)
        {
            BitConverter.GetBytes(numerator1[i]).CopyTo(_buffer, i * 16);
            BitConverter.GetBytes(denominator1[i]).CopyTo(_buffer, i * 16 + 4);
            BitConverter.GetBytes(numerator2[i]).CopyTo(_buffer, i * 16 + 8);
            BitConverter.GetBytes(denominator2[i]).CopyTo(_buffer, i * 16 + 12);
        }
    }

    public EncoderParameter(Encoder encoder, int NumberOfValues, int Type, int Value)
        : this(encoder, NumberOfValues, (EncoderParameterValueType)Type, (IntPtr)Value)
    {
    }

    public EncoderParameter(Encoder encoder, int numberValues, EncoderParameterValueType type, IntPtr value)
    {
        _encoder = encoder ?? throw new ArgumentNullException(nameof(encoder));
        ValueType = type;
        NumberOfValues = numberValues;
        int elemSize = type switch
        {
            EncoderParameterValueType.ValueTypeByte or EncoderParameterValueType.ValueTypeAscii or EncoderParameterValueType.ValueTypeUndefined => 1,
            EncoderParameterValueType.ValueTypeShort => 2,
            EncoderParameterValueType.ValueTypeLong => 4,
            EncoderParameterValueType.ValueTypeRational or EncoderParameterValueType.ValueTypeLongRange => 8,
            EncoderParameterValueType.ValueTypeRationalRange => 16,
            _ => IntPtr.Size,
        };
        if (value != IntPtr.Zero && numberValues > 0)
        {
            _buffer = new byte[checked(numberValues * elemSize)];
            Marshal.Copy(value, _buffer, 0, _buffer.Length);
        }
    }

    /// <summary>Gets/Sets the <see cref="Imaging.Encoder"/> object in the <see cref="EncoderParameter"/>.</summary>
    public Encoder Encoder
    {
        get => _encoder;
        set => _encoder = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>Gets the data type of the values stored in the <see cref="EncoderParameter"/> object.</summary>
    public EncoderParameterValueType Type => ValueType;

    /// <summary>Gets the data type of the values stored in the <see cref="EncoderParameter"/> object.</summary>
    public EncoderParameterValueType ValueType { get; }

    /// <summary>Gets the number of elements in the array of values stored in this <see cref="EncoderParameter"/> object.</summary>
    public int NumberOfValues { get; }

    internal int? TryGetIntValue()
    {
        if (_buffer is null)
        {
            return null;
        }

        return ValueType switch
        {
            EncoderParameterValueType.ValueTypeByte when _buffer.Length >= 1 => _buffer[0],
            EncoderParameterValueType.ValueTypeShort when _buffer.Length >= 2 => BitConverter.ToInt16(_buffer, 0),
            EncoderParameterValueType.ValueTypeLong when _buffer.Length >= 4 => BitConverter.ToInt32(_buffer, 0),
            _ => null,
        };
    }

    /// <summary>Releases all resources used by this <see cref="EncoderParameter"/> object.</summary>
    public void Dispose()
    {
        if (!_disposed)
        {
            _disposed = true;
            _buffer = null;
        }

        GC.SuppressFinalize(this);
    }

    /// <summary>Allows an object to try to free resources before it is reclaimed by garbage collection.</summary>
    ~EncoderParameter() => Dispose();
}
