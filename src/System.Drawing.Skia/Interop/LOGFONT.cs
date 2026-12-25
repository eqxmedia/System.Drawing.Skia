using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace System.Drawing.Interop;

/// <summary>
/// Defines the attributes of a font (Win32 LOGFONTW).
/// </summary>
[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
public struct LOGFONT
{
    private const int FaceNameCapacity = 32;

    public int lfHeight;
    public int lfWidth;
    public int lfEscapement;
    public int lfOrientation;
    public int lfWeight;
    public byte lfItalic;
    public byte lfUnderline;
    public byte lfStrikeOut;
    public byte lfCharSet;
    public byte lfOutPrecision;
    public byte lfClipPrecision;
    public byte lfQuality;
    public byte lfPitchAndFamily;
    private FaceNameBuffer _lfFaceName;

    /// <summary>Gets a span over the typeface name characters.</summary>
    [UnscopedRef]
    public Span<char> lfFaceName => MemoryMarshal.CreateSpan(ref _lfFaceName.First, FaceNameCapacity);

    [InlineArray(FaceNameCapacity)]
    private struct FaceNameBuffer
    {
        public char First;
    }
}
