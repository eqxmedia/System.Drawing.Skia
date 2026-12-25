using System.Buffers.Binary;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using DrawingShowcase.Abstractions;

namespace DrawingShowcase.Scenes;

internal sealed class MultiFrameAndTiffScene : IShowcaseScene
{
    private static readonly string[] s_frameChoices =
    [
        "Frame 1 · 0° Phase",
        "Frame 2 · 90° Phase",
        "Frame 3 · 180° Phase",
        "Frame 4 · 270° Phase",
    ];

    public SceneDescriptor Descriptor { get; } = new(
        Id: "imaging-multiframe-tiff",
        Title: "Multi-Frame GIF, ImageAnimator & TIFF",
        Subtitle: "Animated GIF89a Frame Strip, ImageAnimator, Multi-Page TIFF SaveAdd & SelectActiveFrame",
        Category: SceneCategory.Imaging,
        Description: "Encodes and decodes a 4-frame animated GIF89a stream (verifying FrameDimension.Time, PropertyTagFrameDelay 0x5100, SelectActiveFrame, and ImageAnimator) alongside a 3-page archival TIFF created via EncoderValue.MultiFrame and Image.SaveAdd.",
        Highlights:
        [
            "GIF89a FrameDimension.Time",
            "ImageAnimator.CanAnimate & Animate",
            "Multi-page TIFF SaveAdd(Page)",
            "SelectActiveFrame & PropertyItem",
        ],
        Parameters:
        [
            new("EffectIndex", "Active GIF Frame", ParameterControlKind.Choice, Choices: s_frameChoices),
            new("PaletteIndex", "Accent Theme", ParameterControlKind.Choice, Choices: ["Indigo", "Emerald", "Amber", "Rose"]),
        ],
        SourceCode: """
            using var gif = Image.FromStream(gifStream);
            bool anim = ImageAnimator.CanAnimate(gif);
            int frames = gif.GetFrameCount(FrameDimension.Time);
            gif.SelectActiveFrame(FrameDimension.Time, activeFrame);

            page1.Save(tiffStream, tiffCodec, multiFrameParams);
            page1.SaveAdd(page2, pageDimensionParams);
            page1.SaveAdd(flushParams);
            """);

