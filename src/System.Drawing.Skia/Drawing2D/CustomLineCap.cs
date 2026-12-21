namespace System.Drawing.Drawing2D;

/// <summary>
/// Encapsulates a custom user-defined line cap.
/// </summary>
public class CustomLineCap : MarshalByRefObject, ICloneable, IDisposable
{
    private GraphicsPath? _fillPath;
    private GraphicsPath? _strokePath;
    private LineCap _startCap = LineCap.Flat;
    private LineCap _endCap = LineCap.Flat;
    private bool _disposed;

    internal CustomLineCap()
    {
    }

    /// <summary>Initializes a new instance of the <see cref="CustomLineCap"/> class with the specified outline and fill.</summary>
    public CustomLineCap(GraphicsPath? fillPath, GraphicsPath? strokePath)
        : this(fillPath, strokePath, LineCap.Flat, 0f)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="CustomLineCap"/> class from the specified existing <see cref="LineCap"/> enumeration with the specified outline and fill.</summary>
    public CustomLineCap(GraphicsPath? fillPath, GraphicsPath? strokePath, LineCap baseCap)
        : this(fillPath, strokePath, baseCap, 0f)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="CustomLineCap"/> class from the specified existing <see cref="LineCap"/> enumeration with the specified outline, fill, and inset.</summary>
    public CustomLineCap(GraphicsPath? fillPath, GraphicsPath? strokePath, LineCap baseCap, float baseInset)
    {
        _fillPath = fillPath?.Clone() as GraphicsPath;
        _strokePath = strokePath?.Clone() as GraphicsPath;
        BaseCap = baseCap;
        BaseInset = baseInset;
        WidthScale = 1f;
    }

    /// <summary>Gets or sets the <see cref="LineJoin"/> enumeration that determines how lines that compose this <see cref="CustomLineCap"/> object are joined.</summary>
    public LineJoin StrokeJoin { get; set; } = LineJoin.Miter;

    /// <summary>Gets or sets the <see cref="LineCap"/> enumeration on which this <see cref="CustomLineCap"/> is based.</summary>
    public LineCap BaseCap { get; set; } = LineCap.Flat;

    /// <summary>Gets or sets the distance between the cap and the line.</summary>
    public float BaseInset { get; set; }

    /// <summary>Gets or sets the amount by which to scale this <see cref="CustomLineCap"/> class object with respect to the width of the <see cref="Pen"/> object.</summary>
    public float WidthScale { get; set; } = 1f;

    /// <summary>Sets the caps used to start and end lines that make up this custom cap.</summary>
    public void SetStrokeCaps(LineCap startCap, LineCap endCap)
    {
        _startCap = startCap;
        _endCap = endCap;
    }

    /// <summary>Gets the caps used to start and end lines that make up this custom cap.</summary>
    public void GetStrokeCaps(out LineCap startCap, out LineCap endCap)
    {
        startCap = _startCap;
        endCap = _endCap;
    }

    /// <summary>Creates an exact copy of this <see cref="CustomLineCap"/>.</summary>
    public object Clone()
    {
        var clone = new CustomLineCap(_fillPath, _strokePath, BaseCap, BaseInset)
        {
            StrokeJoin = StrokeJoin,
            WidthScale = WidthScale,
        };
        clone.SetStrokeCaps(_startCap, _endCap);
        return clone;
    }

    /// <summary>Releases all resources used by this <see cref="CustomLineCap"/> object.</summary>
    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    /// <summary>Releases the unmanaged resources used by the <see cref="CustomLineCap"/> and optionally releases the managed resources.</summary>
    protected virtual void Dispose(bool disposing)
    {
        if (!_disposed)
        {
            _disposed = true;
            if (disposing)
            {
                _fillPath?.Dispose();
                _strokePath?.Dispose();
                _fillPath = null;
                _strokePath = null;
            }
        }
    }

    /// <summary>Allows an object to try to free resources before it is reclaimed by garbage collection.</summary>
    ~CustomLineCap() => Dispose(false);
}
