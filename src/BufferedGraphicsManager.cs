namespace System.Drawing;

/// <summary>
/// Provides access to the main buffered graphics context object for the application domain.
/// </summary>
public static class BufferedGraphicsManager
{
    static BufferedGraphicsManager()
    {
        Current = new BufferedGraphicsContext();
    }

    /// <summary>Gets the <see cref="BufferedGraphicsContext"/> for the current application domain.</summary>
    public static BufferedGraphicsContext Current { get; }
}
