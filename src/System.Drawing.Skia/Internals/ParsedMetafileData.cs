using System.Drawing.Imaging;
using SkiaSharp;

namespace System.Drawing.Internals;

internal sealed class ParsedMetafileData
{
    public required MetafileHeader Header { get; init; }

    public SKPicture? Picture { get; init; }

    public required SKBitmap Bitmap { get; init; }

    public required List<MetafileRecordEntry> Records { get; init; }
}
