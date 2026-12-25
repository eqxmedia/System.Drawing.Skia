using System.Drawing.Imaging;
using SkiaSharp;

namespace System.Drawing.Internals;

internal static class ImageAttributesFilterHelper
{
    private const int MaxRemapBatchSize = 16;

    private const string ColorKeySksl = """
        uniform float3 uLow;
        uniform float3 uHigh;

        half4 main(half4 color) {
            if (color.a <= 0.0) {
                return color;
            }
            float a = float(color.a);
            float3 rgb = clamp(float3(color.rgb) / a, 0.0, 1.0);
            const float eps = 0.00196;
            if (rgb.r >= uLow.r - eps && rgb.r <= uHigh.r + eps &&
                rgb.g >= uLow.g - eps && rgb.g <= uHigh.g + eps &&
                rgb.b >= uLow.b - eps && rgb.b <= uHigh.b + eps) {
                return half4(0.0);
            }
            return color;
        }
        """;

    private const string OutputChannelSksl = """
        uniform int uChannel;

        half4 main(half4 color) {
            if (color.a <= 0.0) {
                return color;
            }
            float a = float(color.a);
            float3 rgb = clamp(float3(color.rgb) / a, 0.0, 1.0);
            float maxC = max(max(rgb.r, rgb.g), rgb.b);
            float k = 1.0 - maxC;
            float ink = 0.0;
            if (uChannel == 3) {
                ink = k;
            } else if (maxC > 0.0001) {
                float ch = uChannel == 0 ? rgb.r : (uChannel == 1 ? rgb.g : rgb.b);
                ink = (maxC - ch) / maxC;
            }
            float plate = clamp(1.0 - ink, 0.0, 1.0) * a;
            return half4(half(plate), half(plate), half(plate), color.a);
        }
        """;

    private const string GrayAwareColorMatrixSksl = """
        uniform colorFilter uColorFilter;
        uniform colorFilter uGrayFilter;
        uniform int uSkipGrays;

        half4 main(half4 color) {
            if (color.a > 0.0) {
                float a = float(color.a);
                float3 rgb = float3(color.rgb) / a;
                const float eps = 0.002;
                if (abs(rgb.r - rgb.g) <= eps && abs(rgb.g - rgb.b) <= eps) {
                    return uSkipGrays != 0 ? color : uGrayFilter.eval(color);
                }
            }
            return uColorFilter.eval(color);
        }
        """;

    private const string RemapBatchSksl = """
        uniform int uCount;
        uniform float4 uOld[16];
        uniform float4 uNew[16];

        half4 main(half4 color) {
            if (color.a <= 0.0) {
                return color;
            }
            float a = float(color.a);
            float4 unpremul = float4(clamp(float3(color.rgb) / a, 0.0, 1.0), a);
            const float eps = 0.002;
            for (int i = 0; i < 16; i++) {
                if (i >= uCount) {
                    break;
                }
                float4 target = uOld[i];
                if (abs(unpremul.r - target.r) <= eps &&
                    abs(unpremul.g - target.g) <= eps &&
                    abs(unpremul.b - target.b) <= eps &&
                    abs(unpremul.a - target.a) <= eps) {
                    float4 repl = uNew[i];
                    return half4(half3(repl.rgb * repl.a), half(repl.a));
                }
            }
            return color;
        }
        """;

    private static readonly SKRuntimeEffect? s_colorKeyEffect = SKRuntimeEffect.CreateColorFilter(ColorKeySksl, out _);
    private static readonly SKRuntimeEffect? s_outputChannelEffect = SKRuntimeEffect.CreateColorFilter(OutputChannelSksl, out _);
    private static readonly SKRuntimeEffect? s_grayMatrixEffect = SKRuntimeEffect.CreateColorFilter(GrayAwareColorMatrixSksl, out _);
    private static readonly SKRuntimeEffect? s_remapBatchEffect = SKRuntimeEffect.CreateColorFilter(RemapBatchSksl, out _);

    public static SKColorFilter? CreateColorKeyFilter(Color low, Color high)
    {
        if (s_colorKeyEffect is null)
        {
            return null;
        }

        using var uniforms = new SKRuntimeEffectUniforms(s_colorKeyEffect);
        uniforms["uLow"] = new float[]
        {
            Math.Min(low.R, high.R) / 255f,
            Math.Min(low.G, high.G) / 255f,
            Math.Min(low.B, high.B) / 255f,
        };
        uniforms["uHigh"] = new float[]
        {
            Math.Max(low.R, high.R) / 255f,
            Math.Max(low.G, high.G) / 255f,
            Math.Max(low.B, high.B) / 255f,
        };
        return s_colorKeyEffect.ToColorFilter(uniforms);
    }

