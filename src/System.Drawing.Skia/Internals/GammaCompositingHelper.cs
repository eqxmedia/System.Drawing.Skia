using SkiaSharp;

namespace System.Drawing.Internals;

/// <summary>
/// Provides a cached Skia runtime blender that matches GDI+ 2.2 linear-gamma compositing
/// when <see cref="Drawing2D.CompositingQuality.HighQuality"/> or
/// <see cref="Drawing2D.CompositingQuality.GammaCorrected"/> is active.
/// </summary>
internal static class GammaCompositingHelper
{
    // Uses exact-endpoint minimax polynomials in sqrt(x) (decode max error 0.011/255)
    // and sqrt(sqrt(y)) (encode max error 0.32/255) to avoid transcendental log2/exp2 in SIMD.
    private const string GammaSrcOverSksl = """
        half4 main(half4 src, half4 dst) {
            if (src.a <= 0.0) {
                return dst;
            }
            if (src.a >= 0.9999 || dst.a <= 0.0001) {
                return src + dst * (1.0 - src.a);
            }
            float sa = float(src.a);
            float invSa = 1.0 - sa;
            float rcpSa = 1.0 / sa;

            float3 cs = clamp(float3(src.rgb) * rcpSa, 0.0, 1.0);
            float3 scs = sqrt(cs);
            float3 linS = (cs * scs) * (-0.037846 + scs * (0.582946 + scs * (0.548712 - 0.093812 * scs)));

            if (dst.a >= 0.9999) {
                float3 cd = float3(dst.rgb);
                float3 scd = sqrt(cd);
                float3 linD = (cd * scd) * (-0.037846 + scd * (0.582946 + scd * (0.548712 - 0.093812 * scd)));
                float3 lin = max(linS * sa + linD * invSa, 0.0);
                float3 r = sqrt(sqrt(lin));
                float3 srgb = r * (0.052717 + r * (1.144682 + r * (-0.267439 + 0.070040 * r)));
                return half4(half3(srgb), 1.0);
            }

            float da = float(dst.a);
            float outA = sa + da * invSa;
            float3 cd = clamp(float3(dst.rgb) * (1.0 / da), 0.0, 1.0);
            float3 scd = sqrt(cd);
            float3 linD = (cd * scd) * (-0.037846 + scd * (0.582946 + scd * (0.548712 - 0.093812 * scd)));

            float3 lin = max((linS * sa + linD * (da * invSa)) * (1.0 / outA), 0.0);
            float3 r = sqrt(sqrt(lin));
            float3 srgb = r * (0.052717 + r * (1.144682 + r * (-0.267439 + 0.070040 * r)));
            return half4(half3(srgb * outA), half(outA));
        }
        """;

    public static SKBlender? SrcOverBlender { get; } = CreateBlender();

    public static SKPaint? BlitPaint { get; } = SrcOverBlender is { } blender
        ? new SKPaint { Blender = blender }
        : null;

    private static SKBlender? CreateBlender()
    {
        using SKRuntimeEffect? effect = SKRuntimeEffect.CreateBlender(GammaSrcOverSksl, out _);
        return effect?.ToBlender();
    }
}
