namespace System.Drawing.Drawing2D;

/// <summary>Specifies the available cap styles with which a <see cref="Pen"/> object can end a line.</summary>
public enum LineCap
{
    Flat = 0,
    Square = 1,
    Round = 2,
    Triangle = 3,
    NoAnchor = 16,
    SquareAnchor = 17,
    RoundAnchor = 18,
    DiamondAnchor = 19,
    ArrowAnchor = 20,
    Custom = 255,
    AnchorMask = 240,
}
