extern alias SkiaShim;

using System.Reflection;
using System.Runtime.Loader;

namespace ScottPlotRedirectSample.WinForms;

/// <summary>
/// Custom <see cref="AssemblyLoadContext"/> that loads a precompiled third-party library
/// (built against <c>System.Drawing.Common</c>) and redirects its <c>System.Drawing.Common</c>
/// references to <c>System.Drawing.Skia</c> via a type-forwarding <c>System.Drawing.Common.dll</c> facade
/// (satisfying .NET's simple-name validation rule in <see cref="AssemblyLoadContext"/>).
/// </summary>
internal sealed class SkiaDrawingLoadContext : AssemblyLoadContext
{
    private static readonly Assembly s_skiaAssembly = typeof(SkiaShim::System.Drawing.Bitmap).Assembly;
    private readonly AssemblyDependencyResolver _resolver;
    private readonly string _facadeAssemblyPath;
    private Assembly? _facadeAssembly;

    public SkiaDrawingLoadContext(string pluginAssemblyPath, string facadeAssemblyPath)
        : base(nameof(SkiaDrawingLoadContext), isCollectible: false)
    {
        _resolver = new AssemblyDependencyResolver(pluginAssemblyPath);
        _facadeAssemblyPath = facadeAssemblyPath;
    }

    protected override Assembly? Load(AssemblyName assemblyName)
    {
        if (string.Equals(assemblyName.Name, "System.Drawing.Common", StringComparison.OrdinalIgnoreCase))
        {
            return _facadeAssembly ??= LoadFromAssemblyPath(_facadeAssemblyPath);
        }

        if (string.Equals(assemblyName.Name, "System.Drawing.Skia", StringComparison.OrdinalIgnoreCase))
        {
            return s_skiaAssembly;
        }

        string? assemblyPath = _resolver.ResolveAssemblyToPath(assemblyName);
        return assemblyPath is not null ? LoadFromAssemblyPath(assemblyPath) : null;
    }
}
