using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using SkiaSharp;

namespace System.Drawing.Internals;

/// <summary>
/// Pure-Skia TrueType <c>kern</c> table parser cached per <see cref="SKTypeface"/> so
/// <see cref="Drawing2D.GraphicsPath.AddString(string, FontFamily, int, float, PointF, StringFormat?)"/> reproduces GDI+ pair kerning across all platforms.
/// </summary>
internal static class TrueTypeKerningCache
{
    private const uint KernTableTag = 0x6B65726Eu; // 'kern'
    private static readonly ConditionalWeakTable<SKTypeface, KerningMap> s_cache = new();

    public static float GetKerningPixels(SKTypeface? typeface, ushort leftGlyph, ushort rightGlyph, float emSize)
    {
        if (typeface is null || leftGlyph == 0 || rightGlyph == 0 || emSize <= 0f)
        {
            return 0f;
        }

        KerningMap map = s_cache.GetValue(typeface, static tf => ParseKernTable(tf));
        if (map.IsEmpty)
        {
            return 0f;
        }

        return map.TryGetValue(leftGlyph, rightGlyph, out short fUnits)
            ? fUnits * emSize / map.UnitsPerEm
            : 0f;
    }

    public static bool HasKerning(SKTypeface? typeface)
    {
        if (typeface is null)
        {
            return false;
        }

        KerningMap map = s_cache.GetValue(typeface, static tf => ParseKernTable(tf));
        return !map.IsEmpty;
    }

    internal static KerningMap GetMap(SKTypeface? typeface)
    {
        if (typeface is null)
        {
            return KerningMap.Empty;
        }

        return s_cache.GetValue(typeface, static tf => ParseKernTable(tf));
    }

