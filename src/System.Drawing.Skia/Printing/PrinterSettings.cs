using System.Collections;
using System.Drawing.Imaging;
using System.Drawing.Internals;

namespace System.Drawing.Printing;

/// <summary>
/// Specifies information about how a document is printed, including the printer that prints it.
/// </summary>
public class PrinterSettings : ICloneable
{
    private const int DefaultMaximumCopies = 9999;
    private const int DefaultLandscapeAngle = 90;

    private string _printerName = string.Empty;
    private short _copies = 1;
    private int _fromPage;
    private int _toPage;
    private int _minimumPage;
    private int _maximumPage = DefaultMaximumCopies;
    private PageSettings? _defaultPageSettings;

    /// <summary>Initializes a new instance of the <see cref="PrinterSettings"/> class.</summary>
    public PrinterSettings()
    {
        _defaultPageSettings = new PageSettings(this);
    }

    public bool CanDuplex => false;

    public short Copies
    {
        get => _copies;
        set
        {
            if (value < 0)
            {
                throw new ArgumentException("Copies must be non-negative.", nameof(value));
            }

            _copies = value;
        }
    }

    public bool Collate { get; set; }

    public PageSettings DefaultPageSettings => _defaultPageSettings ??= new PageSettings(this);

    public Duplex Duplex { get; set; } = Duplex.Default;

    public int FromPage
    {
        get => _fromPage;
        set
        {
            if (value < 0)
            {
                throw new ArgumentException("FromPage must be non-negative.", nameof(value));
            }

            _fromPage = value;
        }
    }

    public static StringCollection InstalledPrinters => new(NativePrintSpooler.Current.GetInstalledPrinters());

    public bool IsDefaultPrinter
    {
        get
        {
            if (string.IsNullOrEmpty(_printerName))
            {
                return true;
            }

            string defaultPrinter = NativePrintSpooler.Current.GetDefaultPrinterName();
            return !string.IsNullOrEmpty(defaultPrinter)
                && string.Equals(_printerName, defaultPrinter, StringComparison.OrdinalIgnoreCase);
        }
    }

    public bool IsPlotter => false;
    public bool IsValid => NativePrintSpooler.Current.IsPrinterValid(PrinterName);
    public int LandscapeAngle => DefaultLandscapeAngle;
    public int MaximumCopies => DefaultMaximumCopies;

    public int MaximumPage
    {
        get => _maximumPage;
        set
        {
            if (value < 0)
            {
                throw new ArgumentException("MaximumPage must be non-negative.", nameof(value));
            }

            _maximumPage = value;
        }
    }

    public int MinimumPage
    {
        get => _minimumPage;
        set
        {
            if (value < 0)
            {
                throw new ArgumentException("MinimumPage must be non-negative.", nameof(value));
            }

            _minimumPage = value;
        }
    }

    public string PrintFileName { get; set; } = string.Empty;

    public PaperSizeCollection PaperSizes => new(
    [
        new PaperSize(PaperKind.Letter, "Letter", 850, 1100),
        new PaperSize(PaperKind.A4, "A4", 827, 1169),
        new PaperSize(PaperKind.Legal, "Legal", 850, 1400),
    ]);

    public PaperSourceCollection PaperSources => new(
    [
        new PaperSource(PaperSourceKind.AutomaticFeed, "Automatically Select"),
    ]);

    public PrintRange PrintRange { get; set; } = PrintRange.AllPages;
    public bool PrintToFile { get; set; }

    public string PrinterName
    {
        get => string.IsNullOrEmpty(_printerName) ? NativePrintSpooler.Current.GetDefaultPrinterName() : _printerName;
        set => _printerName = value ?? string.Empty;
    }

    public PrinterResolutionCollection PrinterResolutions => new(
    [
        new PrinterResolution(PrinterResolutionKind.High, 600, 600),
        new PrinterResolution(PrinterResolutionKind.Medium, 300, 300),
        new PrinterResolution(PrinterResolutionKind.Low, 150, 150),
        new PrinterResolution(PrinterResolutionKind.Draft, 72, 72),
    ]);

    public bool SupportsColor => true;

    public int ToPage
    {
        get => _toPage;
        set
        {
            if (value < 0)
            {
                throw new ArgumentException("ToPage must be non-negative.", nameof(value));
            }

            _toPage = value;
        }
    }

    public bool IsDirectPrintingSupported(ImageFormat imageFormat)
        => imageFormat is not null && (imageFormat.Equals(ImageFormat.Jpeg) || imageFormat.Equals(ImageFormat.Png));

    public bool IsDirectPrintingSupported(Image image)
    {
        ArgumentNullException.ThrowIfNull(image);
        return true;
    }

    /// <summary>Creates a copy of this <see cref="PrinterSettings"/>.</summary>
    public object Clone()
    {
        var copy = (PrinterSettings)MemberwiseClone();
        copy._defaultPageSettings = (PageSettings)DefaultPageSettings.Clone();
        copy._defaultPageSettings.PrinterSettings = copy;
        return copy;
    }

    public Graphics CreateMeasurementGraphics() => CreateMeasurementGraphics(DefaultPageSettings, honorOriginAtMargins: false);

    public Graphics CreateMeasurementGraphics(bool honorOriginAtMargins)
        => CreateMeasurementGraphics(DefaultPageSettings, honorOriginAtMargins);

