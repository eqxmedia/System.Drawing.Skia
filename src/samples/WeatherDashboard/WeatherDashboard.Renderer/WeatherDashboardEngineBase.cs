using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using WeatherDashboard.Core;

namespace WeatherDashboard.Renderer;

public abstract class WeatherDashboardEngineBase : IWeatherDashboardEngine
{
    public abstract string EngineName { get; }
    public abstract string ShortName { get; }
    public abstract bool IsNativeGdi { get; }

    public RenderedDashboardFrame Render(
        WeatherSnapshot snapshot,
        DashboardInteractionState state,
        int width,
        int height)
    {
        width = Math.Max(320, width);
        height = Math.Max(240, height);

        var sw = Stopwatch.StartNew();
        using var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        List<HitRegion> hitRegions;
        RectangleF hourlyPlot;
        using (var g = Graphics.FromImage(bitmap))
        {
            (hitRegions, hourlyPlot) = WeatherDashboardRenderer.Render(g, width, height, snapshot, state, EngineName);
        }
        sw.Stop();

        byte[] pixels = ExtractBgraPixels(bitmap);
        return new RenderedDashboardFrame(
            pixels,
            width,
            height,
            sw.Elapsed.TotalMilliseconds,
            EngineName,
            hitRegions,
            hourlyPlot.Left,
            hourlyPlot.Top,
            hourlyPlot.Width,
            hourlyPlot.Height,
            snapshot.Hourly.Count);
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