    public string? Render(Graphics g, int width, int height, SceneParameters p)
    {
        bool dark = p.DarkTheme;
        SceneHelpers.DrawSubtleGrid(g, width, height, dark);
        Color accent = SceneHelpers.GetAccent(p.PaletteIndex, dark);
        int selectedFrame = Math.Abs(p.EffectIndex) % 4;

        int pad = 12;
        float topH = height * 0.50f;

        // 1. Top Card: Animated 4-Frame GIF89a + ImageAnimator
        var topCard = new RectangleF(pad, pad, width - (pad * 2), topH - pad);
        byte[] gifBytes = BuildFourFrameOrbitalGif();
        using var gifStream = new MemoryStream(gifBytes);
        using Image gif = Image.FromStream(gifStream);

        bool canAnimate = ImageAnimator.CanAnimate(gif);
        int gifFrameCount = gif.GetFrameCount(FrameDimension.Time);
        int delayMs = ReadFirstFrameDelayMs(gif);

        EventHandler noopHandler = static (_, _) => { };
        ImageAnimator.Animate(gif, noopHandler);
        ImageAnimator.UpdateFrames(gif);
        ImageAnimator.StopAnimate(gif, noopHandler);

        SceneHelpers.DrawCard(
            g,
            topCard,
            $"Animated GIF89a Stream · {gifFrameCount} Time Frames · CanAnimate={canAnimate} · {delayMs} ms/frame",
            accent,
            dark);

        // Cinema filmstrip housing on left side of top card
        var stripRect = new RectangleF(topCard.X + 12f, topCard.Y + 30f, topCard.Width * 0.67f, topCard.Height - 40f);
        using (var slateBrush = new SolidBrush(Color.FromArgb(255, 15, 23, 42)))
        {
            g.FillRectangle(slateBrush, stripRect);
        }

        using (var sprocketBrush = new SolidBrush(Color.FromArgb(255, 226, 232, 240)))
        {
            for (float sx = stripRect.X + 8f; sx < stripRect.Right - 10f; sx += 16f)
            {
                g.FillRectangle(sprocketBrush, sx, stripRect.Y + 4f, 8f, 5f);
                g.FillRectangle(sprocketBrush, sx, stripRect.Bottom - 9f, 8f, 5f);
            }
        }

        float cellGap = 8f;
        float cellW = (stripRect.Width - (cellGap * (gifFrameCount + 1))) / gifFrameCount;
        float cellH = stripRect.Height - 28f;
        using var badgeFont = new Font("Arial", 7.5f, FontStyle.Bold);
        using var whiteBrush = new SolidBrush(Color.White);
        using var activePen = new Pen(Color.FromArgb(255, 56, 189, 248), 2f);
        using var idlePen = new Pen(Color.FromArgb(255, 71, 85, 105), 1f);

        for (int i = 0; i < gifFrameCount; i++)
        {
            gif.SelectActiveFrame(FrameDimension.Time, i);
            float cx = stripRect.X + cellGap + (i * (cellW + cellGap));
            float cy = stripRect.Y + 14f;
            var cellRect = new Rectangle(
                (int)MathF.Round(cx),
                (int)MathF.Round(cy),
                (int)MathF.Round(cellW),
                (int)MathF.Round(cellH));

            InterpolateNearest(g, gif, cellRect);
            g.DrawRectangle(i == selectedFrame ? activePen : idlePen, cellRect);
            g.DrawString($"F{i + 1}", badgeFont, whiteBrush, cellRect.X + 4, cellRect.Y + 3);
        }

        // Active GIF Frame enlarged preview on right side of top card
        gif.SelectActiveFrame(FrameDimension.Time, selectedFrame);
        float heroX = stripRect.Right + 12f;
        float heroW = topCard.Right - heroX - 12f;
        var activePreviewRect = new Rectangle(
            (int)MathF.Round(heroX),
            (int)MathF.Round(stripRect.Y),
            (int)MathF.Round(heroW),
            (int)MathF.Round(stripRect.Height));
        InterpolateNearest(g, gif, activePreviewRect);
        using (var heroBorder = new Pen(accent, 2f))
        {
            g.DrawRectangle(heroBorder, activePreviewRect);
        }

        using (var overlayBg = new SolidBrush(Color.FromArgb(190, 15, 23, 42)))
        {
            g.FillRectangle(overlayBg, activePreviewRect.X + 1, activePreviewRect.Bottom - 21, activePreviewRect.Width - 2, 20);
            g.DrawString($"ACTIVE: FRAME {selectedFrame + 1}/{gifFrameCount}", badgeFont, whiteBrush, activePreviewRect.X + 8, activePreviewRect.Bottom - 17);
        }

        // 2. Bottom Card: Multi-Page TIFF SaveAdd + SelectActiveFrame(FrameDimension.Page)
        var botCard = new RectangleF(pad, topH + 6f, width - (pad * 2), height - topH - pad - 6f);
        using MemoryStream tiffStream = BuildThreePageArchivalTiff(accent, dark);
        tiffStream.Position = 0;
        using Image tiff = Image.FromStream(tiffStream);
        int tiffPages = tiff.GetFrameCount(FrameDimension.Page);

        SceneHelpers.DrawCard(
            g,
            botCard,
            $"Multi-Page TIFF Archive (SaveAdd · FrameDimension.Page = {tiffPages} Pages · Lossless Multi-IFD)",
            Color.FromArgb(255, 16, 185, 129),
            dark);

        float sheetGap = 14f;
        float sheetAreaW = botCard.Width - 28f;
        float sheetW = (sheetAreaW - (sheetGap * (tiffPages - 1))) / tiffPages;
        float sheetH = botCard.Height - 42f;
        float sheetY = botCard.Y + 30f;

        using var shadowBrush = new SolidBrush(dark ? Color.FromArgb(95, 2, 6, 23) : Color.FromArgb(32, 15, 23, 42));
        using var sheetBorder = new Pen(SceneHelpers.InnerBorder(dark), 1f);

        for (int page = 0; page < tiffPages; page++)
        {
            tiff.SelectActiveFrame(FrameDimension.Page, page);
            float sx = botCard.X + 14f + (page * (sheetW + sheetGap));
            g.FillRectangle(shadowBrush, sx + 3f, sheetY + 3f, sheetW, sheetH);
            g.DrawImage(tiff, new RectangleF(sx, sheetY, sheetW, sheetH));
            g.DrawRectangle(sheetBorder, sx, sheetY, sheetW, sheetH);
        }

        return $"GIF frames={gifFrameCount} (CanAnimate={canAnimate}) · TIFF pages={tiffPages}";
    }

