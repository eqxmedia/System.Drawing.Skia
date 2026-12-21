using System.Drawing.Drawing2D;
using SkiaSharp;

namespace System.Drawing.Imaging;

/// <summary>
/// Contains information about how bitmap and metafile colors are manipulated during rendering.
/// </summary>
public sealed class ImageAttributes : ICloneable, IDisposable
{
    private readonly Dictionary<ColorAdjustType, ColorMatrix> _colorMatrices = [];
    private readonly Dictionary<ColorAdjustType, ColorMatrix> _grayMatrices = [];
    private readonly Dictionary<ColorAdjustType, float> _gammas = [];
    private readonly Dictionary<ColorAdjustType, float> _thresholds = [];
    private readonly Dictionary<ColorAdjustType, (Color Low, Color High)> _colorKeys = [];
    private readonly Dictionary<ColorAdjustType, ColorMap[]> _remapTables = [];
    private readonly Dictionary<ColorAdjustType, ColorChannelFlag> _outputChannels = [];
    private readonly Dictionary<ColorAdjustType, string> _outputProfiles = [];
    private readonly HashSet<ColorAdjustType> _noOps = [];
    private WrapMode _wrapMode = WrapMode.Clamp;
    private Color _wrapColor = Color.Black;
    private bool _wrapClamp;
    private bool _disposed;

    /// <summary>Initializes a new instance of the <see cref="ImageAttributes"/> class.</summary>
    public ImageAttributes()
    {
    }

    /// <summary>Creates an exact copy of this <see cref="ImageAttributes"/> object.</summary>
    public object Clone()
    {
        ThrowIfDisposed();
        var clone = new ImageAttributes
        {
            _wrapMode = _wrapMode,
            _wrapColor = _wrapColor,
            _wrapClamp = _wrapClamp,
        };
        foreach (KeyValuePair<ColorAdjustType, ColorMatrix> kv in _colorMatrices)
        {
            clone._colorMatrices[kv.Key] = kv.Value.CloneInternal();
        }

        foreach (KeyValuePair<ColorAdjustType, ColorMatrix> kv in _grayMatrices)
        {
            clone._grayMatrices[kv.Key] = kv.Value.CloneInternal();
        }

        foreach (KeyValuePair<ColorAdjustType, float> kv in _gammas)
        {
            clone._gammas[kv.Key] = kv.Value;
        }

        foreach (KeyValuePair<ColorAdjustType, float> kv in _thresholds)
        {
            clone._thresholds[kv.Key] = kv.Value;
        }

        foreach (KeyValuePair<ColorAdjustType, (Color Low, Color High)> kv in _colorKeys)
        {
            clone._colorKeys[kv.Key] = kv.Value;
        }

        foreach (KeyValuePair<ColorAdjustType, ColorMap[]> kv in _remapTables)
        {
            clone._remapTables[kv.Key] = (ColorMap[])kv.Value.Clone();
        }

        foreach (KeyValuePair<ColorAdjustType, ColorChannelFlag> kv in _outputChannels)
        {
            clone._outputChannels[kv.Key] = kv.Value;
        }

        foreach (KeyValuePair<ColorAdjustType, string> kv in _outputProfiles)
        {
            clone._outputProfiles[kv.Key] = kv.Value;
        }

        foreach (ColorAdjustType t in _noOps)
        {
            clone._noOps.Add(t);
        }

        return clone;
    }

    public void SetColorMatrix(ColorMatrix newColorMatrix)
        => SetColorMatrix(newColorMatrix, ColorMatrixFlag.Default, ColorAdjustType.Default);

    public void SetColorMatrix(ColorMatrix newColorMatrix, ColorMatrixFlag flags)
        => SetColorMatrix(newColorMatrix, flags, ColorAdjustType.Default);

