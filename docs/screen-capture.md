# Cross-Platform Screen Capture (`Graphics.CopyFromScreen`)

`System.Drawing.Skia` implements `Graphics.CopyFromScreen` across desktop, mobile, and browser targets while remaining 100% binary compatible with `System.Drawing.Common`.

## Quick Start

Standard `System.Drawing` call sites work without platform-specific code:

```csharp
using System.Drawing;
using System.Drawing.Imaging;

using var bitmap = new Bitmap(800, 600);
using var graphics = Graphics.FromImage(bitmap);

graphics.CopyFromScreen(0, 0, 0, 0, bitmap.Size, CopyPixelOperation.SourceCopy);
bitmap.Save("screenshot.png", ImageFormat.Png);
```

Where an operating system restricts full-display capture behind runtime consent or app extensions (Android, iOS, Mac Catalyst, tvOS, and Browser), `System.Drawing.Skia` uses a **tiered capture pipeline** with automatic fallback. Optional platform hooks are configured via `AppContext.SetData(...)` so no non-standard public APIs are added to `System.Drawing` types.

---

## Platform Support Matrix

| Platform | Target Framework (TFM, `X` = `8`, `9`, `10`, `11`) | Capture Tiers (Priority Order) | Capture Scope | Permissions / Prerequisites |
| --- | --- | --- | --- | --- |
| **Windows** | `netX.0`, `netX.0-windows` | `user32.dll` + `gdi32.dll` (`GetWindowDC` / `BitBlt`) | Full virtual desktop | None |
| **macOS** | `netX.0`, `netX.0-macos` | 1. `ScreenCaptureKit` (macOS 14+)<br>2. `CoreGraphics` (`CGWindowListCreateImage`)<br>3. `/usr/sbin/screencapture` | Full display | macOS Screen Recording permission |
| **Linux (X11)** | `netX.0` | `libX11.so.6` (`XGetImage`) | Full X11 root display | Active X11 `DISPLAY` |
| **Linux (Wayland)** | `netX.0` | Native `libdbus-1.so.3` (`org.freedesktop.portal.Screenshot`) | Full display (portal) | `WAYLAND_DISPLAY` + `xdg-desktop-portal` |
| **FreeBSD (X11 & Wayland)** | `netX.0` | Same as Linux (`libX11` or `libdbus-1` portal) | Full display | Active X11 `DISPLAY` or `WAYLAND_DISPLAY` + portal |
| **Android** | `netX.0-android` | 1. `MediaProjection` (`ImageReader` + `VirtualDisplay`)<br>2. `PixelCopy.Request` (API 26+)<br>3. `DecorView.Draw` (API 21 to 25) | Tier 1: Full device screen<br>Tier 2/3: Active app `Activity.Window` | Tier 1: Host `MediaProjection` consent + foreground service<br>Tier 2/3: None (automatic) |
| **iOS & Mac Catalyst** | `netX.0-ios`, `netX.0-maccatalyst` | 1. `ScreenFrameProvider` (Broadcast Upload Extension / App Group)<br>2. `ReplayKit` (`RPScreenRecorder.StartCapture`)<br>3. `UIWindow.Layer.RenderInContext` | Tier 1: Full device screen<br>Tier 2: App screen incl. Metal/video<br>Tier 3: Active `UIWindow` layer | Tier 1: Broadcast Extension + App Group<br>Tier 2: Opt-in + ReplayKit consent<br>Tier 3: None (automatic) |
| **tvOS** | `netX.0-tvos` | 1. `ScreenFrameProvider`<br>2. `UIWindow.Layer.RenderInContext` | Tier 1: External frame provider<br>Tier 2: Active `UIWindow` layer | Tier 1: Host provider<br>Tier 2: None (automatic) |
| **Browser / WebAssembly** | `netX.0-browser` | 1. `ScreenFrameProvider`<br>2. `getDisplayMedia()` `<video>`<br>3. In-page `<canvas>` | Tier 1: Custom buffer<br>Tier 2: Full screen, window, or tab<br>Tier 3: Primary visible `<canvas>` | Tier 1: Host provider<br>Tier 2: User gesture + `getDisplayMedia`<br>Tier 3: None (automatic) |

