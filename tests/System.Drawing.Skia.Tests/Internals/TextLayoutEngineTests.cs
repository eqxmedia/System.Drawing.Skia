using System.Drawing.Drawing2D;
using System.Drawing.Internals;
using System.Drawing.Text;
using Xunit;

namespace System.Drawing.Skia.Tests.Internals;

public sealed class TextLayoutEngineTests
{
    private const string DefaultFamily = "DejaVu Sans";
    private const string SampleParagraph = "The quick brown fox jumps over the lazy dog and runs away quickly.";

    [Fact]
    public void Layout_EmptyText_ReturnsEmptyResult()
    {
        using var font = new Font(DefaultFamily, 12f);
        TextLayoutEngine.LayoutResult result = TextLayoutEngine.Layout(ReadOnlySpan<char>.Empty, font, new SizeF(200f, 100f), null);

        Assert.Empty(result.Lines);
        Assert.Equal(SizeF.Empty, result.MeasuredSize);
        Assert.Equal(0, result.CharactersFitted);
        Assert.Equal(0, result.LinesFilled);
    }

    [Fact]
    public void MeasureString_AllGraphicsOverloads_ReturnConsistentPositiveSizes()
    {
        using var bmp = new Bitmap(200, 100);
        using Graphics g = Graphics.FromImage(bmp);
        using var font = new Font(DefaultFamily, 12f);
        using var sf = new StringFormat();
        const string text = "Hello World";

        SizeF s1 = g.MeasureString(text, font);
        SizeF s2 = g.MeasureString(text.AsSpan(), font);
        SizeF s3 = g.MeasureString(text, font, 150);
        SizeF s4 = g.MeasureString(text.AsSpan(), font, 150);
        SizeF s5 = g.MeasureString(text, font, new SizeF(150f, 100f));
        SizeF s6 = g.MeasureString(text.AsSpan(), font, new SizeF(150f, 100f));
        SizeF s7 = g.MeasureString(text, font, new PointF(5f, 5f), sf);
        SizeF s8 = g.MeasureString(text.AsSpan(), font, new PointF(5f, 5f), sf);
        SizeF s9 = g.MeasureString(text, font, 150, sf);
        SizeF s10 = g.MeasureString(text.AsSpan(), font, 150, sf);
        SizeF s11 = g.MeasureString(text, font, new SizeF(150f, 100f), sf);
        SizeF s12 = g.MeasureString(text.AsSpan(), font, new SizeF(150f, 100f), sf);
        SizeF s13 = g.MeasureString(text, font, new SizeF(150f, 100f), sf, out int chars1, out int lines1);
        SizeF s14 = g.MeasureString(text.AsSpan(), font, new SizeF(150f, 100f), sf, out int chars2, out int lines2);
        SizeF s15 = g.MeasureStringInternal(text.AsSpan(), font, new RectangleF(0f, 0f, 150f, 100f), sf, out int chars3, out int lines3);

        Assert.True(s1.Width > 0f && s1.Height > 0f);
        Assert.Equal(s1, s2);
        Assert.Equal(s3, s4);
        Assert.Equal(s5, s6);
        Assert.Equal(s7, s8);
        Assert.Equal(s9, s10);
        Assert.Equal(s11, s12);
        Assert.Equal(s13, s14);
        Assert.Equal(s13, s15);
        Assert.Equal(text.Length, chars1);
        Assert.Equal(chars1, chars2);
        Assert.Equal(chars1, chars3);
        Assert.Equal(1, lines1);
        Assert.Equal(1, lines2);
        Assert.Equal(1, lines3);

        SizeF empty = g.MeasureString(string.Empty, font, new SizeF(100f, 100f), sf, out int emptyChars, out int emptyLines);
        Assert.Equal(SizeF.Empty, empty);
        Assert.Equal(0, emptyChars);
        Assert.Equal(0, emptyLines);
    }

