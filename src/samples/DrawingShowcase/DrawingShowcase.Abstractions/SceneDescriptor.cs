namespace DrawingShowcase.Abstractions;

public sealed record SceneDescriptor(
    string Id,
    string Title,
    string Subtitle,
    SceneCategory Category,
    string Description,
    string[] Highlights,
    ParameterSpec[] Parameters,
    string SourceCode);
