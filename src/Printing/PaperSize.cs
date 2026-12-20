namespace System.Drawing.Printing;

/// <summary>
/// Specifies the size of a piece of paper.
/// </summary>
public class PaperSize
{
    private const int DefaultLetterWidth = 850;
    private const int DefaultLetterHeight = 1100;

    private PaperKind _kind;
    private string _name;
    private int _width;
    private int _height;
    private readonly bool _createdByDefaultConstructor;

    /// <summary>Initializes a new instance of the <see cref="PaperSize"/> class.</summary>
    public PaperSize()
    {
        _kind = PaperKind.Custom;
        _name = string.Empty;
        _width = DefaultLetterWidth;
        _height = DefaultLetterHeight;
        _createdByDefaultConstructor = true;
    }

    /// <summary>Initializes a new instance of the <see cref="PaperSize"/> class with the specified name, width, and height.</summary>
    public PaperSize(string name, int width, int height)
    {
        _kind = PaperKind.Custom;
        _name = name;
        _width = width;
        _height = height;
    }

    internal PaperSize(PaperKind kind, string name, int width, int height)
    {
        _kind = kind;
        _name = name;
        _width = width;
        _height = height;
    }

    public int Height
    {
        get => _height;
        set
        {
            EnsureCustom();
            _height = value;
        }
    }

    public PaperKind Kind => _kind <= PaperKind.PrcEnvelopeNumber10Rotated ? _kind : PaperKind.Custom;

    public string PaperName
    {
        get => _name;
        set
        {
            EnsureCustom();
            _name = value;
        }
    }

    public int RawKind
    {
        get => (int)_kind;
        set => _kind = (PaperKind)value;
    }

    public int Width
    {
        get => _width;
        set
        {
            EnsureCustom();
            _width = value;
        }
    }

    /// <inheritdoc/>
    public override string ToString()
        => $"[PaperSize {PaperName} Kind={Kind} Height={Height} Width={Width}]";

    private void EnsureCustom()
    {
        if (_kind != PaperKind.Custom && !_createdByDefaultConstructor)
        {
            throw new ArgumentException("PaperSize cannot be changed unless the Kind property is set to Custom.");
        }
    }
}
