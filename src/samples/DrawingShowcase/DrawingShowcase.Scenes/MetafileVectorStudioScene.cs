using System.Buffers.Binary;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using DrawingShowcase.Abstractions;

namespace DrawingShowcase.Scenes;

internal sealed class MetafileVectorStudioScene : IShowcaseScene
{
    public SceneDescriptor Descriptor { get; } = new(
        Id: "imaging-metafiles",
        Title: "EMF & WMF Metafile Recording & Playback",
        Subtitle: "Recorded EMF Stream, AddMetafileComment, EnumerateMetafile + PlayRecord & Placeable WMF",
        Category: SceneCategory.Imaging,
        Description: "Records vector avionics geometry and an embedded GDI comment into an in-memory EMF Metafile, inspects GetMetafileHeader(), replays records through Graphics.EnumerateMetafile + Metafile.PlayRecord, and renders a 16-bit Aldus Placeable WMF vector stream.",
        Highlights:
        [
            "EMF stream recording + GetHdc",
            "Graphics.AddMetafileComment",
            "EnumerateMetafile + PlayRecord",
            "Aldus Placeable WMF vector parser",
        ],
        Parameters:
        [
            new("AntiAlias", "Anti-Aliasing", ParameterControlKind.Toggle),
            new("ScaleFactor", "Vector Zoom", ParameterControlKind.Slider, 0.80, 1.15, 0.05, Suffix: "×"),
            new("PaletteIndex", "Accent Theme", ParameterControlKind.Choice, Choices: ["Indigo", "Emerald", "Amber", "Rose"]),
        ],
        SourceCode: """
            using (var rec = new Metafile(emfStream, refHdc, bounds, MetafileFrameUnit.Pixel, EmfType.EmfPlusDual))
            using (var gRec = Graphics.FromImage(rec))
            {
                gRec.AddMetafileComment("SDSKIA-EMF"u8.ToArray());
                DrawCompassMedallion(gRec, bounds);
            }
            g.EnumerateMetafile(loadedEmf, destRect, (type, flags, size, data, _) =>
            {
                loadedEmf.PlayRecord(type, flags, size, CopyBytes(data, size));
                return true;
            });
            """);

