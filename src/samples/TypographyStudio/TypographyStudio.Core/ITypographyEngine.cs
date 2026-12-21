namespace TypographyStudio.Core;

public interface ITypographyEngine
{
    string EngineName { get; }
    string ShortName { get; }
    bool IsNativeGdi { get; }

    IReadOnlyList<TypographySceneDescriptor> Scenes { get; }

    RenderedTypographyFrame RenderScene(
        string sceneId,
        int width,
        int height,
        TypographyParameters parameters);
}
