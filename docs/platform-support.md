# Cross-Platform & Target Framework (TFM) Support Guide

`System.Drawing.Skia` is designed as a 100% API-compatible, cross-platform drop-in replacement for `System.Drawing.Common` powered by SkiaSharp. This guide documents every supported Target Framework Moniker (TFM), platform-specific behavior, native dependencies, and source-build requirements.

For feature-specific deep dives, see:
- [Cross-Platform Printing & Print Preview Guide](printing.md) (`PrintDocument`, `StandardPrintController`, `PreviewPrintController`, WinSpool & CUPS)
- [Cross-Platform Screen Capture Guide](screen-capture.md) (`Graphics.CopyFromScreen`)
- [Cross-Platform GDI Handle Interop Guide](gdi-handle-interop.md) (`HBITMAP`, `HICON`, `HFONT`, `HDC`, `HWND`, `HPALETTE`)

---

## Supported TFMs & NuGet Package Assets

The `EQXMedia.System.Drawing.Skia` NuGet package ships `.NET 8`, `.NET 9`, `.NET 10`, and `.NET 11` assets across desktop, mobile, and browser targets:

| Platform | NuGet TFM Group (`X` = `8`, `9`, `10`, `11`) | Compiled Assembly | Minimum OS Version | Native SkiaSharp Asset Package |
| --- | --- | --- | --- | --- |
| **Portable / Linux / FreeBSD** | `netX.0` | `netX.0` | Any supported .NET 8 to 11 OS | `SkiaSharp.NativeAssets.Win32`, `.macOS`, `.Linux` |
| **Windows** | `netX.0-windows7.0` | `netX.0-windows` | Windows 7+ | `SkiaSharp.NativeAssets.Win32` |
| **macOS** | `netX.0-macos14.0` | `netX.0-macos` | macOS 14.0+ (works on 10.15+ via `netX.0`) | `SkiaSharp.NativeAssets.macOS` |
| **Android** | `netX.0-android34.0` | `netX.0-android` | Android 5.0 (API 21)+ | `SkiaSharp.NativeAssets.Android` |
| **iOS** | `netX.0-ios17.0` | `netX.0-ios` | iOS 15.0+ | `SkiaSharp.NativeAssets.iOS` |
| **Mac Catalyst** | `netX.0-maccatalyst17.0` | `netX.0-maccatalyst` | Mac Catalyst 15.0+ | `SkiaSharp.NativeAssets.MacCatalyst` |
| **tvOS** | `netX.0-tvos17.0` | `netX.0-tvos` | tvOS 15.0+ | `SkiaSharp.NativeAssets.tvOS` |
| **Browser / WebAssembly** | `netX.0-browser1.0` | `netX.0-browser` | Modern WASM-capable browsers | `SkiaSharp.NativeAssets.WebAssembly` |

> [!NOTE]
> All platform-specific assemblies expose the exact same public and protected `System.Drawing` API surface. No platform-specific public types or members are added, keeping binary compatibility with `System.Drawing.Common` intact.

---

## Platform Particularities

### Windows (`netX.0`, `netX.0-windows`)

- **Native GDI interop:** Uses genuine Win32 `gdi32.dll` and `user32.dll` handles for `Bitmap.GetHbitmap`, `Image.FromHbitmap`, `Bitmap.GetHicon`, `Bitmap.FromHicon`, `Bitmap.FromResource`, `Font.ToHfont`, `Font.FromHfont`, `Font.FromHdc`, `Graphics.GetHalftonePalette`, and `Graphics.CopyFromScreen`.
- **DPI awareness:** Screen capture coordinates and `Graphics.FromHwnd` / `FromHdc` metrics reflect the process DPI awareness mode. Enable Per-Monitor V2 DPI awareness in your application manifest for 1:1 physical coordinates on high-DPI displays.
- **Coexistence with `System.Drawing.Common`:** In Windows Forms (`Microsoft.WindowsDesktop.App`) hosts where Microsoft's `System.Drawing.Common.dll` is part of the shared framework, third-party libraries can be redirected to `System.Drawing.Skia` using a type-forwarding facade and custom `AssemblyLoadContext`. See [Using System.Drawing.Skia with Third-Party Libraries](../README.md#using-systemdrawingskia-with-third-party-libraries).

---

### Linux & FreeBSD (`netX.0`)