    [Fact]
    public void Layout_WrappingHyphensLineBreaksAndFlags_ProduceExpectedLineCounts()
    {
        using var font = new Font(DefaultFamily, 12f);

        // Word wrapping within narrow width.
        TextLayoutEngine.LayoutResult wrapped = TextLayoutEngine.Layout(SampleParagraph, font, new SizeF(120f, 400f), null);
        Assert.True(wrapped.LinesFilled > 2);
        Assert.Equal(SampleParagraph.Length, wrapped.CharactersFitted);

        // NoWrap keeps single line.
        using var noWrapFmt = new StringFormat(StringFormatFlags.NoWrap);
        TextLayoutEngine.LayoutResult noWrap = TextLayoutEngine.Layout(SampleParagraph, font, new SizeF(120f, 400f), noWrapFmt);
        Assert.Equal(1, noWrap.LinesFilled);

        // LineLimit restricts lines strictly to those fitting within height.
        float lineH = font.GetHeight();
        using var lineLimitFmt = new StringFormat(StringFormatFlags.LineLimit);
        TextLayoutEngine.LayoutResult limited = TextLayoutEngine.Layout(SampleParagraph, font, new SizeF(120f, lineH * 1.5f), lineLimitFmt);
        Assert.Equal(1, limited.LinesFilled);
        Assert.True(limited.CharactersFitted < SampleParagraph.Length);

        // Explicit CRLF, LF, CR, and empty lines.
        const string multiPara = "Line1\r\n\r\nLine3\nLine4\rLine5";
        TextLayoutEngine.LayoutResult paras = TextLayoutEngine.Layout(multiPara, font, new SizeF(300f, 300f), null);
        Assert.Equal(5, paras.LinesFilled);
        Assert.Equal(string.Empty, paras.Lines[1].Text);

        // Hyphen break and prohibited space break before punctuation.
        const string hyphenAndPunct = "super-long-hyphenated-word hello , world !";
        TextLayoutEngine.LayoutResult hp = TextLayoutEngine.Layout(hyphenAndPunct, font, new SizeF(85f, 300f), null);
        Assert.True(hp.LinesFilled >= 2);

        // Very long unbroken token wraps by character.
        const string unbroken = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
        TextLayoutEngine.LayoutResult charWrap = TextLayoutEngine.Layout(unbroken, font, new SizeF(60f, 300f), null);
        Assert.True(charWrap.LinesFilled >= 2);

        // MeasureTrailingSpaces increases measured width.
        using var trailingFmt = new StringFormat(StringFormatFlags.MeasureTrailingSpaces);
        TextLayoutEngine.LayoutResult withoutTrailing = TextLayoutEngine.Layout("Hello     ", font, SizeF.Empty, null);
        TextLayoutEngine.LayoutResult withTrailing = TextLayoutEngine.Layout("Hello     ", font, SizeF.Empty, trailingFmt);
        Assert.True(withTrailing.MeasuredSize.Width > withoutTrailing.MeasuredSize.Width);

        // GenericTypographic has zero horizontal inset.
        using StringFormat typo = StringFormat.GenericTypographic;
        TextLayoutEngine.LayoutResult typoRes = TextLayoutEngine.Layout("Hello", font, SizeF.Empty, typo);
        Assert.Equal(0f, typoRes.HorizontalInset);
        Assert.Equal(0f, typoRes.VerticalPad);
    }

    [Theory]
    [InlineData(StringTrimming.None)]
    [InlineData(StringTrimming.Character)]
    [InlineData(StringTrimming.Word)]
    [InlineData(StringTrimming.EllipsisCharacter)]
    [InlineData(StringTrimming.EllipsisWord)]
    [InlineData(StringTrimming.EllipsisPath)]
    public void Layout_AllStringTrimmingModes_ProduceValidTrimmedLines(StringTrimming trimming)
    {
        using var font = new Font(DefaultFamily, 12f);
        using var sf = new StringFormat(StringFormatFlags.NoWrap) { Trimming = trimming };
        const string pathText = @"C:\Users\Developer\Projects\System.Drawing.Skia\Typography.cs";

        TextLayoutEngine.LayoutResult res = TextLayoutEngine.Layout(pathText, font, new SizeF(140f, 40f), sf);
        Assert.Equal(1, res.LinesFilled);
        Assert.True(res.Lines[0].Text.Length > 0);

        if (trimming is StringTrimming.EllipsisCharacter or StringTrimming.EllipsisWord or StringTrimming.EllipsisPath)
        {
            Assert.True(res.Lines[0].IsEllipsisTrimmed);
            Assert.True(res.Lines[0].Text.Contains('\u2026') || res.Lines[0].Text.Contains("..."));
        }

        // Also test EllipsisPath without any directory separator and vertical truncation ellipsis.
        if (trimming == StringTrimming.EllipsisPath)
        {
            TextLayoutEngine.LayoutResult noSep = TextLayoutEngine.Layout("LongIdentifierWithoutAnyPathSeparatorsAtAll", font, new SizeF(110f, 40f), sf);
            Assert.Equal(1, noSep.LinesFilled);
            Assert.True(noSep.Lines[0].IsEllipsisTrimmed);
        }

        // Multi-line vertical truncation with ellipsis.
        using var wrapSf = new StringFormat(StringFormatFlags.LineLimit) { Trimming = trimming };
        TextLayoutEngine.LayoutResult trunc = TextLayoutEngine.Layout(SampleParagraph, font, new SizeF(110f, font.GetHeight() * 1.4f), wrapSf);
        Assert.Equal(1, trunc.LinesFilled);
    }

