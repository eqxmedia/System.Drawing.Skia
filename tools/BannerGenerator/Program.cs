namespace BannerGenerator;

internal static class Program
{
    private static int Main(string[] args)
    {
        string outputPath = args.Length > 0 && !string.IsNullOrWhiteSpace(args[0])
            ? Path.GetFullPath(args[0])
            : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "docs", "images", "readme-banner.png"));

        BannerRenderer.RenderToFile(outputPath);
        Console.WriteLine($"Generated README banner ({BannerRenderer.BannerWidth}x{BannerRenderer.BannerHeight}) at: {outputPath}");
        return 0;
    }
}
