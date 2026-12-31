# EQXMedia.System.Drawing.Skia.Facade

[![NuGet Version](https://img.shields.io/nuget/v/EQXMedia.System.Drawing.Skia.Facade.svg)](https://www.nuget.org/packages/EQXMedia.System.Drawing.Skia.Facade/) [![NuGet Downloads](https://img.shields.io/nuget/dt/EQXMedia.System.Drawing.Skia.Facade.svg)](https://www.nuget.org/packages/EQXMedia.System.Drawing.Skia.Facade/) [![License](https://img.shields.io/github/license/eqxmedia/System.Drawing.Skia.svg)](https://github.com/eqxmedia/System.Drawing.Skia/blob/v1.1.2/LICENSE)

**Run precompiled `System.Drawing.Common` libraries on top of [`EQXMedia.System.Drawing.Skia`](https://www.nuget.org/packages/EQXMedia.System.Drawing.Skia/) without recompiling them.**

This package ships a single, tiny assembly named **`System.Drawing.Common.dll`** that contains no drawing code at all. Every public type it exposes is a `[TypeForwardedTo]` pointing at `System.Drawing.Skia.dll`. When a third-party binary asks the runtime for `System.Drawing.Common`, it gets this facade, and every `Bitmap`, `Graphics`, `Font`, `Pen`, `Metafile`, `PrintDocument` (and so on) it touches is transparently served by the Skia-based implementation.

> [!NOTE]
> If you own the source code that uses `System.Drawing`, you most likely do **not** need this package. Reference `EQXMedia.System.Drawing.Skia` directly instead. The facade exists for code you **cannot** recompile.

---

## Table of Contents

- [How It Works](#how-it-works)
- [Installation](#installation)
- [Examples](#examples)
- [Pros](#pros)
- [Cons](#cons)
- [Pitfalls](#pitfalls)
- [When Not to Use It](#when-not-to-use-it)
- [Configuration Reference](#configuration-reference)
- [Symbols & Debugging](#symbols--debugging)
- [Troubleshooting](#troubleshooting)
- [Supported Target Frameworks](#supported-target-frameworks)

---

## How It Works

```text
 ┌──────────────────────────────┐        ┌─────────────────────────────────┐        ┌──────────────────────────┐
 │ Precompiled 3rd-party DLL    │  refs  │ System.Drawing.Common.dll       │ fwd'd  │ System.Drawing.Skia.dll  │
 │ (e.g. QRCoder, ScottPlot 4,  │ ─────▶ │ (this facade, v10.0.0.0)        │ ─────▶ │ (real implementation on  │
 │  Svg.NET, HtmlRenderer, ...) │        │ [TypeForwardedTo] only, no code │        │  SkiaSharp, no GDI+)     │
 └──────────────────────────────┘        └─────────────────────────────────┘        └──────────────────────────┘
```

The facade's assembly identity matches the official contract exactly:

| Property | Value |
| --- | --- |
| Simple name | `System.Drawing.Common` |
| Assembly version | `10.0.0.0` |
| Public key token | `cc7b13ffcd2ddd51` (public-signed) |
| Contents | `[assembly: TypeForwardedTo(...)]` for every exported `System.Drawing.Common` type |

Because the identity matches, existing binaries bind to it with no binding redirects, no IL rewriting, and no recompilation.

The package also ships MSBuild `build/` and `buildTransitive/` assets that run automatically when the package is referenced (directly **or** transitively). They:

1. Add `EQXMedia.System.Drawing.Skia.Facade` to `PackageConflictPreferredPackages` so the facade wins NuGet asset conflicts.
2. Remove any compile, runtime, and publish assets that originate from Microsoft's `System.Drawing.Common` NuGet package, so only the facade ends up in `bin/`, `publish/`, and `*.deps.json`.

---

## Installation

```bash
dotnet add package EQXMedia.System.Drawing.Skia.Facade
```

or in your project file:

```xml
<ItemGroup>
  <PackageReference Include="EQXMedia.System.Drawing.Skia.Facade" Version="1.1.2" />
</ItemGroup>
```

`EQXMedia.System.Drawing.Skia` is pulled in automatically as a dependency. You do not need to add it separately (it does no harm if you do).

---

## Examples

### 1. Run an unmodified Windows-era NuGet package on Linux

`QRCoder 1.10.0` is compiled against `System.Drawing.Common` and throws `PlatformNotSupportedException` on Linux and macOS with Microsoft's implementation. With the facade it runs unchanged:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="QRCoder" Version="1.10.0" />
    <PackageReference Include="EQXMedia.System.Drawing.Skia.Facade" Version="1.1.2" />
  </ItemGroup>
</Project>
```

```csharp
using System.Drawing;
using System.Drawing.Imaging;
using QRCoder;

using var generator = new QRCodeGenerator();
using QRCodeData data = generator.CreateQrCode("https://www.eqxmedia.com/", QRCodeGenerator.ECCLevel.Q);
using var qrCode = new QRCode(data);

// QRCode.GetGraphic is precompiled IL that calls System.Drawing.Common.
// The facade forwards every call to System.Drawing.Skia.
using Bitmap bitmap = qrCode.GetGraphic(pixelsPerModule: 20);
bitmap.Save("qr.png", ImageFormat.Png);
```

The same project builds and runs in a plain `mcr.microsoft.com/dotnet/runtime:10.0-alpine` container with no `libgdiplus` installed.

### 2. Verify at runtime that the facade is active

A quick sanity check you can drop into a health endpoint or a unit test:

```csharp
using System.Drawing;
using System.Reflection;

AssemblyName contract = typeof(Bitmap).Assembly.GetName();

Console.WriteLine($"Bitmap is implemented by: {contract.Name} {contract.Version}");
// Expected: "Bitmap is implemented by: System.Drawing.Skia 1.1.2.0"

Assembly facade = Assembly.Load("System.Drawing.Common, Version=10.0.0.0, Culture=neutral, PublicKeyToken=cc7b13ffcd2ddd51");
Console.WriteLine($"Contract assembly loaded from: {facade.Location}");
// Expected: a path inside your app's output folder, not inside Microsoft.WindowsDesktop.App
```

If the first line prints `System.Drawing.Common`, Microsoft's GDI+ implementation was loaded instead. See [Troubleshooting](#troubleshooting).

### 3. Ship a library that flows the facade to its consumers

If you publish a NuGet package that depends on a precompiled `System.Drawing.Common` library, flow the facade to your consumers so they don't have to know about it:

```xml
<ItemGroup>
  <!-- PrivateAssets="none" makes the facade and its buildTransitive targets flow to consumers. -->
  <PackageReference Include="EQXMedia.System.Drawing.Skia.Facade" Version="1.1.2" PrivateAssets="none" />
</ItemGroup>
```

Because the package ships `buildTransitive/` targets, Microsoft's `System.Drawing.Common` assets are stripped in the **consuming application** too, even if it never references the facade directly.

### 4. Use real GDI+ on Windows and Skia everywhere else

Multi-targeting projects can keep Microsoft's implementation for the Windows TFM and use the facade for everything else:

```xml
<PropertyGroup>
  <TargetFrameworks>net10.0;net10.0-windows</TargetFrameworks>
</PropertyGroup>

<ItemGroup Condition="'$(TargetFramework)' == 'net10.0-windows'">
  <PackageReference Include="System.Drawing.Common" Version="10.0.0" />
</ItemGroup>

<ItemGroup Condition="'$(TargetFramework)' != 'net10.0-windows'">
  <PackageReference Include="EQXMedia.System.Drawing.Skia.Facade" Version="1.1.2" />
</ItemGroup>
```

### 5. Temporarily opt out without removing the package

Useful for A/B comparisons against GDI+ or for isolating a rendering regression:

```bash
dotnet build -p:SystemDrawingSkiaFacadeEnabled=false
```

or permanently for one project or configuration:

```xml
<PropertyGroup Condition="'$(Configuration)' == 'GdiPlusBaseline'">
  <SystemDrawingSkiaFacadeEnabled>false</SystemDrawingSkiaFacadeEnabled>
</PropertyGroup>
```

> [!IMPORTANT]
> Opting out only disables the MSBuild conflict-resolution targets. If no other package supplies `System.Drawing.Common`, the facade assembly is still the one that gets copied. Add an explicit `System.Drawing.Common` package reference in the opted-out configuration if you want Microsoft's implementation.

### 6. Load a legacy plugin with a scoped `AssemblyLoadContext`

When only a plugin (not your whole app) needs redirecting, you can resolve `System.Drawing.Common` to the facade inside an isolated load context:

```csharp
using System.Reflection;
using System.Runtime.Loader;

internal sealed class SkiaDrawingPluginContext : AssemblyLoadContext
{
    private readonly AssemblyDependencyResolver _resolver;
    private readonly string _facadePath;

    public SkiaDrawingPluginContext(string pluginPath, string facadePath)
        : base(isCollectible: true)
    {
        _resolver = new AssemblyDependencyResolver(pluginPath);
        _facadePath = facadePath;
    }

    protected override Assembly? Load(AssemblyName assemblyName)
    {
        if (string.Equals(assemblyName.Name, "System.Drawing.Common", StringComparison.Ordinal))
        {
            return LoadFromAssemblyPath(_facadePath);
        }

        string? path = _resolver.ResolveAssemblyToPath(assemblyName);
        return path is null ? null : LoadFromAssemblyPath(path);
    }
}
```

More variations are covered in the [Third-Party Library Redirection Guide](https://github.com/eqxmedia/System.Drawing.Skia/blob/v1.1.2/docs/third-party-redirection.md).

---

## Pros

- **Zero recompilation.** Closed-source, abandoned, or vendor-locked binaries keep working exactly as shipped.
- **Truly cross-platform.** Windows, Linux (glibc and musl/Alpine, x64 and ARM64), FreeBSD, macOS, Android, iOS, Mac Catalyst, tvOS, and WebAssembly from one package.
- **No native GDI+ dependency.** No `gdiplus.dll`, no `libgdiplus`, no `apt install libgdiplus` in your Dockerfile, no cross-distro rendering drift.
- **Exact binary contract.** Same simple name, version, and public key token as the official assembly, so no binding redirects or `app.config` tricks are needed.
- **Automatic conflict resolution.** Transitive `System.Drawing.Common` references from other packages are removed at build, run, and publish time, including in downstream consumers via `buildTransitive`.
- **Negligible overhead.** Type forwarding is resolved once by the runtime when a type is first loaded. There is no wrapper, proxy, or extra call per method.
- **NativeAOT and trimming friendly.** The facade is marked `IsAotCompatible` and forwarded types are preserved by the trimmer like any other referenced type.
- **Fast and visually close.** Inherits `System.Drawing.Skia`'s performance (faster than Windows GDI+ on every CI suite) and visual parity (97%+ average pixel match against GDI+).

## Cons

- **It is not GDI+.** Output is visually very close but not always bit-identical. Anti-aliasing, ClearType vs. grayscale text, and font hinting can differ by a few pixels.
- **Global effect.** Every assembly in the process that asks for `System.Drawing.Common` gets the Skia implementation. You cannot (without an `AssemblyLoadContext`) use GDI+ for one library and Skia for another.
- **An extra layer to reason about.** Developers debugging a rendering issue must know that `System.Drawing.Common` in their stack trace or `deps.json` is really `System.Drawing.Skia`.
- **Native-handle limitations.** `HDC`, `HBITMAP`, `HICON`, `HFONT` interop is emulated cross-platform. Code that passes those handles to arbitrary native Win32 APIs may not behave identically. See the [GDI Handle Interop Guide](https://github.com/eqxmedia/System.Drawing.Skia/blob/v1.1.2/docs/gdi-handle-interop.md).
- **Larger deployment than nothing.** SkiaSharp native binaries (`libSkiaSharp`) are added to your output for each runtime identifier you publish.

---

## Pitfalls

### 1. Windows Desktop SDK projects (`<UseWindowsForms>` / `<UseWPF>`)

Projects that set `<UseWindowsForms>true</UseWindowsForms>` or `<UseWPF>true</UseWPF>` reference the **`Microsoft.WindowsDesktop.App` shared framework**, which contains Microsoft's own `System.Drawing.Common.dll`. Shared-framework assemblies are resolved by the host independently of NuGet assets, so the facade's MSBuild targets cannot remove it, and depending on assembly/file versions the runtime may load Microsoft's copy instead of the facade.

You will typically see compile errors like:

```text
error CS0433: The type 'Graphics' exists in both 'System.Drawing.Common, Version=10.0.0.0, ...'
              and 'System.Drawing.Skia, Version=1.1.2.0, ...'
```

**Fix:** don't combine the facade with the real Windows Desktop framework. Keep WinForms/WPF projects on Microsoft's `System.Drawing.Common`, and move the drawing code that must run cross-platform into a separate project that targets a non-`-windows` TFM and references the facade (or `EQXMedia.System.Drawing.Skia`).

### 2. Referencing both the facade and `System.Drawing.Skia` types by assembly-qualified name

The real types live in `System.Drawing.Skia`. Code that builds types from strings with an explicit assembly name keeps working thanks to forwarding:

```csharp
// Works: the runtime follows the TypeForwardedTo.
Type? t = Type.GetType("System.Drawing.Bitmap, System.Drawing.Common");
```

But **comparisons** of assembly names will not match what you might expect:

```csharp
// False with the facade: the implementing assembly is System.Drawing.Skia.
bool isCommon = typeof(Bitmap).Assembly.GetName().Name == "System.Drawing.Common";
```

Audit code that checks `Assembly.GetName().Name`, `Type.AssemblyQualifiedName`, or `Assembly.Location` for `System.Drawing.Common`.

### 3. Libraries that P/Invoke `gdiplus.dll` directly

The facade only redirects **managed** `System.Drawing.Common` calls. A library that calls `[DllImport("gdiplus.dll")]` itself (for example `GdipCreateBitmapFromScan0`) bypasses `System.Drawing` entirely and will still fail on non-Windows platforms. The facade cannot fix that.

### 4. `System.Drawing.Primitives` types are not redirected

`Point`, `PointF`, `Size`, `SizeF`, `Rectangle`, `RectangleF`, `Color`, and `KnownColor` are part of the .NET runtime itself (`System.Drawing.Primitives`), not of `System.Drawing.Common`. They are shared unchanged between your code, third-party code, and `System.Drawing.Skia`. That is intentional and correct, but it means you will never see those types "moved" to `System.Drawing.Skia` when inspecting assemblies.

### 5. Fonts in containers and minimal images

GDI+ on Windows always finds Arial, Segoe UI, and friends. A slim Linux container has almost no fonts. Text rendered by a third-party library may fall back to a different family and change metrics or layout. Install the fonts you need (for example `fonts-dejavu`, `ttf-mscorefonts-installer`) or load them via `PrivateFontCollection`. See the [Migration Guide](https://github.com/eqxmedia/System.Drawing.Skia/blob/v1.1.2/docs/migration-guide.md).

### 6. Explicit `System.Drawing.Common` references with `PrivateAssets` or `ExcludeAssets`

The conflict-resolution targets match items by `NuGetPackageId`. Assets added in unusual ways (a raw `<Reference Include="...\System.Drawing.Common.dll" />`, a `HintPath`, or files copied by custom targets) are **not** removed. Remove those manually and let NuGet resolve the facade.

### 7. Forgetting `PrivateAssets="none"` in libraries

If your library references the facade with the default `PrivateAssets` (or `PrivateAssets="all"`), consumers won't get the facade or its `buildTransitive` targets, and the consuming application will load Microsoft's `System.Drawing.Common` (or fail on Linux). See [Example 3](#3-ship-a-library-that-flows-the-facade-to-its-consumers).

### 8. Pixel-exact snapshot tests

Golden-image tests recorded against GDI+ will usually fail by a small percentage of pixels. Use a tolerance (for example a per-channel delta of `±12`) or re-record baselines with the facade enabled.

---

## When Not to Use It

| Situation | Use this instead |
| --- | --- |
| You own the source code that uses `System.Drawing` | Reference [`EQXMedia.System.Drawing.Skia`](https://www.nuget.org/packages/EQXMedia.System.Drawing.Skia/) directly |
| Windows-only app that must match GDI+ output bit-for-bit (regulated documents, legacy print layouts) | Keep Microsoft's `System.Drawing.Common` |
| Classic WinForms/WPF app on Windows using `Microsoft.WindowsDesktop.App` | Keep Microsoft's `System.Drawing.Common` |
| .NET Framework 4.x or `netstandard2.0`-only consumers | Not supported. The facade targets .NET 8 through .NET 11 only |
| A dependency P/Invokes `gdiplus.dll` / `gdi32.dll` directly for drawing | The facade can't help. Replace or wrap that dependency |
| You need GDI+ in one plugin and Skia in another, in the same process | Use separate `AssemblyLoadContext`s ([Example 6](#6-load-a-legacy-plugin-with-a-scoped-assemblyloadcontext)) instead of a global package reference |
| Your app only uses `Point`, `Size`, `Rectangle`, or `Color` | You don't need any `System.Drawing.Common` implementation at all |

---

## Configuration Reference

| MSBuild property | Default | Description |
| --- | --- | --- |
| `SystemDrawingSkiaFacadeEnabled` | `true` | When `true`, prefers the facade in NuGet conflict resolution and strips Microsoft `System.Drawing.Common` package assets from compile, runtime, and publish item groups. Set to `false` to disable. |

Inspect what was resolved:

```bash
# Which packages bring in System.Drawing.Common?
dotnet list package --include-transitive | grep -i drawing

# Which System.Drawing.Common ended up in the app?
grep -A3 '"System.Drawing.Common' bin/Release/net10.0/YourApp.deps.json
```

With the facade active, `YourApp.deps.json` lists `System.Drawing.Common.dll` under `EQXMedia.System.Drawing.Skia.Facade` and no entry for Microsoft's `System.Drawing.Common` package.

---

## Symbols & Debugging

The facade is published with a matching **symbol package** (`EQXMedia.System.Drawing.Skia.Facade.<version>.snupkg`) on nuget.org. Portable PDBs embed all sources and are built with `ContinuousIntegrationBuild` for deterministic paths.

To step through code:

1. In Visual Studio, enable **Tools → Options → Debugging → Symbols → NuGet.org Symbol Server**, and disable **Enable Just My Code**.
   In Rider, enable **Settings → Build, Execution, Deployment → Debugger → Symbols → Use NuGet.org symbol server**.
2. Step into a `System.Drawing` call made by a third-party library.

Because the facade contains only type forwards, its PDB is intentionally tiny. You will land directly in **`System.Drawing.Skia`** source, whose symbols come from the [`EQXMedia.System.Drawing.Skia`](https://www.nuget.org/packages/EQXMedia.System.Drawing.Skia/) symbol package. Make sure that package's `.snupkg` is reachable too (it is on nuget.org by default).

---

## Troubleshooting

| Symptom | Likely cause | Fix |
| --- | --- | --- |
| `PlatformNotSupportedException: System.Drawing.Common is not supported on this platform` | Microsoft's `System.Drawing.Common` was loaded instead of the facade | Check `deps.json`; ensure the facade is referenced by the **app** (or flowed with `PrivateAssets="none"`), and that no raw `<Reference>`/`HintPath` copies Microsoft's DLL |
| `CS0433: The type 'X' exists in both 'System.Drawing.Common' and 'System.Drawing.Skia'` | Project also references `Microsoft.WindowsDesktop.App` (`UseWindowsForms`/`UseWPF`) | See [Pitfall 1](#1-windows-desktop-sdk-projects-usewindowsforms--usewpf) |
| `DllNotFoundException: libSkiaSharp` | SkiaSharp native assets for your RID were not published | Publish with the correct `-r <rid>`; for Linux add `SkiaSharp.NativeAssets.Linux` (or `.Linux.NoDependencies`) if your environment needs it |
| Text looks different or overflows on Linux | Missing fonts | See [Pitfall 5](#5-fonts-in-containers-and-minimal-images) |
| Library still fails on Linux with `gdiplus` in the message | The library P/Invokes GDI+ directly | See [Pitfall 3](#3-libraries-that-pinvoke-gdiplusdll-directly) |

---

## Supported Target Frameworks

| .NET | Desktop & Server | Windows 7 | macOS | Android | iOS | Mac Catalyst | tvOS | Browser (WASM) |
| --- | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: |
| .NET 8 | `net8.0` | `net8.0-windows7.0` | `net8.0-macos14.0` | `net8.0-android34.0` | `net8.0-ios17.0` | `net8.0-maccatalyst17.0` | `net8.0-tvos17.0` | `net8.0-browser1.0` |
| .NET 9 | `net9.0` | `net9.0-windows7.0` | `net9.0-macos14.0` | `net9.0-android34.0` | `net9.0-ios17.0` | `net9.0-maccatalyst17.0` | `net9.0-tvos17.0` | `net9.0-browser1.0` |
| .NET 10 | `net10.0` | `net10.0-windows7.0` | `net10.0-macos14.0` | `net10.0-android34.0` | `net10.0-ios17.0` | `net10.0-maccatalyst17.0` | `net10.0-tvos17.0` | `net10.0-browser1.0` |
| .NET 11 | `net11.0` | `net11.0-windows7.0` | `net11.0-macos14.0` | `net11.0-android34.0` | `net11.0-ios17.0` | `net11.0-maccatalyst17.0` | `net11.0-tvos17.0` | `net11.0-browser1.0` |

---

## Related Links

- [System.Drawing.Skia main README](https://github.com/eqxmedia/System.Drawing.Skia/blob/v1.1.2/README.md)
- [Third-Party Library Redirection Guide](https://github.com/eqxmedia/System.Drawing.Skia/blob/v1.1.2/docs/third-party-redirection.md)
- [Migration Guide (`System.Drawing.Common` & `libgdiplus`)](https://github.com/eqxmedia/System.Drawing.Skia/blob/v1.1.2/docs/migration-guide.md)
- [Samples & Visual Parity Showcase](https://github.com/eqxmedia/System.Drawing.Skia/blob/v1.1.2/docs/samples.md)
- [Performance, NativeAOT & Trimming Guide](https://github.com/eqxmedia/System.Drawing.Skia/blob/v1.1.2/docs/performance-and-aot.md)

---

Copyright © 2026 EQX Media B.V. Licensed under the [MIT License](https://github.com/eqxmedia/System.Drawing.Skia/blob/v1.1.2/LICENSE).