    [Fact]
    public void LayoutAndDraw_HotkeyPrefixDisplayFormatControlAndDigitSubstitution_WorkCorrectly()
    {
        using var font = new Font(DefaultFamily, 12f);

        // HotkeyPrefix.Show extracts hotkey flags, collapses && to &, handles trailing & and &\n.
        using var showSf = new StringFormat { HotkeyPrefix = HotkeyPrefix.Show };
        TextLayoutEngine.LayoutResult showRes = TextLayoutEngine.Layout("&File && &Edit\nNext&\nEnd&", font, SizeF.Empty, showSf);
        Assert.Equal(3, showRes.LinesFilled);
        Assert.Equal("File & Edit", showRes.Lines[0].Text);
        Assert.NotNull(showRes.Lines[0].HotkeyFlags);
        Assert.True(showRes.Lines[0].HotkeyFlags![0]);

        // HotkeyPrefix.Hide strips single & without setting HotkeyFlags.
        using var hideSf = new StringFormat { HotkeyPrefix = HotkeyPrefix.Hide };
        TextLayoutEngine.LayoutResult hideRes = TextLayoutEngine.Layout("&Open && &Save", font, SizeF.Empty, hideSf);
        Assert.Equal("Open & Save", hideRes.Lines[0].Text);
        Assert.Null(hideRes.Lines[0].HotkeyFlags);

        // DisplayFormatControl shows visible glyphs vs strips them when disabled.
        const string withCtrl = "A\u200EB\u200FC";
        using var showCtrl = new StringFormat(StringFormatFlags.DisplayFormatControl);
        TextLayoutEngine.LayoutResult shownCtrlRes = TextLayoutEngine.Layout(withCtrl, font, SizeF.Empty, showCtrl);
        TextLayoutEngine.LayoutResult hiddenCtrlRes = TextLayoutEngine.Layout(withCtrl, font, SizeF.Empty, null);
        Assert.Equal(5, shownCtrlRes.Lines[0].Text.Length);
        Assert.Equal("ABC", hiddenCtrlRes.Lines[0].Text);

        // National digit substitution (Arabic) including after hotkey prefix.
        using var digitSf = new StringFormat { HotkeyPrefix = HotkeyPrefix.Show };
        digitSf.SetDigitSubstitution(0x0401, StringDigitSubstitute.National);
        TextLayoutEngine.LayoutResult digitRes = TextLayoutEngine.Layout("&1 Order 42", font, SizeF.Empty, digitSf);
        Assert.Contains('\u0661', digitRes.Lines[0].Text);
        Assert.Contains('\u0664', digitRes.Lines[0].Text);
        Assert.Contains('\u0662', digitRes.Lines[0].Text);

        // Draw hotkey underlined text onto a bitmap.
        using var bmp = new Bitmap(200, 60);
        using Graphics g = Graphics.FromImage(bmp);
        g.Clear(Color.White);
        g.DrawString("&File && &Edit", font, Brushes.Black, new RectangleF(4f, 4f, 190f, 50f), showSf);
        Assert.True(CountNonColorPixels(bmp, Color.White) > 0);
    }

