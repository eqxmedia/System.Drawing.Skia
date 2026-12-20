namespace System.Drawing;

/// <summary>Options for use with <see cref="SystemIcons.GetStockIcon(StockIconId, StockIconOptions)"/>.</summary>
[Flags]
public enum StockIconOptions
{
    Default = 0,
    SmallIcon = 1,
    ShellIconSize = 4,
    LinkOverlay = 32768,
    Selected = 65536,
}
