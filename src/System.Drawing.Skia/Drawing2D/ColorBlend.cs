namespace System.Drawing.Drawing2D;

/// <summary>
/// Defines arrays of colors and positions used for interpolating color blending in a multicolor gradient. This class cannot be inherited.
/// </summary>
public sealed class ColorBlend
{
    /// <summary>Initializes a new instance of the <see cref="ColorBlend"/> class.</summary>
    public ColorBlend()
    {
        Colors = new Color[1];
        Positions = new float[1];
    }

    /// <summary>Initializes a new instance of the <see cref="ColorBlend"/> class with the specified number of colors and positions.</summary>
    public ColorBlend(int count)
    {
        Colors = new Color[count];
        Positions = new float[count];
    }

    /// <summary>Gets or sets an array of colors that represents the colors to use at corresponding positions along a gradient.</summary>
    public Color[] Colors { get; set; }

    /// <summary>Gets or sets the positions along a gradient line.</summary>
    public float[] Positions { get; set; }
}
