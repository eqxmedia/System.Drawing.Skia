using System.Drawing.Drawing2D;
using System.Drawing.Internals;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace System.Drawing.Imaging;

/// <summary>
/// Contains information about how bitmap and metafile colors are manipulated during rendering.
/// </summary>
public sealed class ImageAttributes : ICloneable, IDisposable
{
    private static readonly float[] s_byteToUnitFloat = BuildByteToUnitFloatTable();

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
    private SKColorFilter? _cachedBitmapFilter;
    private bool _hasCachedBitmapFilter;
    private bool _disposed;

    /// <summary>Initializes a new instance of the <see cref="ImageAttributes"/> class.</summary>
    public ImageAttributes()
    {
    }

    private static float[] BuildByteToUnitFloatTable()
    {
        float[] table = new float[256];
        for (int i = 0; i < 256; i++)
        {
            table[i] = i / 255f;
        }

        return table;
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
        InvalidateCachedFilter();
    }

    public void ClearColorMatrix() => ClearColorMatrix(ColorAdjustType.Default);

    public void ClearColorMatrix(ColorAdjustType type)
    {
        ThrowIfDisposed();
        _colorMatrices.Remove(type);
        _grayMatrices.Remove(type);
        _colorMatrixFlags.Remove(type);
        InvalidateCachedFilter();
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

        InvalidateCachedFilter();
    }

    public void SetThreshold(float threshold) => SetThreshold(threshold, ColorAdjustType.Default);

    public void SetThreshold(float threshold, ColorAdjustType type)
    {
        ThrowIfDisposed();
        _thresholds[type] = threshold;
        InvalidateCachedFilter();
    }

    public void ClearThreshold() => ClearThreshold(ColorAdjustType.Default);

    public void ClearThreshold(ColorAdjustType type)
    {
        ThrowIfDisposed();
        _thresholds.Remove(type);
        InvalidateCachedFilter();
    }

    public void SetGamma(float gamma) => SetGamma(gamma, ColorAdjustType.Default);

    public void SetGamma(float gamma, ColorAdjustType type)
    {
        ThrowIfDisposed();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(gamma);
        _gammas[type] = gamma;
        InvalidateCachedFilter();
    }

    public void ClearGamma() => ClearGamma(ColorAdjustType.Default);

    public void ClearGamma(ColorAdjustType type)
    {
        ThrowIfDisposed();
        _gammas.Remove(type);
        InvalidateCachedFilter();
    }

    public void SetNoOp() => SetNoOp(ColorAdjustType.Default);

    public void SetNoOp(ColorAdjustType type)
    {
        ThrowIfDisposed();
        _noOps.Add(type);
        InvalidateCachedFilter();
    }

    public void ClearNoOp() => ClearNoOp(ColorAdjustType.Default);

    public void ClearNoOp(ColorAdjustType type)
    {
        ThrowIfDisposed();
        _noOps.Remove(type);
        InvalidateCachedFilter();
    }

    public void SetColorKey(Color colorLow, Color colorHigh) => SetColorKey(colorLow, colorHigh, ColorAdjustType.Default);

    public void SetColorKey(Color colorLow, Color colorHigh, ColorAdjustType type)
    {
        ThrowIfDisposed();
        _colorKeys[type] = (colorLow, colorHigh);
        InvalidateCachedFilter();
    }

    public void ClearColorKey() => ClearColorKey(ColorAdjustType.Default);

    public void ClearColorKey(ColorAdjustType type)
    {
        ThrowIfDisposed();
        _colorKeys.Remove(type);
        InvalidateCachedFilter();
    }

    public void SetOutputChannel(ColorChannelFlag flags) => SetOutputChannel(flags, ColorAdjustType.Default);

    public void SetOutputChannel(ColorChannelFlag flags, ColorAdjustType type)
    {
        ThrowIfDisposed();
        _outputChannels[type] = flags;
        InvalidateCachedFilter();
    }

    public void ClearOutputChannel() => ClearOutputChannel(ColorAdjustType.Default);

