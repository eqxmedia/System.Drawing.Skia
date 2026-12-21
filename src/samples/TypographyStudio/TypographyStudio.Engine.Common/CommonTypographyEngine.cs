using TypographyStudio.Scenes;

namespace TypographyStudio.Engine.Common;

public sealed class CommonTypographyEngine : TypographyEngineBase
{
    public override string EngineName => "System.Drawing.Common (Windows GDI+)";
    public override string ShortName => "Windows GDI+";
    public override bool IsNativeGdi => true;
}
