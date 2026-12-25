using SkiaSharp;

namespace System.Drawing.Imaging.Effects;

/// <summary>Applies per-channel byte lookup tables to a bitmap.</summary>
public class ColorLookupTableEffect : Effect
{
    private const int TableLength = 256;
    private const string LookupTableLengthMessage = "Lookup table must contain 256 entries.";

    private readonly byte[] _red;
    private readonly byte[] _green;
    private readonly byte[] _blue;
    private readonly byte[] _alpha;

    public ColorLookupTableEffect(byte[] redLookupTable, byte[] greenLookupTable, byte[] blueLookupTable, byte[] alphaLookupTable)
        : this(
            (redLookupTable ?? throw new ArgumentNullException(nameof(redLookupTable))).AsSpan(),
            (greenLookupTable ?? throw new ArgumentNullException(nameof(greenLookupTable))).AsSpan(),
            (blueLookupTable ?? throw new ArgumentNullException(nameof(blueLookupTable))).AsSpan(),
            (alphaLookupTable ?? throw new ArgumentNullException(nameof(alphaLookupTable))).AsSpan())
    {
    }

    public ColorLookupTableEffect(
        ReadOnlySpan<byte> redLookupTable,
        ReadOnlySpan<byte> greenLookupTable,
        ReadOnlySpan<byte> blueLookupTable,
        ReadOnlySpan<byte> alphaLookupTable)
    {
        if (redLookupTable.Length != TableLength)
        {
            throw new ArgumentException(LookupTableLengthMessage, nameof(redLookupTable));
        }

        if (greenLookupTable.Length != TableLength)
        {
            throw new ArgumentException(LookupTableLengthMessage, nameof(greenLookupTable));
        }

        if (blueLookupTable.Length != TableLength)
        {
            throw new ArgumentException(LookupTableLengthMessage, nameof(blueLookupTable));
        }

        if (alphaLookupTable.Length != TableLength)
        {
            throw new ArgumentException(LookupTableLengthMessage, nameof(alphaLookupTable));
        }

        _red = redLookupTable.ToArray();
        _green = greenLookupTable.ToArray();
        _blue = blueLookupTable.ToArray();
        _alpha = alphaLookupTable.ToArray();
    }

    public ReadOnlyMemory<byte> BlueLookupTable => _blue;
    public ReadOnlyMemory<byte> GreenLookupTable => _green;
    public ReadOnlyMemory<byte> RedLookupTable => _red;
    public ReadOnlyMemory<byte> AlphaLookupTable => _alpha;

    internal override SKColorFilter? CreateColorFilter()
        => SKColorFilter.CreateTable(_alpha, _red, _green, _blue);
}
