using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace System.Drawing.Internals;

internal static class GammaBitmapBlitter
{
    private const int LinearScale = 4095;
    private static readonly ushort[] s_toLinear = BuildToLinearTable();
    private static readonly byte[] s_toGamma = BuildToGammaTable();
    private static readonly byte[] s_unpremul = BuildUnpremulTable();

    public static bool TryBlit(in GammaBlitRequest req)
    {
        if (!BitConverter.IsLittleEndian
            || req.Source.ColorType != SKColorType.Bgra8888
            || req.Source.AlphaType != SKAlphaType.Premul
            || req.Target.ColorType != SKColorType.Bgra8888
            || req.Target.AlphaType != SKAlphaType.Premul)
        {
            return false;
        }

        if (req.OpacityByte == 0 || req.ClipBounds.Width <= 0 || req.ClipBounds.Height <= 0)
        {
            return true;
        }

        if (Is1To1IntegerAligned(req.SrcRect, req.DevDstRect, out int srcOffX, out int srcOffY))
        {
            Blit1To1(in req, srcOffX, srcOffY);
            return true;
        }

        if (req.NearestNeighbor)
        {
            BlitNearest(in req);
        }
        else
        {
            BlitBilinear(in req);
        }

        return true;
    }

    private static bool Is1To1IntegerAligned(SKRect src, SKRect dst, out int srcMinusDstX, out int srcMinusDstY)
    {
        const float SizeEps = 0.01f;
        const float PosEps = 0.01f;
        srcMinusDstX = 0;
        srcMinusDstY = 0;

        if (MathF.Abs(src.Width - dst.Width) >= SizeEps || MathF.Abs(src.Height - dst.Height) >= SizeEps)
        {
            return false;
        }

        float roundedDstX = MathF.Round(dst.Left);
        float roundedDstY = MathF.Round(dst.Top);
        float roundedSrcX = MathF.Round(src.Left);
        float roundedSrcY = MathF.Round(src.Top);

        if (MathF.Abs(dst.Left - roundedDstX) >= PosEps
            || MathF.Abs(dst.Top - roundedDstY) >= PosEps
            || MathF.Abs(src.Left - roundedSrcX) >= PosEps
            || MathF.Abs(src.Top - roundedSrcY) >= PosEps)
        {
            return false;
        }

        srcMinusDstX = (int)roundedSrcX - (int)roundedDstX;
        srcMinusDstY = (int)roundedSrcY - (int)roundedDstY;
        return true;
    }

    private static void Blit1To1(in GammaBlitRequest req, int srcMinusDstX, int srcMinusDstY)
    {
        int srcW = req.Source.Width;
        int srcH = req.Source.Height;
        int x0 = Math.Max(req.ClipBounds.Left, Math.Max((int)MathF.Round(req.DevDstRect.Left), -srcMinusDstX));
        int y0 = Math.Max(req.ClipBounds.Top, Math.Max((int)MathF.Round(req.DevDstRect.Top), -srcMinusDstY));
        int x1 = Math.Min(req.ClipBounds.Right, Math.Min((int)MathF.Round(req.DevDstRect.Right), srcW - srcMinusDstX));
        int y1 = Math.Min(req.ClipBounds.Bottom, Math.Min((int)MathF.Round(req.DevDstRect.Bottom), srcH - srcMinusDstY));
        if (x1 <= x0 || y1 <= y0)
        {
            return;
        }

        GammaBlitRequest localReq = req;
        int srcStride = localReq.Source.RowBytes >> 2;
        int dstStride = localReq.Target.RowBytes >> 2;
        int maskStride = localReq.ClipAlphaMask?.RowBytes ?? 0;
        int count = x1 - x0;

        ParallelScanlineHelper.ForRowBands(y0, y1, count, (bandStart, bandEnd) =>
        {
            ReadOnlySpan<uint> srcAll = MemoryMarshal.Cast<byte, uint>(localReq.Source.GetPixelSpan());
            Span<uint> dstAll = MemoryMarshal.Cast<byte, uint>(localReq.Target.GetPixelSpan());
            ReadOnlySpan<byte> maskAll = localReq.ClipAlphaMask is not null ? localReq.ClipAlphaMask.GetPixelSpan() : default;

            for (int dy = bandStart; dy < bandEnd; dy++)
            {
                ReadOnlySpan<uint> srcRow = srcAll.Slice(((dy + srcMinusDstY) * srcStride) + x0 + srcMinusDstX, count);
                Span<uint> dstRow = dstAll.Slice((dy * dstStride) + x0, count);
                ReadOnlySpan<byte> maskRow = maskStride > 0 ? maskAll.Slice((dy * maskStride) + x0, count) : default;
                BlendRow1To1(srcRow, dstRow, maskRow, localReq.OpacityByte);
            }
        });
    }

