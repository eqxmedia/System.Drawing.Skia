namespace DrawingShowcase.Abstractions;

public interface IDrawingEngine
{
    string Name { get; }
    string ShortName { get; }
    string Description { get; }
    bool IsAvailable { get; }
    IReadOnlyList<SceneDescriptor> Scenes { get; }
    RenderedFrame Render(string sceneId, int width, int height, SceneParameters parameters);
}
