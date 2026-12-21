using System.Drawing;
using WeatherDashboard.Core;

namespace WeatherDashboard.Renderer;

internal sealed class WeatherThemePalette
{
    public Color SkyTop { get; init; }
    public Color SkyMid { get; init; }
    public Color SkyBottom { get; init; }
    public Color CardTop { get; init; }
    public Color CardBottom { get; init; }
    public Color CardBorder { get; init; }
    public Color CardHighlight { get; init; }
    public Color TextPrimary { get; init; }
    public Color TextSecondary { get; init; }
    public Color TextMuted { get; init; }
    public Color AccentPrimary { get; init; }
    public Color AccentSecondary { get; init; }
    public Color WarmColor { get; init; }
    public Color CoolColor { get; init; }
    public Color RainColor { get; init; }
    public Color PillBg { get; init; }
    public Color PillHoverBg { get; init; }
    public Color PillActiveBg { get; init; }

    public static WeatherThemePalette ForCondition(WeatherConditionKind kind, bool isDay)
    {
        if (!isDay)
        {
            return new WeatherThemePalette
            {
                SkyTop = Color.FromArgb(255, 8, 13, 30),
                SkyMid = Color.FromArgb(255, 15, 25, 54),
                SkyBottom = Color.FromArgb(255, 24, 38, 74),
                CardTop = Color.FromArgb(148, 22, 34, 62),
                CardBottom = Color.FromArgb(175, 14, 22, 44),
                CardBorder = Color.FromArgb(65, 148, 163, 184),
                CardHighlight = Color.FromArgb(45, 255, 255, 255),
                TextPrimary = Color.FromArgb(255, 248, 250, 252),
                TextSecondary = Color.FromArgb(255, 196, 210, 232),
                TextMuted = Color.FromArgb(255, 134, 154, 184),
                AccentPrimary = Color.FromArgb(255, 99, 179, 255),
                AccentSecondary = Color.FromArgb(255, 129, 140, 248),
                WarmColor = Color.FromArgb(255, 251, 191, 36),
                CoolColor = Color.FromArgb(255, 56, 189, 248),
                RainColor = Color.FromArgb(255, 96, 165, 250),
                PillBg = Color.FromArgb(120, 30, 41, 69),
                PillHoverBg = Color.FromArgb(175, 51, 65, 105),
                PillActiveBg = Color.FromArgb(235, 79, 70, 229),
            };
        }

        return kind switch
        {
            WeatherConditionKind.Clear => new WeatherThemePalette
            {
                SkyTop = Color.FromArgb(255, 15, 58, 118),
                SkyMid = Color.FromArgb(255, 24, 88, 156),
                SkyBottom = Color.FromArgb(255, 36, 118, 184),
                CardTop = Color.FromArgb(135, 15, 42, 82),
                CardBottom = Color.FromArgb(165, 12, 32, 66),
                CardBorder = Color.FromArgb(72, 186, 230, 253),
                CardHighlight = Color.FromArgb(52, 255, 255, 255),
                TextPrimary = Color.FromArgb(255, 248, 250, 252),
                TextSecondary = Color.FromArgb(255, 214, 234, 252),
                TextMuted = Color.FromArgb(255, 156, 194, 226),
                AccentPrimary = Color.FromArgb(255, 251, 191, 36),
                AccentSecondary = Color.FromArgb(255, 56, 189, 248),
                WarmColor = Color.FromArgb(255, 251, 146, 60),
                CoolColor = Color.FromArgb(255, 56, 189, 248),
                RainColor = Color.FromArgb(255, 125, 211, 252),
                PillBg = Color.FromArgb(120, 14, 42, 82),
                PillHoverBg = Color.FromArgb(180, 24, 68, 124),
                PillActiveBg = Color.FromArgb(240, 14, 165, 233),
            },
            WeatherConditionKind.Rain or WeatherConditionKind.Drizzle or WeatherConditionKind.Showers => new WeatherThemePalette
            {
                SkyTop = Color.FromArgb(255, 20, 32, 52),
                SkyMid = Color.FromArgb(255, 32, 49, 76),
                SkyBottom = Color.FromArgb(255, 46, 68, 98),
                CardTop = Color.FromArgb(148, 24, 38, 60),
                CardBottom = Color.FromArgb(175, 16, 26, 44),
                CardBorder = Color.FromArgb(70, 148, 178, 212),
                CardHighlight = Color.FromArgb(45, 255, 255, 255),
                TextPrimary = Color.FromArgb(255, 248, 250, 252),
                TextSecondary = Color.FromArgb(255, 203, 218, 235),
                TextMuted = Color.FromArgb(255, 145, 166, 192),
                AccentPrimary = Color.FromArgb(255, 56, 189, 248),
                AccentSecondary = Color.FromArgb(255, 99, 102, 241),
                WarmColor = Color.FromArgb(255, 251, 191, 36),
                CoolColor = Color.FromArgb(255, 56, 189, 248),
                RainColor = Color.FromArgb(255, 96, 165, 250),
                PillBg = Color.FromArgb(125, 26, 40, 64),
                PillHoverBg = Color.FromArgb(180, 44, 66, 98),
                PillActiveBg = Color.FromArgb(235, 37, 99, 235),
            },
            WeatherConditionKind.Thunderstorm => new WeatherThemePalette
            {
                SkyTop = Color.FromArgb(255, 18, 16, 42),
                SkyMid = Color.FromArgb(255, 34, 28, 68),
                SkyBottom = Color.FromArgb(255, 48, 42, 86),
                CardTop = Color.FromArgb(150, 30, 26, 58),
                CardBottom = Color.FromArgb(180, 18, 16, 40),
                CardBorder = Color.FromArgb(72, 167, 139, 250),
                CardHighlight = Color.FromArgb(45, 255, 255, 255),
                TextPrimary = Color.FromArgb(255, 248, 250, 252),
                TextSecondary = Color.FromArgb(255, 212, 206, 242),
                TextMuted = Color.FromArgb(255, 154, 146, 196),
                AccentPrimary = Color.FromArgb(255, 250, 204, 21),
                AccentSecondary = Color.FromArgb(255, 167, 139, 250),
                WarmColor = Color.FromArgb(255, 250, 204, 21),
                CoolColor = Color.FromArgb(255, 96, 165, 250),
                RainColor = Color.FromArgb(255, 129, 140, 248),
                PillBg = Color.FromArgb(125, 34, 28, 66),
                PillHoverBg = Color.FromArgb(180, 56, 46, 102),
                PillActiveBg = Color.FromArgb(235, 124, 58, 237),
            },
            WeatherConditionKind.Snow => new WeatherThemePalette
            {
                SkyTop = Color.FromArgb(255, 26, 50, 82),
                SkyMid = Color.FromArgb(255, 44, 76, 114),
                SkyBottom = Color.FromArgb(255, 68, 106, 144),
                CardTop = Color.FromArgb(145, 26, 48, 78),
                CardBottom = Color.FromArgb(172, 18, 34, 58),
                CardBorder = Color.FromArgb(80, 224, 242, 254),
                CardHighlight = Color.FromArgb(55, 255, 255, 255),
                TextPrimary = Color.FromArgb(255, 248, 250, 252),
                TextSecondary = Color.FromArgb(255, 219, 234, 254),
                TextMuted = Color.FromArgb(255, 165, 196, 226),
                AccentPrimary = Color.FromArgb(255, 186, 230, 253),
                AccentSecondary = Color.FromArgb(255, 56, 189, 248),
                WarmColor = Color.FromArgb(255, 251, 191, 36),
                CoolColor = Color.FromArgb(255, 125, 211, 252),
                RainColor = Color.FromArgb(255, 186, 230, 253),
                PillBg = Color.FromArgb(125, 28, 52, 84),
                PillHoverBg = Color.FromArgb(180, 48, 82, 122),
                PillActiveBg = Color.FromArgb(235, 14, 165, 233),
            },
            _ => new WeatherThemePalette // PartlyCloudy, Overcast, Fog
            {
                SkyTop = Color.FromArgb(255, 18, 42, 78),
                SkyMid = Color.FromArgb(255, 30, 62, 104),
                SkyBottom = Color.FromArgb(255, 46, 82, 124),
                CardTop = Color.FromArgb(142, 22, 42, 74),
                CardBottom = Color.FromArgb(172, 15, 30, 56),
                CardBorder = Color.FromArgb(68, 164, 196, 228),
                CardHighlight = Color.FromArgb(48, 255, 255, 255),
                TextPrimary = Color.FromArgb(255, 248, 250, 252),
                TextSecondary = Color.FromArgb(255, 208, 224, 244),
                TextMuted = Color.FromArgb(255, 148, 174, 204),
                AccentPrimary = Color.FromArgb(255, 56, 189, 248),
                AccentSecondary = Color.FromArgb(255, 129, 140, 248),
                WarmColor = Color.FromArgb(255, 251, 191, 36),
                CoolColor = Color.FromArgb(255, 56, 189, 248),
                RainColor = Color.FromArgb(255, 96, 165, 250),
                PillBg = Color.FromArgb(122, 24, 44, 76),
                PillHoverBg = Color.FromArgb(180, 40, 68, 108),
                PillActiveBg = Color.FromArgb(235, 79, 70, 229),
            },
        };
    }
}