    public string? Render(Graphics g, int width, int height, SceneParameters p)
    {
        bool dark = p.DarkTheme;
        SceneHelpers.DrawSubtleGrid(g, width, height, dark);
        Color accent = SceneHelpers.GetAccent(p.PaletteIndex, dark);
        float zoom = Math.Clamp(p.ScaleFactor, 0.75f, 1.2f);

        int pad = 12;
        float topH = height * 0.81f;
        float cardW = (width - (pad * 3)) * 0.5f;

        // 1. Left Card: Record live EMF stream + AddMetafileComment, reload, and replay via EnumerateMetafile + PlayRecord
        var leftCard = new RectangleF(pad, pad, cardW, topH - pad);
        SceneHelpers.DrawCard(g, leftCard, "Recorded EMF · EnumerateMetafile + PlayRecord", accent, dark);

        const int emfSize = 240;
        var emfLogicalBounds = new Rectangle(0, 0, emfSize, emfSize);
        using var emfStream = new MemoryStream();
        using (var refBmp = new Bitmap(16, 16, PixelFormat.Format32bppArgb))
        using (var refG = Graphics.FromImage(refBmp))
        {
            IntPtr refHdc = refG.GetHdc();
            try
            {
                using var recMetafile = new Metafile(
                    emfStream,
                    refHdc,
                    emfLogicalBounds,
                    MetafileFrameUnit.Pixel,
                    EmfType.EmfPlusDual);
                using var gEmf = Graphics.FromImage(recMetafile);
                gEmf.SmoothingMode = p.AntiAlias ? SmoothingMode.AntiAlias : SmoothingMode.None;
                gEmf.AddMetafileComment("SDSKIA-EMF-STUDIO"u8.ToArray());
                DrawCompassMedallionPx(gEmf, emfSize, accent);
            }
            finally
            {
                refG.ReleaseHdc(refHdc);
            }
        }

        emfStream.Position = 0;
        using var loadedEmf = new Metafile(emfStream);
        MetafileHeader emfHeader = loadedEmf.GetMetafileHeader();

        Rectangle emfDest = ComputeCenteredSquare(leftCard, zoom);
        int enumeratedRecords = 0;
        g.EnumerateMetafile(
            loadedEmf,
            emfDest,
            emfLogicalBounds,
            GraphicsUnit.Pixel,
            (recordType, flags, dataSize, data, _) =>
            {
                enumeratedRecords++;
                byte[] bytes = dataSize > 0 ? new byte[dataSize] : [];
                if (dataSize > 0 && data != IntPtr.Zero)
                {
                    Marshal.Copy(data, bytes, 0, dataSize);
                }

                loadedEmf.PlayRecord(recordType, flags, dataSize, bytes);
                return true;
            });

        // 2. Right Card: 16-bit Aldus Placeable WMF vector stream
        var rightCard = new RectangleF((pad * 2) + cardW, pad, cardW, topH - pad);
        SceneHelpers.DrawCard(g, rightCard, "Aldus Placeable WMF · 16-Bit GDI Records", Color.FromArgb(255, 14, 165, 233), dark);

        byte[] wmfBytes = BuildPlaceableArchitecturalWmf(accent);
        using var wmfStream = new MemoryStream(wmfBytes);
        using var loadedWmf = new Metafile(wmfStream);
        MetafileHeader wmfHeader = loadedWmf.GetMetafileHeader();

        Rectangle wmfDest = ComputeCenteredSquare(rightCard, zoom);
        g.DrawImage(loadedWmf, wmfDest);

        // 3. Bottom Telemetry Strip
        var stripCard = new RectangleF(pad, topH + 6f, width - (pad * 2), height - topH - pad - 6f);
        SceneHelpers.DrawCard(g, stripCard, string.Empty, Color.FromArgb(255, 16, 185, 129), dark);

        (string Label, string Value)[] pills =
        [
            ("EMF HEADER", emfHeader.IsEmfOrEmfPlus() ? "EMF / Dual Valid" : "Invalid"),
            ("EMF VIEWPORT", "240×240 px SubRect"),
            ("ENUMERATION", enumeratedRecords > 0 ? "PlayRecord OK" : "None"),
            ("WMF PLACEABLE", wmfHeader.IsWmf() ? $"WMF · {wmfBytes.Length} B" : "Invalid"),
        ];

        using var keyFont = new Font("Arial", 7f, FontStyle.Bold);
        using var valFont = new Font("Arial", 8.5f, FontStyle.Bold);
        using var keyBrush = new SolidBrush(SceneHelpers.TextSecondary(dark));
        using var valBrush = new SolidBrush(SceneHelpers.TextPrimary(dark));
        using var pillBg = new SolidBrush(SceneHelpers.SurfaceElevated(dark));

        float pillGap = 10f;
        float pillW = (stripCard.Width - 24f - (pillGap * (pills.Length - 1))) / pills.Length;
        for (int i = 0; i < pills.Length; i++)
        {
            var pr = new RectangleF(stripCard.X + 12f + (i * (pillW + pillGap)), stripCard.Y + 11f, pillW, stripCard.Height - 18f);
            g.FillRectangle(pillBg, pr);
            g.DrawString(pills[i].Label, keyFont, keyBrush, pr.X + 8f, pr.Y + 4f);
            g.DrawString(pills[i].Value, valFont, valBrush, pr.X + 8f, pr.Y + 17f);
        }

        return $"EMF IsEmf={emfHeader.IsEmfOrEmfPlus()} · WMF IsWmf={wmfHeader.IsWmf()}";
    }

