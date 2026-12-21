namespace TypographyStudio.Core;

public sealed record TypographyParameterSpec(
    string Key,
    string Label,
    ParameterKind Kind,
    double Min = 0,
    double Max = 100,
    double Step = 1,
    string[]? Choices = null,
    string? Unit = null);
