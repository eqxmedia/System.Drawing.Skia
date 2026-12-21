namespace System.Drawing.Imaging;

/// <summary>
/// Encapsulates an array of <see cref="EncoderParameter"/> objects.
/// </summary>
public sealed class EncoderParameters : IDisposable
{
    /// <summary>Initializes a new instance of the <see cref="EncoderParameters"/> class that can contain the specified number of <see cref="EncoderParameter"/> objects.</summary>
    public EncoderParameters(int count)
    {
        Param = new EncoderParameter[count];
    }

    /// <summary>Initializes a new instance of the <see cref="EncoderParameters"/> class that can contain one <see cref="EncoderParameter"/> object.</summary>
    public EncoderParameters()
        : this(1)
    {
    }

    /// <summary>Gets or sets an array of <see cref="EncoderParameter"/> objects.</summary>
    public EncoderParameter[] Param { get; set; }

    /// <summary>Releases all resources used by this <see cref="EncoderParameters"/> object.</summary>
    public void Dispose()
    {
        if (Param is not null)
        {
            foreach (EncoderParameter p in Param)
            {
                p?.Dispose();
            }
        }

        GC.SuppressFinalize(this);
    }
}
