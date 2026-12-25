using System.Drawing;
using System.Drawing.Imaging.Effects;
using DrawingShowcase.Abstractions;

namespace DrawingShowcase.Scenes;

internal sealed class ImageEffectsStudioScene : IShowcaseScene
{
    private static readonly string[] EffectNames =
    [
        "BlurEffect",
        "BrightnessContrastEffect",
        "ColorBalanceEffect",
        "GrayScaleEffect",
        "InvertEffect",
        "SepiaEffect",
        "TintEffect",
        "SharpenEffect",
        "LevelsEffect",
    ];

    public SceneDescriptor Descriptor { get; } = new(
        Id: "imaging-effects",
        Title: "GDI+ Image Effects Studio",
        Subtitle: "Interactive System.Drawing.Imaging.Effects pipeline (Blur, Sepia, Tint, Levels, etc.)",
        Category: SceneCategory.Effects,
        Description: "Applies .NET 10 System.Drawing.Imaging.Effects via Bitmap.ApplyEffect() on identical procedural artwork, comparing original vs processed output live across both engines.",
        Highlights: ["BlurEffect & SharpenEffect", "BrightnessContrast & Levels", "GrayScale, Invert & Sepia", "ColorBalance & TintEffect"],
        Parameters:
        [
            new("EffectIndex", "Effect", ParameterControlKind.Choice, Choices: EffectNames),
            new("EffectIntensity", "Intensity", ParameterControlKind.Slider, 0, 100, 5, Suffix: "%"),
        ],
        SourceCode: """
            using var processed = (Bitmap)original.Clone();
            using Effect effect = selectedEffect switch
            {
                0 => new BlurEffect(radius: 1f + intensity * 0.14f, expandEdge: false),
                1 => new BrightnessContrastEffect((int)(intensity - 50), (int)(intensity - 50)),
                5 => new SepiaEffect(),
                _ => new GrayScaleEffect(),
            };
            processed.ApplyEffect(effect, new Rectangle(0, 0, processed.Width, processed.Height));
            g.DrawImage(processed, destRect);
            """);

    public string? Render(Graphics g, int width, int height, SceneParameters p)
    {
        bool dark = p.DarkTheme;
        SceneHelpers.DrawSubtleGrid(g, width, height, dark);
        int idx = p.EffectIndex % EffectNames.Length;
        string name = EffectNames[idx];

        int pad = 14;
        float cw = (width - pad * 3) / 2f;
        float topH = height * 0.62f;

        using var source = SceneHelpers.CreateSampleArtwork(240, 170);

        // Left: Original
        var c1 = new RectangleF(pad, pad, cw, topH - pad);
        SceneHelpers.DrawCard(g, c1, "Original Artwork", Color.FromArgb(255, 100, 116, 139), dark);
        g.DrawImage(source, new RectangleF(c1.X + 12, c1.Y + 34, cw - 24, c1.Height - 46));

        // Right: Selected Effect
        var c2 = new RectangleF(pad * 2 + cw, pad, cw, topH - pad);
        SceneHelpers.DrawCard(g, c2, $"{name} ({p.EffectIntensity:F0}%)", Color.FromArgb(255, 99, 102, 241), dark);
        using (var processed = (Bitmap)source.Clone())
        using (var effect = CreateEffect(idx, p.EffectIntensity))
        {
            processed.ApplyEffect(effect, new Rectangle(0, 0, processed.Width, processed.Height));
            g.DrawImage(processed, new RectangleF(c2.X + 12, c2.Y + 34, cw - 24, c2.Height - 46));
        }

        // Bottom strip: 4 quick preset thumbnails (GrayScale, Sepia, Invert, Blur)
        float botY = topH + 6;
        float botH = height - botY - pad;
        (string Title, Func<Effect> Factory)[] strip =
        [
            ("GrayScale", () => new GrayScaleEffect()),
            ("Sepia", () => new SepiaEffect()),
            ("Invert", () => new InvertEffect()),
            ("Blur 5px", () => new BlurEffect(5f, false)),
        ];

        float sw = (width - pad * 5) / 4f;
        for (int i = 0; i < strip.Length; i++)
        {
            var card = new RectangleF(pad + i * (sw + pad), botY, sw, botH);
            SceneHelpers.DrawCard(g, card, strip[i].Title, Color.FromArgb(255, 14, 165, 233), dark);
            using var thumb = (Bitmap)source.Clone();
            using var eff = strip[i].Factory();
            thumb.ApplyEffect(eff, new Rectangle(0, 0, thumb.Width, thumb.Height));
            g.DrawImage(thumb, new RectangleF(card.X + 8, card.Y + 26, card.Width - 16, card.Height - 34));
        }

        return $"{name} @ {p.EffectIntensity:F0}%";
    }

    private static Effect CreateEffect(int index, float intensity) => index switch
    {
        0 => new BlurEffect(MathF.Max(0.5f, intensity * 0.14f), false),
        1 => new BrightnessContrastEffect((int)((intensity - 50f) * 2f), (int)((intensity - 50f) * 1.6f)),
        2 => new ColorBalanceEffect((int)((intensity - 50f) * 1.8f), 0, (int)((50f - intensity) * 1.5f)),
        3 => new GrayScaleEffect(),
        4 => new InvertEffect(),
        5 => new SepiaEffect(),
        6 => new TintEffect(Color.FromArgb(255, 56, 189, 248), (int)intensity),
        7 => new SharpenEffect(3f, intensity),
        8 => new LevelsEffect(Math.Clamp((int)(60 + intensity * 0.4f), 0, 100), (int)(intensity - 50f), 10),
        _ => new GrayScaleEffect(),
    };
}
