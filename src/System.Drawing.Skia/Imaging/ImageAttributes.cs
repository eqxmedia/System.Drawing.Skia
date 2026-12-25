using System.Drawing.Drawing2D;
using System.Drawing.Internals;
using SkiaSharp;

namespace System.Drawing.Imaging;

/// <summary>
/// Contains information about how bitmap and metafile colors are manipulated during rendering.
/// </summary>
public sealed class ImageAttributes : ICloneable, IDisposable
{
    private readonly Dictionary<ColorAdjustType, ColorMatrix> _colorMatrices = [];
    private readonly Dictionary<ColorAdjustType, ColorMatrix> _grayMatrices = [];
    private readonly Dictionary<ColorAdjustType, ColorMatrixFlag> _colorMatrixFlags = [];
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

        foreach (KeyValuePair<ColorAdjustType, ColorMatrixFlag> kv in _colorMatrixFlags)
        {
            clone._colorMatrixFlags[kv.Key] = kv.Value;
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
        _colorMatrixFlags[type] = mode;
        _grayMatrices.Remove(type);
    }

    public void ClearColorMatrix() => ClearColorMatrix(ColorAdjustType.Default);

    public void ClearColorMatrix(ColorAdjustType type)
    {
        ThrowIfDisposed();
        _colorMatrices.Remove(type);
        _grayMatrices.Remove(type);
        _colorMatrixFlags.Remove(type);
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
        _colorMatrixFlags[type] = mode;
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

        // 1. Remap table (OldColor -> NewColor)
        if (TryResolve(_remapTables, type, out ColorMap[]? remap) && remap is { Length: > 0 })
        {
            SKColorFilter? remapFilter = ImageAttributesFilterHelper.CreateRemapFilter(remap);
            if (remapFilter is not null)
            {
                filter = ImageAttributesFilterHelper.AppendFilter(filter, remapFilter);
            }
        }

        // 2. Color key transparency range [Low, High]
        if (TryResolve(_colorKeys, type, out (Color Low, Color High) keyRange))
        {
            SKColorFilter? keyFilter = ImageAttributesFilterHelper.CreateColorKeyFilter(keyRange.Low, keyRange.High);
            if (keyFilter is not null)
            {
                filter = ImageAttributesFilterHelper.AppendFilter(filter, keyFilter);
            }
        }

        // 3. ColorMatrix (including SkipGrays / AltGrays modes)
        if (TryResolveKey(_colorMatrices, type, out ColorAdjustType resolvedMatrixKey, out ColorMatrix? cm) && cm is not null)
        {
            ColorMatrixFlag mode = _colorMatrixFlags.GetValueOrDefault(resolvedMatrixKey, ColorMatrixFlag.Default);
            _grayMatrices.TryGetValue(resolvedMatrixKey, out ColorMatrix? grayCm);
            SKColorFilter matrixFilter = ImageAttributesFilterHelper.CreateColorMatrixFilter(cm, grayCm, mode);
            filter = ImageAttributesFilterHelper.AppendFilter(filter, matrixFilter);
        }

        // 4. CMYK Output channel separation
        if (TryResolve(_outputChannels, type, out ColorChannelFlag channel))
        {
            SKColorFilter? channelFilter = ImageAttributesFilterHelper.CreateOutputChannelFilter(channel);
            if (channelFilter is not null)
            {
                filter = ImageAttributesFilterHelper.AppendFilter(filter, channelFilter);
            }
        }

        // 5. Gamma LUT
        if (TryResolve(_gammas, type, out float gamma))
        {
            var table = new byte[256];
            for (int i = 0; i < 256; i++)
            {
                table[i] = (byte)Math.Clamp((int)MathF.Round(MathF.Pow(i / 255f, gamma) * 255f), 0, 255);
            }

            SKColorFilter gammaFilter = SKColorFilter.CreateTable(ImageAttributesFilterHelper.IdentityLut, table, table, table);
            filter = ImageAttributesFilterHelper.AppendFilter(filter, gammaFilter);
        }

        // 6. Binary threshold LUT
        if (TryResolve(_thresholds, type, out float threshold))
        {
            SKColorFilter thresholdFilter = ImageAttributesFilterHelper.CreateThresholdFilter(threshold);
            filter = ImageAttributesFilterHelper.AppendFilter(filter, thresholdFilter);
        }

        return filter;
    }

    internal WrapMode WrapMode => _wrapMode;

    internal Color WrapColor => _wrapColor;

    internal bool WrapClamp => _wrapClamp;

    internal bool RequiresPreSamplingFilter(ColorAdjustType type = ColorAdjustType.Bitmap)
    {
        if (TryResolve(_remapTables, type, out ColorMap[]? remap) && remap is { Length: > 0 })
        {
            return true;
        }

        if (TryResolve(_colorKeys, type, out _))
        {
            return true;
        }

        if (TryResolveKey(_colorMatrices, type, out ColorAdjustType matrixKey, out ColorMatrix? cm)
            && cm is not null
            && _colorMatrixFlags.GetValueOrDefault(matrixKey, ColorMatrixFlag.Default) != ColorMatrixFlag.Default)
        {
            return true;
        }

        return false;
    }

