using System.Reflection;
using System.Runtime.Loader;

namespace ScottPlotRedirectSample.WinForms;

/// <summary>
/// Standard <see cref="AssemblyLoadContext"/> without redirection, letting the third-party
/// library bind to Microsoft's native <c>System.Drawing.Common</c> (Windows GDI+) for side-by-side comparison.
/// </summary>
internal sealed class NativeDrawingLoadContext : AssemblyLoadContext
{
    private readonly AssemblyDependencyResolver _resolver;

    public NativeDrawingLoadContext(string pluginAssemblyPath)
        : base(nameof(NativeDrawingLoadContext), isCollectible: false)
    {
        _resolver = new AssemblyDependencyResolver(pluginAssemblyPath);
    }

    protected override Assembly? Load(AssemblyName assemblyName)
    {
        if (string.Equals(assemblyName.Name, "System.Drawing.Common", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(assemblyName.Name, "System.Drawing", StringComparison.OrdinalIgnoreCase))
        {
            return null; // Fall back to AssemblyLoadContext.Default (Microsoft System.Drawing.Common)
        }

        string? assemblyPath = _resolver.ResolveAssemblyToPath(assemblyName);
        return assemblyPath is not null ? LoadFromAssemblyPath(assemblyPath) : null;
    }
}