    public void ClearOutputChannel(ColorAdjustType type)
    {
        ThrowIfDisposed();
        _outputChannels.Remove(type);
        InvalidateCachedFilter();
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
        InvalidateCachedFilter();
    }

    public void SetRemapTable(ReadOnlySpan<ColorMap> map) => SetRemapTable(ColorAdjustType.Default, map);

    public void SetRemapTable(ReadOnlySpan<(Color OldColor, Color NewColor)> map)
        => SetRemapTable(ColorAdjustType.Default, map);

    public void SetRemapTable(ColorAdjustType type, ReadOnlySpan<ColorMap> map)
    {
        ThrowIfDisposed();
        _remapTables[type] = map.ToArray();
        InvalidateCachedFilter();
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
        InvalidateCachedFilter();
    }

    public void ClearRemapTable() => ClearRemapTable(ColorAdjustType.Default);

    public void ClearRemapTable(ColorAdjustType type)
    {
        ThrowIfDisposed();
        _remapTables.Remove(type);
        InvalidateCachedFilter();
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
                int currentArgb = palette.Entries[i].ToArgb();
                ColorMap? match = map.FirstOrDefault(entry => entry is not null && entry.OldColor.ToArgb() == currentArgb);
                if (match is not null)
                {
                    palette.Entries[i] = match.NewColor;
                }
            }
        }
    }

    internal SKColorFilter? GetCachedBitmapColorFilter()
    {
        ThrowIfDisposed();
        if (_hasCachedBitmapFilter)
        {
            return _cachedBitmapFilter;
        }

        _cachedBitmapFilter = CreateSKColorFilter(ColorAdjustType.Bitmap);
        _hasCachedBitmapFilter = true;
        return _cachedBitmapFilter;
    }

    private void InvalidateCachedFilter()
    {
        _cachedBitmapFilter?.Dispose();
        _cachedBitmapFilter = null;
        _hasCachedBitmapFilter = false;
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
            filter = AppendOptionalFilter(filter, ImageAttributesFilterHelper.CreateRemapFilter(remap));
        }

        // 2. Color key transparency range [Low, High]
        if (TryResolve(_colorKeys, type, out (Color Low, Color High) keyRange))
        {
            filter = AppendOptionalFilter(filter, ImageAttributesFilterHelper.CreateColorKeyFilter(keyRange.Low, keyRange.High));
        }

        // 3. ColorMatrix (including SkipGrays / AltGrays modes)
        filter = AppendOptionalFilter(filter, TryCreateMatrixColorFilter(type));

        // 4. CMYK Output channel separation
        if (TryResolve(_outputChannels, type, out ColorChannelFlag channel))
        {
            filter = AppendOptionalFilter(filter, ImageAttributesFilterHelper.CreateOutputChannelFilter(channel));
        }

        // 5. Gamma LUT
        if (TryResolve(_gammas, type, out float gamma))
        {
            filter = AppendOptionalFilter(filter, CreateGammaColorFilter(gamma));
        }

        // 6. Binary threshold LUT
        if (TryResolve(_thresholds, type, out float threshold))
        {
            filter = AppendOptionalFilter(filter, ImageAttributesFilterHelper.CreateThresholdFilter(threshold));
        }

        return filter;
    }

    private static SKColorFilter? AppendOptionalFilter(SKColorFilter? current, SKColorFilter? next)
        => next is null ? current : ImageAttributesFilterHelper.AppendFilter(current, next);

    private SKColorFilter? TryCreateMatrixColorFilter(ColorAdjustType type)
    {
        if (!TryResolveKey(_colorMatrices, type, out ColorAdjustType resolvedMatrixKey, out ColorMatrix? cm) || cm is null)
        {
            return null;
        }

        ColorMatrixFlag mode = _colorMatrixFlags.GetValueOrDefault(resolvedMatrixKey, ColorMatrixFlag.Default);
        _grayMatrices.TryGetValue(resolvedMatrixKey, out ColorMatrix? grayCm);
        return ImageAttributesFilterHelper.CreateColorMatrixFilter(cm, grayCm, mode);
    }

    private static SKColorFilter CreateGammaColorFilter(float gamma)
    {
        var table = new byte[256];
        for (int i = 0; i < 256; i++)
        {
            table[i] = (byte)Math.Clamp((int)MathF.Round(MathF.Pow(i / 255f, gamma) * 255f), 0, 255);
        }

        return SKColorFilter.CreateTable(ImageAttributesFilterHelper.IdentityLut, table, table, table);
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

    internal bool TryGetPureOpacity(out float opacity, ColorAdjustType type = ColorAdjustType.Bitmap)
    {
        opacity = 1f;
        if (_noOps.Contains(type) || _noOps.Contains(ColorAdjustType.Default))
        {
            return true;
        }

        if ((TryResolve(_remapTables, type, out ColorMap[]? remap) && remap is { Length: > 0 })
            || TryResolve(_colorKeys, type, out _)
            || TryResolve(_outputChannels, type, out _)
            || TryResolve(_gammas, type, out _)
            || TryResolve(_thresholds, type, out _))
        {
            return false;
        }

        if (!TryResolveKey(_colorMatrices, type, out ColorAdjustType matrixKey, out ColorMatrix? cm) || cm is null)
        {
            return true;
        }

        if (_colorMatrixFlags.GetValueOrDefault(matrixKey, ColorMatrixFlag.Default) != ColorMatrixFlag.Default
            || !IsPureOpacityColorMatrix(cm))
        {
            return false;
        }

        opacity = Math.Clamp(cm.Matrix33, 0f, 1f);
        return true;
    }

    private static bool IsNearlyEqual(float a, float b) => MathF.Abs(a - b) <= 1e-6f;

    private static bool IsNearlyZero(float value) => MathF.Abs(value) <= 1e-6f;

    private static bool IsPureOpacityColorMatrix(ColorMatrix cm)
        => IsNearlyEqual(cm.Matrix00, 1f) && IsNearlyZero(cm.Matrix01) && IsNearlyZero(cm.Matrix02) && IsNearlyZero(cm.Matrix03)
            && IsNearlyZero(cm.Matrix10) && IsNearlyEqual(cm.Matrix11, 1f) && IsNearlyZero(cm.Matrix12) && IsNearlyZero(cm.Matrix13)
            && IsNearlyZero(cm.Matrix20) && IsNearlyZero(cm.Matrix21) && IsNearlyEqual(cm.Matrix22, 1f) && IsNearlyZero(cm.Matrix23)
            && IsNearlyZero(cm.Matrix30) && IsNearlyZero(cm.Matrix31) && IsNearlyZero(cm.Matrix32) && cm.Matrix33 >= 0f
            && IsNearlyZero(cm.Matrix40) && IsNearlyZero(cm.Matrix41) && IsNearlyZero(cm.Matrix42) && IsNearlyZero(cm.Matrix43);

    internal bool CanReduceAlpha(ColorAdjustType type = ColorAdjustType.Bitmap)
    {
        if (_noOps.Contains(type) || _noOps.Contains(ColorAdjustType.Default))
        {
            return false;
        }

        if (TryResolve(_colorKeys, type, out _))
        {
            return true;
        }

        if (TryResolve(_remapTables, type, out ColorMap[]? remap) && remap is { Length: > 0 })
        {
            for (int i = 0; i < remap.Length; i++)
            {
                if (remap[i] is { NewColor.A: < 255 })
                {
                    return true;
                }
            }
        }

        if (TryResolve(_colorMatrices, type, out ColorMatrix? cm) && cm is not null)
        {
            return !IsNearlyZero(cm.Matrix03)
                || !IsNearlyZero(cm.Matrix13)
                || !IsNearlyZero(cm.Matrix23)
                || cm.Matrix33 < 1f
                || cm.Matrix43 < 0f;
        }

        return false;
    }

    private readonly struct PackedRemapEntry(Color oldColor, Color newColor)
    {
        public readonly byte OldA = oldColor.A;
        public readonly byte OldR = oldColor.R;
        public readonly byte OldG = oldColor.G;
        public readonly byte OldB = oldColor.B;
        public readonly uint OldOpaqueBgra = 0xFF000000u | ((uint)oldColor.R << 16) | ((uint)oldColor.G << 8) | oldColor.B;
        public readonly byte NewA = newColor.A;
        public readonly byte NewR = newColor.R;
        public readonly byte NewG = newColor.G;
        public readonly byte NewB = newColor.B;
    }

    private readonly struct FlatColorMatrix(ColorMatrix cm)
    {
        public readonly float M00 = cm.Matrix00;
        public readonly float M01 = cm.Matrix01;
        public readonly float M02 = cm.Matrix02;
        public readonly float M03 = cm.Matrix03;
        public readonly float M10 = cm.Matrix10;
        public readonly float M11 = cm.Matrix11;
        public readonly float M12 = cm.Matrix12;
        public readonly float M13 = cm.Matrix13;
        public readonly float M20 = cm.Matrix20;
        public readonly float M21 = cm.Matrix21;
        public readonly float M22 = cm.Matrix22;
        public readonly float M23 = cm.Matrix23;
        public readonly float M30 = cm.Matrix30;
        public readonly float M31 = cm.Matrix31;
        public readonly float M32 = cm.Matrix32;
        public readonly float M33 = cm.Matrix33;
        public readonly float M40 = cm.Matrix40;
        public readonly float M41 = cm.Matrix41;
        public readonly float M42 = cm.Matrix42;
        public readonly float M43 = cm.Matrix43;
    }

    private readonly struct CpuFilterState
    {
        public required PackedRemapEntry[]? RemapEntries { get; init; }
        public required bool HasKey { get; init; }
        public required byte LowR { get; init; }
        public required byte HighR { get; init; }
        public required byte LowG { get; init; }
        public required byte HighG { get; init; }
        public required byte LowB { get; init; }
        public required byte HighB { get; init; }
        public required bool HasMainMatrix { get; init; }
        public required FlatColorMatrix MainMatrix { get; init; }
        public required bool HasGrayMatrix { get; init; }
        public required FlatColorMatrix GrayMatrix { get; init; }
        public required ColorMatrixFlag MatrixFlag { get; init; }
        public required bool HasChannel { get; init; }
        public required ColorChannelFlag Channel { get; init; }
        public required byte[]? PostLut { get; init; }
    }

    internal SKBitmap PreFilterBitmapCpu(SKBitmap source, ColorAdjustType type = ColorAdjustType.Bitmap)
        => PreFilterBitmapCpu(source, out _, type);

    internal SKBitmap PreFilterBitmapCpu(SKBitmap source, out bool allOpaque, ColorAdjustType type = ColorAdjustType.Bitmap)
    {
        CpuFilterState state = BuildCpuFilterState(type);
        if (BitConverter.IsLittleEndian
            && source.ColorType == SKColorType.Bgra8888
            && source.AlphaType == SKAlphaType.Premul
            && source.RowBytes == source.Width * 4)
        {
            SKBitmap fastResult = NativeBitmapBufferPool.CreateBitmap(source.Width, source.Height, zeroInitialize: false);
            int count = Math.Min(
                source.Width * source.Height,
                Math.Min(source.GetPixelSpan().Length >> 2, fastResult.GetPixelSpan().Length >> 2));
            int opaqueFlag = 1;

            ParallelScanlineHelper.ForRangeChunks(count, (start, end) =>
            {
                ReadOnlySpan<uint> srcPixels = MemoryMarshal.Cast<byte, uint>(source.GetPixelSpan());
                Span<uint> dstPixels = MemoryMarshal.Cast<byte, uint>(fastResult.GetPixelSpan());
                bool chunkOpaque = true;
                for (int i = start; i < end; i++)
                {
                    uint outPx = ProcessCpuPixelU32(srcPixels[i], in state);
                    dstPixels[i] = outPx;
                    chunkOpaque &= outPx >= 0xFF000000u;
                }

                if (!chunkOpaque)
                {
                    Volatile.Write(ref opaqueFlag, 0);
                }
            });

            allOpaque = Volatile.Read(ref opaqueFlag) != 0;
            fastResult.SetImmutable();
            return fastResult;
        }

        SKBitmap result = CloneAsPremulBgra8888(source);
        int pixelCount = Math.Min(source.Width * source.Height, result.GetPixelSpan().Length >> 2);
        int fallbackOpaqueFlag = 1;

        ParallelScanlineHelper.ForRangeChunks(pixelCount, (start, end) =>
        {
            Span<byte> pixelBytes = result.GetPixelSpan();
            bool chunkOpaque = true;
            for (int i = start; i < end; i++)
            {
                Span<byte> px = pixelBytes.Slice(i * 4, 4);
                ProcessCpuPixel(px, in state);
                chunkOpaque &= px[3] == 255;
            }

            if (!chunkOpaque)
            {
                Volatile.Write(ref fallbackOpaqueFlag, 0);
            }
        });

        allOpaque = Volatile.Read(ref fallbackOpaqueFlag) != 0;
        result.SetImmutable();
        return result;
    }

    private static SKBitmap CloneAsPremulBgra8888(SKBitmap source)
    {
        SKBitmap result = NativeBitmapBufferPool.CreateBitmap(source.Width, source.Height, zeroInitialize: false);
        if (source.ColorType == SKColorType.Bgra8888 && source.AlphaType == SKAlphaType.Premul)
        {
            source.GetPixelSpan().CopyTo(result.GetPixelSpan());
        }
        else
        {
            using var copyCanvas = new SKCanvas(result);
            using var srcPaint = new SKPaint { BlendMode = SKBlendMode.Src };
            copyCanvas.DrawBitmap(source, 0f, 0f, srcPaint);
        }

        return result;
    }

    private CpuFilterState BuildCpuFilterState(ColorAdjustType type)
    {
        bool hasKey = TryResolve(_colorKeys, type, out (Color Low, Color High) keyRange);
        bool hasMatrix = TryResolveKey(_colorMatrices, type, out ColorAdjustType matrixKey, out ColorMatrix? mainCm) && mainCm is not null;
        ColorMatrixFlag matrixFlag = hasMatrix
            ? _colorMatrixFlags.GetValueOrDefault(matrixKey, ColorMatrixFlag.Default)
            : ColorMatrixFlag.Default;
        ColorMatrix? grayCm = null;
        if (hasMatrix && matrixFlag == ColorMatrixFlag.AltGrays)
        {
            _grayMatrices.TryGetValue(matrixKey, out grayCm);
        }

        bool hasChannel = TryResolve(_outputChannels, type, out ColorChannelFlag channel);

        return new CpuFilterState
        {
            RemapEntries = BuildRemapEntries(type),
            HasKey = hasKey,
            LowR = hasKey ? Math.Min(keyRange.Low.R, keyRange.High.R) : (byte)0,
            HighR = hasKey ? Math.Max(keyRange.Low.R, keyRange.High.R) : (byte)0,
            LowG = hasKey ? Math.Min(keyRange.Low.G, keyRange.High.G) : (byte)0,
            HighG = hasKey ? Math.Max(keyRange.Low.G, keyRange.High.G) : (byte)0,
            LowB = hasKey ? Math.Min(keyRange.Low.B, keyRange.High.B) : (byte)0,
            HighB = hasKey ? Math.Max(keyRange.Low.B, keyRange.High.B) : (byte)0,
            HasMainMatrix = hasMatrix,
            MainMatrix = hasMatrix ? new FlatColorMatrix(mainCm!) : default,
            HasGrayMatrix = grayCm is not null,
            GrayMatrix = grayCm is not null ? new FlatColorMatrix(grayCm) : default,
            MatrixFlag = matrixFlag,
            HasChannel = hasChannel,
            Channel = channel,
            PostLut = BuildPostLut(type),
        };
    }

    private PackedRemapEntry[]? BuildRemapEntries(ColorAdjustType type)
    {
        if (!TryResolve(_remapTables, type, out ColorMap[]? remap) || remap is not { Length: > 0 })
        {
            return null;
        }

        var entries = new List<PackedRemapEntry>(remap.Length);
        for (int i = 0; i < remap.Length; i++)
        {
            if (remap[i] is { } entry)
            {
                entries.Add(new PackedRemapEntry(entry.OldColor, entry.NewColor));
            }
        }

        return entries.Count > 0 ? [.. entries] : null;
    }

    private byte[]? BuildPostLut(ColorAdjustType type)
    {
        bool hasGamma = TryResolve(_gammas, type, out float gamma);
        bool hasThreshold = TryResolve(_thresholds, type, out float threshold);
        if (!hasGamma && !hasThreshold)
        {
            return null;
        }

        var postLut = new byte[256];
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

        return postLut;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint ProcessCpuPixelU32(uint px, in CpuFilterState state)
    {
        byte a = (byte)(px >> 24);
        if (a == 0)
        {
            return 0u;
        }

        byte b;
        byte g;
        byte r;
        if (a == 255)
        {
            b = (byte)px;
            g = (byte)(px >> 8);
            r = (byte)(px >> 16);
        }
        else
        {
            b = (byte)Math.Min(255, (((int)(px & 0xFFu) * 255) + (a >> 1)) / a);
            g = (byte)Math.Min(255, (((int)((px >> 8) & 0xFFu) * 255) + (a >> 1)) / a);
            r = (byte)Math.Min(255, (((int)((px >> 16) & 0xFFu) * 255) + (a >> 1)) / a);
        }

        if (!TryApplyRemap(state.RemapEntries, px, ref r, ref g, ref b, ref a)
            || IsColorKeyMatch(in state, r, g, b)
            || !TryApplyColorMatrix(in state, ref r, ref g, ref b, ref a))
        {
            return 0u;
        }

        if (state.HasChannel)
        {
            ApplyOutputChannel(state.Channel, ref r, ref g, ref b);
        }

        if (state.PostLut is { } postLut)
        {
            r = postLut[r];
            g = postLut[g];
            b = postLut[b];
        }

        if (a == 255)
        {
            return 0xFF000000u | ((uint)r << 16) | ((uint)g << 8) | b;
        }

        uint pb = (uint)Div255((b * a) + 127);
        uint pg = (uint)Div255((g * a) + 127);
        uint pr = (uint)Div255((r * a) + 127);
        return ((uint)a << 24) | (pr << 16) | (pg << 8) | pb;
    }

    private static void ProcessCpuPixel(Span<byte> pixel, in CpuFilterState state)
    {
        byte a = pixel[3];
        if (a == 0)
        {
            return;
        }

        UnpremultiplyBgra(pixel, a, out byte r, out byte g, out byte b);
        uint opaqueHint = a == 255 ? (0xFF000000u | ((uint)r << 16) | ((uint)g << 8) | b) : 0u;

        if (!TryApplyRemap(state.RemapEntries, opaqueHint, ref r, ref g, ref b, ref a)
            || IsColorKeyMatch(in state, r, g, b)
            || !TryApplyColorMatrix(in state, ref r, ref g, ref b, ref a))
        {
            pixel.Clear();
            return;
        }

        if (state.HasChannel)
        {
            ApplyOutputChannel(state.Channel, ref r, ref g, ref b);
        }

        if (state.PostLut is { } postLut)
        {
            r = postLut[r];
            g = postLut[g];
            b = postLut[b];
        }

        WritePremultipliedBgra(pixel, r, g, b, a);
    }

    private static void UnpremultiplyBgra(ReadOnlySpan<byte> pixel, byte a, out byte r, out byte g, out byte b)
    {
        if (a == 255)
        {
            b = pixel[0];
            g = pixel[1];
            r = pixel[2];
        }
        else
        {
            b = (byte)Math.Min(255, ((pixel[0] * 255) + (a / 2)) / a);
            g = (byte)Math.Min(255, ((pixel[1] * 255) + (a / 2)) / a);
            r = (byte)Math.Min(255, ((pixel[2] * 255) + (a / 2)) / a);
        }
    }

    private static void WritePremultipliedBgra(Span<byte> pixel, byte r, byte g, byte b, byte a)
    {
        if (a == 255)
        {
            pixel[0] = b;
            pixel[1] = g;
            pixel[2] = r;
            pixel[3] = 255;
        }
        else
        {
            pixel[0] = (byte)Div255((b * a) + 127);
            pixel[1] = (byte)Div255((g * a) + 127);
            pixel[2] = (byte)Div255((r * a) + 127);
            pixel[3] = a;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Div255(int v) => (v + 1 + (v >> 8)) >> 8;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool TryApplyRemap(
        PackedRemapEntry[]? entries,
        uint opaqueBgra,
        ref byte r,
        ref byte g,
        ref byte b,
        ref byte a)
    {
        if (entries is null)
        {
            return true;
        }

        if (a == 255)
        {
            for (int m = 0; m < entries.Length; m++)
            {
                ref readonly PackedRemapEntry e = ref entries[m];
                if (e.OldOpaqueBgra == opaqueBgra && e.OldA == 255)
                {
                    a = e.NewA;
                    r = e.NewR;
                    g = e.NewG;
                    b = e.NewB;
                    break;
                }
            }

            return a != 0;
        }

        for (int m = 0; m < entries.Length; m++)
        {
            ref readonly PackedRemapEntry e = ref entries[m];
            if (a == e.OldA && r == e.OldR && g == e.OldG && b == e.OldB)
            {
                a = e.NewA;
                r = e.NewR;
                g = e.NewG;
                b = e.NewB;
                break;
            }
        }

        return a != 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsColorKeyMatch(in CpuFilterState state, byte r, byte g, byte b)
        => state.HasKey
            && r >= state.LowR && r <= state.HighR
            && g >= state.LowG && g <= state.HighG
            && b >= state.LowB && b <= state.HighB;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool TryApplyColorMatrix(in CpuFilterState state, ref byte r, ref byte g, ref byte b, ref byte a)
    {
        if (!state.HasMainMatrix)
        {
            return true;
        }

        if (state.MatrixFlag != ColorMatrixFlag.Default)
        {
            bool isGray = Math.Abs(r - g) <= 1 && Math.Abs(g - b) <= 1;
            if (isGray)
            {
                if (state.MatrixFlag == ColorMatrixFlag.SkipGrays)
                {
                    return true;
                }

                if (state.MatrixFlag == ColorMatrixFlag.AltGrays && state.HasGrayMatrix)
                {
                    ApplyColorMatrixPixel(state.GrayMatrix, ref r, ref g, ref b, ref a);
                    return a != 0;
                }
            }
        }

        ApplyColorMatrixPixel(state.MainMatrix, ref r, ref g, ref b, ref a);
        return a != 0;
    }

    private static void ApplyOutputChannel(ColorChannelFlag channel, ref byte r, ref byte g, ref byte b)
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

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void ApplyColorMatrixPixel(in FlatColorMatrix cm, ref byte r, ref byte g, ref byte b, ref byte a)
    {
        float[] lut = s_byteToUnitFloat;
        float rf = lut[r];
        float gf = lut[g];
        float bf = lut[b];
        float af = lut[a];

        float nr = (rf * cm.M00) + (gf * cm.M10) + (bf * cm.M20) + (af * cm.M30) + cm.M40;
        float ng = (rf * cm.M01) + (gf * cm.M11) + (bf * cm.M21) + (af * cm.M31) + cm.M41;
        float nb = (rf * cm.M02) + (gf * cm.M12) + (bf * cm.M22) + (af * cm.M32) + cm.M42;
        float na = (rf * cm.M03) + (gf * cm.M13) + (bf * cm.M23) + (af * cm.M33) + cm.M43;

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
        InvalidateCachedFilter();
        GC.SuppressFinalize(this);
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);
}