    private static Rectangle ComputeCenteredSquare(RectangleF card, float zoom)
    {
        float availW = card.Width - 24f;
        float availH = card.Height - 44f;
        float baseSide = MathF.Min(availW, availH);
        int side = Math.Max(40, (int)MathF.Round(MathF.Min(baseSide * zoom, MathF.Min(availW, availH))));
        int cx = (int)MathF.Round(card.X + ((card.Width - side) * 0.5f));
        int cy = (int)MathF.Round(card.Y + 32f + ((availH - side) * 0.5f));
        return new Rectangle(cx, cy, side, side);
    }

    private static void DrawCompassMedallionPx(Graphics g, float size, Color accent)
    {
        float c = size * 0.5f;

        using (var bgGrad = new LinearGradientBrush(
                   new RectangleF(0f, 0f, size, size),
                   Color.FromArgb(255, 15, 23, 42),
                   Color.FromArgb(255, 30, 41, 59),
                   LinearGradientMode.ForwardDiagonal))
        {
            g.FillEllipse(bgGrad, 8f, 8f, size - 16f, size - 16f);
        }

        using (var outerRing = new Pen(accent, 3f))
        using (var innerRing = new Pen(Color.FromArgb(180, 56, 189, 248), 1.5f))
        {
            g.DrawEllipse(outerRing, 12f, 12f, size - 24f, size - 24f);
            g.DrawEllipse(innerRing, 30f, 30f, size - 60f, size - 60f);
        }

        // Degree ticks around bezel
        using (var tickPen = new Pen(Color.FromArgb(200, 203, 213, 225), 1.4f))
        {
            for (int deg = 0; deg < 360; deg += 15)
            {
                float rad = deg * MathF.PI / 180f;
                float rOuter = (size * 0.5f) - 15f;
                float rInner = (deg % 45 == 0) ? rOuter - 12f : rOuter - 6f;
                g.DrawLine(
                    tickPen,
                    c + (MathF.Cos(rad) * rInner),
                    c + (MathF.Sin(rad) * rInner),
                    c + (MathF.Cos(rad) * rOuter),
                    c + (MathF.Sin(rad) * rOuter));
            }
        }

        // 4-point compass star
        float rTip = (size * 0.5f) - 34f;
        float rWaist = 20f;
        using (var northBrush = new SolidBrush(accent))
        using (var southBrush = new SolidBrush(Color.FromArgb(255, 56, 189, 248)))
        using (var goldBrush = new SolidBrush(Color.FromArgb(255, 250, 204, 21)))
        {
            g.FillPolygon(northBrush, [new PointF(c, c - rTip), new PointF(c + rWaist, c), new PointF(c, c + rTip), new PointF(c - rWaist, c)]);
            g.FillPolygon(southBrush, [new PointF(c - rTip, c), new PointF(c, c - rWaist), new PointF(c + rTip, c), new PointF(c, c + rWaist)]);
            g.FillEllipse(goldBrush, c - 11f, c - 11f, 22f, 22f);
        }
    }