    private static void BlendRow1To1(ReadOnlySpan<uint> srcRow, Span<uint> dstRow, ReadOnlySpan<byte> maskRow, byte opacity)
    {
        int first = srcRow.IndexOfAnyExcept(0u);
        if (first < 0)
        {
            return;
        }

        int last = srcRow.LastIndexOfAnyExcept(0u);
        for (int i = first; i <= last; i++)
        {
            uint src = srcRow[i];
            if (src == 0u)
            {
                continue;
            }

            byte cov = ResolveCoverage(maskRow, i);
            if (cov != 0)
            {
                dstRow[i] = BlendPremulPixelGamma(src, dstRow[i], CombineAlphaScale(opacity, cov));
            }
        }
    }

    private static void BlitNearest(in GammaBlitRequest req)
    {
        if (!TryComputeDestinationBounds(in req, out int x0, out int y0, out int x1, out int y1))
        {
            return;
        }

        GammaBlitRequest localReq = req;
        int srcStride = localReq.Source.RowBytes >> 2;
        int dstStride = localReq.Target.RowBytes >> 2;
        int maskStride = localReq.ClipAlphaMask?.RowBytes ?? 0;
        int srcMaxY = localReq.Source.Height - 1;
        float invScaleY = localReq.SrcRect.Height / localReq.DevDstRect.Height;

        ParallelScanlineHelper.ForRowBands(y0, y1, x1 - x0, (bandStart, bandEnd) =>
        {
            ReadOnlySpan<uint> srcAll = MemoryMarshal.Cast<byte, uint>(localReq.Source.GetPixelSpan());
            Span<uint> dstAll = MemoryMarshal.Cast<byte, uint>(localReq.Target.GetPixelSpan());
            ReadOnlySpan<byte> maskAll = localReq.ClipAlphaMask is not null ? localReq.ClipAlphaMask.GetPixelSpan() : default;

            for (int dy = bandStart; dy < bandEnd; dy++)
            {
                float centerY = dy + 0.5f;
                if (centerY < localReq.DevDstRect.Top || centerY >= localReq.DevDstRect.Bottom)
                {
                    continue;
                }

                int sy = Math.Clamp((int)MathF.Floor(localReq.SrcRect.Top + ((centerY - localReq.DevDstRect.Top) * invScaleY)), 0, srcMaxY);
                ReadOnlySpan<uint> srcRow = srcAll.Slice(sy * srcStride, localReq.Source.Width);
                Span<uint> dstRow = dstAll.Slice(dy * dstStride, localReq.Target.Width);
                ReadOnlySpan<byte> maskRow = maskStride > 0 ? maskAll.Slice(dy * maskStride, localReq.Target.Width) : default;
                BlitNearestRow(in localReq, srcRow, dstRow, maskRow, x0, x1);
            }
        });
    }

    private static void BlitNearestRow(
        in GammaBlitRequest req,
        ReadOnlySpan<uint> srcRow,
        Span<uint> dstRow,
        ReadOnlySpan<byte> maskRow,
        int x0,
        int x1)
    {
        float invScaleX = req.SrcRect.Width / req.DevDstRect.Width;
        int srcMaxX = srcRow.Length - 1;
        int clampedStart = Math.Max(x0, (int)MathF.Ceiling(req.DevDstRect.Left - 0.5f));
        int clampedEnd = Math.Min(x1, (int)MathF.Ceiling(req.DevDstRect.Right - 0.5f));

        for (int dx = clampedStart; dx < clampedEnd; dx++)
        {
            byte cov = ResolveCoverage(maskRow, dx);
            if (cov == 0)
            {
                continue;
            }

            int sx = Math.Clamp((int)MathF.Floor(req.SrcRect.Left + (((dx + 0.5f) - req.DevDstRect.Left) * invScaleX)), 0, srcMaxX);
            uint src = srcRow[sx];
            if (src != 0u)
            {
                dstRow[dx] = BlendPremulPixelGamma(src, dstRow[dx], CombineAlphaScale(req.OpacityByte, cov));
            }
        }
    }

