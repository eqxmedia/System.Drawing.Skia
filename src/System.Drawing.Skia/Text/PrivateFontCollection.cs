using System.Drawing.Internals;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace System.Drawing.Text;

/// <summary>
/// Provides a collection of font families built from font files that are provided by the client application.
/// </summary>
public sealed class PrivateFontCollection : FontCollection
{
    private readonly List<(string FamilyName, SKFontStyle Style, byte[] Data)> _fonts = [];
    private bool _disposed;

    /// <summary>
    /// Initializes a new instance of the <see cref="PrivateFontCollection"/> class.
    /// </summary>
    public PrivateFontCollection()
    {
    }

    /// <summary>
    /// Adds a font from the specified file to this <see cref="PrivateFontCollection"/>.
    /// </summary>
    public void AddFontFile(string filename)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(filename);
        if (!File.Exists(filename))
        {
            throw new FileNotFoundException("Font file not found.", filename);
        }

        var bytes = File.ReadAllBytes(filename);
        AddFontBytes(bytes, filename);
    }

    /// <summary>
    /// Adds a font contained in system memory to this <see cref="PrivateFontCollection"/>.
    /// </summary>
    public void AddMemoryFont(IntPtr memory, int length)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (memory == IntPtr.Zero)
        {
            throw new ArgumentException("Memory pointer cannot be zero.", nameof(memory));
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(length);

        var bytes = new byte[length];
        Marshal.Copy(memory, bytes, 0, length);
        AddFontBytes(bytes, null);
    }

    private void AddFontBytes(byte[] bytes, string? source)
    {
        using var data = SKData.CreateCopy(bytes);
        using SKTypeface typeface = SKTypeface.FromData(data)
            ?? throw new ArgumentException(
                source is not null ? $"Unable to load font from '{source}'." : "Unable to load font from memory.");
        _fonts.Add((typeface.FamilyName, typeface.FontStyle, bytes));
        if (OperatingSystem.IsBrowser())
        {
            SkiaFontFallbackRegistry.RegisterBrowserFallbackFont(bytes, typeface.FontStyle.Weight >= 600);
        }
    }

    internal SKTypeface? CreateTypeface(string familyName, FontStyle style)
    {
        var targetStyle = style.ToSKFontStyle();
        byte[]? fallback = null;
        foreach ((string FamilyName, SKFontStyle Style, byte[] Data) entry in _fonts)
        {
            if (string.Equals(entry.FamilyName, familyName, StringComparison.OrdinalIgnoreCase))
            {
                fallback ??= entry.Data;
                if (entry.Style == targetStyle)
                {
                    using var data = SKData.CreateCopy(entry.Data);
                    return SKTypeface.FromData(data);
                }
            }
        }

        if (fallback is null)
        {
            return null;
        }

        using var fallbackData = SKData.CreateCopy(fallback);
        return SKTypeface.FromData(fallbackData);
    }

    internal override FontFamily[] GetFamiliesCore()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var families = new List<FontFamily>();
        foreach ((string FamilyName, SKFontStyle Style, byte[] Data) entry in _fonts)
        {
            if (!string.IsNullOrEmpty(entry.FamilyName) && seen.Add(entry.FamilyName))
            {
                families.Add(new FontFamily(entry.FamilyName, this));
            }
        }

        return [.. families];
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (!_disposed)
        {
            _disposed = true;
            if (disposing)
            {
                _fonts.Clear();
            }
        }

        base.Dispose(disposing);
    }
}
