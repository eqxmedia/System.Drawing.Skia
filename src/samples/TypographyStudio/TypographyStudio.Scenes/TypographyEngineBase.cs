using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using TypographyStudio.Core;

namespace TypographyStudio.Scenes;

public abstract class TypographyEngineBase : ITypographyEngine
{
    private readonly IReadOnlyList<ITypographyScene> _scenes;
    private readonly Dictionary<string, ITypographyScene> _sceneMap;

    protected TypographyEngineBase()
    {
        _scenes = TypographySceneRegistry.CreateAll();
        _sceneMap = _scenes.ToDictionary(s => s.Descriptor.Id, StringComparer.OrdinalIgnoreCase);
        Scenes = _scenes.Select(s => s.Descriptor).ToArray();
    }

    public abstract string EngineName { get; }
    public abstract string ShortName { get; }
    public abstract bool IsNativeGdi { get; }

    public IReadOnlyList<TypographySceneDescriptor> Scenes { get; }

    public RenderedTypographyFrame RenderScene(
        string sceneId,
        int width,
        int height,
        TypographyParameters parameters)
    {
        width = Math.Max(320, width);
        height = Math.Max(240, height);
        var scene = _sceneMap.TryGetValue(sceneId, out var found) ? found : _scenes[0];

        var sw = Stopwatch.StartNew();
        string? meta;

        using var bmp = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.Default;

            meta = scene.Render(g, width, height, parameters);
        }

        byte[] pixels = CopyBgra(bmp, width, height);
        sw.Stop();

        return new RenderedTypographyFrame(pixels, width, height, sw.Elapsed.TotalMilliseconds, EngineName, meta);
    }

    private static byte[] CopyBgra(Bitmap bmp, int width, int height)
    {
        var data = bmp.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
        try
        {
            int dstStride = width * 4;
            byte[] buf = new byte[dstStride * height];
            if (data.Stride == dstStride)
            {
                Marshal.Copy(data.Scan0, buf, 0, buf.Length);
            }
            else
            {
                for (int y = 0; y < height; y++)
                {
                    Marshal.Copy(data.Scan0 + y * data.Stride, buf, y * dstStride, dstStride);
                }
            }
            return buf;
        }
        finally
        {
            bmp.UnlockBits(data);
        }
    }
}
