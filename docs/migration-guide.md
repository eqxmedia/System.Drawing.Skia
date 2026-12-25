# Migrating from `System.Drawing.Common` & `libgdiplus`

Moving off Windows-only `System.Drawing.Common` (or fragile Linux `libgdiplus` containers) to **`System.Drawing.Skia`** does not require rewriting your rendering code. Because `System.Drawing.Skia` implements all **182 exported types** of `System.Drawing.Common` with 100% binary compatibility, most teams complete their migration in minutes instead of months.

---

## Why Migrate Now?

- **Drop `libgdiplus` for Good:** No more `apt-get install libgdiplus libc6-dev libx11-dev` in Dockerfiles, no native crashes under Linux concurrency, and no Alpine (`musl`) incompatibilities.
- **Keep Your Existing Codebase:** Zero namespace changes (`System.Drawing`, `System.Drawing.Drawing2D`, `System.Drawing.Imaging`, `System.Drawing.Text`, `System.Drawing.Printing`).
- **Faster Out of the Box:** 1.4x to 4.9x faster than native Windows GDI+ across graphics, typography, imaging, and third-party workloads.
- **Unblock Modern Deployment Targets:** Ship to Linux `x64`/`ARM64`, Alpine `musl`, FreeBSD, macOS, mobile, WebAssembly, and NativeAOT from one codebase.

---

## Step 1: Replace the Package Reference

Remove `System.Drawing.Common` and add `EQXMedia.System.Drawing.Skia`:

```bash
dotnet remove package System.Drawing.Common
dotnet add package EQXMedia.System.Drawing.Skia
```

Remove any `runtimeconfig.template.json` or `AppContext` switch that previously enabled legacy Unix `System.Drawing.Common` support:

```json
// No longer needed; remove this entry:
// "System.Drawing.EnableUnixSupport": true
```

---

## Step 2: Simplify Your Linux & Alpine Dockerfiles

### Before (`System.Drawing.Common` + `libgdiplus`)

```dockerfile
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
RUN apt-get update \
    && apt-get install -y --no-install-recommends libgdiplus libc6-dev libx11-dev \
    && rm -rf /var/lib/apt/lists/*
```

### After (`System.Drawing.Skia`)

```dockerfile
# Works on Debian, Ubuntu, RHEL/UBI, and even slim Alpine (musl) images:
FROM mcr.microsoft.com/dotnet/aspnet:10.0-alpine AS runtime
# Optional: install system fonts if your app does not bundle TTF/OTF fonts via PrivateFontCollection
RUN apk add --no-cache fontconfig ttf-dejavu
```

> **Tip:** On Alpine Linux (`musl`), SkiaSharp's native library loads automatically with zero `libgdiplus` or X11 packages required.

---

## Step 3: Font Strategy in Headless Linux Containers

Minimal Docker images often ship with zero preinstalled fonts (unlike Windows, which always has `Arial`, `Segoe UI`, and `Times New Roman`). To guarantee identical typography across Windows, Linux, and macOS:

1. **Best Practice (Zero-Dependency Deterministic Fonts):** Bundle your `.ttf` or `.otf` files with your app and load them through `PrivateFontCollection`:

```csharp
using System.Drawing;
using System.Drawing.Text;

using var fonts = new PrivateFontCollection();
fonts.AddFontFile(Path.Combine(AppContext.BaseDirectory, "Fonts", "Inter-Regular.ttf"));
fonts.AddFontFile(Path.Combine(AppContext.BaseDirectory, "Fonts", "Inter-Bold.ttf"));

using var font = new Font(fonts.Families[0], 14f, FontStyle.Bold);
```

2. **System Fonts Fallback:** If your code requests generic or classic Windows font names (`"Arial"`, `"Times New Roman"`, `"Courier New"`, `FontFamily.GenericSansSerif`), install a standard font package (`fonts-dejavu-core` or `fonts-liberation` on Debian/Ubuntu; `ttf-dejavu` or `font-liberation` on Alpine) so system font resolution maps cleanly.

---

## Step 4: Handling Third-Party NuGet Packages

If your solution references a precompiled third-party NuGet package that depends transitively on `System.Drawing.Common` (such as `ScottPlot 4`, `Svg.NET`, `TheArtOfDev.HtmlRenderer.WinForms`, `QRCoder`, or a reporting SDK):

- Use the lightweight **type-forwarding `System.Drawing.Common.dll` facade** so the unmodified third-party binary redirects straight into `System.Drawing.Skia` at build time or runtime.
- See the [Third-Party Library Redirection Guide](third-party-redirection.md) for copy-paste `.csproj` and `AssemblyLoadContext` recipes.

---

## Step 5: Gradual / Hybrid Windows Forms Migration

If you maintain a large Windows Forms desktop application and want to migrate incrementally:

- Keep Microsoft's `System.Drawing.Common` for legacy WinForms controls while routing charts, reports, or cross-platform plugins to `System.Drawing.Skia` inside a scoped `AssemblyLoadContext` (Option 3 in [Third-Party Library Redirection Guide](third-party-redirection.md)).
- When migrating the UI shell to Avalonia UI, reuse your `System.Drawing` rendering code directly on Avalonia's live Skia canvas with zero bitmap copies (see [Avalonia UI & SkiaSharp Interop](avalonia-and-skiasharp-interop.md)).

---

## Migration Verification Checklist

- [ ] Replace `System.Drawing.Common` with `EQXMedia.System.Drawing.Skia` (or wire the type-forwarding facade for third-party NuGet libraries).
- [ ] Remove `libgdiplus`, `libc6-dev`, and `System.Drawing.EnableUnixSupport` from Dockerfiles and runtime config.
- [ ] Bundle `.ttf`/`.otf` fonts via `PrivateFontCollection` (or install `fontconfig` + `ttf-dejavu` / `fonts-liberation`) in minimal containers.
- [ ] Verify multi-page TIFF, PDF printing (`PrintToFile = true`), and EMF/WMF metafile outputs on Linux CI runners.
- [ ] Run your unit tests and visual regression checks in `Release` mode.