    [Fact]
    public void LayoutAndDraw_CustomTabStopsAndDefaultTabs_AdvanceCursor()
    {
        using var font = new Font(DefaultFamily, 12f);
        const string tabbed = "Col1\tCol2\tCol3\tCol4";

        using var defaultSf = new StringFormat();
        TextLayoutEngine.LayoutResult defaultTabs = TextLayoutEngine.Layout(tabbed, font, SizeF.Empty, defaultSf);

        using var customSf = new StringFormat();
        customSf.SetTabStops(15f, [60f, 80f]);
        TextLayoutEngine.LayoutResult customTabs = TextLayoutEngine.Layout(tabbed, font, SizeF.Empty, customSf);

        Assert.True(defaultTabs.MeasuredSize.Width > 0f);
        Assert.True(customTabs.MeasuredSize.Width > 0f);
        Assert.NotEqual(defaultTabs.MeasuredSize.Width, customTabs.MeasuredSize.Width);

        using var bmp = new Bitmap(350, 60);
        using Graphics g = Graphics.FromImage(bmp);
        g.Clear(Color.White);
        g.DrawString(tabbed, font, Brushes.Black, new RectangleF(4f, 4f, 340f, 50f), customSf);
        Assert.True(CountNonColorPixels(bmp, Color.White) > 0);
    }

    [Fact]
    public void LayoutAndDraw_RtlAndBidiAndVertical_ReorderAndRender()
    {
        using var font = new Font(DefaultFamily, 12f);
        const string bidiText = "\u05E9\u05DC\u05D5\u05DD (Hello 123) \u05E2\u05D5\u05DC\u05DD   ";

        using var rtlSf = new StringFormat(StringFormatFlags.DirectionRightToLeft);
        TextLayoutEngine.LayoutResult rtlRes = TextLayoutEngine.Layout(bidiText, font, new SizeF(250f, 100f), rtlSf);
        Assert.True(rtlRes.IsRtl);
        Assert.True(rtlRes.LinesFilled >= 1);

        // Single mirrored bracket in RTL context.
        TextLayoutEngine.LayoutResult singleBracket = TextLayoutEngine.Layout("(", font, new SizeF(100f, 50f), rtlSf);
        Assert.Equal(")", singleBracket.Lines[0].Text);

        // Vertical LTR and Vertical RTL.
        using var vertLtrSf = new StringFormat(StringFormatFlags.DirectionVertical);
        using var vertRtlSf = new StringFormat(StringFormatFlags.DirectionVertical | StringFormatFlags.DirectionRightToLeft);
        TextLayoutEngine.LayoutResult vertLtr = TextLayoutEngine.Layout("Line A\nLine B", font, new SizeF(120f, 200f), vertLtrSf);
        TextLayoutEngine.LayoutResult vertRtl = TextLayoutEngine.Layout("Line A\nLine B", font, new SizeF(120f, 200f), vertRtlSf);

        Assert.True(vertLtr.IsVertical);
        Assert.Equal(2, vertLtr.LinesFilled);
        Assert.True(vertRtl.IsVertical);
        Assert.True(vertRtl.IsRtl);
        Assert.Equal(2, vertRtl.LinesFilled);

        using var bmp = new Bitmap(260, 220);
        using Graphics g = Graphics.FromImage(bmp);
        g.Clear(Color.White);
        g.DrawString(bidiText, font, Brushes.Black, new RectangleF(10f, 10f, 240f, 40f), rtlSf);
        g.DrawString("Vert1\nVert2", font, Brushes.Navy, new RectangleF(10f, 60f, 100f, 140f), vertLtrSf);
        g.DrawString("VertR1\nVertR2", font, Brushes.DarkGreen, new RectangleF(120f, 60f, 100f, 140f), vertRtlSf);
        Assert.True(CountNonColorPixels(bmp, Color.White) > 0);
    }

    [Theory]
    [InlineData(TextRenderingHint.SystemDefault)]
    [InlineData(TextRenderingHint.ClearTypeGridFit)]
    [InlineData(TextRenderingHint.AntiAlias)]
    [InlineData(TextRenderingHint.AntiAliasGridFit)]
    [InlineData(TextRenderingHint.SingleBitPerPixel)]
    [InlineData(TextRenderingHint.SingleBitPerPixelGridFit)]
    public void DrawString_AllTextRenderingHints_RenderVisiblePixels(TextRenderingHint hint)
    {
        using var bmp = new Bitmap(220, 60);
        using Graphics g = Graphics.FromImage(bmp);
        g.Clear(Color.White);
        g.TextRenderingHint = hint;

        using var font = new Font(DefaultFamily, 12.5f, FontStyle.Regular);
        g.DrawString("Render Hint Test 123", font, Brushes.Black, 8f, 10f);

        Assert.True(CountNonColorPixels(bmp, Color.White) > 0);
    }

