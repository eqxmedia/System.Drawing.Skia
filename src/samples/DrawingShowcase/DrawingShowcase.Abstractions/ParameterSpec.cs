namespace DrawingShowcase.Abstractions;

public sealed record ParameterSpec(
    string Key,
    string Label,
    ParameterControlKind Kind,
    double Minimum = 0,
    double Maximum = 100,
    double Step = 1,
    string[]? Choices = null,
    string? Suffix = null);
