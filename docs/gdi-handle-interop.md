# Cross-Platform GDI Handle Interop (`HBITMAP`, `HICON`, `HFONT`, `HDC`, `HWND`)

`System.Drawing.Skia` implements the full set of `System.Drawing.Common` handle-interop APIs across Windows and non-Windows platforms:

- **On Windows:** Methods interoperate directly with native Win32 GDI32 / User32 handles (`HBITMAP`, `HICON`, `HFONT`, `HDC`, `HWND`, `HPALETTE`, `HINSTANCE`), so handles can be exchanged with Win32 APIs, Windows Forms, and WPF.
- **On Linux, macOS, FreeBSD, Android, iOS, Mac Catalyst, tvOS, and Browser:** Methods that create and consume handles (`GetHbitmap` / `FromHbitmap`, `GetHicon` / `FromHicon`, `ToHfont` / `FromHfont`, `GetHalftonePalette`, and `Graphics.FromHwnd` / `FromHdc`) work cross-platform via a managed handle table, allowing existing `System.Drawing` code and third-party libraries to round-trip handles without platform `#if` guards.

---

## API Support Matrix

| Category | Public API | Windows Behavior | Non-Windows Behavior |
| --- | --- | --- | --- |
| **Bitmaps** | `Bitmap.GetHbitmap()`<br>`Bitmap.GetHbitmap(Color)` | Creates a 32-bit top-down Win32 DIB section (`HBITMAP`) composited onto the background color (`Color.LightGray` by default) | Composites onto the background color and returns a managed handle for round-tripping |
| **Bitmaps** | `Image.FromHbitmap(IntPtr)`<br>`Image.FromHbitmap(IntPtr, IntPtr)` | Reads pixel data from a Win32 `HBITMAP` (optionally applying `hpalette`) via `GetDIBits` | Resolves a handle created by `Bitmap.GetHbitmap` into a cloned `Bitmap` |
| **Bitmaps** | `Bitmap.FromResource(IntPtr, string)` | Loads a bitmap resource from a Win32 module handle (`LoadBitmapW`) | Throws `PlatformNotSupportedException` (requires Win32 module resources) |
| **Icons** | `Bitmap.GetHicon()` | Creates a native Win32 `HICON` via `CreateIconIndirect` | Stores a cloned bitmap and returns a managed handle for round-tripping |
| **Icons** | `Bitmap.FromHicon(IntPtr)` | Extracts the color/mask bitmap from a Win32 `HICON` via `GetIconInfo` + `GetDIBits` | Resolves a handle created by `Bitmap.GetHicon` into a cloned `Bitmap` |
| **Fonts** | `Font.ToHfont()` | Creates a native Win32 `HFONT` via `CreateFontW` (and also preserves `PrivateFontCollection` families for `FromHfont`) | Stores font metadata (including `PrivateFontCollection` families) and returns a managed handle |
| **Fonts** | `Font.FromHfont(IntPtr)` | Reads a `LOGFONTW` via `GetObjectW` (or restores the exact `PrivateFontCollection` family if created by `ToHfont()`) | Resolves a handle created by `Font.ToHfont()` into an equivalent `Font` |
| **Fonts** | `Font.FromHdc(IntPtr)` | Reads the currently selected font from the Win32 `HDC` via `GetCurrentObject(hdc, OBJ_FONT)` | Returns a default sans-serif `Font` (throws `ArgumentException` if `hdc == IntPtr.Zero`) |
| **Graphics** | `Graphics.FromHdc(IntPtr)`<br>`Graphics.FromHdc(IntPtr, IntPtr)`<br>`Graphics.FromHdcInternal(IntPtr)` | Creates a Skia-backed `Graphics` sized and DPI-calibrated from the `HDC` (`GetDeviceCaps`) | Creates a Skia-backed `Graphics` calibrated to the platform display DPI |
| **Graphics** | `Graphics.FromHwnd(IntPtr)`<br>`Graphics.FromHwndInternal(IntPtr)` | Creates a Skia-backed `Graphics` sized to the window client area (`GetClientRect`) and window DPI | Creates a Skia-backed `Graphics` calibrated to the platform display DPI (including `IntPtr.Zero`) |
| **Graphics** | `Graphics.ReleaseHdcInternal(IntPtr)` | Validates that the `Graphics` instance is not disposed | Validates that the `Graphics` instance is not disposed |
| **Palettes** | `Graphics.GetHalftonePalette()` | Creates a Win32 halftone `HPALETTE` via `CreateHalftonePalette` | Returns a non-zero managed palette handle |