---

## Platform Details & Code Examples

### Windows (`netX.0` / `netX.0-windows`)

- **How it works:** Captures directly from the desktop device context (`GetDesktopWindow` / `GetWindowDC`) using `gdi32.dll` `BitBlt` into a 32-bit top-down DIB section (`BI_RGB`), honoring the requested `CopyPixelOperation` raster op.
- **Requirements:** None. Works out of the box on Windows 7+.
- **Notes:** Coordinates are in physical screen pixels. For high-DPI displays, make sure your application manifest declares Per-Monitor V2 DPI awareness if you expect 1:1 physical coordinates.

---

### macOS (`netX.0` / `netX.0-macos`)

- **How it works:** Runs a 3-tier native capture pipeline with zero external Swift or C++ helper binaries:
  1. **Tier 1 (macOS 14.0+):** Invokes `ScreenCaptureKit` (`SCScreenshotManager.captureImageInRect:completionHandler:`) directly from C# via Objective-C runtime interop (`objc_msgSend` + native Objective-C block).
  2. **Tier 2 (macOS 10.15 to 14.x):** Calls `CoreGraphics` `CGWindowListCreateImage`.
  3. **Tier 3 (Fallback):** Invokes `/usr/sbin/screencapture -x -R...` into a temporary PNG file and loads it into SkiaSharp.
- **Requirements:** macOS requires the user to grant **Screen Recording** permission in **System Settings > Privacy & Security > Screen & System Audio Recording** for the host app (or terminal when running via `dotnet run`).

---

### Linux & FreeBSD (`netX.0`)

- **How it works:**
  - When `WAYLAND_DISPLAY` is set, `System.Drawing.Skia` communicates natively with `org.freedesktop.portal.Screenshot` over the session D-Bus using `libdbus-1.so.3` (no CLI subprocesses such as `grim` or `spectacle` required).
  - Otherwise, it captures the X11 root window directly via `libX11.so.6` (`XOpenDisplay`, `XGetImage`).
- **Requirements:**
  - **X11:** `libX11.so.6` and an active `DISPLAY`.
  - **Wayland:** `libdbus-1.so.3` and a running `xdg-desktop-portal` backend (GNOME, KDE Plasma, wlroots/Sway/Hyprland).
- **Notes:** On Wayland, the desktop portal may prompt the user for confirmation depending on compositor policy.

---

### Android (`netX.0-android`)

- **How it works:**
  1. **Tier 1 (Full Device Screen):** If the host app registers an active `MediaProjection` via `AppContext.SetData`, `System.Drawing.Skia` captures frames through a cached `ImageReader` (`RGBA_8888`) + `VirtualDisplay` on a dedicated `HandlerThread` and crops `(sourceX, sourceY, width, height)`.
  2. **Tier 2 (Active App Window, automatic fallback):** Tracks the current `Activity` automatically via `[ModuleInitializer]` + `Application.IActivityLifecycleCallbacks` and captures `Activity.Window` using `PixelCopy.Request` on Android 8.0+ (API 26+), falling back to `DecorView.Draw` on API 21 to 25.

> [!IMPORTANT]
> On **Android 10+ (API 29+)**, calling `MediaProjectionManager.GetMediaProjection(resultCode, data)` requires an active foreground service with `foregroundServiceType="mediaProjection"`. On **Android 14+ (API 34+)**, `FOREGROUND_SERVICE_MEDIA_PROJECTION` is also required and each projection token can only create one `VirtualDisplay`. `System.Drawing.Skia` complies with Android 14+ by registering a `MediaProjection.Callback` before `CreateVirtualDisplay`, reusing the `VirtualDisplay` for the lifetime of the projection, and releasing it automatically in `OnStop()`.

#### Opt-In for Full-Screen Capture on Android

1. Declare the permissions and foreground service in `AndroidManifest.xml`:

```xml
<uses-permission android:name="android.permission.FOREGROUND_SERVICE" />
<uses-permission android:name="android.permission.FOREGROUND_SERVICE_MEDIA_PROJECTION" />

<application ...>
  <service
      android:name=".ScreenCaptureForegroundService"
      android:exported="false"
      android:foregroundServiceType="mediaProjection" />
</application>
```

