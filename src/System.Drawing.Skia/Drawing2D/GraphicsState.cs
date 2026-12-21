namespace System.Drawing.Drawing2D;

/// <summary>
/// Represents the state of a <see cref="Graphics"/> object. This object is returned by a call to the <see cref="Graphics.Save"/> method.
/// </summary>
public sealed class GraphicsState : MarshalByRefObject
{
    internal int NativeState { get; }

    internal GraphicsState(int nativeState)
    {
        NativeState = nativeState;
    }
}