    private static void BlitBilinear(in GammaBlitRequest req)
    {
        if (!TryComputeDestinationBounds(in req, out int x0, out int y0, out int x1, out int y1))
        {
            return;
        }

        GammaBlitRequest localReq = req;
        int spanW = x1 - x0;
        BilinearXGrid xGrid = BilinearXGrid.Create(in localReq, x0, spanW);

        ParallelScanlineHelper.ForRowBands(y0, y1, spanW, (bandStart, bandEnd) =>
        {
            ReadOnlySpan<uint> srcAll = MemoryMarshal.Cast<byte, uint>(localReq.Source.GetPixelSpan());
            Span<uint> dstAll = MemoryMarshal.Cast<byte, uint>(localReq.Target.GetPixelSpan());
            ReadOnlySpan<byte> maskAll = localReq.ClipAlphaMask is not null ? localReq.ClipAlphaMask.GetPixelSpan() : default;

            for (int dy = bandStart; dy < bandEnd; dy++)
            {
                BlitBilinearScanline(in localReq, xGrid, srcAll, dstAll, maskAll, dy);
            }
        });
    }

    private static bool TryComputeDestinationBounds(
        in GammaBlitRequest req,
        out int x0,
        out int y0,
        out int x1,
        out int y1)
    {
        x0 = Math.Max(req.ClipBounds.Left, (int)MathF.Floor(req.DevDstRect.Left));
        y0 = Math.Max(req.ClipBounds.Top, (int)MathF.Floor(req.DevDstRect.Top));
        x1 = Math.Min(req.ClipBounds.Right, (int)MathF.Ceiling(req.DevDstRect.Right));
        y1 = Math.Min(req.ClipBounds.Bottom, (int)MathF.Ceiling(req.DevDstRect.Bottom));
        return x1 > x0 && y1 > y0;
    }

    private static void BlitBilinearScanline(
        in GammaBlitRequest req,
        BilinearXGrid xGrid,
        ReadOnlySpan<uint> srcAll,
        Span<uint> dstAll,
        ReadOnlySpan<byte> maskAll,
        int dy)
    {
        float centerY = dy + 0.5f;
        if (centerY < req.DevDstRect.Top || centerY >= req.DevDstRect.Bottom)
        {
            return;
        }

        float sy = req.SrcRect.Top + ((centerY - req.DevDstRect.Top) * xGrid.InvScaleY) - 0.5f;
        int iy0 = (int)MathF.Floor(sy);
        int fy = (int)MathF.Round((sy - iy0) * 256f);
        int cy0 = Math.Clamp(iy0, xGrid.SrcMinY, xGrid.SrcMaxY);
        int cy1 = Math.Clamp(iy0 + 1, xGrid.SrcMinY, xGrid.SrcMaxY);
        ReadOnlySpan<uint> srcRow0 = srcAll.Slice(cy0 * xGrid.SrcStride, req.Source.Width);
        ReadOnlySpan<uint> srcRow1 = srcAll.Slice(cy1 * xGrid.SrcStride, req.Source.Width);
        if (srcRow0.Slice(xGrid.SrcMinX, xGrid.ActiveWidth).IndexOfAnyExcept(0u) < 0
            && srcRow1.Slice(xGrid.SrcMinX, xGrid.ActiveWidth).IndexOfAnyExcept(0u) < 0)
        {
            return;
        }

        Span<uint> dstRow = dstAll.Slice(dy * xGrid.DstStride, req.Target.Width);
        ReadOnlySpan<byte> maskRow = xGrid.MaskStride > 0 ? maskAll.Slice(dy * xGrid.MaskStride, req.Target.Width) : default;
        BlitBilinearRow(in req, xGrid, srcRow0, srcRow1, dstRow, maskRow, fy);
    }