    public void SetColorMatrix(ColorMatrix newColorMatrix, ColorMatrixFlag mode, ColorAdjustType type)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(newColorMatrix);
        _colorMatrices[type] = newColorMatrix.CloneInternal();
    }

    public void ClearColorMatrix() => ClearColorMatrix(ColorAdjustType.Default);

    public void ClearColorMatrix(ColorAdjustType type)
    {
        ThrowIfDisposed();
        _colorMatrices.Remove(type);
        _grayMatrices.Remove(type);
    }

    public void SetColorMatrices(ColorMatrix newColorMatrix, ColorMatrix? grayMatrix)
        => SetColorMatrices(newColorMatrix, grayMatrix, ColorMatrixFlag.Default, ColorAdjustType.Default);

    public void SetColorMatrices(ColorMatrix newColorMatrix, ColorMatrix? grayMatrix, ColorMatrixFlag flags)
        => SetColorMatrices(newColorMatrix, grayMatrix, flags, ColorAdjustType.Default);

    public void SetColorMatrices(ColorMatrix newColorMatrix, ColorMatrix? grayMatrix, ColorMatrixFlag mode, ColorAdjustType type)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(newColorMatrix);
        _colorMatrices[type] = newColorMatrix.CloneInternal();
        if (grayMatrix is not null)
        {
            _grayMatrices[type] = grayMatrix.CloneInternal();
        }
        else
        {
            _grayMatrices.Remove(type);
        }
    }

    public void SetThreshold(float threshold) => SetThreshold(threshold, ColorAdjustType.Default);

    public void SetThreshold(float threshold, ColorAdjustType type)
    {
        ThrowIfDisposed();
        _thresholds[type] = threshold;
    }

    public void ClearThreshold() => ClearThreshold(ColorAdjustType.Default);

    public void ClearThreshold(ColorAdjustType type)
    {
        ThrowIfDisposed();
        _thresholds.Remove(type);
    }

    public void SetGamma(float gamma) => SetGamma(gamma, ColorAdjustType.Default);

    public void SetGamma(float gamma, ColorAdjustType type)
    {
        ThrowIfDisposed();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(gamma);
        _gammas[type] = gamma;
    }

    public void ClearGamma() => ClearGamma(ColorAdjustType.Default);

    public void ClearGamma(ColorAdjustType type)
    {
        ThrowIfDisposed();
        _gammas.Remove(type);
    }

    public void SetNoOp() => SetNoOp(ColorAdjustType.Default);

    public void SetNoOp(ColorAdjustType type)
    {
        ThrowIfDisposed();
        _noOps.Add(type);
    }

    public void ClearNoOp() => ClearNoOp(ColorAdjustType.Default);

    public void ClearNoOp(ColorAdjustType type)
    {
        ThrowIfDisposed();
        _noOps.Remove(type);
    }

    public void SetColorKey(Color colorLow, Color colorHigh) => SetColorKey(colorLow, colorHigh, ColorAdjustType.Default);

    public void SetColorKey(Color colorLow, Color colorHigh, ColorAdjustType type)
    {
        ThrowIfDisposed();
        _colorKeys[type] = (colorLow, colorHigh);
    }

    public void ClearColorKey() => ClearColorKey(ColorAdjustType.Default);

    public void ClearColorKey(ColorAdjustType type)
    {
        ThrowIfDisposed();
        _colorKeys.Remove(type);
    }

    public void SetOutputChannel(ColorChannelFlag flags) => SetOutputChannel(flags, ColorAdjustType.Default);

    public void SetOutputChannel(ColorChannelFlag flags, ColorAdjustType type)
    {
        ThrowIfDisposed();
        _outputChannels[type] = flags;
    }

    public void ClearOutputChannel() => ClearOutputChannel(ColorAdjustType.Default);

    public void ClearOutputChannel(ColorAdjustType type)
    {
        ThrowIfDisposed();
        _outputChannels.Remove(type);
    }

    public void SetOutputChannelColorProfile(string colorProfileFilename)
        => SetOutputChannelColorProfile(colorProfileFilename, ColorAdjustType.Default);

    public void SetOutputChannelColorProfile(string colorProfileFilename, ColorAdjustType type)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(colorProfileFilename);
        _outputProfiles[type] = colorProfileFilename;
    }

    public void ClearOutputChannelColorProfile() => ClearOutputChannelColorProfile(ColorAdjustType.Default);

    public void ClearOutputChannelColorProfile(ColorAdjustType type)
    {
        ThrowIfDisposed();
        _outputProfiles.Remove(type);
    }

    public void SetRemapTable(ColorMap[] map) => SetRemapTable(map, ColorAdjustType.Default);

    public void SetRemapTable(ColorMap[] map, ColorAdjustType type)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(map);
        _remapTables[type] = (ColorMap[])map.Clone();
    }

    public void SetRemapTable(ReadOnlySpan<ColorMap> map) => SetRemapTable(ColorAdjustType.Default, map);

    public void SetRemapTable(ReadOnlySpan<(Color OldColor, Color NewColor)> map)
        => SetRemapTable(ColorAdjustType.Default, map);

    public void SetRemapTable(ColorAdjustType type, ReadOnlySpan<ColorMap> map)
    {
        ThrowIfDisposed();
        _remapTables[type] = map.ToArray();
    }

    public void SetRemapTable(ColorAdjustType type, ReadOnlySpan<(Color OldColor, Color NewColor)> map)
    {
        ThrowIfDisposed();
        var table = new ColorMap[map.Length];
        for (int i = 0; i < map.Length; i++)
        {
            table[i] = new ColorMap { OldColor = map[i].OldColor, NewColor = map[i].NewColor };
        }

        _remapTables[type] = table;
    }

    public void ClearRemapTable() => ClearRemapTable(ColorAdjustType.Default);

    public void ClearRemapTable(ColorAdjustType type)
    {
        ThrowIfDisposed();
        _remapTables.Remove(type);
    }

    public void SetBrushRemapTable(ColorMap[] map) => SetRemapTable(map, ColorAdjustType.Brush);

    public void SetBrushRemapTable(ReadOnlySpan<ColorMap> map) => SetRemapTable(ColorAdjustType.Brush, map);

    public void SetBrushRemapTable(ReadOnlySpan<(Color OldColor, Color NewColor)> map)
        => SetRemapTable(ColorAdjustType.Brush, map);

    public void ClearBrushRemapTable() => ClearRemapTable(ColorAdjustType.Brush);

    public void SetWrapMode(WrapMode mode) => SetWrapMode(mode, Color.Black, clamp: false);

    public void SetWrapMode(WrapMode mode, Color color) => SetWrapMode(mode, color, clamp: false);

    public void SetWrapMode(WrapMode mode, Color color, bool clamp)
    {
        ThrowIfDisposed();
        _wrapMode = mode;
        _wrapColor = color;
        _wrapClamp = clamp;
    }

    public void GetAdjustedPalette(ColorPalette palette, ColorAdjustType type)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(palette);
        if (_noOps.Contains(type) || _noOps.Contains(ColorAdjustType.Default))
        {
            return;
        }

        if (_remapTables.TryGetValue(type, out ColorMap[]? map) || _remapTables.TryGetValue(ColorAdjustType.Default, out map))
        {
            for (int i = 0; i < palette.Entries.Length; i++)
            {
                foreach (ColorMap? entry in map)
                {
                    if (entry is not null && palette.Entries[i].ToArgb() == entry.OldColor.ToArgb())
                    {
                        palette.Entries[i] = entry.NewColor;
                        break;
                    }
                }
            }
        }
    }

    internal SKColorFilter? CreateSKColorFilter(ColorAdjustType type = ColorAdjustType.Bitmap)
    {
        ThrowIfDisposed();
        if (_noOps.Contains(type) || _noOps.Contains(ColorAdjustType.Default))
        {
            return null;
        }

        SKColorFilter? filter = null;
        if (_colorMatrices.TryGetValue(type, out ColorMatrix? cm) || _colorMatrices.TryGetValue(ColorAdjustType.Default, out cm))
        {
            filter = cm.CreateSKColorFilter();
        }

        if (_gammas.TryGetValue(type, out float gamma) || _gammas.TryGetValue(ColorAdjustType.Default, out gamma))
        {
            var table = new byte[256];
            for (int i = 0; i < 256; i++)
            {
                table[i] = (byte)Math.Clamp((int)MathF.Round(MathF.Pow(i / 255f, gamma) * 255f), 0, 255);
            }

            var gammaFilter = SKColorFilter.CreateTable(null, table, table, table);
            filter = filter is not null ? SKColorFilter.CreateCompose(gammaFilter, filter) : gammaFilter;
        }

        return filter;
    }

    internal WrapMode WrapMode => _wrapMode;

    /// <summary>Releases all resources used by this <see cref="ImageAttributes"/> object.</summary>
    public void Dispose()
    {
        _disposed = true;
        GC.SuppressFinalize(this);
    }

    /// <summary>Allows an object to try to free resources before it is reclaimed by garbage collection.</summary>
    ~ImageAttributes() => _disposed = true;

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);
}
