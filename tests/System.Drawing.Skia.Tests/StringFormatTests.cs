using System.ComponentModel;
using System.Drawing.Text;
using Xunit;

namespace System.Drawing.Skia.Tests;

public sealed class StringFormatTests
{
    [Fact]
    public void Constructors_SetExpectedDefaultsAndOptions()
    {
        using var def = new StringFormat();
        Assert.Equal(StringAlignment.Near, def.Alignment);
        Assert.Equal(StringAlignment.Near, def.LineAlignment);
        Assert.Equal((StringFormatFlags)0, def.FormatFlags);
        Assert.Equal(StringTrimming.Character, def.Trimming);
        Assert.Equal(HotkeyPrefix.None, def.HotkeyPrefix);
        Assert.Equal(0, def.DigitSubstitutionLanguage);
        Assert.Equal(StringDigitSubstitute.User, def.DigitSubstitutionMethod);
        Assert.False(def.IsGenericTypographic);

        using var withFlags = new StringFormat(StringFormatFlags.NoWrap | StringFormatFlags.NoClip);
        Assert.Equal(StringFormatFlags.NoWrap | StringFormatFlags.NoClip, withFlags.FormatFlags);

        using var withLang = new StringFormat(StringFormatFlags.DirectionRightToLeft, 0x0401);
        Assert.Equal(StringFormatFlags.DirectionRightToLeft, withLang.FormatFlags);
        Assert.Equal(0x0401, withLang.DigitSubstitutionLanguage);
    }

    [Fact]
    public void CopyConstructorAndClone_DeepCopyAllSettings()
    {
        using var src = new StringFormat
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Far,
            FormatFlags = StringFormatFlags.DirectionVertical | StringFormatFlags.LineLimit,
            Trimming = StringTrimming.EllipsisWord,
            HotkeyPrefix = HotkeyPrefix.Show,
        };
        src.SetDigitSubstitution(0x0401, StringDigitSubstitute.National);
        src.SetTabStops(10f, [40f, 80f]);
        src.SetMeasurableCharacterRanges([new CharacterRange(0, 3), new CharacterRange(4, 2)]);

        using var copy = new StringFormat(src);
        using var cloned = (StringFormat)src.Clone();

        Assert.Equal(src.Alignment, copy.Alignment);
        Assert.Equal(src.LineAlignment, copy.LineAlignment);
        Assert.Equal(src.FormatFlags, copy.FormatFlags);
        Assert.Equal(src.Trimming, copy.Trimming);
        Assert.Equal(src.HotkeyPrefix, copy.HotkeyPrefix);
        Assert.Equal(src.DigitSubstitutionLanguage, copy.DigitSubstitutionLanguage);
        Assert.Equal(src.DigitSubstitutionMethod, copy.DigitSubstitutionMethod);

        float[] copyTabs = copy.GetTabStops(out float copyFirst);
        Assert.Equal(10f, copyFirst);
        Assert.Equal([40f, 80f], copyTabs);

        // Mutating original does not affect clone.
        src.SetTabStops(0f, [12f]);
        float[] clonedTabs = cloned.GetTabStops(out float clonedFirst);
        Assert.Equal(10f, clonedFirst);
        Assert.Equal([40f, 80f], clonedTabs);

        CharacterRange[]? copyRanges = copy.GetMeasurableCharacterRangesInternal();
        Assert.NotNull(copyRanges);
        Assert.Equal(2, copyRanges.Length);

        Assert.Throws<ArgumentNullException>(() => new StringFormat(null!));
    }

    [Fact]
    public void Properties_InvalidEnumValues_ThrowInvalidEnumArgumentException()
    {
        using var sf = new StringFormat();

        Assert.Throws<InvalidEnumArgumentException>(() => sf.Alignment = (StringAlignment)(-1));
        Assert.Throws<InvalidEnumArgumentException>(() => sf.Alignment = (StringAlignment)99);
        Assert.Throws<InvalidEnumArgumentException>(() => sf.LineAlignment = (StringAlignment)(-1));
        Assert.Throws<InvalidEnumArgumentException>(() => sf.LineAlignment = (StringAlignment)99);
        Assert.Throws<InvalidEnumArgumentException>(() => sf.Trimming = (StringTrimming)(-1));
        Assert.Throws<InvalidEnumArgumentException>(() => sf.Trimming = (StringTrimming)99);
        Assert.Throws<InvalidEnumArgumentException>(() => sf.HotkeyPrefix = (HotkeyPrefix)(-1));
        Assert.Throws<InvalidEnumArgumentException>(() => sf.HotkeyPrefix = (HotkeyPrefix)99);
    }

    [Fact]
    public void TabStopsAndMeasurableRanges_ValidateArgumentsAndDefensiveCopy()
    {
        using var sf = new StringFormat();
        float[] initialTabs = sf.GetTabStops(out float initialOffset);
        Assert.Empty(initialTabs);
        Assert.Equal(0f, initialOffset);

        Assert.Throws<ArgumentNullException>(() => sf.SetTabStops(0f, null!));
        Assert.Throws<ArgumentException>(() => sf.SetTabStops(-1f, [20f]));
        Assert.Throws<ArgumentNullException>(() => sf.SetMeasurableCharacterRanges(null!));

        float[] input = [25f, 50f];
        sf.SetTabStops(5f, input);
        input[0] = 999f;

        float[] fetched = sf.GetTabStops(out float offset);
        Assert.Equal(5f, offset);
        Assert.Equal([25f, 50f], fetched);
    }

    [Fact]
    public void GenericDefaultAndGenericTypographic_HaveExpectedProperties()
    {
        using StringFormat genericDefault = StringFormat.GenericDefault;
        using StringFormat genericTypo = StringFormat.GenericTypographic;

        Assert.False(genericDefault.IsGenericTypographic);
        Assert.Equal(StringTrimming.Character, genericDefault.Trimming);
        Assert.Equal((StringFormatFlags)0, genericDefault.FormatFlags);

        Assert.True(genericTypo.IsGenericTypographic);
        Assert.Equal(StringTrimming.None, genericTypo.Trimming);
        Assert.True(genericTypo.FormatFlags.HasFlag(StringFormatFlags.FitBlackBox));
        Assert.True(genericTypo.FormatFlags.HasFlag(StringFormatFlags.LineLimit));
        Assert.True(genericTypo.FormatFlags.HasFlag(StringFormatFlags.NoClip));

        string str = genericTypo.ToString();
        Assert.Contains("StringFormat", str);
        Assert.Contains("FormatFlags=", str);

        Assert.False(genericTypo.IsDisposed);
        genericTypo.Dispose();
        Assert.True(genericTypo.IsDisposed);
    }
}
