using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;

namespace RedirectSample.Common;

/// <summary>
/// Custom <see cref="AssemblyLoadContext"/> that loads a precompiled third-party library
/// (built against <c>System.Drawing.Common</c>) and redirects its <c>System.Drawing.Common</c>
/// references to <c>System.Drawing.Skia</c> via a type-forwarding <c>System.Drawing.Common.dll</c> facade.
/// </summary>
public sealed class SkiaDrawingLoadContext : AssemblyLoadContext
{
    private static readonly Assembly s_skiaAssembly = typeof(System.Drawing.Bitmap).Assembly;
    private readonly AssemblyDependencyResolver _resolver;
    private readonly string _facadeAssemblyPath;
    private readonly bool _isolateLegacySystemDrawing;
    private Assembly? _facadeAssembly;
    private Assembly? _legacySystemDrawingAssembly;

    public SkiaDrawingLoadContext(
        string pluginAssemblyPath,
        string facadeAssemblyPath,
        bool hookDefaultContextForLegacyNetFramework = false)
        : base(nameof(SkiaDrawingLoadContext), isCollectible: false)
    {
        _resolver = new AssemblyDependencyResolver(pluginAssemblyPath);
        _facadeAssemblyPath = facadeAssemblyPath;
        _isolateLegacySystemDrawing = hookDefaultContextForLegacyNetFramework;

        if (hookDefaultContextForLegacyNetFramework)
        {
            // Legacy .NET Framework assemblies reference System.Drawing v4.0,
            // which forwards to System.Drawing.Common inside AssemblyLoadContext.Default.
            Default.Resolving += OnDefaultResolving;
        }
    }

    protected override Assembly? Load(AssemblyName assemblyName)
    {
        if (string.Equals(assemblyName.Name, "System.Drawing.Common", StringComparison.OrdinalIgnoreCase))
        {
            return _facadeAssembly ??= LoadFromAssemblyPath(_facadeAssemblyPath);
        }

        if (_isolateLegacySystemDrawing &&
            string.Equals(assemblyName.Name, "System.Drawing", StringComparison.OrdinalIgnoreCase))
        {
            string bclDrawingPath = Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "System.Drawing.dll");
            if (File.Exists(bclDrawingPath))
            {
                return _legacySystemDrawingAssembly ??= LoadFromAssemblyPath(bclDrawingPath);
            }
        }

        if (string.Equals(assemblyName.Name, "System.Drawing.Skia", StringComparison.OrdinalIgnoreCase))
        {
            return s_skiaAssembly;
        }

        string? assemblyPath = _resolver.ResolveAssemblyToPath(assemblyName);
        return assemblyPath is not null ? LoadFromAssemblyPath(assemblyPath) : null;
    }

    private Assembly? OnDefaultResolving(AssemblyLoadContext context, AssemblyName assemblyName)
    {
        if (string.Equals(assemblyName.Name, "System.Drawing.Common", StringComparison.OrdinalIgnoreCase))
        {
            return _facadeAssembly ??= context.LoadFromAssemblyPath(_facadeAssemblyPath);
        }

        return null;
    }
}
