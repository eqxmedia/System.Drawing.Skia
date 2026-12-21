using SkiaSharp;

namespace System.Drawing.Internals;

/// <summary>
/// Shared pure-SkiaSharp helpers for <see cref="System.Drawing.Imaging.Effects.Effect"/> implementations.
/// </summary>
internal static class EffectHelpers
{
    private const float TintChromaScale = 126f / 128f;

    // Effective Gaussian sigma matching GDI+'s Gaussian kernel (sigma = radius / 2 truncated at ±radius).
    private const float GdiBlurSigmaFactor = 0.44f;

    // Rec.709 / sRGB luminance weights used by GDI+ TintEffect.
    private const float LumaR = 0.2125f;
    private const float LumaG = 0.7154f;
    private const float LumaB = 0.0721f;

    private const string TintSksl = """
        uniform float3 uHueDelta;
        uniform float uAmount;

        half4 main(half4 color) {
            float a = float(color.a);
            if (a <= 0.0) {
                return half4(0.0);
            }

            float3 rgb = float3(color.rgb) / a;
            float y = dot(rgb, float3(0.2125, 0.7154, 0.0721));
            float m = max(rgb.r, max(rgb.g, rgb.b));
            float3 target = float3(y) + m * uHueDelta;
            float3 result = clamp(rgb + uAmount * (target - rgb), 0.0, 1.0);
            return half4(result * a, a);
        }
        """;

    private static readonly Lazy<SKRuntimeEffect?> s_tintRuntimeEffect = new(() =>
    {
        var effect = SKRuntimeEffect.CreateColorFilter(TintSksl, out _);
        return effect;
    });

    private static readonly byte[] s_identityLut = CreateIdentityLut();

    internal static byte[] IdentityLut => s_identityLut;

    private static byte[] CreateIdentityLut()
    {
        var lut = new byte[256];
        for (int i = 0; i < 256; i++)
        {
            lut[i] = (byte)i;
        }

        return lut;
    }

    internal static float ComputeBlurSigma(float radius) => radius * GdiBlurSigmaFactor;

    /// <summary>
    /// Computes GDI+'s exact piecewise-linear log2 midtone gamma curve used by LevelsEffect and MidtoneCurveEffect.
    /// </summary>
    internal static double ComputeMidtoneGamma(int midtone)
    {
        if (midtone == 0)
        {
            return 1.0;
        }

        double m = Math.Abs(midtone) / 100.0;
        double p;
        if (m >= 1.0)
        {
            p = 10.0;
        }
        else
        {
            double u = 1.0 - m;
            int k = 0;
            while (u <= 0.5)
            {
                u *= 2.0;
                k++;
            }

            p = Math.Min(10.0, k + 1.0 + (2.0 - u * 2.0));
        }

        return midtone > 0 ? 1.0 / p : p;
    }

    internal static SKColorFilter? CreateTintColorFilter(int hue, int amount)
    {
        if (amount == 0)
        {
            return null;
        }

        SKRuntimeEffect? runtimeEffect = s_tintRuntimeEffect.Value;
        if (runtimeEffect is null)
        {
            return null;
        }

        int normalizedHue = ((hue % 360) + 360) % 360;
        HueToRgb(normalizedHue, out float cr, out float cg, out float cb);
        float yc = LumaR * cr + LumaG * cg + LumaB * cb;

        float dr = (cr - yc) * TintChromaScale;
        float dg = (cg - yc) * TintChromaScale;
        float db = (cb - yc) * TintChromaScale;

        using var uniforms = new SKRuntimeEffectUniforms(runtimeEffect)
        {
            ["uHueDelta"] = new SKPoint3(dr, dg, db),
            ["uAmount"] = amount / 100f,
        };

        return runtimeEffect.ToColorFilter(uniforms);
    }

    private static void HueToRgb(int hue, out float r, out float g, out float b)
    {
        float sector = hue / 60f;
        int i = (int)MathF.Floor(sector) % 6;
        float f = sector - MathF.Floor(sector);
        switch (i)
        {
            case 0: r = 1f; g = f; b = 0f; break;
            case 1: r = 1f - f; g = 1f; b = 0f; break;
            case 2: r = 0f; g = 1f; b = f; break;
            case 3: r = 0f; g = 1f - f; b = 1f; break;
            case 4: r = f; g = 0f; b = 1f; break;
            default: r = 1f; g = 0f; b = 1f - f; break;
        }
    }
}
