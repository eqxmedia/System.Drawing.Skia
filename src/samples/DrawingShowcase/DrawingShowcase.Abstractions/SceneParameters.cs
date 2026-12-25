namespace DrawingShowcase.Abstractions;

public sealed record SceneParameters
{
    public bool DarkTheme { get; init; } = true;
    public bool AntiAlias { get; init; } = true;
    public float PenWidth { get; init; } = 2.0f;
    public float Tension { get; init; } = 0.5f;
    public float RotationAngle { get; init; } = 25f;
    public float ScaleFactor { get; init; } = 1.0f;
    public float EffectIntensity { get; init; } = 50f;
    public bool FillModeWinding { get; init; }
    public int DashStyleIndex { get; init; }
    public int HatchStyleIndex { get; init; }
    public int TrimmingIndex { get; init; } = 3;
    public int HotkeyModeIndex { get; init; } = 1;
    public int EffectIndex { get; init; }
    public int PaletteIndex { get; init; }

    public static SceneParameters Default { get; } = new();
}
