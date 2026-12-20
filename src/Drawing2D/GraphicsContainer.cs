namespace System.Drawing.Drawing2D;

/// <summary>
/// Represents the internal data of a graphics container. This class is used when saving the state of a <see cref="Graphics"/> object.
/// </summary>
public sealed class GraphicsContainer : MarshalByRefObject
{
    internal int NativeGraphicsContainer { get; }

    internal GraphicsContainer(int nativeContainer)
    {
        NativeGraphicsContainer = nativeContainer;
    }
}
