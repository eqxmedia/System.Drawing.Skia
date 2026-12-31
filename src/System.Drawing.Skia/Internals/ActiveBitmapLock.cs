using System.Drawing.Imaging;

namespace System.Drawing.Internals;

internal readonly record struct ActiveBitmapLock(
    BitmapData Data,
    Rectangle Rect,
    ImageLockMode Flags,
    PixelFormat Format,
    byte[]? StagingBuffer);