    private static void InterpolateNearest(Graphics g, Image img, Rectangle dest)
    {
        InterpolationMode prev = g.InterpolationMode;
        PixelOffsetMode prevOffset = g.PixelOffsetMode;
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.DrawImage(img, dest);
        g.InterpolationMode = prev;
        g.PixelOffsetMode = prevOffset;
    }

    private static int ReadFirstFrameDelayMs(Image gif)
    {
        try
        {
            PropertyItem? item = gif.GetPropertyItem(0x5100);
            if (item?.Value is { Length: >= 4 } raw)
            {
                int cs = BinaryPrimitives.ReadInt32LittleEndian(raw.AsSpan(0, 4));
                return Math.Max(10, cs * 10);
            }
        }
        catch
        {
        }

        return 80;
    }

    private static MemoryStream BuildThreePageArchivalTiff(Color accent, bool dark)
    {
        const int pw = 180;
        const int ph = 128;

        using Bitmap p1 = RenderTiffPage(pw, ph, 1, "PAGE 1 · OVERVIEW", accent, [0.45f, 0.72f, 0.64f, 0.90f], dark);
        using Bitmap p2 = RenderTiffPage(pw, ph, 2, "PAGE 2 · TELEMETRY", Color.FromArgb(255, 14, 165, 233), [0.82f, 0.54f, 0.92f, 0.68f], dark);
        using Bitmap p3 = RenderTiffPage(pw, ph, 3, "PAGE 3 · SIGN-OFF", Color.FromArgb(255, 16, 185, 129), [0.60f, 0.85f, 0.76f, 0.96f], dark);

        ImageCodecInfo tiffCodec = Array.Find(
            ImageCodecInfo.GetImageEncoders(),
            static c => c.FormatID == ImageFormat.Tiff.Guid)
            ?? throw new InvalidOperationException("TIFF encoder not available.");

        var ms = new MemoryStream();
        using (var startParams = new EncoderParameters(1))
        {
            startParams.Param[0] = new EncoderParameter(Encoder.SaveFlag, (long)EncoderValue.MultiFrame);
            p1.Save(ms, tiffCodec, startParams);
        }

        using (var pageParams = new EncoderParameters(1))
        {
            pageParams.Param[0] = new EncoderParameter(Encoder.SaveFlag, (long)EncoderValue.FrameDimensionPage);
            p1.SaveAdd(p2, pageParams);
            p1.SaveAdd(p3, pageParams);
        }

        using (var flushParams = new EncoderParameters(1))
        {
            flushParams.Param[0] = new EncoderParameter(Encoder.SaveFlag, (long)EncoderValue.Flush);
            p1.SaveAdd(flushParams);
        }

        return ms;
    }