---

## Usage Examples

### 1. Bitmap `HBITMAP` Round-Trip & Win32 / WPF Interop

```csharp
using System.Drawing;
using System.Runtime.InteropServices;

using var source = new Bitmap(128, 128);
using (var g = Graphics.FromImage(source))
{
    g.Clear(Color.CornflowerBlue);
}

// Default background is Color.LightGray; pass an explicit background color if desired.
IntPtr hbitmap = source.GetHbitmap(Color.Transparent);
try
{
    using Bitmap copy = Image.FromHbitmap(hbitmap);
    // Use copy across Windows, Linux, macOS, FreeBSD, Android, iOS, or Browser.
}
finally
{
    // On Windows, callers own the returned native HBITMAP and must release it with DeleteObject.
    if (OperatingSystem.IsWindows())
    {
        DeleteObject(hbitmap);
    }
}

[DllImport("gdi32.dll")]
static extern bool DeleteObject(IntPtr hObject);
```

### 2. Icon `HICON` Round-Trip

```csharp
using System.Drawing;
using System.Runtime.InteropServices;

using var source = new Bitmap(32, 32);
IntPtr hicon = source.GetHicon();
try
{
    using Bitmap iconBitmap = Bitmap.FromHicon(hicon);
}
finally
{
    // On Windows, callers own the returned native HICON and must release it with DestroyIcon.
    if (OperatingSystem.IsWindows())
    {
        DestroyIcon(hicon);
    }
}

[DllImport("user32.dll")]
static extern bool DestroyIcon(IntPtr hIcon);
```

### 3. Font `HFONT` Round-Trip (Including `PrivateFontCollection`)

```csharp
using System.Drawing;
using System.Drawing.Text;
using System.Runtime.InteropServices;

using var privateFonts = new PrivateFontCollection();
privateFonts.AddFontFile("CustomFont.ttf");

using var original = new Font(privateFonts.Families[0], 14.5f, FontStyle.Bold);
IntPtr hfont = original.ToHfont();
try
{
    // Preserves both system fonts and PrivateFontCollection families across all platforms.
    using Font roundTripped = Font.FromHfont(hfont);
}
finally
{
    if (OperatingSystem.IsWindows())
    {
        DeleteObject(hfont);
    }
}

[DllImport("gdi32.dll")]
static extern bool DeleteObject(IntPtr hObject);
```

> [!NOTE]
> For system fonts on Windows, `CreateFontW` uses an integer pixel `lfHeight`, so fractional point sizes round to the nearest device pixel when read back via `GetObjectW` (matching Windows GDI+). For `PrivateFontCollection` fonts created via `ToHfont()`, `System.Drawing.Skia` preserves both the private `FontFamily` and the exact fractional `SizeInPoints`.

### 4. Text Measurement via `Graphics.FromHwnd(IntPtr.Zero)`

Many existing `System.Drawing` libraries create a lightweight desktop `Graphics` instance solely to measure strings or inspect display DPI:

```csharp
using System.Drawing;

using Graphics g = Graphics.FromHwnd(IntPtr.Zero);
using var font = new Font("Arial", 12f);

SizeF textSize = g.MeasureString("Hello, cross-platform System.Drawing!", font);
float dpiX = g.DpiX;
float dpiY = g.DpiY;
```

This pattern works identically on Windows, Linux, macOS, FreeBSD, Android, iOS, Mac Catalyst, tvOS, and Browser.

---

## Resource Ownership & Lifetime Notes

> [!IMPORTANT]
> Just like `System.Drawing.Common`, handles returned by `Bitmap.GetHbitmap(...)`, `Bitmap.GetHicon()`, `Font.ToHfont()`, and `Graphics.GetHalftonePalette()` are owned by the caller on Windows:
> - Release `HBITMAP`, `HFONT`, and `HPALETTE` handles with Win32 `DeleteObject`.
> - Release `HICON` handles with Win32 `DestroyIcon`.

- `Graphics.FromHdc(...)` and `Graphics.FromHwnd(...)` return an off-screen Skia-backed `Graphics` instance; drawing into it does not paint directly onto a live Win32 `HWND` or `HDC`. To blit rendered output to a Win32 window or control, draw into a `Bitmap` and present it via `GetHbitmap()` or `LockBits(...)`.
- `Bitmap.FromResource(IntPtr hinstance, string bitmapName)` loads native Win32 PE module resources and is only supported on Windows; on other platforms it throws `PlatformNotSupportedException`.
