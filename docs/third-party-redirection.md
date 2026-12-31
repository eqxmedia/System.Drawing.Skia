# Using System.Drawing.Skia with Third-Party Libraries

When your application depends on a precompiled third-party NuGet package (such as `ScottPlot` 4.x, `Svg.NET`, `TheArtOfDev.HtmlRenderer`, `QRCoder`, or a reporting/PDF library) that was built against `System.Drawing.Common`, .NET's `AssemblyLoadContext` enforces that any resolved assembly must have the **same simple name** (`System.Drawing.Common`) as the requested assembly (returning `System.Drawing.Skia.dll` directly from `AssemblyLoadContext.Load` or `Resolving` throws `InvalidOperationException: Resolved assembly's simple name must be the same as of the requested assembly`).

To satisfy that rule cleanly, reference the official **`EQXMedia.System.Drawing.Skia.Facade`** NuGet package (which ships a binary-compatible `System.Drawing.Common.dll` forwarding all `System.Drawing.*` types to `System.Drawing.Skia` via `[assembly: TypeForwardedTo(...)]`, plus MSBuild conflict-resolution targets) using one of the three wiring approaches below.

---

## Option 1: Direct Build-Time Replacement via `EQXMedia.System.Drawing.Skia.Facade` (Recommended for Cross-Platform / NativeAOT)

Add `EQXMedia.System.Drawing.Skia.Facade` to your application or bridge package. Its MSBuild `.props` and `.targets` automatically prefer the facade `System.Drawing.Common.dll` over any transitive Microsoft `System.Drawing.Common` NuGet package asset at compile time, runtime, and publish time:

```xml
<ItemGroup>
  <PackageReference Include="EQXMedia.System.Drawing.Skia.Facade" Version="1.1.2" />
  <PackageReference Include="ScottPlot" Version="4.1.74" />
</ItemGroup>
```

- **Pros:** Single NuGet reference with zero boilerplate or duplicate facade projects; zero runtime hooks; works across Linux, FreeBSD, macOS, Windows, Android, iOS, Mac Catalyst, tvOS, and WebAssembly; fully compatible with NativeAOT, trimming, and single-file publishing; no type-identity boundary issues between your app and the third-party library.
- **Cons:** Replaces `System.Drawing.Common` app-wide (cannot be used directly inside a native Windows `Microsoft.WindowsDesktop.App` WinForms host where Microsoft's `System.Drawing.Common.dll` is loaded from the desktop shared framework; use Option 3 for hybrid native WinForms hosts).

---

## Option 2: App-Wide Runtime Redirection with `AssemblyLoadContext.Default.Resolving`

If you want to keep `System.Drawing.Common.dll` (the facade) in a subfolder (such as `facade/System.Drawing.Common.dll`) and resolve it on demand at startup, exclude the transitive NuGet asset and register a `[ModuleInitializer]`:

```csharp
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

internal static class SystemDrawingSkiaRedirect
{
    private static readonly string s_facadePath =
        Path.Combine(AppContext.BaseDirectory, "facade", "System.Drawing.Common.dll");

    [ModuleInitializer]
    internal static void Initialize()
    {
        AssemblyLoadContext.Default.Resolving += static (context, assemblyName) =>
        {
            if (string.Equals(assemblyName.Name, "System.Drawing.Common", StringComparison.OrdinalIgnoreCase))
            {
                return context.LoadFromAssemblyPath(s_facadePath);
            }

            return null;
        };
    }
}
```

- **Pros:** Keeps the facade assembly out of the root output directory; applies automatically across all third-party libraries in the process without custom plugin loading code.
- **Cons:** Relies on runtime `AssemblyLoadContext` resolution (not supported under NativeAOT); requires `ExcludeAssets="all"` on `System.Drawing.Common` (and will not fire if `System.Drawing.Common.dll` is already provided by the `Microsoft.WindowsDesktop.App` shared framework).

---

## Option 3: Scoped Redirection with a Custom `AssemblyLoadContext` (Hybrid Windows Forms / Plugin Hosts)

When your application already uses Microsoft's `System.Drawing.Common` in the default context (for example, a native Windows `System.Windows.Forms` app or a plugin host) and you want a specific third-party library to render through `System.Drawing.Skia`, load that library inside a dedicated `AssemblyLoadContext` that returns the type-forwarding facade. See the working WinForms and cross-platform Avalonia samples in [`src/samples/RedirectSamples/`](../src/samples/RedirectSamples/).

```csharp
extern alias SkiaShim;

using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;

internal sealed class SkiaDrawingLoadContext : AssemblyLoadContext
{
    private static readonly Assembly s_skiaAssembly = typeof(SkiaShim::System.Drawing.Bitmap).Assembly;
    private readonly AssemblyDependencyResolver _resolver;
    private readonly string _facadeAssemblyPath;
    private readonly bool _isolateLegacySystemDrawing;
    private Assembly? _facadeAssembly;
    private Assembly? _legacySystemDrawingAssembly;

    public SkiaDrawingLoadContext(
        string pluginAssemblyPath,
        string facadeAssemblyPath,
        bool isolateLegacySystemDrawing = false)
        : base(nameof(SkiaDrawingLoadContext), isCollectible: false)
    {
        _resolver = new AssemblyDependencyResolver(pluginAssemblyPath);
        _facadeAssemblyPath = facadeAssemblyPath;
        _isolateLegacySystemDrawing = isolateLegacySystemDrawing;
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
}
```

- **Pros:** Works even inside native Windows Forms (`Microsoft.WindowsDesktop.App`) apps where `System.Drawing.Common.dll` is part of the shared framework; isolates redirection to a single library or plugin so both engines can coexist side by side; supports legacy `.NET Framework` assemblies referencing `System.Drawing` v4.0 (such as `HtmlRenderer.WinForms`) via `isolateLegacySystemDrawing: true`; supports collectible/unloadable plugins.
- **Cons:** Requires loading the third-party library through the custom `AssemblyLoadContext` and passing primitive/serialized data (such as PNG `byte[]`) across the context boundary; not supported under NativeAOT.

---

## Comparison Summary

| Approach | Setup Effort | NativeAOT / Trimming | Works in WinForms (`WindowsDesktop.App`) | Isolated per Library | Best For |
| --- | --- | --- | --- | --- | --- |
| **1. Direct Build-Time Facade** | Low | Yes | No | No (app-wide) | Cross-platform server, Avalonia, mobile, and NativeAOT apps |
| **2. `AssemblyLoadContext.Default.Resolving` + Facade** | Low | No | No | No (app-wide) | Dynamic resolution without placing the facade in the root output folder |
| **3. Custom `AssemblyLoadContext` + Facade** | Medium | No | Yes | Yes | Hybrid Windows Forms apps and isolated plugin hosts |

---

## Working Samples

See [Samples & Visual Parity Showcase](samples.md#4-scottplotredirectsample) and [`src/samples/RedirectSamples/`](../src/samples/RedirectSamples/) for complete working WinForms and cross-platform Avalonia apps redirecting unmodified **`ScottPlot 4.1.74`**, **`Svg.NET 3.4.8`**, **`TheArtOfDev.HtmlRenderer 1.6.1`**, and **`QRCoder 1.10.0`** packages.