    private static Bitmap RenderTiffPage(int w, int h, int pageNumber, string heading, Color theme, float[] series, bool dark)
    {
        var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(dark ? Color.FromArgb(255, 26, 37, 58) : Color.White);

        using (var hdrBrush = new SolidBrush(theme))
        {
            g.FillRectangle(hdrBrush, 0, 0, w, 26);
        }

        using var hdrFont = new Font("Arial", 7.5f, FontStyle.Bold);
        using var subFont = new Font("Arial", 7f, FontStyle.Regular);
        using var white = new SolidBrush(Color.White);
        using var slate = new SolidBrush(SceneHelpers.TextPrimary(dark));
        using var track = new SolidBrush(dark ? Color.FromArgb(255, 15, 23, 42) : Color.FromArgb(255, 241, 245, 249));
        using var fill = new SolidBrush(Color.FromArgb(220, theme.R, theme.G, theme.B));

        g.DrawString(heading, hdrFont, white, 8f, 6f);

        for (int i = 0; i < series.Length; i++)
        {
            float y = 36f + (i * 20f);
            g.DrawString($"Q{i + 1}", subFont, slate, 8f, y);
            g.FillRectangle(track, 28f, y + 1f, w - 72f, 11f);
            g.FillRectangle(fill, 28f, y + 1f, (w - 72f) * series[i], 11f);
        }

        // Corner seal ring
        using var sealPen = new Pen(theme, 1.8f);
        g.DrawEllipse(sealPen, w - 34, h - 34, 24, 24);
        g.DrawString($"#{pageNumber}", hdrFont, slate, w - 29f, h - 28f);

        return bmp;
    }

    private static byte[] BuildFourFrameOrbitalGif()
    {
        const int size = 32;
        using var ms = new MemoryStream();

        // GIF89a header + Logical Screen Descriptor (32x32, 8-color Global Color Table: size bits = 2 -> 2^(2+1)=8 colors)
        ms.Write("GIF89a"u8);
        Span<byte> lsd = stackalloc byte[7];
        BinaryPrimitives.WriteUInt16LittleEndian(lsd[..2], size);
        BinaryPrimitives.WriteUInt16LittleEndian(lsd.Slice(2, 2), size);
        lsd[4] = 0x80 | (2 << 4) | 2; // GCT present, 8 entries
        lsd[5] = 0;
        lsd[6] = 0;
        ms.Write(lsd);

        // 8-color Global Color Table (24 bytes)
        ReadOnlySpan<byte> gct =
        [
            15, 23, 42,     // 0: Deep space navy
            30, 41, 59,     // 1: Grid ring slate
            56, 189, 248,   // 2: Cyan orbit ring
            250, 204, 21,   // 3: Solar gold core
            99, 102, 241,   // 4: Indigo sweep
            16, 185, 129,   // 5: Emerald satellite
            244, 63, 94,    // 6: Rose beacon
            248, 250, 252,  // 7: Starlight white
        ];
        ms.Write(gct);

        // Netscape 2.0 infinite loop application extension
        ms.Write([0x21, 0xFF, 0x0B]);
        ms.Write("NETSCAPE2.0"u8);
        ms.Write([0x03, 0x01, 0x00, 0x00, 0x00]);

        (int SatX, int SatY, IntQuad Quadrant)[] phases =
        [
            (25, 16, new IntQuad(1, 0)),
            (16, 25, new IntQuad(0, 1)),
            (7, 16, new IntQuad(-1, 0)),
            (16, 7, new IntQuad(0, -1)),
        ];

        byte[] indices = new byte[size * size];
        Span<byte> desc = stackalloc byte[10];
        for (int f = 0; f < 4; f++)
        {
            BuildOrbitalFrameIndices(indices, size, phases[f].SatX, phases[f].SatY, phases[f].Quadrant);

            // Graphic Control Extension: disposal=1, delay=8 (80 ms), no transparency
            ms.Write([0x21, 0xF9, 0x04, 0x04, 0x08, 0x00, 0x00, 0x00]);

            // Image Descriptor (0, 0, 32, 32)
            desc[0] = 0x2C;
            BinaryPrimitives.WriteUInt16LittleEndian(desc.Slice(1, 2), 0);
            BinaryPrimitives.WriteUInt16LittleEndian(desc.Slice(3, 2), 0);
            BinaryPrimitives.WriteUInt16LittleEndian(desc.Slice(5, 2), size);
            BinaryPrimitives.WriteUInt16LittleEndian(desc.Slice(7, 2), size);
            desc[9] = 0;
            ms.Write(desc);

            WriteUncompressedGifLzw(ms, indices, minCodeSize: 3);
        }

        ms.WriteByte(0x3B);
        return ms.ToArray();
    }

