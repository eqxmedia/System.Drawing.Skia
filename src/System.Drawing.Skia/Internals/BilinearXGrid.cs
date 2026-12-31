namespace System.Drawing.Internals;

internal sealed class BilinearXGrid
{
    private BilinearXGrid()
    {
    }

    public required int StartX { get; init; }

    public required int Count { get; init; }

    public required int[] Idx0 { get; init; }

    public required int[] Idx1 { get; init; }

    public required int[] Frac { get; init; }

    public required int SrcStride { get; init; }

    public required int DstStride { get; init; }

    public required int MaskStride { get; init; }

    public required int SrcMinX { get; init; }

    public required int ActiveWidth { get; init; }

    public required int SrcMinY { get; init; }

    public required int SrcMaxY { get; init; }

    public required float InvScaleY { get; init; }

    public static BilinearXGrid Create(in GammaBlitRequest req, int x0, int spanW)
    {
        int srcMinX = Math.Clamp((int)MathF.Floor(req.SrcRect.Left), 0, req.Source.Width - 1);
        int srcMaxX = Math.Clamp((int)MathF.Ceiling(req.SrcRect.Right) - 1, srcMinX, req.Source.Width - 1);
        int srcMinY = Math.Clamp((int)MathF.Floor(req.SrcRect.Top), 0, req.Source.Height - 1);
        int srcMaxY = Math.Clamp((int)MathF.Ceiling(req.SrcRect.Bottom) - 1, srcMinY, req.Source.Height - 1);

        float invScaleX = req.SrcRect.Width / req.DevDstRect.Width;
        int[] xIdx0 = new int[spanW];
        int[] xIdx1 = new int[spanW];
        int[] xFrac = new int[spanW];
        for (int i = 0; i < spanW; i++)
        {
            float sx = req.SrcRect.Left + (((x0 + i + 0.5f) - req.DevDstRect.Left) * invScaleX) - 0.5f;
            int ix0 = (int)MathF.Floor(sx);
            xFrac[i] = (int)MathF.Round((sx - ix0) * 256f);
            xIdx0[i] = Math.Clamp(ix0, srcMinX, srcMaxX);
            xIdx1[i] = Math.Clamp(ix0 + 1, srcMinX, srcMaxX);
        }

        return new BilinearXGrid
        {
            StartX = x0,
            Count = spanW,
            Idx0 = xIdx0,
            Idx1 = xIdx1,
            Frac = xFrac,
            SrcStride = req.Source.RowBytes >> 2,
            DstStride = req.Target.RowBytes >> 2,
            MaskStride = req.ClipAlphaMask?.RowBytes ?? 0,
            SrcMinX = srcMinX,
            ActiveWidth = (srcMaxX - srcMinX) + 1,
            SrcMinY = srcMinY,
            SrcMaxY = srcMaxY,
            InvScaleY = req.SrcRect.Height / req.DevDstRect.Height,
        };
    }
}