2. After starting your foreground service and receiving the user's consent result from `MediaProjectionManager.CreateScreenCaptureIntent()`, hand the `MediaProjection` to `System.Drawing.Skia`:

```csharp
using Android.Media.Projection;

// Enable full-device screen capture for Graphics.CopyFromScreen:
AppContext.SetData("System.Drawing.Skia.Android.MediaProjection", mediaProjection);

// Clear when stopping capture (reverts automatically to PixelCopy / DecorView):
AppContext.SetData("System.Drawing.Skia.Android.MediaProjection", null);
```

---

### iOS, Mac Catalyst & tvOS (`netX.0-ios`, `netX.0-maccatalyst`, `netX.0-tvos`)

- **How it works:**
  1. **Tier 1 (Broadcast Extension / Custom Frame Provider):** Reads `AppContext.GetData("System.Drawing.Skia.iOS.ScreenFrameProvider")` (works on iOS, Mac Catalyst, and tvOS). Use this to feed full-device frames produced by an Apple ReplayKit Broadcast Upload Extension (`RPBroadcastSampleHandler`) over an App Group shared buffer.
  2. **Tier 2 (In-App ReplayKit, iOS & Mac Catalyst only):** When `AppContext.SetData("System.Drawing.Skia.iOS.UseReplayKit", true)` is set, `System.Drawing.Skia` captures live `CVPixelBuffer` (`BGRA8888`) frames from `RPScreenRecorder.SharedRecorder.StartCapture(...)`, including Metal, OpenGL, and video surfaces that `CALayer.RenderInContext` cannot render.
  3. **Tier 3 (Active `UIWindow` Fallback, automatic):** Finds the active key `UIWindow` across `UIApplication.SharedApplication.ConnectedScenes` and renders `window.Layer.RenderInContext(context)` on the main thread.

> [!NOTE]
> Apple's iOS sandbox does not allow a regular app process to capture other apps or SpringBoard directly. For true full-device capture across apps, Apple requires a separate **ReplayKit Broadcast Upload Extension** (`RPBroadcastSampleHandler`) sharing frames via an App Group. On **tvOS**, `RPScreenRecorder.StartCapture` is not supported by Apple, so tvOS uses Tier 1 and Tier 3.

#### Opt-In Examples for iOS / Mac Catalyst / tvOS

```csharp
// Option A (Tier 1): Supply full-device frames from a Broadcast Upload Extension (App Group)
AppContext.SetData(
    "System.Drawing.Skia.iOS.ScreenFrameProvider",
    (Func<(byte[] BgraPixels, int Width, int Height, int RowBytes)?>)ReadLatestAppGroupFrame);

// Option B (Tier 2, iOS & Mac Catalyst): Enable in-app ReplayKit capture (prompts user once)
AppContext.SetData("System.Drawing.Skia.iOS.UseReplayKit", true);

// Disable ReplayKit capture (stops RPScreenRecorder and reverts to UIWindow fallback)
AppContext.SetData("System.Drawing.Skia.iOS.UseReplayKit", false);
```

`System.Drawing.Skia.iOS.ScreenFrameProvider` accepts either:
- `Func<SkiaSharp.SKBitmap?>`
- `Func<(byte[] BgraPixels, int Width, int Height, int RowBytes)?>`

---

### Browser / WebAssembly (`netX.0-browser`)

- **How it works:** Because `Graphics.CopyFromScreen` is synchronous and browser WebAssembly cannot synchronously block on a JS `Promise`, `BrowserScreenCapture` uses pure synchronous DOM `[JSImport]` calls (no `eval` or `data:` script URLs, 100% CSP-safe):
  1. **Tier 1 (Host Frame Provider):** Reads `AppContext.GetData("System.Drawing.Skia.Browser.ScreenFrameProvider")` as `Func<SKBitmap?>` or `Func<(byte[] RgbaPixels, int Width, int Height, int RowBytes)?>`.
  2. **Tier 2 (Full Screen / Window / Tab via `getDisplayMedia`):** Synchronously draws `(sourceX, sourceY, width, height)` from `globalThis.__systemDrawingSkiaScreenVideo` onto a cached offscreen 2D `<canvas>` and reads `ImageData` when `readyState >= 2` and a live video track is active. Automatically reverts to Tier 3 when the user clicks "Stop sharing".
  3. **Tier 3 (Zero-Permission In-Page `<canvas>` Fallback):** Resolves the target `<canvas>` in order: (a) `document.getElementById(...)` using `AppContext.GetData("System.Drawing.Skia.Browser.ScreenCanvasId")`, (b) `<canvas data-system-drawing-skia-screen>`, or (c) the largest visible `<canvas>` in the DOM, and reads `ImageData` synchronously.

