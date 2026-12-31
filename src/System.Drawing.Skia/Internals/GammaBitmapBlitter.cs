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
        bool hasMask = !maskRow.IsEmpty;
        for (int i = first; i <= last; i++)
        {
            uint src = srcRow[i];
            if (src == 0u)
            {
                continue;
            }

            byte cov = hasMask ? maskRow[i] : (byte)255;
            if (cov == 0)
            {
                continue;
            }

            byte scale = opacity == 255 ? cov : (cov == 255 ? opacity : (byte)Div255((opacity * cov) + 127));
            dstRow[i] = BlendPremulPixelGamma(src, dstRow[i], scale);
        }
    }

    private static void BlitNearest(in GammaBlitRequest req)
    {
        int x0 = Math.Max(req.ClipBounds.Left, (int)MathF.Floor(req.DevDstRect.Left));
        int y0 = Math.Max(req.ClipBounds.Top, (int)MathF.Floor(req.DevDstRect.Top));
        int x1 = Math.Min(req.ClipBounds.Right, (int)MathF.Ceiling(req.DevDstRect.Right));
        int y1 = Math.Min(req.ClipBounds.Bottom, (int)MathF.Ceiling(req.DevDstRect.Bottom));
        if (x1 <= x0 || y1 <= y0)
        {
            return;
        }

        GammaBlitRequest localReq = req;
        int srcStride = localReq.Source.RowBytes >> 2;
        int dstStride = localReq.Target.RowBytes >> 2;
        int maskStride = localReq.ClipAlphaMask?.RowBytes ?? 0;
        int srcMaxX = localReq.Source.Width - 1;
        int srcMaxY = localReq.Source.Height - 1;
        float invScaleX = localReq.SrcRect.Width / localReq.DevDstRect.Width;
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
                BlitNearestRow(in localReq, srcRow, dstRow, maskRow, x0, x1, invScaleX, srcMaxX);
            }
        });
    }

    private static void BlitNearestRow(
        in GammaBlitRequest req,
        ReadOnlySpan<uint> srcRow,
        Span<uint> dstRow,
        ReadOnlySpan<byte> maskRow,
        int x0,
        int x1,
        float invScaleX,
        int srcMaxX)
    {
        bool hasMask = !maskRow.IsEmpty;
        for (int dx = x0; dx < x1; dx++)
        {
            float centerX = dx + 0.5f;
            if (centerX < req.DevDstRect.Left || centerX >= req.DevDstRect.Right)
            {
                continue;
            }

            byte cov = hasMask ? maskRow[dx] : (byte)255;
            if (cov == 0)
            {
                continue;
            }

            int sx = Math.Clamp((int)MathF.Floor(req.SrcRect.Left + ((centerX - req.DevDstRect.Left) * invScaleX)), 0, srcMaxX);
            uint src = srcRow[sx];
            if (src != 0u)
            {
                byte scale = req.OpacityByte == 255 ? cov : (cov == 255 ? req.OpacityByte : (byte)Div255((req.OpacityByte * cov) + 127));
                dstRow[dx] = BlendPremulPixelGamma(src, dstRow[dx], scale);
            }
        }
    }

    private static void BlitBilinear(in GammaBlitRequest req)
    {
        int x0 = Math.Max(req.ClipBounds.Left, (int)MathF.Floor(req.DevDstRect.Left));
        int y0 = Math.Max(req.ClipBounds.Top, (int)MathF.Floor(req.DevDstRect.Top));
        int x1 = Math.Min(req.ClipBounds.Right, (int)MathF.Ceiling(req.DevDstRect.Right));
        int y1 = Math.Min(req.ClipBounds.Bottom, (int)MathF.Ceiling(req.DevDstRect.Bottom));
        if (x1 <= x0 || y1 <= y0)
        {
            return;
        }

        GammaBlitRequest localReq = req;
        int srcStride = localReq.Source.RowBytes >> 2;
        int dstStride = localReq.Target.RowBytes >> 2;
        int maskStride = localReq.ClipAlphaMask?.RowBytes ?? 0;
        int srcMinX = Math.Clamp((int)MathF.Floor(localReq.SrcRect.Left), 0, localReq.Source.Width - 1);
        int srcMaxX = Math.Clamp((int)MathF.Ceiling(localReq.SrcRect.Right) - 1, srcMinX, localReq.Source.Width - 1);
        int srcMinY = Math.Clamp((int)MathF.Floor(localReq.SrcRect.Top), 0, localReq.Source.Height - 1);
        int srcMaxY = Math.Clamp((int)MathF.Ceiling(localReq.SrcRect.Bottom) - 1, srcMinY, localReq.Source.Height - 1);
        float invScaleX = localReq.SrcRect.Width / localReq.DevDstRect.Width;
        float invScaleY = localReq.SrcRect.Height / localReq.DevDstRect.Height;

        // Precompute X sample indices and 8-bit weights once across all rows.
        int spanW = x1 - x0;
        var xIdx0 = new int[spanW];
        var xIdx1 = new int[spanW];
        var xFrac = new int[spanW];
        for (int i = 0; i < spanW; i++)
        {
            float sx = localReq.SrcRect.Left + (((x0 + i + 0.5f) - localReq.DevDstRect.Left) * invScaleX) - 0.5f;
            int ix0 = (int)MathF.Floor(sx);
            xFrac[i] = (int)MathF.Round((sx - ix0) * 256f);
            xIdx0[i] = Math.Clamp(ix0, srcMinX, srcMaxX);
            xIdx1[i] = Math.Clamp(ix0 + 1, srcMinX, srcMaxX);
        }

        var xGrid = new BilinearXGrid(x0, spanW, xIdx0, xIdx1, xFrac);
        int activeWidth = (srcMaxX - srcMinX) + 1;

        ParallelScanlineHelper.ForRowBands(y0, y1, spanW, (bandStart, bandEnd) =>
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

                float sy = localReq.SrcRect.Top + ((centerY - localReq.DevDstRect.Top) * invScaleY) - 0.5f;
                int iy0 = (int)MathF.Floor(sy);
                int fy = (int)MathF.Round((sy - iy0) * 256f);
                int cy0 = Math.Clamp(iy0, srcMinY, srcMaxY);
                int cy1 = Math.Clamp(iy0 + 1, srcMinY, srcMaxY);
                ReadOnlySpan<uint> srcRow0 = srcAll.Slice(cy0 * srcStride, localReq.Source.Width);
                ReadOnlySpan<uint> srcRow1 = srcAll.Slice(cy1 * srcStride, localReq.Source.Width);
                if (srcRow0.Slice(srcMinX, activeWidth).IndexOfAnyExcept(0u) < 0
                    && srcRow1.Slice(srcMinX, activeWidth).IndexOfAnyExcept(0u) < 0)
                {
                    continue;
                }

                Span<uint> dstRow = dstAll.Slice(dy * dstStride, localReq.Target.Width);
                ReadOnlySpan<byte> maskRow = maskStride > 0 ? maskAll.Slice(dy * maskStride, localReq.Target.Width) : default;

                BlitBilinearRow(in localReq, in xGrid, srcRow0, srcRow1, dstRow, maskRow, fy);
            }
        });
    }

    private readonly record struct BilinearXGrid(int StartX, int Count, int[] Idx0, int[] Idx1, int[] Frac);

    private static void BlitBilinearRow(
        in GammaBlitRequest req,
        in BilinearXGrid xGrid,
        ReadOnlySpan<uint> srcRow0,
        ReadOnlySpan<uint> srcRow1,
        Span<uint> dstRow,
        ReadOnlySpan<byte> maskRow,
        int fy)
    {
        bool hasMask = !maskRow.IsEmpty;
        for (int i = 0; i < xGrid.Count; i++)
        {
            int dx = xGrid.StartX + i;
            float centerX = dx + 0.5f;
            if (centerX < req.DevDstRect.Left || centerX >= req.DevDstRect.Right)
            {
                continue;
            }

            byte cov = hasMask ? maskRow[dx] : (byte)255;
            if (cov == 0)
            {
                continue;
            }

            int ix0 = xGrid.Idx0[i];
            int ix1 = xGrid.Idx1[i];
            uint p00 = srcRow0[ix0];
            uint p10 = srcRow0[ix1];
            uint p01 = srcRow1[ix0];
            uint p11 = srcRow1[ix1];
            if ((p00 | p10 | p01 | p11) == 0u)
            {
                continue;
            }

            uint sampled = LerpBilinearPremul(p00, p10, p01, p11, xGrid.Frac[i], fy);
            if (sampled != 0u)
            {
                byte scale = req.OpacityByte == 255 ? cov : (cov == 255 ? req.OpacityByte : (byte)Div255((req.OpacityByte * cov) + 127));
                dstRow[dx] = BlendPremulPixelGamma(sampled, dstRow[dx], scale);
            }
        }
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
        var table = new ushort[256];
        for (int i = 1; i < 255; i++)
        {
            table[i] = (ushort)Math.Clamp((int)MathF.Round(MathF.Pow(i / 255f, 2.2f) * LinearScale), 0, LinearScale);
        }

        table[255] = LinearScale;
        return table;
    }

    private static byte[] BuildToGammaTable()
    {
        var table = new byte[LinearScale + 1];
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
        var table = new byte[256 * 256];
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
