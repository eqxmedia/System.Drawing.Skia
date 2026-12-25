using System.Reflection;
using System.Runtime.Loader;

namespace System.Drawing.Skia.ParityGate;

internal sealed class NativePluginLoadContext : AssemblyLoadContext
{
    private readonly AssemblyDependencyResolver _resolver;

    public NativePluginLoadContext(string pluginAssemblyPath)
        : base(nameof(NativePluginLoadContext), isCollectible: false)
    {
        _resolver = new AssemblyDependencyResolver(pluginAssemblyPath);
    }

    protected override Assembly? Load(AssemblyName assemblyName)
    {
        if (string.Equals(assemblyName.Name, "System.Drawing.Common", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(assemblyName.Name, "System.Drawing", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        string? assemblyPath = _resolver.ResolveAssemblyToPath(assemblyName);
        return assemblyPath is not null ? LoadFromAssemblyPath(assemblyPath) : null;
    }
}