- **No `libgdiplus` required:** Rendering, imaging, and typography run purely on SkiaSharp without installing `libgdiplus` or Mono.
- **Minimal containers (Docker / Alpine / musl / distroless):** If no system fonts are installed via Fontconfig, `InstalledFontCollection` and font resolution fall back gracefully to the built-in fallback font registry. For deterministic typography in containers, bundle `.ttf`/`.otf` fonts and load them with `PrivateFontCollection`.
- **Display servers (X11 & Wayland):** `Graphics.CopyFromScreen` automatically detects `WAYLAND_DISPLAY` and uses native `libdbus-1.so.3` (`org.freedesktop.portal.Screenshot`) on Wayland, or `libX11.so.6` (`XGetImage`) on X11, on both Linux and FreeBSD. Display DPI detection (`Xft.dpi`, `GDK_SCALE`, `QT_SCALE_FACTOR`, and X11 screen metrics) also runs on both Linux and FreeBSD.
- **FreeBSD native SkiaSharp library:** Because NuGet.org does not publish an official `SkiaSharp.NativeAssets.FreeBSD` package, FreeBSD deployments should provide a native FreeBSD `libSkiaSharp.so` (for example via FreeBSD ports/pkg or in `/usr/local/lib` / the application directory).
- **Handle interop:** `GetHbitmap` / `FromHbitmap`, `GetHicon` / `FromHicon`, `ToHfont` / `FromHfont`, `GetHalftonePalette`, and `Graphics.FromHwnd` / `FromHdc` round-trip via an in-process managed handle table.

---

### macOS (`netX.0`, `netX.0-macos`)

- **Architecture:** Supports both Apple Silicon (`osx-arm64`) and Intel (`osx-x64`) via `SkiaSharp.NativeAssets.macOS`.
- **Screen capture:** Uses a 3-tier native pipeline (`ScreenCaptureKit` on macOS 14+ -> `CoreGraphics` -> `/usr/sbin/screencapture`) with no external Swift/C++ helper binaries. Requires the macOS **Screen Recording** privacy permission.
- **Handle interop:** Uses the cross-platform managed handle table for round-tripping `HBITMAP`, `HICON`, `HFONT`, and `HPALETTE` handles.

---

### Android (`netX.0-android`)