> [!TIP]
> For WebGL `<canvas>` elements read outside a render callback, create the WebGL context with `{ preserveDrawingBuffer: true }`. Plain HTML DOM elements outside `<canvas>` cannot be read directly by JavaScript due to browser security rules; use Tier 2 (`getDisplayMedia`) to capture full tabs, windows, or monitors.

#### Opt-In for Full-Screen Capture in the Browser (JavaScript)

Call this from a user click handler:

```javascript
async function enableScreenCapture() {
    const stream = await navigator.mediaDevices.getDisplayMedia({ video: true });
    const video = document.createElement("video");
    video.srcObject = stream;
    video.muted = true;
    await video.play();
    globalThis.__systemDrawingSkiaScreenVideo = video;
}
```

#### Pinning a Specific `<canvas>` for Tier 3 Fallback

When multiple canvases exist in the DOM, choose either of the two options below:

**Option 1: Specify the canvas `id` from C#**

```html
<canvas id="app-surface"></canvas>
```

```csharp
// Pin a specific canvas element by its DOM id (clears with null):
AppContext.SetData("System.Drawing.Skia.Browser.ScreenCanvasId", "app-surface");
```

**Option 2: Mark the canvas in HTML**

```html
<canvas data-system-drawing-skia-screen></canvas>
```

---

## Configuration Reference

| Key / Attribute | Platform | Accepted Value | Default |
| --- | --- | --- | --- |
| `AppContext`: `"System.Drawing.Skia.Android.MediaProjection"` | Android | `Android.Media.Projection.MediaProjection` (or `null` to clear) | `null` (uses `PixelCopy` / `DecorView`) |
| `AppContext`: `"System.Drawing.Skia.iOS.ScreenFrameProvider"` | iOS, Mac Catalyst, tvOS | `Func<SKBitmap?>` or `Func<(byte[] BgraPixels, int Width, int Height, int RowBytes)?>` | `null` |
| `AppContext`: `"System.Drawing.Skia.iOS.UseReplayKit"` | iOS, Mac Catalyst | `bool` or `"true"` / `"false"` | `false` |
| `AppContext`: `"System.Drawing.Skia.Browser.ScreenFrameProvider"` | Browser | `Func<SKBitmap?>` or `Func<(byte[] RgbaPixels, int Width, int Height, int RowBytes)?>` | `null` |
| `AppContext`: `"System.Drawing.Skia.Browser.ScreenCanvasId"` | Browser | `string` DOM element ID (optional leading `#` is trimmed) | `null` (falls back to attribute / largest `<canvas>`) |
| JS Global: `globalThis.__systemDrawingSkiaScreenVideo` | Browser | Active `HTMLVideoElement` playing a `getDisplayMedia()` `MediaStream` | `undefined` |
| HTML Attribute: `data-system-drawing-skia-screen` | Browser | Present on target `<canvas>` element | Largest visible `<canvas>` |

---

## Building Platform Targets from Source

When building `System.Drawing.Skia.csproj` from source, install the corresponding .NET workloads for the targets you need:

```bash
dotnet workload install android ios maccatalyst wasm-tools
# Optional: enable netX.0-tvos target (auto-detected once installed)
dotnet workload install tvos
```

- On `.NET 10`, `net10.0-android` requires Android SDK API 36 (`dotnet build -t:InstallAndroidDependencies -f net10.0-android -p:AcceptAndroidSDKLicenses=True`).
- `netX.0-tvos` is included automatically when the `tvos` workload is installed, or can be forced explicitly with `-p:IncludeTvosTarget=true`.
