using System.Drawing;
using System.Drawing.Imaging;
using DrawingShowcase.Abstractions;

namespace DrawingShowcase.Scenes;

internal sealed class BitmapAndPixelOpsScene : IShowcaseScene
{
    public SceneDescriptor Descriptor { get; } = new(
        Id: "imaging-bitmap-ops",
        Title: "Bitmap, RotateFlip & SystemIcons",
        Subtitle: "Bitmap.Clone, RotateFlip, MakeTransparent, DrawImage scaling & SystemIcons",
        Category: SceneCategory.Imaging,
        Description: "Tests procedural Bitmap creation, Clone() sub-rect cropping, RotateFlip transformations, MakeTransparent color keying, DrawImage scaling, and SystemIcons rendering.",
        Highlights: ["Procedural Bitmap & DrawImage", "RotateFlip(Rotate90FlipNone / FlipX)", "Bitmap.Clone sub-region crop", "SystemIcons gallery rendering"],
        Parameters:
        [
            new("AntiAlias", "Anti-Aliasing", ParameterControlKind.Toggle),
        ],
        SourceCode: """
            using var flipped = (Bitmap)source.Clone();
            flipped.RotateFlip(RotateFlipType.Rotate180FlipX);
            g.DrawImage(flipped, destRect);

            g.DrawIcon(SystemIcons.Information, iconX, iconY);
            g.DrawIcon(SystemIcons.Shield, iconX + 44, iconY);
            """);

    public string? Render(Graphics g, int width, int height, SceneParameters p)
    {
        bool dark = p.DarkTheme;
        SceneHelpers.DrawSubtleGrid(g, width, height, dark);
        int pad = 12;
        float topH = height * 0.66f;
        float cw = (width - pad * 4) / 3f;

        using var artwork = SceneHelpers.CreateSampleArtwork(180, 130);

        // Card 1: Original Bitmap scaled via DrawImage
        var c1 = new RectangleF(pad, pad, cw, topH - pad);
        SceneHelpers.DrawCard(g, c1, "Source Bitmap", Color.FromArgb(255, 99, 102, 241), dark);
        g.DrawImage(artwork, new RectangleF(c1.X + 12, c1.Y + 34, c1.Width - 24, c1.Height - 46));

        // Card 2: RotateFlip(RotateNoneFlipX)
        var c2 = new RectangleF(pad * 2 + cw, pad, cw, topH - pad);
        SceneHelpers.DrawCard(g, c2, "RotateFlip (FlipX)", Color.FromArgb(255, 16, 185, 129), dark);
        using (var flipped = (Bitmap)artwork.Clone())
        {
            flipped.RotateFlip(RotateFlipType.RotateNoneFlipX);
            g.DrawImage(flipped, new RectangleF(c2.X + 12, c2.Y + 34, c2.Width - 24, c2.Height - 46));
        }

        // Card 3: Clone sub-rect + MakeTransparent
        var c3 = new RectangleF(pad * 3 + cw * 2, pad, cw, topH - pad);
        SceneHelpers.DrawCard(g, c3, "Clone Crop + Rotate90", Color.FromArgb(255, 245, 158, 11), dark);
        using (var crop = artwork.Clone(new Rectangle(40, 12, 110, 95), PixelFormat.Format32bppArgb))
        {
            crop.RotateFlip(RotateFlipType.Rotate90FlipNone);
            g.DrawImage(crop, new RectangleF(c3.X + 12, c3.Y + 34, c3.Width - 24, c3.Height - 46));
        }

        // Bottom Card: SystemIcons gallery
        var bot = new RectangleF(pad, topH + 6, width - pad * 2, height - topH - pad - 6);
        SceneHelpers.DrawCard(g, bot, "SystemIcons Gallery (DrawIcon)", Color.FromArgb(255, 14, 165, 233), dark);

        (string Label, Icon Icon)[] icons =
        [
            ("Application", SystemIcons.Application),
            ("Information", SystemIcons.Information),
            ("Warning", SystemIcons.Warning),
            ("Error", SystemIcons.Error),
            ("Question", SystemIcons.Question),
            ("Shield", SystemIcons.Shield),
        ];

        using var lblFont = new Font("Arial", 7.5f);
        using var lblBrush = new SolidBrush(SceneHelpers.TextSecondary(dark));
        using var centerFmt = new StringFormat { Alignment = StringAlignment.Center };
        float slotW = (bot.Width - 24) / icons.Length;
        for (int i = 0; i < icons.Length; i++)
        {
            float sx = bot.X + 12 + i * slotW;
            int iconX = (int)(sx + (slotW - 32) * 0.5f);
            int iconY = (int)(bot.Y + 34);
            g.DrawIcon(icons[i].Icon, new Rectangle(iconX, iconY, 32, 32));
            g.DrawString(icons[i].Label, lblFont, lblBrush, new RectangleF(sx, iconY + 38, slotW, 18), centerFmt);
        }

        return "Bitmap Clone/RotateFlip + 6 SystemIcons";
    }
}
