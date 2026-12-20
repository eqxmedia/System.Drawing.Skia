namespace System.Drawing.Drawing2D;

/// <summary>
/// Defines a blend pattern for a <see cref="LinearGradientBrush"/> object. This class cannot be inherited.
/// </summary>
public sealed class Blend
{
    /// <summary>Initializes a new instance of the <see cref="Blend"/> class.</summary>
    public Blend()
    {
        Factors = new float[1];
        Positions = new float[1];
    }

    /// <summary>Initializes a new instance of the <see cref="Blend"/> class with the specified number of factors and positions.</summary>
    public Blend(int count)
    {
        Factors = new float[count];
        Positions = new float[count];
    }

    /// <summary>Gets or sets an array of blend factors for the gradient.</summary>
    public float[] Factors { get; set; }

    /// <summary>Gets or sets an array of blend positions for the gradient.</summary>
    public float[] Positions { get; set; }
}