    public Graphics CreateMeasurementGraphics(PageSettings pageSettings)
        => CreateMeasurementGraphics(pageSettings, honorOriginAtMargins: false);

    public Graphics CreateMeasurementGraphics(PageSettings pageSettings, bool honorOriginAtMargins)
    {
        ArgumentNullException.ThrowIfNull(pageSettings);
        Rectangle bounds = pageSettings.Bounds;
        var bmp = new Bitmap(Math.Max(1, bounds.Width), Math.Max(1, bounds.Height));
        return Graphics.FromImage(bmp);
    }

    public IntPtr GetHdevmode() => DevModeInterop.CreateHdevmode(this, DefaultPageSettings);

    public IntPtr GetHdevmode(PageSettings pageSettings)
    {
        ArgumentNullException.ThrowIfNull(pageSettings);
        return DevModeInterop.CreateHdevmode(this, pageSettings);
    }

    public IntPtr GetHdevnames() => DevModeInterop.CreateHdevnames(this);

    public void SetHdevmode(IntPtr hdevmode) => DevModeInterop.ApplyHdevmodeToPrinterSettings(hdevmode, this);

    public void SetHdevnames(IntPtr hdevnames) => DevModeInterop.ApplyHdevnamesToPrinterSettings(hdevnames, this);

    /// <inheritdoc/>
    public override string ToString()
        => $"[PrinterSettings {PrinterName} Copies={Copies} Collate={Collate} Duplex={Duplex} FromPage={FromPage} LandscapeAngle={LandscapeAngle} MaximumCopies={MaximumCopies} OutputPort= ToPage={ToPage}]";

    /// <summary>Contains a collection of <see cref="PaperSize"/> objects.</summary>
    public class PaperSizeCollection : ICollection, IEnumerable
    {
        private readonly List<PaperSize> _items;

        public PaperSizeCollection(PaperSize[] array)
        {
            ArgumentNullException.ThrowIfNull(array);
            _items = [.. array];
        }

        public int Count => _items.Count;
        public virtual PaperSize this[int index] => _items[index];
        bool ICollection.IsSynchronized => false;
        object ICollection.SyncRoot => this;
        public IEnumerator GetEnumerator() => _items.GetEnumerator();
        public void CopyTo(PaperSize[] paperSizes, int index) => _items.CopyTo(paperSizes, index);
        void ICollection.CopyTo(Array array, int index) => ((ICollection)_items).CopyTo(array, index);
        public int Add(PaperSize paperSize)
        {
            _items.Add(paperSize);
            return _items.Count - 1;
        }
    }

    /// <summary>Contains a collection of <see cref="PaperSource"/> objects.</summary>
    public class PaperSourceCollection : ICollection, IEnumerable
    {
        private readonly List<PaperSource> _items;

        public PaperSourceCollection(PaperSource[] array)
        {
            ArgumentNullException.ThrowIfNull(array);
            _items = [.. array];
        }

        public int Count => _items.Count;
        public virtual PaperSource this[int index] => _items[index];
        bool ICollection.IsSynchronized => false;
        object ICollection.SyncRoot => this;
        public IEnumerator GetEnumerator() => _items.GetEnumerator();
        public void CopyTo(PaperSource[] paperSources, int index) => _items.CopyTo(paperSources, index);
        void ICollection.CopyTo(Array array, int index) => ((ICollection)_items).CopyTo(array, index);
        public int Add(PaperSource paperSource)
        {
            _items.Add(paperSource);
            return _items.Count - 1;
        }
    }

    /// <summary>Contains a collection of <see cref="PrinterResolution"/> objects.</summary>
    public class PrinterResolutionCollection : ICollection, IEnumerable
    {
        private readonly List<PrinterResolution> _items;

        public PrinterResolutionCollection(PrinterResolution[] array)
        {
            ArgumentNullException.ThrowIfNull(array);
            _items = [.. array];
        }

        public int Count => _items.Count;
        public virtual PrinterResolution this[int index] => _items[index];
        bool ICollection.IsSynchronized => false;
        object ICollection.SyncRoot => this;
        public IEnumerator GetEnumerator() => _items.GetEnumerator();
        public void CopyTo(PrinterResolution[] printerResolutions, int index) => _items.CopyTo(printerResolutions, index);
        void ICollection.CopyTo(Array array, int index) => ((ICollection)_items).CopyTo(array, index);
        public int Add(PrinterResolution printerResolution)
        {
            _items.Add(printerResolution);
            return _items.Count - 1;
        }
    }

    /// <summary>Contains a collection of <see cref="string"/> objects.</summary>
    public class StringCollection : ICollection, IEnumerable, IEnumerable<string>
    {
        private readonly List<string> _items;

        public StringCollection(string[] array)
        {
            ArgumentNullException.ThrowIfNull(array);
            _items = [.. array];
        }

        public int Count => _items.Count;
        public virtual string this[int index] => _items[index];
        bool ICollection.IsSynchronized => false;
        object ICollection.SyncRoot => this;
        public IEnumerator GetEnumerator() => _items.GetEnumerator();
        IEnumerator<string> IEnumerable<string>.GetEnumerator() => _items.GetEnumerator();
        public void CopyTo(string[] strings, int index) => _items.CopyTo(strings, index);
        void ICollection.CopyTo(Array array, int index) => ((ICollection)_items).CopyTo(array, index);
        public int Add(string value)
        {
            _items.Add(value);
            return _items.Count - 1;
        }
    }
}
