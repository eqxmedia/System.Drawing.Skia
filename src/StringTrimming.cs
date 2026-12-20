namespace System.Drawing;

/// <summary>Specifies how to trim characters from a string that does not completely fit into a layout shape.</summary>
public enum StringTrimming
{
    None = 0,
    Character = 1,
    Word = 2,
    EllipsisCharacter = 3,
    EllipsisWord = 4,
    EllipsisPath = 5,
}
