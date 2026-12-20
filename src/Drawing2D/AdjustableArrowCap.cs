namespace System.Drawing.Drawing2D;

/// <summary>
/// Represents an adjustable arrow-shaped line cap. This class cannot be inherited.
/// </summary>
public sealed class AdjustableArrowCap : CustomLineCap
{
    /// <summary>Initializes a new instance of the <see cref="AdjustableArrowCap"/> class with the specified width and height.</summary>
    public AdjustableArrowCap(float width, float height)
        : this(width, height, isFilled: true)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="AdjustableArrowCap"/> class with the specified width, height, and fill property.</summary>
    public AdjustableArrowCap(float width, float height, bool isFilled)
    {
        Width = width;
        Height = height;
        Filled = isFilled;
    }

    /// <summary>Gets or sets the height of the arrow cap.</summary>
    public float Height { get; set; }

    /// <summary>Gets or sets the width of the arrow cap.</summary>
    public float Width { get; set; }

    /// <summary>Gets or sets the number of units between the outline of the arrow cap and the fill.</summary>
    public float MiddleInset { get; set; }

    /// <summary>Gets or sets whether the arrow cap is filled.</summary>
    public bool Filled { get; set; }
}
