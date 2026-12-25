namespace System.Drawing.Printing;

/// <summary>
/// Specifies the paper tray from which the printer gets paper.
/// </summary>
public class PaperSource
{
    private PaperSourceKind _kind;

    /// <summary>Initializes a new instance of the <see cref="PaperSource"/> class.</summary>
    public PaperSource()
    {
        _kind = PaperSourceKind.Custom;
        SourceName = string.Empty;
    }

    internal PaperSource(PaperSourceKind kind, string name)
    {
        _kind = kind;
        SourceName = name;
    }

    public PaperSourceKind Kind => (int)_kind >= (int)PaperSourceKind.Custom ? PaperSourceKind.Custom : _kind;

    public int RawKind
    {
        get => (int)_kind;
        set => _kind = (PaperSourceKind)value;
    }

    public string SourceName { get; set; }

    /// <inheritdoc/>
    public override string ToString() => $"[PaperSource {SourceName} Kind={Kind}]";
}