    private static void BlitBilinearRow(
        in GammaBlitRequest req,
        BilinearXGrid xGrid,
        ReadOnlySpan<uint> srcRow0,
        ReadOnlySpan<uint> srcRow1,
        Span<uint> dstRow,
        ReadOnlySpan<byte> maskRow,
        int fy)
    {
        int minIndex = Math.Max(0, (int)MathF.Ceiling(req.DevDstRect.Left - 0.5f) - xGrid.StartX);
        int maxIndex = Math.Min(xGrid.Count, (int)MathF.Ceiling(req.DevDstRect.Right - 0.5f) - xGrid.StartX);

        for (int i = minIndex; i < maxIndex; i++)
        {
            int dx = xGrid.StartX + i;
            byte cov = ResolveCoverage(maskRow, dx);
            if (cov == 0)
            {
                continue;
            }

            uint sampled = SampleBilinearGridAt(xGrid, i, srcRow0, srcRow1, fy);
            if (sampled != 0u)
            {
                dstRow[dx] = BlendPremulPixelGamma(sampled, dstRow[dx], CombineAlphaScale(req.OpacityByte, cov));
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint SampleBilinearGridAt(
        BilinearXGrid xGrid,
        int index,
        ReadOnlySpan<uint> srcRow0,
        ReadOnlySpan<uint> srcRow1,
        int fy)
    {
        int ix0 = xGrid.Idx0[index];
        int ix1 = xGrid.Idx1[index];
        uint p00 = srcRow0[ix0];
        uint p10 = srcRow0[ix1];
        uint p01 = srcRow1[ix0];
        uint p11 = srcRow1[ix1];
        return (p00 | p10 | p01 | p11) == 0u ? 0u : LerpBilinearPremul(p00, p10, p01, p11, xGrid.Frac[index], fy);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte ResolveCoverage(ReadOnlySpan<byte> maskRow, int index)
        => maskRow.IsEmpty ? (byte)255 : maskRow[index];

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte CombineAlphaScale(byte opacity, byte coverage)
    {
        if (opacity == 255)
        {
            return coverage;
        }

        if (coverage == 255)
        {
            return opacity;
        }

        return (byte)Div255((opacity * coverage) + 127);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint LerpBilinearPremul(uint p00, uint p10, uint p01, uint p11, int fx, int fy)
    {
        if (p00 == p10 && p00 == p01 && p00 == p11)
        {
            return p00;
        }

        int ifx = 256 - fx;
        int ify = 256 - fy;
        int w00 = ifx * ify;
        int w10 = fx * ify;
        int w01 = ifx * fy;
        int w11 = fx * fy;

        uint b = (uint)((((int)(p00 & 0xFFu) * w00) + ((int)(p10 & 0xFFu) * w10) + ((int)(p01 & 0xFFu) * w01) + ((int)(p11 & 0xFFu) * w11) + 32768) >> 16);
        uint g = (uint)((((int)((p00 >> 8) & 0xFFu) * w00) + ((int)((p10 >> 8) & 0xFFu) * w10) + ((int)((p01 >> 8) & 0xFFu) * w01) + ((int)((p11 >> 8) & 0xFFu) * w11) + 32768) >> 16);
        uint r = (uint)((((int)((p00 >> 16) & 0xFFu) * w00) + ((int)((p10 >> 16) & 0xFFu) * w10) + ((int)((p01 >> 16) & 0xFFu) * w01) + ((int)((p11 >> 16) & 0xFFu) * w11) + 32768) >> 16);
        uint a = (uint)((((int)(p00 >> 24) * w00) + ((int)(p10 >> 24) * w10) + ((int)(p01 >> 24) * w01) + ((int)(p11 >> 24) * w11) + 32768) >> 16);
        return (a << 24) | (r << 16) | (g << 8) | b;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint BlendPremulPixelGamma(uint src, uint dst, byte scale)
    {
        int sa = (int)(src >> 24);
        if (sa == 0)
        {
            return dst;
        }

        if (sa == 255 && scale == 255)
        {
            return src;
        }

        byte[] unpremul = s_unpremul;
        int sBase = sa << 8;
        int sb = unpremul[sBase | (int)(src & 0xFFu)];
        int sg = unpremul[sBase | (int)((src >> 8) & 0xFFu)];
        int sr = unpremul[sBase | (int)((src >> 16) & 0xFFu)];

        if (scale < 255)
        {
            sa = Div255((sa * scale) + 127);
            if (sa == 0)
            {
                return dst;
            }
        }

        if (sa == 255)
        {
            return 0xFF000000u | ((uint)sr << 16) | ((uint)sg << 8) | (uint)sb;
        }

        if (dst == 0u)
        {
            uint pb = (uint)Div255((sb * sa) + 127);
            uint pg = (uint)Div255((sg * sa) + 127);
            uint pr = (uint)Div255((sr * sa) + 127);
            return ((uint)sa << 24) | (pr << 16) | (pg << 8) | pb;
        }

        ushort[] toLin = s_toLinear;
        byte[] toGam = s_toGamma;
        int da = (int)(dst >> 24);
        if (da == 255)
        {
            int invSa = 255 - sa;
            uint ob = toGam[Div255Large((toLin[sb] * sa) + (toLin[dst & 0xFFu] * invSa) + 127)];
            uint og = toGam[Div255Large((toLin[sg] * sa) + (toLin[(dst >> 8) & 0xFFu] * invSa) + 127)];
            uint or = toGam[Div255Large((toLin[sr] * sa) + (toLin[(dst >> 16) & 0xFFu] * invSa) + 127)];
            return 0xFF000000u | (or << 16) | (og << 8) | ob;
        }

        int dBase = da << 8;
        int db = unpremul[dBase | (int)(dst & 0xFFu)];
        int dg = unpremul[dBase | (int)((dst >> 8) & 0xFFu)];
        int dr = unpremul[dBase | (int)((dst >> 16) & 0xFFu)];
        int wDst = Div255((da * (255 - sa)) + 127);
        int outA = sa + wDst;
        int halfOutA = outA >> 1;

        int lb = ((toLin[sb] * sa) + (toLin[db] * wDst) + halfOutA) / outA;
        int lg = ((toLin[sg] * sa) + (toLin[dg] * wDst) + halfOutA) / outA;
        int lr = ((toLin[sr] * sa) + (toLin[dr] * wDst) + halfOutA) / outA;

        uint fb = (uint)Div255((toGam[lb] * outA) + 127);
        uint fg = (uint)Div255((toGam[lg] * outA) + 127);
        uint fr = (uint)Div255((toGam[lr] * outA) + 127);
        return ((uint)outA << 24) | (fr << 16) | (fg << 8) | fb;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Div255(int v) => (v + 1 + (v >> 8)) >> 8;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Div255Large(int v) => (int)(((long)v * 0x8081L) >> 23);

    private static ushort[] BuildToLinearTable()
    {
        ushort[] table = new ushort[256];
        for (int i = 1; i < 255; i++)
        {
            table[i] = (ushort)Math.Clamp((int)MathF.Round(MathF.Pow(i / 255f, 2.2f) * LinearScale), 0, LinearScale);
        }

        table[255] = LinearScale;
        return table;
    }

    private static byte[] BuildToGammaTable()
    {
        byte[] table = new byte[LinearScale + 1];
        const float InvGamma = 1f / 2.2f;
        for (int i = 1; i < LinearScale; i++)
        {
            table[i] = (byte)Math.Clamp((int)MathF.Round(MathF.Pow((float)i / LinearScale, InvGamma) * 255f), 0, 255);
        }

        table[LinearScale] = 255;
        return table;
    }

    private static byte[] BuildUnpremulTable()
    {
        byte[] table = new byte[256 * 256];
        for (int a = 1; a < 255; a++)
        {
            int row = a << 8;
            int half = a >> 1;
            for (int c = 0; c < 256; c++)
            {
                table[row | c] = (byte)Math.Min(255, ((c * 255) + half) / a);
            }
        }

        for (int c = 0; c < 256; c++)
        {
            table[(255 << 8) | c] = (byte)c;
        }

        return table;
    }
}