    [Fact]
    public void DrawString_StylesBrushesAlignmentsTransformsAndLongText_RenderSuccessfully()
    {
        using var bmp = new Bitmap(320, 260);
        using Graphics g = Graphics.FromImage(bmp);
        g.Clear(Color.White);

        // Bold, Italic, Underline, Strikeout with SolidBrush, LinearGradientBrush, HatchBrush.
        using var styledFont = new Font(DefaultFamily, 13f, FontStyle.Bold | FontStyle.Italic | FontStyle.Underline | FontStyle.Strikeout);
        using var monoFont = new Font(FontFamily.GenericMonospace, 11f, FontStyle.Regular);
        using var gradBrush = new LinearGradientBrush(new RectangleF(0f, 0f, 200f, 40f), Color.Red, Color.Blue, 0f);
        using var hatchBrush = new HatchBrush(HatchStyle.Cross, Color.DarkGreen, Color.LightYellow);

        g.DrawString("Solid Styled", styledFont, Brushes.Black, new PointF(5f, 5f));
        g.DrawString("Gradient Text".AsSpan(), styledFont, gradBrush, 5f, 30f);
        g.DrawString("Hatch Mono Text", monoFont, hatchBrush, new RectangleF(5f, 55f, 200f, 30f));

        // Center and Far alignments with NoClip.
        using var centerSf = new StringFormat(StringFormatFlags.NoClip)
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Center,
        };
        using var farSf = new StringFormat
        {
            Alignment = StringAlignment.Far,
            LineAlignment = StringAlignment.Far,
        };
        g.DrawString("Centered", monoFont, Brushes.Black, new RectangleF(10f, 90f, 200f, 35f), centerSf);
        g.DrawString("Far Aligned", monoFont, Brushes.Black, new RectangleF(10f, 130f, 200f, 35f), farSf);

        // Long text (> 128 chars) + Greek/Cyrillic + fallback CJK.
        string longLine = new string('a', 140) + " \u041F\u0440\u0438\u0432\u0435\u0442 \u0395\u03BB\u03BB\u03B7\u03BD\u03B9\u03BA\u03AC \u4E2D\u6587";
        g.DrawString(longLine, monoFont, Brushes.Black, new RectangleF(5f, 170f, 310f, 40f));

        // Rotated transform path.
        g.TranslateTransform(260f, 40f);
        g.RotateTransform(25f);
        g.DrawString("Rotated", styledFont, Brushes.Purple, 0f, 0f);
        g.ResetTransform();