    public static SKColorFilter? CreateOutputChannelFilter(ColorChannelFlag channel)
    {
        if (s_outputChannelEffect is null)
        {
            return null;
        }

        int channelIdx = channel switch
        {
            ColorChannelFlag.ColorChannelC => 0,
            ColorChannelFlag.ColorChannelM => 1,
            ColorChannelFlag.ColorChannelY => 2,
            ColorChannelFlag.ColorChannelK => 3,
            _ => 3,
        };

        using var uniforms = new SKRuntimeEffectUniforms(s_outputChannelEffect);
        uniforms["uChannel"] = channelIdx;
        return s_outputChannelEffect.ToColorFilter(uniforms);
    }

    public static SKColorFilter CreateColorMatrixFilter(ColorMatrix colorMatrix, ColorMatrix? grayMatrix, ColorMatrixFlag mode)
    {
        SKColorFilter primary = colorMatrix.CreateSKColorFilter();
        if (mode == ColorMatrixFlag.Default || s_grayMatrixEffect is null)
        {
            return primary;
        }

        SKColorFilter gray = mode == ColorMatrixFlag.AltGrays && grayMatrix is not null
            ? grayMatrix.CreateSKColorFilter()
            : primary;

        try
        {
            using var uniforms = new SKRuntimeEffectUniforms(s_grayMatrixEffect);
            uniforms["uSkipGrays"] = mode == ColorMatrixFlag.SkipGrays ? 1 : 0;
            using var children = new SKRuntimeEffectChildren(s_grayMatrixEffect);
            children["uColorFilter"] = primary;
            children["uGrayFilter"] = gray;
            SKColorFilter? combined = s_grayMatrixEffect.ToColorFilter(uniforms, children);
            if (combined is not null)
            {
                if (!ReferenceEquals(gray, primary))
                {
                    gray.Dispose();
                }

                primary.Dispose();
                return combined;
            }
        }
        catch
        {
            if (!ReferenceEquals(gray, primary))
            {
                gray.Dispose();
            }
        }

        return primary;
    }

    public static readonly byte[] IdentityLut = CreateIdentityLut();

    public static SKColorFilter CreateThresholdFilter(float threshold)
    {
        float clamped = Math.Clamp(threshold, 0f, 1f);
        var table = new byte[256];
        for (int i = 0; i < 256; i++)
        {
            table[i] = (i / 255f) >= clamped ? (byte)255 : (byte)0;
        }

        return SKColorFilter.CreateTable(IdentityLut, table, table, table);
    }

    private static byte[] CreateIdentityLut()
    {
        var lut = new byte[256];
        for (int i = 0; i < 256; i++)
        {
            lut[i] = (byte)i;
        }

        return lut;
    }

    public static SKColorFilter? CreateRemapFilter(ColorMap[] map)
    {
        if (s_remapBatchEffect is null || map.Length == 0)
        {
            return null;
        }

        var valid = new List<ColorMap>(map.Length);
        for (int i = 0; i < map.Length; i++)
        {
            if (map[i] is not null)
            {
                valid.Add(map[i]);
            }
        }

        if (valid.Count == 0)
        {
            return null;
        }

        SKColorFilter? composed = null;
        for (int offset = 0; offset < valid.Count; offset += MaxRemapBatchSize)
        {
            int count = Math.Min(MaxRemapBatchSize, valid.Count - offset);
            var oldArr = new float[MaxRemapBatchSize * 4];
            var newArr = new float[MaxRemapBatchSize * 4];
            for (int i = 0; i < count; i++)
            {
                Color oc = valid[offset + i].OldColor;
                Color nc = valid[offset + i].NewColor;
                int baseIdx = i * 4;
                oldArr[baseIdx] = oc.R / 255f;
                oldArr[baseIdx + 1] = oc.G / 255f;
                oldArr[baseIdx + 2] = oc.B / 255f;
                oldArr[baseIdx + 3] = oc.A / 255f;

                newArr[baseIdx] = nc.R / 255f;
                newArr[baseIdx + 1] = nc.G / 255f;
                newArr[baseIdx + 2] = nc.B / 255f;
                newArr[baseIdx + 3] = nc.A / 255f;
            }

            using var uniforms = new SKRuntimeEffectUniforms(s_remapBatchEffect);
            uniforms["uCount"] = count;
            uniforms["uOld"] = oldArr;
            uniforms["uNew"] = newArr;
            SKColorFilter? batchFilter = s_remapBatchEffect.ToColorFilter(uniforms);
            if (batchFilter is not null)
            {
                composed = AppendFilter(composed, batchFilter);
            }
        }

        return composed;
    }

    public static SKColorFilter AppendFilter(SKColorFilter? current, SKColorFilter next)
    {
        if (current is null)
        {
            return next;
        }

        SKColorFilter combined = SKColorFilter.CreateCompose(next, current);
        current.Dispose();
        next.Dispose();
        return combined;
    }
}