- **Minimum OS:** `SupportedOSPlatformVersion` is set to `21.0` (Android 5.0) so apps targeting phones, tablets, and Android TV / Google TV can reference it without version mismatches.
- **Automatic `Activity` tracking:** On load, a `[ModuleInitializer]` registers `Application.IActivityLifecycleCallbacks` so `Graphics.CopyFromScreen` can capture the active `Activity.Window` via `PixelCopy.Request` (API 26+) or `DecorView.Draw` (API 21 to 25) with zero setup.
- **Full-device screen capture:** Host apps with `FOREGROUND_SERVICE_MEDIA_PROJECTION` and user consent can register their `MediaProjection` via `AppContext.SetData("System.Drawing.Skia.Android.MediaProjection", projection)` (Android 14+ compliant `VirtualDisplay` reuse and `OnStop()` cleanup). See [docs/screen-capture.md](screen-capture.md#android-netx0-android).
- **Fonts:** System fonts are resolved via Android's Skia font manager; bundle custom `.ttf`/`.otf` fonts with `PrivateFontCollection` for exact cross-device typography.

---

### iOS & Mac Catalyst (`netX.0-ios`, `netX.0-maccatalyst`)

- **Minimum OS:** `SupportedOSPlatformVersion` is set to `15.0`.
- **Trimming & AOT:** Builds cleanly with the .NET iOS trim analyzer enabled (0 warnings). TypeConverter reflection overrides carry matching `[RequiresUnreferencedCode]` annotations matching `System.ComponentModel.TypeConverter`.
- **Screen capture:** Supports 3 tiers: (1) host-supplied `ScreenFrameProvider` (for ReplayKit Broadcast Upload Extensions / App Groups), (2) opt-in `RPScreenRecorder.StartCapture` via `AppContext.SetData("System.Drawing.Skia.iOS.UseReplayKit", true)`, and (3) automatic `UIWindow.Layer.RenderInContext` fallback. See [docs/screen-capture.md](screen-capture.md#ios-mac-catalyst--tvos-netx0-ios-netx0-maccatalyst-netx0-tvos).

---

### tvOS (`netX.0-tvos`)

- **Minimum OS:** `SupportedOSPlatformVersion` is set to `15.0`.
- **Screen capture:** Supports Tier 1 (`ScreenFrameProvider`) and Tier 3 (`UIWindow.Layer.RenderInContext`). Tier 2 (`RPScreenRecorder.StartCapture`) is omitted on tvOS because Apple does not support sample-buffer capture in tvOS ReplayKit.
- **Automatic workload detection:** When building from source, `netX.0-tvos` is included in `<TargetFrameworks>` automatically when the `tvos` workload pack is installed (or when `-p:IncludeTvosTarget=true` is passed), so developers without the `tvos` workload can restore and build all other targets without `NETSDK1147` errors.

---

### Browser / WebAssembly (`netX.0-browser`)

- **CSP safety:** All JavaScript interop uses pure `[JSImport]` DOM calls with no `eval` and no `data:` script URLs, making it compatible with strict Content Security Policies.
- **Fonts:** Browser WebAssembly sandboxes have no direct OS font folder access. Load bundled `.ttf`/`.otf` fonts via `PrivateFontCollection.AddMemoryFont(...)` for consistent text rendering.
- **Screen capture:** Uses a synchronous 3-tier pipeline (`ScreenFrameProvider` -> `getDisplayMedia()` `<video>` -> in-page `<canvas>`). Note that WebGL canvases read outside a render callback require `{ preserveDrawingBuffer: true }`, and plain HTML DOM outside `<canvas>` requires `getDisplayMedia()`. See [docs/screen-capture.md](screen-capture.md#browser--webassembly-netx0-browser).

---

## Known Platform Exceptions

- **`Bitmap.FromResource(IntPtr hinstance, string bitmapName)`:** Loads a native Win32 PE bitmap resource via `user32.dll` `LoadBitmapW`. Because non-Windows platforms do not have Win32 PE module resource tables, this method throws `PlatformNotSupportedException` outside Windows.
- **Printing (`System.Drawing.Printing`):** `StandardPrintController` prints natively via WinSpool on Windows, CUPS (`libcups.so.2`, `libcups.so.3`, or `lp`) on Linux, FreeBSD, and macOS, `Android.Print.PrintManager` on Android, Apple AirPrint (`UIPrintInteractionController`) on iOS and Mac Catalyst, a CSP-safe hidden print `<iframe>` (`window.print()`) on Browser/WebAssembly, and optional vector-PDF `PrintHandler` hooks across Android, iOS/Mac Catalyst/tvOS, and Browser, while exporting multi-page vector PDFs or multi-page TIFFs on every platform via `PrintToFile = true`. `PreviewPrintController` records vector-backed `Metafile` preview pages directly in memory across all platforms without querying an OS print spooler. See [docs/printing.md](printing.md).
- **Off-screen `Graphics.FromHdc` / `Graphics.FromHwnd`:** Returns an off-screen Skia-backed `Graphics` calibrated to the target DPI/dimensions rather than painting directly onto a live Win32 device context. To present rendered output to a native window, draw to a `Bitmap` and blit via `LockBits` or `GetHbitmap`.

---

## NativeAOT & IL Trimming

`System.Drawing.Skia` is compiled with `<IsAotCompatible>true</IsAotCompatible>`, enabling the .NET AOT, trimming, and single-file analyzers across every TFM with **0 warnings**:

- No dynamic code generation (`System.Reflection.Emit`, `Expression.Compile`), `Assembly.Load`, or `Activator.CreateInstance` calls.
- All P/Invoke declarations use blittable types and static entry points compatible with NativeAOT and Mono AOT (Android, iOS, Mac Catalyst, tvOS, WebAssembly).
- `TypeConverter` reflection overrides (`FontConverter.GetProperties`, `ImageConverter.GetProperties`) carry matching `[RequiresUnreferencedCode]` annotations matching `System.ComponentModel.TypeConverter`.

---

## Building from Source Across All TFMs

`Directory.Build.props` automatically selects `net8.0`, `net9.0`, `net10.0`, or `net11.0` based on the active .NET SDK (override with `-p:DotNetTargetFramework=net8.0`, `net9.0`, `net10.0`, or `net11.0`).

`System.Drawing.Skia.csproj` always builds `netX.0` and `netX.0-windows` (with `EnableWindowsTargeting=true` for cross-OS builds) and automatically includes each optional workload target (`browser`, `android`, `ios`, `maccatalyst`, `macos`, `tvos`) when its workload pack is installed for the active `DotNetTargetFramework`, or when forced via `-p:IncludeBrowserTarget=true`, `-p:IncludeAndroidTarget=true`, `-p:IncludeIosTarget=true`, `-p:IncludeMacCatalystTarget=true`, `-p:IncludeMacosTarget=true`, or `-p:IncludeTvosTarget=true`.

### Required Workloads

```bash
dotnet workload install android ios maccatalyst wasm-tools

# Optional: enables netX.0-tvos automatically
dotnet workload install tvos
```

### Android SDK API Levels

- `net8.0-android` requires **Android SDK API 34** (`android-34`).
- `net9.0-android` requires **Android SDK API 35** (`android-35`).
- `net10.0-android` requires **Android SDK API 36** (`android-36`).
- `net11.0-android` requires **Android SDK API 37** (`android-37`).

If an Android platform SDK is not installed locally, install it with:

```bash
dotnet build src/System.Drawing.Skia/System.Drawing.Skia.csproj -t:InstallAndroidDependencies -f net10.0-android -p:AcceptAndroidSDKLicenses=True
```

### Targeted Builds

```bash
# Build across .NET 8, 9, 10, and 11
dotnet build src/System.Drawing.Skia/System.Drawing.Skia.csproj -p:DotNetTargetFramework=net8.0
dotnet build src/System.Drawing.Skia/System.Drawing.Skia.csproj -p:DotNetTargetFramework=net9.0
dotnet build src/System.Drawing.Skia/System.Drawing.Skia.csproj -p:DotNetTargetFramework=net10.0
dotnet build src/System.Drawing.Skia/System.Drawing.Skia.csproj -p:DotNetTargetFramework=net11.0
```