        Assert.True(CountNonColorPixels(bmp, Color.White) > 0);
    }

    [Fact]
    public void MeasureCharacterRanges_LtrMultilineRtlVerticalAndTabs_ReturnsNonEmptyRegions()
    {
        using var bmp = new Bitmap(300, 200);
        using Graphics g = Graphics.FromImage(bmp);
        using var font = new Font(DefaultFamily, 12f);

        // Empty text or no ranges returns empty array.
        Assert.Empty(g.MeasureCharacterRanges(string.Empty, font, new RectangleF(0, 0, 100, 100), null));
        Assert.Empty(g.MeasureCharacterRanges("Hello", font, new RectangleF(0, 0, 100, 100), null));

        // LTR multi-range.
        using var sf = new StringFormat();
        sf.SetMeasurableCharacterRanges([new CharacterRange(0, 5), new CharacterRange(6, 5)]);
        Region[] regions = g.MeasureCharacterRanges("Hello World", font, new RectangleF(10f, 10f, 200f, 50f), sf);
        Assert.Equal(2, regions.Length);
        RectangleF b0 = regions[0].GetBounds(g);
        RectangleF b1 = regions[1].GetBounds(g);
        Assert.True(b0.Width > 0f && b0.Height > 0f);
        Assert.True(b1.Width > 0f && b1.Height > 0f);
        Assert.True(b1.Left >= b0.Right - 1f);
        regions[0].Dispose();
        regions[1].Dispose();

        // Tabbed range.
        using var tabSf = new StringFormat();
        tabSf.SetTabStops(0f, [80f]);
        tabSf.SetMeasurableCharacterRanges([new CharacterRange(2, 3)]);
        Region[] tabRegions = g.MeasureCharacterRanges("A\tBCD", font, new RectangleF(0f, 0f, 250f, 40f), tabSf);
        Assert.Single(tabRegions);
        Assert.True(tabRegions[0].GetBounds(g).Left >= 70f);
        tabRegions[0].Dispose();

        // Vertical text range.
        using var vertSf = new StringFormat(StringFormatFlags.DirectionVertical);
        vertSf.SetMeasurableCharacterRanges([new CharacterRange(0, 4)]);
        Region[] vertRegions = g.MeasureCharacterRanges("VertText", font, new RectangleF(0f, 0f, 100f, 200f), vertSf);
        Assert.Single(vertRegions);
        RectangleF vb = vertRegions[0].GetBounds(g);
        Assert.True(vb.Width > 0f && vb.Height > 0f);
        vertRegions[0].Dispose();

        // RTL BiDi range.
        using var rtlSf = new StringFormat(StringFormatFlags.DirectionRightToLeft);
        rtlSf.SetMeasurableCharacterRanges([new CharacterRange(0, 4)]);
        Region[] rtlRegions = g.MeasureCharacterRanges("\u05E9\u05DC\u05D5\u05DD test", font, new RectangleF(0f, 0f, 200f, 50f), rtlSf);
        Assert.Single(rtlRegions);
        Assert.True(rtlRegions[0].GetBounds(g).Width > 0f);
        rtlRegions[0].Dispose();
    }

    [Fact]
    public void AddStringToPath_HorizontalVerticalDecorationsTabsAndHotkeys_GeneratesGeometry()
    {
        using FontFamily family = FontFamily.GenericSansSerif;

        // Horizontal with underline, strikeout, tabs, and multi-line.
        var pts1 = new List<PointF>();
        var types1 = new List<byte>();
        using var sf = new StringFormat();
        sf.SetTabStops(0f, [50f]);
        TextLayoutEngine.AddStringToPath(
            "Hello\tWorld\nSecond Line",
            family,
            FontStyle.Bold | FontStyle.Underline | FontStyle.Strikeout,
            16f,
            new RectangleF(0f, 0f, 200f, 100f),
            sf,
            pts1,
            types1);
        Assert.NotEmpty(pts1);
        Assert.Equal(pts1.Count, types1.Count);

        // Hotkey underline in path.
        var pts2 = new List<PointF>();
        var types2 = new List<byte>();
        using var hotkeySf = new StringFormat { HotkeyPrefix = HotkeyPrefix.Show };
        TextLayoutEngine.AddStringToPath("&Click Me", family, FontStyle.Regular, 14f, new RectangleF(0f, 0f, 150f, 40f), hotkeySf, pts2, types2);
        Assert.NotEmpty(pts2);

        // Vertical path.
        var pts3 = new List<PointF>();
        var types3 = new List<byte>();
        using var vertSf = new StringFormat(StringFormatFlags.DirectionVertical);
        TextLayoutEngine.AddStringToPath("Vertical", family, FontStyle.Underline, 14f, new RectangleF(0f, 0f, 80f, 180f), vertSf, pts3, types3);
        Assert.NotEmpty(pts3);

        // Empty text or non-positive emSize adds nothing.
        var ptsEmpty = new List<PointF>();
        var typesEmpty = new List<byte>();
        TextLayoutEngine.AddStringToPath(string.Empty, family, FontStyle.Regular, 12f, RectangleF.Empty, null, ptsEmpty, typesEmpty);
        TextLayoutEngine.AddStringToPath("abc", family, FontStyle.Regular, 0f, RectangleF.Empty, null, ptsEmpty, typesEmpty);
        Assert.Empty(ptsEmpty);
    }

    [Fact]
    public void Layout_PreprocessTextFormatControlsHotkeysAndDigitSubstitution_AppliesExpectedTransformations()
    {
        using var font = new Font(DefaultFamily, 12f);

        // DisplayFormatControl keeps vs strips Unicode BiDi/format-control characters.
        const string withControls = "A\u200EB\u061CC\u200FD";
        using var stripSf = new StringFormat();
        using var showControlsSf = new StringFormat(StringFormatFlags.DisplayFormatControl);

        TextLayoutEngine.LayoutResult stripped = TextLayoutEngine.Layout(withControls, font, SizeF.Empty, stripSf);
        TextLayoutEngine.LayoutResult shown = TextLayoutEngine.Layout(withControls, font, SizeF.Empty, showControlsSf);

        Assert.Equal("ABCD", stripped.Lines[0].Text);
        Assert.Equal("A\u2192B\u2190C\u2190D", shown.Lines[0].Text);

        // HotkeyPrefix Show/Hide with escaped && and trailing &.
        using var showHotkeySf = new StringFormat { HotkeyPrefix = HotkeyPrefix.Show };
        using var hideHotkeySf = new StringFormat { HotkeyPrefix = HotkeyPrefix.Hide };

        TextLayoutEngine.LayoutResult shownHotkey = TextLayoutEngine.Layout("Save && &Exit&", font, SizeF.Empty, showHotkeySf);
        TextLayoutEngine.LayoutResult hiddenHotkey = TextLayoutEngine.Layout("Save && &Exit&", font, SizeF.Empty, hideHotkeySf);

        Assert.Equal("Save & Exit", shownHotkey.Lines[0].Text);
        Assert.NotNull(shownHotkey.Lines[0].HotkeyFlags);
        Assert.Contains(true, shownHotkey.Lines[0].HotkeyFlags!);
        Assert.Equal("Save & Exit", hiddenHotkey.Lines[0].Text);
        Assert.Null(hiddenHotkey.Lines[0].HotkeyFlags);

        // National Arabic-Indic digit substitution (0x0401 = ar-SA).
        using var digitSf = new StringFormat();
        digitSf.SetDigitSubstitution(0x0401, StringDigitSubstitute.National);
        TextLayoutEngine.LayoutResult substituted = TextLayoutEngine.Layout("Order 12345", font, SizeF.Empty, digitSf);
        Assert.Contains('\u0661', substituted.Lines[0].Text);
        Assert.Contains('\u0665', substituted.Lines[0].Text);
    }

    [Theory]
    [InlineData(StringTrimming.Character)]
    [InlineData(StringTrimming.Word)]
    [InlineData(StringTrimming.EllipsisCharacter)]
    [InlineData(StringTrimming.EllipsisWord)]
    [InlineData(StringTrimming.EllipsisPath)]
    public void Layout_AllTrimmingModesWithTightBoundsAndTrailingSpaces_TrimsPredictably(StringTrimming trimming)
    {
        using var font = new Font(DefaultFamily, 12f);
        const string text = @"C:\Projects\SystemDrawingSkia\src\Internals\TextLayoutEngine.cs   ";

        using var sf = new StringFormat(StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces)
        {
            Trimming = trimming,
        };

        TextLayoutEngine.LayoutResult res = TextLayoutEngine.Layout(text, font, new SizeF(110f, 30f), sf);

        Assert.Single(res.Lines);
        Assert.True(res.Lines[0].Text.Length < text.Length);
        if (trimming is StringTrimming.EllipsisCharacter or StringTrimming.EllipsisWord or StringTrimming.EllipsisPath)
        {
            Assert.True(res.Lines[0].IsEllipsisTrimmed);
            Assert.True(res.Lines[0].Text.Contains("...", StringComparison.Ordinal) || res.Lines[0].Text.Contains('\u2026'));
        }
    }

    [Fact]
    public void MeasureCharacterRanges_MultiLineClippedAndOutOfBoundsRanges_ReturnsExpectedRegionCount()
    {
        using var bmp = new Bitmap(220, 120);
        using Graphics g = Graphics.FromImage(bmp);
        using var font = new Font(DefaultFamily, 12f);

        const string text = "First line of text\nSecond line of text\nThird line of text";
        using var sf = new StringFormat(StringFormatFlags.LineLimit)
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Far,
        };
        sf.SetMeasurableCharacterRanges([
            new CharacterRange(0, 10),
            new CharacterRange(19, 11),
            new CharacterRange(0, 0),
            new CharacterRange(500, 5),
        ]);

        Region[] regions = g.MeasureCharacterRanges(text, font, new RectangleF(10f, 10f, 180f, 80f), sf);
        Assert.Equal(4, regions.Length);
        Assert.True(regions[0].GetBounds(g).Width > 0f);
        Assert.True(regions[1].GetBounds(g).Width > 0f);
        foreach (Region r in regions)
        {
            r.Dispose();
        }
    }

    [Fact]
    public void DrawMeasureAndPath_NonAsciiHybridGridFitModesAndTabbedFallbackRuns_ExecuteAllHybridPaths()
    {
        using var bmp = new Bitmap(360, 140);
        using Graphics g = Graphics.FromImage(bmp);
        g.Clear(Color.White);

        const string nonAsciiSimpleLatin = "Caf\u00E9 na\u00EFve r\u00E9sum\u00E9 \u03A9\u03BC\u03AD\u03B3\u03B1 \u041F\u0440\u0438\u0432\u0435\u0442 \u20AC100";
        const string tabbedFallback = "Head\t\u4E2D\u6587\u6D4B\u8BD5\t\u03A9\u03BC\u03AD\u03B3\u03B1\tTail";

        using var propSmall = new Font(DefaultFamily, 8f, FontStyle.Regular);
        using var propMedium = new Font(DefaultFamily, 11f, FontStyle.Regular);
        using var propLarge = new Font(DefaultFamily, 16f, FontStyle.Regular);
        using var monoFont = new Font(FontFamily.GenericMonospace, 11f, FontStyle.Regular);
        using var tabSf = new StringFormat();
        tabSf.SetTabStops(0f, [70f, 90f]);

        TextRenderingHint[] hints =
        [
            TextRenderingHint.ClearTypeGridFit,
            TextRenderingHint.SingleBitPerPixelGridFit,
            TextRenderingHint.AntiAliasGridFit,
        ];

        foreach (TextRenderingHint hint in hints)
        {
            g.TextRenderingHint = hint;

            SizeF sSmall = g.MeasureString(nonAsciiSimpleLatin, propSmall);
            SizeF sMed = g.MeasureString(nonAsciiSimpleLatin, propMedium);
            SizeF sLarge = g.MeasureString(nonAsciiSimpleLatin, propLarge);
            SizeF sMono = g.MeasureString(nonAsciiSimpleLatin, monoFont);
            SizeF sTab = g.MeasureString(tabbedFallback, propMedium, new PointF(0f, 0f), tabSf);

            Assert.True(sSmall.Width > 0f);
            Assert.True(sMed.Width > sSmall.Width);
            Assert.True(sLarge.Width > sMed.Width);
            Assert.True(sMono.Width > 0f);
            Assert.True(sTab.Width > 0f);

            g.DrawString(nonAsciiSimpleLatin, propSmall, Brushes.Black, 4f, 4f);
            g.DrawString(nonAsciiSimpleLatin, propMedium, Brushes.Black, 4f, 22f);
            g.DrawString(nonAsciiSimpleLatin, propLarge, Brushes.Black, 4f, 44f);
            g.DrawString(nonAsciiSimpleLatin, monoFont, Brushes.Navy, 4f, 72f);
            g.DrawString(tabbedFallback, propMedium, Brushes.DarkGreen, new RectangleF(4f, 96f, 350f, 32f), tabSf);
        }

        Assert.True(CountNonColorPixels(bmp, Color.White) > 0);

        // AddStringToPath with non-ASCII CJK + Latin fallback runs.
        using FontFamily sans = FontFamily.GenericSansSerif;
        var pts = new List<PointF>();
        var types = new List<byte>();
        TextLayoutEngine.AddStringToPath(
            "Hello \u4E2D\u6587 \u03A9\u03BC World",
            sans,
            FontStyle.Regular,
            15f,
            new RectangleF(0f, 0f, 300f, 50f),
            tabSf,
            pts,
            types);
        Assert.NotEmpty(pts);
        Assert.Equal(pts.Count, types.Count);
    }

    private static int CountNonColorPixels(Bitmap bmp, Color baseline)
    {
        int targetArgb = baseline.ToArgb();
        int count = 0;
        for (int y = 0; y < bmp.Height; y++)
        {
            for (int x = 0; x < bmp.Width; x++)
            {
                if (bmp.GetPixel(x, y).ToArgb() != targetArgb)
                {
                    count++;
                }
            }
        }

        return count;
    }
}