    private static byte[] BuildPlaceableArchitecturalWmf(Color accent)
    {
        const short extent = 240;
        var records = new List<byte[]>();

        uint ToColorRef(Color c) => (uint)(c.R | (c.G << 8) | (c.B << 16));

        void AddCreateBrush(ushort style, Color color)
        {
            byte[] r = new byte[14];
            BinaryPrimitives.WriteUInt32LittleEndian(r.AsSpan(0, 4), 7u);
            BinaryPrimitives.WriteUInt16LittleEndian(r.AsSpan(4, 2), 0x02FC);
            BinaryPrimitives.WriteUInt16LittleEndian(r.AsSpan(6, 2), style);
            BinaryPrimitives.WriteUInt32LittleEndian(r.AsSpan(8, 4), ToColorRef(color));
            BinaryPrimitives.WriteUInt16LittleEndian(r.AsSpan(12, 2), 0);
            records.Add(r);
        }

        void AddCreatePen(ushort style, short width, Color color)
        {
            byte[] r = new byte[16];
            BinaryPrimitives.WriteUInt32LittleEndian(r.AsSpan(0, 4), 8u);
            BinaryPrimitives.WriteUInt16LittleEndian(r.AsSpan(4, 2), 0x02FA);
            BinaryPrimitives.WriteUInt16LittleEndian(r.AsSpan(6, 2), style);
            BinaryPrimitives.WriteInt16LittleEndian(r.AsSpan(8, 2), width);
            BinaryPrimitives.WriteInt16LittleEndian(r.AsSpan(10, 2), 0);
            BinaryPrimitives.WriteUInt32LittleEndian(r.AsSpan(12, 4), ToColorRef(color));
            records.Add(r);
        }

        void AddSelectObject(ushort index)
        {
            byte[] r = new byte[8];
            BinaryPrimitives.WriteUInt32LittleEndian(r.AsSpan(0, 4), 4u);
            BinaryPrimitives.WriteUInt16LittleEndian(r.AsSpan(4, 2), 0x012D);
            BinaryPrimitives.WriteUInt16LittleEndian(r.AsSpan(6, 2), index);
            records.Add(r);
        }

        void AddEllipse(short left, short top, short right, short bottom)
        {
            byte[] r = new byte[14];
            BinaryPrimitives.WriteUInt32LittleEndian(r.AsSpan(0, 4), 7u);
            BinaryPrimitives.WriteUInt16LittleEndian(r.AsSpan(4, 2), 0x0418);
            BinaryPrimitives.WriteInt16LittleEndian(r.AsSpan(6, 2), bottom);
            BinaryPrimitives.WriteInt16LittleEndian(r.AsSpan(8, 2), right);
            BinaryPrimitives.WriteInt16LittleEndian(r.AsSpan(10, 2), top);
            BinaryPrimitives.WriteInt16LittleEndian(r.AsSpan(12, 2), left);
            records.Add(r);
        }

        void AddPolygon(ReadOnlySpan<(short X, short Y)> pts)
        {
            int byteLen = 8 + (pts.Length * 4);
            byte[] r = new byte[byteLen];
            BinaryPrimitives.WriteUInt32LittleEndian(r.AsSpan(0, 4), (uint)(byteLen / 2));
            BinaryPrimitives.WriteUInt16LittleEndian(r.AsSpan(4, 2), 0x0324);
            BinaryPrimitives.WriteInt16LittleEndian(r.AsSpan(6, 2), (short)pts.Length);
            for (int i = 0; i < pts.Length; i++)
            {
                BinaryPrimitives.WriteInt16LittleEndian(r.AsSpan(8 + (i * 4), 2), pts[i].X);
                BinaryPrimitives.WriteInt16LittleEndian(r.AsSpan(10 + (i * 4), 2), pts[i].Y);
            }

            records.Add(r);
        }

        void AddLine(short x1, short y1, short x2, short y2)
        {
            byte[] mv = new byte[10];
            BinaryPrimitives.WriteUInt32LittleEndian(mv.AsSpan(0, 4), 5u);
            BinaryPrimitives.WriteUInt16LittleEndian(mv.AsSpan(4, 2), 0x0214);
            BinaryPrimitives.WriteInt16LittleEndian(mv.AsSpan(6, 2), y1);
            BinaryPrimitives.WriteInt16LittleEndian(mv.AsSpan(8, 2), x1);
            records.Add(mv);

            byte[] ln = new byte[10];
            BinaryPrimitives.WriteUInt32LittleEndian(ln.AsSpan(0, 4), 5u);
            BinaryPrimitives.WriteUInt16LittleEndian(ln.AsSpan(4, 2), 0x0213);
            BinaryPrimitives.WriteInt16LittleEndian(ln.AsSpan(6, 2), y2);
            BinaryPrimitives.WriteInt16LittleEndian(ln.AsSpan(8, 2), x2);
            records.Add(ln);
        }

        // SetWindowOrg(0,0) + SetWindowExt(240,240)
        {
            byte[] org = new byte[10];
            BinaryPrimitives.WriteUInt32LittleEndian(org.AsSpan(0, 4), 5u);
            BinaryPrimitives.WriteUInt16LittleEndian(org.AsSpan(4, 2), 0x020B);
            records.Add(org);

            byte[] ext = new byte[10];
            BinaryPrimitives.WriteUInt32LittleEndian(ext.AsSpan(0, 4), 5u);
            BinaryPrimitives.WriteUInt16LittleEndian(ext.AsSpan(4, 2), 0x020C);
            BinaryPrimitives.WriteInt16LittleEndian(ext.AsSpan(6, 2), extent);
            BinaryPrimitives.WriteInt16LittleEndian(ext.AsSpan(8, 2), extent);
            records.Add(ext);
        }

        // Object 0: Navy background brush; Object 1: Cyan border pen; Object 2: Accent star brush;
        // Object 3: Gold core brush; Object 4: Slate crosshair pen
        AddCreateBrush(0, Color.FromArgb(255, 15, 23, 42));
        AddCreatePen(0, 3, Color.FromArgb(255, 14, 165, 233));
        AddCreateBrush(0, accent);
        AddCreateBrush(0, Color.FromArgb(255, 250, 204, 21));
        AddCreatePen(0, 1, Color.FromArgb(255, 148, 163, 184));

        // Outer disc
        AddSelectObject(0);
        AddSelectObject(1);
        AddEllipse(10, 10, 230, 230);

        // Crosshairs
        AddSelectObject(4);
        AddLine(24, 120, 216, 120);
        AddLine(120, 24, 120, 216);
        AddEllipse(44, 44, 196, 196);

        // 8-vertex architectural star polygon
        AddSelectObject(2);
        AddSelectObject(1);
        AddPolygon(
        [
            (120, 26),
            (142, 98),
            (214, 120),
            (142, 142),
            (120, 214),
            (98, 142),
            (26, 120),
            (98, 98),
        ]);

        // Inner gold jewel core
        AddSelectObject(3);
        AddEllipse(100, 100, 140, 140);

        // META_EOF
        byte[] eof = new byte[6];
        BinaryPrimitives.WriteUInt32LittleEndian(eof.AsSpan(0, 4), 3u);
        records.Add(eof);

        uint totalRecordWords = 9;
        uint maxRecordWords = 9;
        for (int i = 0; i < records.Count; i++)
        {
            uint words = (uint)(records[i].Length / 2);
            totalRecordWords += words;
            if (words > maxRecordWords)
            {
                maxRecordWords = words;
            }
        }

        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);

