using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using DrawingShowcase.Abstractions;

namespace DrawingShowcase.Scenes;

public abstract class DrawingEngineBase : IDrawingEngine
{
    private readonly Dictionary<string, IShowcaseScene> _sceneMap;
    private readonly IReadOnlyList<SceneDescriptor> _descriptors;

    protected DrawingEngineBase()
    {
        var scenes = SceneRegistry.CreateAll();
        _sceneMap = scenes.ToDictionary(s => s.Descriptor.Id, s => s, StringComparer.OrdinalIgnoreCase);
        _descriptors = scenes.Select(s => s.Descriptor).ToArray();
    }

    public abstract string Name { get; }
    public abstract string ShortName { get; }
    public abstract string Description { get; }
    public virtual bool IsAvailable => true;
    public IReadOnlyList<SceneDescriptor> Scenes => _descriptors;

    public RenderedFrame Render(string sceneId, int width, int height, SceneParameters parameters)
    {
        if (!_sceneMap.TryGetValue(sceneId, out var scene))
        {
            return new RenderedFrame([], width, height, 0, Name, Error: $"Unknown scene '{sceneId}'.");
        }

        try
        {
            var sw = Stopwatch.StartNew();
            using var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            bitmap.SetResolution(96f, 96f);
            string? metadata;
            using (var g = Graphics.FromImage(bitmap))
            {
                g.SmoothingMode = parameters.AntiAlias ? SmoothingMode.AntiAlias : SmoothingMode.None;
                g.Clear(SceneHelpers.CanvasBg(parameters.DarkTheme));
                metadata = scene.Render(g, width, height, parameters);
            }
            sw.Stop();

            byte[] pixels = ExtractBgraPixels(bitmap);
            return new RenderedFrame(pixels, width, height, sw.Elapsed.TotalMilliseconds, Name, metadata);
        }
        catch (Exception ex)
        {
            return new RenderedFrame([], width, height, 0, Name, Error: $"{ex.GetType().Name}: {ex.Message}");
        }
    }

    private static byte[] ExtractBgraPixels(Bitmap bitmap)
    {
        int width = bitmap.Width;
        int height = bitmap.Height;
        int destStride = width * 4;
        var buffer = new byte[destStride * height];

        var rect = new Rectangle(0, 0, width, height);
        var data = bitmap.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
        try
        {
            int copyBytes = Math.Min(destStride, Math.Abs(data.Stride));
            for (int y = 0; y < height; y++)
            {
                IntPtr rowPtr = data.Scan0 + y * data.Stride;
                Marshal.Copy(rowPtr, buffer, y * destStride, copyBytes);
            }
        }
        finally
        {
            bitmap.UnlockBits(data);
        }

        return buffer;
    }
}
