using DrawingShowcase.Scenes;

namespace DrawingShowcase.Engine.Common;

public sealed class CommonDrawingEngine : DrawingEngineBase
{
    public override string Name => "System.Drawing.Common";
    public override string ShortName => "GDI+";
    public override string Description => "Native Microsoft Windows GDI+ reference implementation";
    public override bool IsAvailable => OperatingSystem.IsWindows();
}