        // 22-byte Aldus Placeable WMF header
        Span<byte> aldus = stackalloc byte[22];
        aldus.Clear();
        BinaryPrimitives.WriteUInt32LittleEndian(aldus[..4], 0x9AC6CDD7u);
        BinaryPrimitives.WriteInt16LittleEndian(aldus.Slice(6, 2), 0);
        BinaryPrimitives.WriteInt16LittleEndian(aldus.Slice(8, 2), 0);
        BinaryPrimitives.WriteInt16LittleEndian(aldus.Slice(10, 2), extent);
        BinaryPrimitives.WriteInt16LittleEndian(aldus.Slice(12, 2), extent);
        BinaryPrimitives.WriteUInt16LittleEndian(aldus.Slice(14, 2), 96);
        ushort checksum = 0;
        for (int i = 0; i < 10; i++)
        {
            checksum ^= BinaryPrimitives.ReadUInt16LittleEndian(aldus.Slice(i * 2, 2));
        }

        BinaryPrimitives.WriteUInt16LittleEndian(aldus.Slice(20, 2), checksum);
        bw.Write(aldus);

        // 18-byte Standard WMF Header
        bw.Write((ushort)1);
        bw.Write((ushort)9);
        bw.Write((ushort)0x0300);
        bw.Write(totalRecordWords);
        bw.Write((ushort)8);
        bw.Write(maxRecordWords);
        bw.Write((ushort)0);

        for (int i = 0; i < records.Count; i++)
        {
            bw.Write(records[i]);
        }

        return ms.ToArray();
    }
}
