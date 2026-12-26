using System.Runtime.CompilerServices;
using SkiaSharp;

namespace System.Drawing.Internals;

/// <summary>
/// Caches <see cref="SKTypeface.IsBold"/> and <see cref="SKTypeface.IsItalic"/> per typeface.
/// Each of those SkiaSharp properties allocates a native <see cref="SKFontStyle"/> wrapper that is never disposed,
/// so evaluating them on every <see cref="Font"/> creation floods the finalizer queue.
/// </summary>
internal static class TypefaceStyleCache
{
    private const byte BoldFlag = 1;
    private const byte ItalicFlag = 2;
    private const byte FixedPitchFlag = 4;

    private static readonly ConditionalWeakTable<SKTypeface, StrongBox<byte>> s_flags = new();

    public static bool IsBold(SKTypeface typeface) => (GetFlags(typeface) & BoldFlag) != 0;

    public static bool IsItalic(SKTypeface typeface) => (GetFlags(typeface) & ItalicFlag) != 0;

    public static bool IsFixedPitch(SKTypeface? typeface)
        => typeface is not null && (GetFlags(typeface) & FixedPitchFlag) != 0;

    private static byte GetFlags(SKTypeface typeface)
    {
        return s_flags.GetValue(typeface, static tf =>
        {
            byte flags = 0;
            if (tf.IsBold)
            {
                flags |= BoldFlag;
            }

            if (tf.IsItalic)
            {
                flags |= ItalicFlag;
            }

            if (tf.IsFixedPitch)
            {
                flags |= FixedPitchFlag;
            }

            return new StrongBox<byte>(flags);
        }).Value;
    }
}
