using TypographyStudio.Scenes;

namespace TypographyStudio.Engine.Skia;

public sealed class SkiaTypographyEngine : TypographyEngineBase
{
    public override string EngineName => "System.Drawing.Skia (SkiaSharp Shim)";
    public override string ShortName => "Skia Shim";
    public override bool IsNativeGdi => false;
}
