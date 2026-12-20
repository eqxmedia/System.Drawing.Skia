namespace System.Drawing.Drawing2D;

/// <summary>Specifies how different clipping regions can be combined.</summary>
public enum CombineMode
{
    Replace = 0,
    Intersect = 1,
    Union = 2,
    Xor = 3,
    Exclude = 4,
    Complement = 5,
}
