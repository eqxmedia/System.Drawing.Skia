namespace TypographyStudio.Core;

public sealed record TypographySceneDescriptor(
    string Id,
    string Title,
    TypographyCategory Category,
    string Summary,
    string[] Highlights,
    string SampleCode,
    TypographyParameterSpec[] Parameters);
