using System.Drawing.Internals;

namespace System.Drawing.Printing;

/// <summary>
/// Specifies settings that apply to a single, printed page.
/// </summary>
public class PageSettings : ICloneable
{
    private PrinterSettings _printerSettings;
    private Margins _margins = new();
    private PaperSize _paperSize = new(PaperKind.Letter, "Letter", 850, 1100);
    private PaperSource _paperSource = new(PaperSourceKind.AutomaticFeed, "Automatically Select");
    private PrinterResolution _printerResolution = new(PrinterResolutionKind.High, 300, 300);

    /// <summary>Initializes a new instance of the <see cref="PageSettings"/> class using the default printer.</summary>
    public PageSettings()
        : this(new PrinterSettings())
    {
    }

    /// <summary>Initializes a new instance of the <see cref="PageSettings"/> class using a specified printer.</summary>
    public PageSettings(PrinterSettings printerSettings)
    {
        _printerSettings = printerSettings ?? new PrinterSettings();
    }

    public Rectangle Bounds
    {
        get
        {
            int w = _paperSize.Width;
            int h = _paperSize.Height;
            return Landscape ? new Rectangle(0, 0, h, w) : new Rectangle(0, 0, w, h);
        }
    }

    public bool Color { get; set; } = true;
    public float HardMarginX => 0f;
    public float HardMarginY => 0f;
    public bool Landscape { get; set; }

    public Margins Margins
    {
        get => _margins;
        set => _margins = value ?? new Margins();
    }

    public PaperSize PaperSize
    {
        get => _paperSize;
        set => _paperSize = value ?? throw new ArgumentNullException(nameof(value));
    }

    public PaperSource PaperSource
    {
        get => _paperSource;
        set => _paperSource = value ?? throw new ArgumentNullException(nameof(value));
    }

    public RectangleF PrintableArea => Bounds;

    public PrinterResolution PrinterResolution
    {
        get => _printerResolution;
        set => _printerResolution = value ?? throw new ArgumentNullException(nameof(value));
    }

    public PrinterSettings PrinterSettings
    {
        get => _printerSettings;
        set => _printerSettings = value ?? new PrinterSettings();
    }

    /// <summary>Creates a copy of this <see cref="PageSettings"/>.</summary>
    public object Clone()
    {
        var clone = (PageSettings)MemberwiseClone();
        clone._margins = (Margins)_margins.Clone();
        return clone;
    }

    public void CopyToHdevmode(IntPtr hdevmode)
        => DevModeInterop.CopyPageSettingsToHdevmode(this, hdevmode);

    public void SetHdevmode(IntPtr hdevmode)
        => DevModeInterop.ApplyHdevmodeToPageSettings(hdevmode, this);

    /// <inheritdoc/>
    public override string ToString()
        => $"[PageSettings: Color={Color}, Landscape={Landscape}, Margins={Margins}, PaperSize={PaperSize}, PaperSource={PaperSource}, PrinterResolution={PrinterResolution}]";
}