    internal unsafe SKBitmap PreFilterBitmapCpu(SKBitmap source, ColorAdjustType type = ColorAdjustType.Bitmap)
    {
        int width = source.Width;
        int height = source.Height;
        var result = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        int count = width * height;
        long totalBytes = (long)count * 4;
        if (source.ColorType == SKColorType.Bgra8888 && source.AlphaType == SKAlphaType.Premul)
        {
            Buffer.MemoryCopy((void*)source.GetPixels(), (void*)result.GetPixels(), totalBytes, totalBytes);
        }
        else
        {
            using var copyCanvas = new SKCanvas(result);
            using var srcPaint = new SKPaint { BlendMode = SKBlendMode.Src };
            copyCanvas.DrawBitmap(source, 0f, 0f, srcPaint);
        }

        // 1. Pre-unpack RemapTable
        byte[]? oldA = null;
        byte[]? oldR = null;
        byte[]? oldG = null;
        byte[]? oldB = null;
        byte[]? newA = null;
        byte[]? newR = null;
        byte[]? newG = null;
        byte[]? newB = null;
        int remapCount = 0;
        if (TryResolve(_remapTables, type, out ColorMap[]? remap) && remap is { Length: > 0 })
        {
            oldA = new byte[remap.Length];
            oldR = new byte[remap.Length];
            oldG = new byte[remap.Length];
            oldB = new byte[remap.Length];
            newA = new byte[remap.Length];
            newR = new byte[remap.Length];
            newG = new byte[remap.Length];
            newB = new byte[remap.Length];
            for (int i = 0; i < remap.Length; i++)
            {
                if (remap[i] is not { } entry)
                {
                    continue;
                }

                Color oc = entry.OldColor;
                Color nc = entry.NewColor;
                oldA[remapCount] = oc.A;
                oldR[remapCount] = oc.R;
                oldG[remapCount] = oc.G;
                oldB[remapCount] = oc.B;
                newA[remapCount] = nc.A;
                newR[remapCount] = nc.R;
                newG[remapCount] = nc.G;
                newB[remapCount] = nc.B;
                remapCount++;
            }
        }

        // 2. Pre-unpack ColorKey
        bool hasKey = TryResolve(_colorKeys, type, out (Color Low, Color High) keyRange);
        byte lowR = 0;
        byte highR = 0;
        byte lowG = 0;
        byte highG = 0;
        byte lowB = 0;
        byte highB = 0;
        if (hasKey)
        {
            lowR = Math.Min(keyRange.Low.R, keyRange.High.R);
            highR = Math.Max(keyRange.Low.R, keyRange.High.R);
            lowG = Math.Min(keyRange.Low.G, keyRange.High.G);
            highG = Math.Max(keyRange.Low.G, keyRange.High.G);
            lowB = Math.Min(keyRange.Low.B, keyRange.High.B);
            highB = Math.Max(keyRange.Low.B, keyRange.High.B);
        }

        // 3. Pre-unpack ColorMatrix
        bool hasMatrix = TryResolveKey(_colorMatrices, type, out ColorAdjustType matrixKey, out ColorMatrix? mainCm) && mainCm is not null;
        ColorMatrixFlag matrixFlag = hasMatrix
            ? _colorMatrixFlags.GetValueOrDefault(matrixKey, ColorMatrixFlag.Default)
            : ColorMatrixFlag.Default;
        ColorMatrix? grayCm = null;
        if (hasMatrix && matrixFlag == ColorMatrixFlag.AltGrays)
        {
            _grayMatrices.TryGetValue(matrixKey, out grayCm);
        }

        // 4. Pre-unpack OutputChannel
        bool hasChannel = TryResolve(_outputChannels, type, out ColorChannelFlag channel);

        // 5 & 6. Combined Gamma + Threshold LUT
        bool hasGamma = TryResolve(_gammas, type, out float gamma);
        bool hasThreshold = TryResolve(_thresholds, type, out float threshold);
        byte[]? postLut = null;
        if (hasGamma || hasThreshold)
        {
            postLut = new byte[256];
            float clampedThresh = Math.Clamp(threshold, 0f, 1f);
            for (int i = 0; i < 256; i++)
            {
                float v = i / 255f;
                if (hasGamma)
                {
                    v = Math.Clamp(MathF.Pow(v, gamma), 0f, 1f);
                }

                if (hasThreshold)
                {
                    postLut[i] = v >= clampedThresh ? (byte)255 : (byte)0;
                }
                else
                {
                    postLut[i] = (byte)Math.Clamp((int)MathF.Round(v * 255f), 0, 255);
                }
            }
        }

        uint* pixels = (uint*)result.GetPixels();
        for (int i = 0; i < count; i++)
        {
            uint px = pixels[i];
            byte a = (byte)(px >> 24);
            if (a == 0)
            {
                continue;
            }

            byte r;
            byte g;
            byte b;
            if (a == 255)
            {
                r = (byte)(px >> 16);
                g = (byte)(px >> 8);
                b = (byte)px;
            }
            else
            {
                r = (byte)Math.Min(255, (((int)(byte)(px >> 16) * 255) + (a / 2)) / a);
                g = (byte)Math.Min(255, (((int)(byte)(px >> 8) * 255) + (a / 2)) / a);
                b = (byte)Math.Min(255, (((int)(byte)px * 255) + (a / 2)) / a);
            }

            if (remapCount > 0)
            {
                for (int m = 0; m < remapCount; m++)
                {
                    if (a == oldA![m] && r == oldR![m] && g == oldG![m] && b == oldB![m])
                    {
                        a = newA![m];
                        r = newR![m];
                        g = newG![m];
                        b = newB![m];
                        break;
                    }
                }

                if (a == 0)
                {
                    pixels[i] = 0;
                    continue;
                }
            }

            if (hasKey && r >= lowR && r <= highR && g >= lowG && g <= highG && b >= lowB && b <= highB)
            {
                pixels[i] = 0;
                continue;
            }

            if (hasMatrix)
            {
                bool isGray = Math.Abs(r - g) <= 1 && Math.Abs(g - b) <= 1;
                if (!(isGray && matrixFlag == ColorMatrixFlag.SkipGrays))
                {
                    ColorMatrix activeCm = (isGray && matrixFlag == ColorMatrixFlag.AltGrays && grayCm is not null)
                        ? grayCm
                        : mainCm!;
                    ApplyColorMatrixPixel(activeCm, ref r, ref g, ref b, ref a);
                    if (a == 0)
                    {
                        pixels[i] = 0;
                        continue;
                    }
                }
            }

            if (hasChannel)
            {
                byte maxC = Math.Max(r, Math.Max(g, b));
                float ink = 0f;
                if (channel == ColorChannelFlag.ColorChannelK)
                {
                    ink = 1f - (maxC / 255f);
                }
                else if (maxC > 0)
                {
                    byte ch = channel switch
                    {
                        ColorChannelFlag.ColorChannelC => r,
                        ColorChannelFlag.ColorChannelM => g,
                        _ => b,
                    };
                    ink = (maxC - ch) / (float)maxC;
                }

                byte plate = (byte)Math.Clamp((int)MathF.Round((1f - ink) * 255f), 0, 255);
                r = plate;
                g = plate;
                b = plate;
            }

            if (postLut is not null)
            {
                r = postLut[r];
                g = postLut[g];
                b = postLut[b];
            }

            if (a == 255)
            {
                pixels[i] = 0xFF00_0000u | ((uint)r << 16) | ((uint)g << 8) | b;
            }
            else
            {
                uint pr = (uint)(((r * a) + 127) / 255);
                uint pg = (uint)(((g * a) + 127) / 255);
                uint pb = (uint)(((b * a) + 127) / 255);
                pixels[i] = ((uint)a << 24) | (pr << 16) | (pg << 8) | pb;
            }
        }

        result.SetImmutable();
        return result;
    }