    private readonly record struct IntQuad(int Dx, int Dy);

    private static void BuildOrbitalFrameIndices(byte[] pixels, int size, int satX, int satY, IntQuad dir)
    {
        float center = (size - 1) * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = x - center;
                float dy = y - center;
                float dist = MathF.Sqrt((dx * dx) + (dy * dy));
                byte color = 0;

                if (((x % 8) == 0 || (y % 8) == 0) && dist > 5f)
                {
                    color = 1;
                }

                // Radar sweep cone in active quadrant
                float dot = (dx * dir.Dx) + (dy * dir.Dy);
                if (dot > 0f && dist is > 4.2f and < 12.8f && MathF.Abs((dx * dir.Dy) - (dy * dir.Dx)) <= dot * 0.65f)
                {
                    color = 4;
                }

                // Orbit ring
                if (MathF.Abs(dist - 9.5f) <= 0.85f)
                {
                    color = 2;
                }

                // Solar gold core
                if (dist <= 3.4f)
                {
                    color = dist <= 1.4f ? (byte)7 : (byte)3;
                }

                // Orbiting satellite + beacon halo
                float sdx = x - satX;
                float sdy = y - satY;
                float sDist = MathF.Sqrt((sdx * sdx) + (sdy * sdy));
                if (sDist <= 3.0f)
                {
                    color = sDist <= 1.5f ? (byte)5 : (byte)6;
                }

                pixels[(y * size) + x] = color;
            }
        }
    }

    private static void WriteUncompressedGifLzw(Stream output, ReadOnlySpan<byte> indices, int minCodeSize)
    {
        // Emit valid clear-reset LZW stream using fixed (minCodeSize + 1)-bit codes so no dictionary overflow occurs.
        output.WriteByte((byte)minCodeSize);
        int codeBits = minCodeSize + 1;
        int clearCode = 1 << minCodeSize;
        int eoiCode = clearCode + 1;
        int maxSymbolsBeforeClear = (1 << minCodeSize) - 2;

        using var bitBuffer = new MemoryStream();
        int bitAccum = 0;
        int bitCount = 0;

        void EmitCode(int code)
        {
            bitAccum |= code << bitCount;
            bitCount += codeBits;
            while (bitCount >= 8)
            {
                bitBuffer.WriteByte((byte)(bitAccum & 0xFF));
                bitAccum >>= 8;
                bitCount -= 8;
            }
        }

        EmitCode(clearCode);
        int sinceClear = 0;
        for (int i = 0; i < indices.Length; i++)
        {
            EmitCode(indices[i] & ((1 << minCodeSize) - 1));
            sinceClear++;
            if (sinceClear >= maxSymbolsBeforeClear)
            {
                EmitCode(clearCode);
                sinceClear = 0;
            }
        }

        EmitCode(eoiCode);
        if (bitCount > 0)
        {
            bitBuffer.WriteByte((byte)(bitAccum & 0xFF));
        }

        byte[] packed = bitBuffer.ToArray();
        int offset = 0;
        while (offset < packed.Length)
        {
            int chunk = Math.Min(255, packed.Length - offset);
            output.WriteByte((byte)chunk);
            output.Write(packed, offset, chunk);
            offset += chunk;
        }

        output.WriteByte(0x00);
    }
}