    private static KerningMap ParseKernTable(SKTypeface typeface)
    {
        int unitsPerEm = typeface.UnitsPerEm;
        if (unitsPerEm <= 0)
        {
            unitsPerEm = 2048;
        }

        if (typeface.GetTableSize(KernTableTag) < 14)
        {
            return KerningMap.Empty;
        }

        byte[]? data;
        try
        {
            data = typeface.GetTableData(KernTableTag);
        }
        catch
        {
            return KerningMap.Empty;
        }

        if (data is null || data.Length < 14)
        {
            return KerningMap.Empty;
        }

        ReadOnlySpan<byte> span = data;
        ushort version = BinaryPrimitives.ReadUInt16BigEndian(span);
        int offset;
        int nTables;

        if (version == 0)
        {
            // Microsoft/OpenType 'kern' table header: uint16 version (0), uint16 nTables
            nTables = BinaryPrimitives.ReadUInt16BigEndian(span.Slice(2, 2));
            offset = 4;
        }
        else if (version == 1 && span.Length >= 8)
        {
            // Apple 'kern' table header: Fixed version (0x00010000), uint32 nTables
            nTables = (int)Math.Min(BinaryPrimitives.ReadUInt32BigEndian(span.Slice(4, 4)), 64u);
            offset = 8;
        }
        else
        {
            return KerningMap.Empty;
        }

        Dictionary<uint, short>? pairs = null;

        for (int t = 0; t < nTables; t++)
        {
            if (version == 0)
            {
                if (offset + 6 > span.Length)
                {
                    break;
                }

                int subLength = BinaryPrimitives.ReadUInt16BigEndian(span.Slice(offset + 2, 2));
                ushort coverage = BinaryPrimitives.ReadUInt16BigEndian(span.Slice(offset + 4, 2));
                int format = coverage >> 8;
                bool isHorizontal = (coverage & 0x0001) != 0;
                bool isMinimum = (coverage & 0x0002) != 0;
                bool isCrossStream = (coverage & 0x0004) != 0;
                bool isOverride = (coverage & 0x0008) != 0;

                if (format == 0 && isHorizontal && !isMinimum && !isCrossStream && offset + 14 <= span.Length)
                {
                    int nPairs = BinaryPrimitives.ReadUInt16BigEndian(span.Slice(offset + 6, 2));
                    int pairStart = offset + 14;
                    int maxPairs = Math.Min(nPairs, (span.Length - pairStart) / 6);
                    if (maxPairs > 0)
                    {
                        pairs ??= new Dictionary<uint, short>(maxPairs);
                        for (int i = 0; i < maxPairs; i++)
                        {
                            int pOff = pairStart + i * 6;
                            ushort left = BinaryPrimitives.ReadUInt16BigEndian(span.Slice(pOff, 2));
                            ushort right = BinaryPrimitives.ReadUInt16BigEndian(span.Slice(pOff + 2, 2));
                            short val = BinaryPrimitives.ReadInt16BigEndian(span.Slice(pOff + 4, 2));
                            if (val == 0)
                            {
                                continue;
                            }

                            uint key = ((uint)left << 16) | right;
                            if (isOverride || !pairs.TryGetValue(key, out short existing))
                            {
                                pairs[key] = val;
                            }
                            else
                            {
                                pairs[key] = (short)Math.Clamp(existing + val, short.MinValue, short.MaxValue);
                            }
                        }
                    }
                }

                if (subLength <= 0)
                {
                    break;
                }

                offset += subLength;
            }
            else
            {
                if (offset + 8 > span.Length)
                {
                    break;
                }

                int subLength = (int)Math.Min(BinaryPrimitives.ReadUInt32BigEndian(span.Slice(offset, 4)), (uint)span.Length);
                ushort coverage = BinaryPrimitives.ReadUInt16BigEndian(span.Slice(offset + 4, 2));
                int format = coverage & 0x00FF;
                bool isVertical = (coverage & 0x8000) != 0;
                bool isCrossStream = (coverage & 0x4000) != 0;

                if (format == 0 && !isVertical && !isCrossStream && offset + 16 <= span.Length)
                {
                    int nPairs = BinaryPrimitives.ReadUInt16BigEndian(span.Slice(offset + 8, 2));
                    int pairStart = offset + 16;
                    int maxPairs = Math.Min(nPairs, (span.Length - pairStart) / 6);
                    if (maxPairs > 0)
                    {
                        pairs ??= new Dictionary<uint, short>(maxPairs);
                        for (int i = 0; i < maxPairs; i++)
                        {
                            int pOff = pairStart + i * 6;
                            ushort left = BinaryPrimitives.ReadUInt16BigEndian(span.Slice(pOff, 2));
                            ushort right = BinaryPrimitives.ReadUInt16BigEndian(span.Slice(pOff + 2, 2));
                            short val = BinaryPrimitives.ReadInt16BigEndian(span.Slice(pOff + 4, 2));
                            if (val == 0)
                            {
                                continue;
                            }

                            uint key = ((uint)left << 16) | right;
                            pairs[key] = val;
                        }
                    }
                }

                if (subLength <= 0)
                {
                    break;
                }

                offset += subLength;
            }
        }

        return pairs is { Count: > 0 } ? new KerningMap(pairs, unitsPerEm) : KerningMap.Empty;
    }

    internal sealed class KerningMap
    {
        public static readonly KerningMap Empty = new(null, 2048);

        private readonly Dictionary<uint, short>? _pairs;

        public KerningMap(Dictionary<uint, short>? pairs, int unitsPerEm)
        {
            _pairs = pairs;
            UnitsPerEm = unitsPerEm;
        }

        public int UnitsPerEm { get; }
        public bool IsEmpty => _pairs is null || _pairs.Count == 0;

        public bool TryGetValue(ushort left, ushort right, out short value)
        {
            if (_pairs is null)
            {
                value = 0;
                return false;
            }

            return _pairs.TryGetValue(((uint)left << 16) | right, out value);
        }

        public float GetPixels(ushort left, ushort right, float emSize)
            => _pairs is not null && _pairs.TryGetValue(((uint)left << 16) | right, out short fUnits)
                ? fUnits * emSize / UnitsPerEm
                : 0f;
    }
}