    private static void ApplyColorMatrixPixel(ColorMatrix cm, ref byte r, ref byte g, ref byte b, ref byte a)
    {
        float rf = r / 255f;
        float gf = g / 255f;
        float bf = b / 255f;
        float af = a / 255f;

        float nr = (rf * cm.Matrix00) + (gf * cm.Matrix10) + (bf * cm.Matrix20) + (af * cm.Matrix30) + cm.Matrix40;
        float ng = (rf * cm.Matrix01) + (gf * cm.Matrix11) + (bf * cm.Matrix21) + (af * cm.Matrix31) + cm.Matrix41;
        float nb = (rf * cm.Matrix02) + (gf * cm.Matrix12) + (bf * cm.Matrix22) + (af * cm.Matrix32) + cm.Matrix42;
        float na = (rf * cm.Matrix03) + (gf * cm.Matrix13) + (bf * cm.Matrix23) + (af * cm.Matrix33) + cm.Matrix43;

        r = (byte)Math.Clamp((int)MathF.Round(nr * 255f), 0, 255);
        g = (byte)Math.Clamp((int)MathF.Round(ng * 255f), 0, 255);
        b = (byte)Math.Clamp((int)MathF.Round(nb * 255f), 0, 255);
        a = (byte)Math.Clamp((int)MathF.Round(na * 255f), 0, 255);
    }

    private static bool TryResolve<TValue>(Dictionary<ColorAdjustType, TValue> dict, ColorAdjustType type, out TValue? value)
        => dict.TryGetValue(type, out value) || dict.TryGetValue(ColorAdjustType.Default, out value);

    private static bool TryResolveKey<TValue>(
        Dictionary<ColorAdjustType, TValue> dict,
        ColorAdjustType type,
        out ColorAdjustType resolvedKey,
        out TValue? value)
    {
        if (dict.TryGetValue(type, out value))
        {
            resolvedKey = type;
            return true;
        }

        if (dict.TryGetValue(ColorAdjustType.Default, out value))
        {
            resolvedKey = ColorAdjustType.Default;
            return true;
        }

        resolvedKey = ColorAdjustType.Default;
        value = default;
        return false;
    }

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
