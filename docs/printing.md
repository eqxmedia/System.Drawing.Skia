# Cross-Platform Printing & Print Preview (`System.Drawing.Printing`)

`System.Drawing.Skia` implements the full `System.Drawing.Printing` namespace - including `PrintDocument`, `StandardPrintController`, `PreviewPrintController`, `PrinterSettings`, `PageSettings`, `PaperSize`, `PrinterResolution`, `Margins`, and binary `DEVMODEW` / `DEVNAMES` handle interop - while remaining 100% binary compatible with `System.Drawing.Common`.

Existing printing, reporting, and print-preview code runs unmodified across Windows, Linux, FreeBSD, macOS, Android, iOS, Mac Catalyst, tvOS, and Browser / WebAssembly without `libgdiplus` or Windows-only dependencies.

---

## Quick Start

Standard event-driven `PrintDocument` code works identically across Windows, Linux, FreeBSD, and macOS:

```csharp
using System.Drawing;
using System.Drawing.Printing;

using var doc = new PrintDocument
{
    DocumentName = "Quarterly Financial Summary",
    OriginAtMargins = true,
};

doc.DefaultPageSettings.PaperSize = new PaperSize("A4", 827, 1169); // 1/100-inch units
doc.DefaultPageSettings.Margins = new Margins(75, 75, 75, 75);      // 0.75-inch margins

int currentPage = 0;
const int TotalPages = 2;

doc.BeginPrint += (_, _) => currentPage = 0;

doc.PrintPage += (_, e) =>
{
    currentPage++;
    Graphics g = e.Graphics!;

    using var titleFont = new Font("Arial", 16f, FontStyle.Bold);
    using var bodyFont = new Font("Arial", 10.5f, FontStyle.Regular);
    using var accentPen = new Pen(Color.FromArgb(37, 99, 235), 2f);

    // When OriginAtMargins = true, (0, 0) starts at the top-left margin corner.
    float contentWidth = e.MarginBounds.Width;
    g.DrawString($"Quarterly Summary (Page {currentPage} of {TotalPages})", titleFont, Brushes.MidnightBlue, 0f, 0f);
    g.DrawLine(accentPen, 0f, 32f, contentWidth, 32f);
    g.DrawString(
        "Rendered via System.Drawing.Skia with native WinSpool / CUPS / Vector PDF output.",
        bodyFont,
        Brushes.Black,
        new RectangleF(0f, 48f, contentWidth, e.MarginBounds.Height - 48f));

    e.HasMorePages = currentPage < TotalPages;
};

doc.Print();
```

---

## Architecture & Output Pipeline

Internally, `System.Drawing.Skia` uses a SOLID composition architecture (`NativePrintSpooler` → `IPrintSpoolerBackend` / `IPrintBackendSession` + `PrintJobSession`):

```
PrintDocument.Print()
 ├── PreviewPrintController
 │    └── Records each page into an SKPicture-backed vector Metafile (100 DPI, zero spooler I/O)
 │
 └── StandardPrintController (PrintJobSession)
      ├── PrinterSettings.PrintToFile == true
      │    ├── .pdf (or .prn / non-image ext) ──► Multi-page vector PDF (SKDocument.CreatePdf, 72 pt/in)
      │    ├── .tif / .tiff                   ──► Multi-page Deflate-compressed TIFF (FrameDimension.Page)
      │    └── .png / .jpg / .bmp / .webp / .emf► Raster or metafile page image
      │
      └── Hardware / OS Print Queue (NativePrintSpooler)
           ├── Windows  ──► WindowsPrintSpoolerBackend (winspool.drv + gdi32.dll GDI printer DC)
           ├── Linux    ──► CupsPrintSpoolerBackend (libcups.so.2 / libcups.so.3 / lpstat + lp)
           ├── FreeBSD  ──► CupsPrintSpoolerBackend (/usr/local/lib/libcups.so.* / /usr/local/bin/lp)
           ├── macOS    ──► CupsPrintSpoolerBackend (/usr/lib/libcups.2.dylib / lp)
           ├── Android  ──► AndroidPrintSpoolerBackend (Android.Print.PrintManager + vector PDF adapter)
           ├── iOS / Mac Catalyst ──► IosPrintSpoolerBackend (UIPrintInteractionController AirPrint + vector PDF)
           ├── tvOS     ──► IosPrintSpoolerBackend (PrintHandler vector PDF hook; PrintToFile & PreviewPrintController)
           └── Browser  ──► BrowserPrintSpoolerBackend (CSP-safe print <iframe> + window.print() or PDF callback)
```

### Coordinate System (`1/100` Inch)

Just like Windows GDI+, all `System.Drawing.Printing` bounds (`PageSettings.Bounds`, `PrintPageEventArgs.PageBounds`, `PrintPageEventArgs.MarginBounds`, and `PaperSize.Width` / `Height`) are expressed in **hundredths of an inch** (`100` units = `1.0` inch; e.g., US Letter is `850 × 1100`, ISO A4 is `827 × 1169`):

- **Vector PDF & CUPS Print Jobs (`72` points/inch):** `System.Drawing.Skia` opens a true vector PDF canvas (`width * 72 / 100` by `height * 72 / 100` points) and pre-applies a `0.72` scale transform. All text, Bézier curves, `GraphicsPath` geometry, and vector lines remain **resolution-independent vector PDF primitives** rather than pre-rasterized bitmaps.
- **Windows WinSpool Jobs (`72`–`600` DPI):** Pages are rendered at `PageSettings.PrinterResolution` (defaulting to `300` DPI when unspecified) with an automatic `dpi / 100` scale transform and blitted to the native `WINSPOOL` printer device context via `StretchDIBits`.
- **`PreviewPrintController` (`100` DPI Vector `Metafile`):** Pages are recorded at `1:1` (`100` DPI) into an `SKPicture`-backed `Metafile`, so preview controls can scale pages smoothly to any zoom factor without blurriness and without waiting on an OS print driver.
- **`PrintDocument.OriginAtMargins`:** When set to `true`, `System.Drawing.Skia` automatically translates `e.Graphics` by `(e.MarginBounds.Left, e.MarginBounds.Top)` before invoking `PrintPage`.

---

## Platform Support & Prerequisites Matrix

| Platform | Target Framework (`X` = `8`..`11`) | Queue Discovery (`InstalledPrinters`) | Direct Spooler Printing (`doc.Print()`) | `PrintToFile` (Vector PDF & Multi-Page TIFF) | `PreviewPrintController` | OS Prerequisites |
| --- | --- | --- | --- | --- | --- | --- |
| **Windows** | `netX.0`, `netX.0-windows` | `winspool.drv` (`EnumPrintersW`, `GetDefaultPrinterW`) | Native Win32 `WINSPOOL` DC (`CreateDCW`, `StartDocW`, `DEVMODEW`) | Supported (zero prerequisites) | Supported (in-memory vector) | Windows **Print Spooler** (`Spooler`) service running for queue printing |
| **Linux** | `netX.0` | 1. `libcups.so.2` / `libcups.so.3`<br>2. `lpstat -a` / `-d`<br>3. `printers.conf` / `printcap` | Vector PDF spooled via `libcups.so.2`, `libcups.so.3`, or `lp` | Supported (zero prerequisites) | Supported (in-memory vector) | Running `cupsd` + `libcups2` / `libcups3` (or `cups-client` `lp`/`lpstat`) for queue printing |
| **FreeBSD** | `netX.0` | 1. `/usr/local/lib/libcups.so.*`<br>2. `/usr/local/bin/lpstat`<br>3. `/usr/local/etc/cups/printers.conf` | Vector PDF spooled via `libcups` or `/usr/local/bin/lp` | Supported (zero prerequisites) | Supported (in-memory vector) | `pkg install libskiasharp cups` + `cupsd` service enabled for queue printing |
| **macOS** | `netX.0`, `netX.0-macos` | System `/usr/lib/libcups.2.dylib` + `lpstat` fallback | Vector PDF spooled via system `libcups.2.dylib` or `lp` | Supported (zero prerequisites) | Supported (in-memory vector) | None (CUPS is built into macOS); App Sandbox apps need `com.apple.security.print` |
| **Android** | `netX.0-android` | `"Android System Print"` (when `android.software.printing` is present or `PrintHandler` is set) | Native `Android.Print.PrintManager` system print sheet streaming vector PDF (or `PrintHandler` callback) | Supported (app storage / cache path) | Supported (in-memory vector) | None (zero manifest permissions required) |
| **Browser / WebAssembly** | `netX.0-browser` | `"Browser System Print"` | CSP-safe hidden `<iframe>` (`@page` CSS + high-DPI `<canvas>`) → `window.print()`, or `PrintHandler` vector PDF callback | Supported (WASM virtual filesystem) | Supported (in-memory vector) | Trigger `doc.Print()` from a user gesture; bundle fonts via `PrivateFontCollection` |
| **iOS & Mac Catalyst** | `netX.0-ios`, `netX.0-maccatalyst` | `"Apple System Print"` (when `UIPrintInteractionController.PrintingAvailable` is `true` or `PrintHandler` is set) | Native Apple **AirPrint** sheet (`UIPrintInteractionController`) streaming vector PDF (modal on iPhone, popover-anchored on iPad & Mac Catalyst), or `PrintHandler` callback | Supported (app sandbox path) | Supported (in-memory vector) | None (zero `Info.plist` keys required) |
| **tvOS** | `netX.0-tvos` | `"Apple System Print"` when `PrintHandler` is set (otherwise empty; Apple omits AirPrint UI on tvOS) | Invokes registered `PrintHandler` callback with vector PDF bytes | Supported (app cache / temp path) | Supported (in-memory vector) | Register `"System.Drawing.Skia.iOS.PrintHandler"` to receive `doc.Print()` PDF bytes |

> [!TIP]
> **`PrintToFile` and `PreviewPrintController` require zero OS print services.** They work identically inside minimal Docker containers (Alpine `musl`, Debian `slim`, Ubuntu `chiseled`, Distroless), CI runners, mobile apps, and WebAssembly without CUPS or the Windows Print Spooler installed.

---

## OS Details & Prerequisites

### 1. Windows (`netX.0`, `netX.0-windows`)

- **Queue Discovery:** Enumerates both local printers and network printer connections (`PRINTER_ENUM_LOCAL | PRINTER_ENUM_CONNECTIONS`) via `winspool.drv` `EnumPrintersW` (Level 4) and resolves the active user's default queue via `GetDefaultPrinterW`.
- **Job Submission:** Marshals `PrinterSettings` and `DefaultPageSettings` into a 220-byte Unicode `DEVMODEW` structure (carrying orientation, paper size/dimensions, copy count, duplex mode, color vs. monochrome, collation, and DPI), creates a `WINSPOOL` device context via `CreateDCW`, and streams pages through `StartDocW` → `StartPage` → `StretchDIBits` → `EndPage` → `EndDoc` (or `AbortDoc` if canceled).
- **Prerequisites:**
  - Built into Windows 7, Windows 10, Windows 11, and Windows Server.
  - Ensure the **Print Spooler** Windows service (`Spooler`) is running when enumerating queues or printing to physical/virtual printers (such as *Microsoft Print to PDF*).

---

### 2. Linux (`netX.0`)

`System.Drawing.Skia` has **no static `[DllImport]` coupling** to CUPS. Instead, it dynamically probes the system at runtime using a 3-tier strategy designed to work across glibc, musl, multiarch, and immutable Linux distributions:

1. **Tier 1: Native `libcups` C Interop (Zero Subprocesses)**
   - Supports **both** classic **CUPS 2.x (`libcups.so.2`)** and modern **OpenPrinting CUPS 3.x (`libcups.so.3`)**.
   - Because `libcups3` changed `cups_dest_t` (`bool is_default; size_t num_options;`), updated `cupsGetDests` to take an `http_t*` parameter, and replaced `cupsPrintFile` with streaming `cupsCreateDestJob` / `cupsStartDestDocument` / `cupsWriteRequestData` / `cupsFinishDestDocument`, `System.Drawing.Skia` strictly fingerprints exported symbols before invoking either ABI. This prevents struct layout mismatches even when unversioned `libcups.so` symlinks are present.
   - Automatically searches standard dynamic linker paths plus Debian/Ubuntu multiarch (`/usr/lib/<arch>-linux-gnu`), RHEL/Fedora/openSUSE (`/usr/lib64`), Alpine/Arch (`/usr/lib`), NixOS (`NIX_LD_LIBRARY_PATH`, `/run/current-system/sw/lib`), GNU Guix (`$GUIX_ENVIRONMENT/lib`), and Flatpak (`/app/lib`).
2. **Tier 2: Unprivileged CUPS CLI Fallback (`lpstat` & `lp`)**
   - If `libcups` shared libraries are not installed in a slim container or host (or when CUPS runs inside Ubuntu's Snap package at `/snap/bin/cups.lpstat` and `/snap/bin/cups.lp`), `System.Drawing.Skia` queries `LC_ALL=C lpstat -a` / `lpstat -d` and submits generated vector PDFs via `lp -d <printer> -t <title> -n <copies>`.
   - Unlike reading `/etc/cups/printers.conf` directly (which is typically `0600 root:lp`), `lpstat` communicates with `/run/cups/cups.sock` (or `CUPS_SERVER`) and works for unprivileged user accounts.
3. **Tier 3: Environment & Config File Fallback**
   - Honors `LPDEST` and `PRINTER` environment variables for default printer selection and falls back to `/etc/cups/printers.conf`, `/var/snap/cups/common/etc/cups/printers.conf`, and `/etc/printcap` when readable.

#### Installing CUPS Prerequisites by Linux Distribution

| Distribution | Package Command (Client Library + Daemon) | Client-Only (Remote `CUPS_SERVER` / Container) |
| --- | --- | --- |
| **Ubuntu / Debian / Mint / Raspberry Pi OS** | `sudo apt install cups libcups2` *(or `libcups2t64` on Ubuntu 24.04+ / Debian 13+)* | `sudo apt install libcups2` *(or `cups-client`)* |
| **Fedora / RHEL / Rocky / AlmaLinux** | `sudo dnf install cups cups-libs` *(or `libcups3` where applicable)* | `sudo dnf install cups-libs` |
| **openSUSE / SLES** | `sudo zypper install cups libcups2` | `sudo zypper install libcups2` |
| **Arch Linux / Manjaro** | `sudo pacman -S cups libcups` | `sudo pacman -S libcups` |
| **Alpine Linux (`musl`)** | `apk add cups cups-libs` | `apk add cups-libs` *(+ `font-dejavu` or `PrivateFontCollection` fonts)* |

> [!NOTE]
> Inside Docker or Kubernetes containers that print to a host or network CUPS server without running a local `cupsd`, you only need `libcups2` / `cups-libs` and the `CUPS_SERVER` environment variable (for example `CUPS_SERVER=printserver.internal:631` or bind-mounting `-v /run/cups/cups.sock:/run/cups/cups.sock`).

---

### 3. FreeBSD (`netX.0`, FreeBSD 13, 14 & 15)

FreeBSD includes legacy BSD `lpd` binaries at `/usr/bin/lp` and `/usr/bin/lpstat` in the base OS, while third-party packages install under `/usr/local` (or `$LOCALBASE` in custom jails/poudriere). `System.Drawing.Skia` handles FreeBSD's layout natively:

- Probes `/usr/local/lib` (and `$LOCALBASE/lib`) automatically for `libcups.so.2` and `libcups.so.3`, even if `/usr/local/lib` is omitted from `LD_LIBRARY_PATH` in an `rc.d` service or jail.
- Prefers `/usr/local/bin/lp` and `/usr/local/bin/lpstat` (and `$LOCALBASE/bin/*`) over `/usr/bin/lp` so CUPS queues are never accidentally routed to legacy base-system `lpd`.
- Checks `/usr/local/etc/cups/printers.conf` and `/usr/local/etc/printcap`.

#### FreeBSD Prerequisites

```bash
# Install native SkiaSharp library, CUPS, and common TrueType fonts
sudo pkg install libskiasharp cups dejavu

# Enable and start the CUPS scheduler (if printing to local or managed queues)
sudo sysrc cupsd_enable="YES"
sudo service cupsd start
```

---

### 4. macOS (`netX.0`, `netX.0-macos`)

- **Out-of-the-Box Support:** macOS ships `/usr/lib/libcups.2.dylib` and `/usr/bin/lp` as part of the base operating system on both Apple Silicon (`arm64`) and Intel (`x64`). No Homebrew packages or external dependencies are needed.
- **App Sandbox Entitlement:** If your macOS application is packaged with the Apple **App Sandbox** enabled (for example for Mac App Store distribution), add the printing entitlement to your `.entitlements` plist so macOS permits CUPS socket communication:

```xml
<key>com.apple.security.print</key>
<true/>
```

---

### 5. Android (`netX.0-android`)

- **Out-of-the-Box System Print Dialog:** `AndroidPrintSpoolerBackend` checks `PackageManager.HasSystemFeature(PackageManager.FeaturePrinting)` (`"android.software.printing"`) and `Context.PrintService`. On phones and tablets that include Android's print framework, `PrinterSettings.InstalledPrinters` exposes `"Android System Print"` as the default queue (`PrinterSettings.IsValid == true`). On stripped Android TV or IoT ROMs without a system print spooler UI, `InstalledPrinters` cleanly reports empty.
- **Zero Permissions Required:** `Android.Print.PrintManager` requires **no** `AndroidManifest.xml` permissions.
- **How `doc.Print()` Works:**
  1. `AndroidPrintBackendSession` renders every page into an in-memory **vector PDF** (`SKDocument.CreatePdf`), preserving selectable text and exact `1/100`-inch page bounds.
  2. Using the foreground `Activity` tracked automatically by `System.Drawing.Skia`'s lifecycle callbacks (or an explicit `Activity` supplied via `AppContext`), it dispatches onto `activity.RunOnUiThread(...)`, maps `PageSettings` (`PaperSize`, `Landscape`, `Color`, `PrinterResolution`) to `Android.Print.PrintAttributes`, and invokes `PrintManager.Print(documentName, adapter, attributes)`.
  3. A custom `PrintDocumentAdapter` streams the generated PDF directly to Android's system print preview sheet, allowing the user to print via Wi-Fi / Mopria / IPP printers or save as PDF.
- **Optional `AppContext` Hooks:**
  - `"System.Drawing.Skia.Android.PrintActivity"`: Pass a specific `Android.App.Activity` if your host manages multiple activities manually.
  - `"System.Drawing.Skia.Android.PrintHandler"`: Pass an `Action<byte[], string>` receiving `(vectorPdfBytes, documentName)` to intercept the generated vector PDF in custom in-app previewers, share sheets, or background services without opening `PrintManager`.

```csharp
// Optional: intercept generated vector PDF bytes on Android instead of opening PrintManager
AppContext.SetData(
    "System.Drawing.Skia.Android.PrintHandler",
    (Action<byte[], string>)((pdfBytes, docName) =>
    {
        File.WriteAllBytes(Path.Combine( Path.GetTempPath(), $"{docName}.pdf"), pdfBytes);
    }));
```

---

### 6. Browser / WebAssembly (`netX.0-browser`)

- **100% Strict-CSP & Trusted-Types Safe:** `BrowserPrintSpoolerBackend` exposes `"Browser System Print"` as the default queue and drives printing purely through `[JSImport]` DOM calls, with **no `eval`**, **no `document.write`**, **no `data:` URLs**, and **no external `.js` script files**.
- **2-Tier Execution Pipeline:**
  1. **Tier 1 (Optional Host Vector-PDF Callback via `AppContext`):** When `AppContext.SetData("System.Drawing.Skia.Browser.PrintHandler", Action<byte[], string> handler)` is registered, `doc.Print()` generates an in-memory multi-page **vector PDF** (`SKDocument.CreatePdf`) and invokes `handler(pdfBytes, documentName)` so your web app can open a custom PDF viewer or trigger a `.pdf` download.
  2. **Tier 2 (Universal Cross-Browser `window.print()` Dialog, Default):** Because Firefox, iOS Safari, and mobile Chrome block scripted `.print()` on `application/pdf` iframes, the default path renders each page at `200` DPI into `<canvas>` elements inside an isolated hidden `<iframe>` configured with exact `@page { size: <width>in <height>in; margin: 0; }` CSS rules and `break-after: page` wrappers, sets `contentDocument.title` to `PrintDocument.DocumentName`, and invokes `contentWindow.print()` synchronously on the same user-gesture call stack.
- **Prerequisites:**
  - Call `doc.Print()` inside a user-initiated UI event (such as a button click) so browser popup/print-dialog blockers allow `print()`.
  - Load bundled `.ttf`/`.otf` fonts via `PrivateFontCollection` because browser WASM sandboxes cannot read host OS font directories.

```csharp
// Default: calling doc.Print() from a button click opens the browser's native print dialog automatically!
doc.Print();

// Optional: intercept the true multi-page vector PDF bytes in WebAssembly instead:
AppContext.SetData(
    "System.Drawing.Skia.Browser.PrintHandler",
    (Action<byte[], string>)((pdfBytes, docName) =>
    {
        Console.WriteLine($"Generated {pdfBytes.Length}-byte vector PDF for '{docName}'.");
    }));
```

---

### 7. iOS, Mac Catalyst & tvOS (`netX.0-ios`, `netX.0-maccatalyst`, `netX.0-tvos`)

- **Out-of-the-Box AirPrint Sheet (iOS & Mac Catalyst):** `IosPrintSpoolerBackend` checks `UIPrintInteractionController.PrintingAvailable` and exposes `"Apple System Print"` as the default queue (`PrinterSettings.IsValid == true`) with **zero `Info.plist` permissions** required.
- **How `doc.Print()` Works on iPhone, iPad & Mac Catalyst:**
  1. `IosPrintBackendSession` records every `PrintPage` event into an in-memory **vector PDF** (`SKDocument.CreatePdf`), preserving selectable text, vector geometry, and exact `1/100`-inch page bounds, and wraps the output in `Foundation.NSData`.
  2. Maps `PrintDocument` and `PageSettings` to `UIKit.UIPrintInfo` (`JobName`, `Portrait` / `Landscape` `Orientation`, `General` color vs. `Grayscale` `OutputType`, and `None` / `LongEdge` / `ShortEdge` `Duplex`).
  3. Dispatches onto the UIKit main thread and handles Apple's idiom-specific presentation rules automatically:
     - **iPhone (`UIUserInterfaceIdiom.Phone`):** Presents the standard modal AirPrint sheet via `UIPrintInteractionController.Present(true, null)`.
     - **iPad & Mac Catalyst:** Resolves the active `UIWindow` root view (or an explicit `UIView` supplied via `AppContext`) and presents AirPrint inside a properly anchored popover via `PresentFromRectInView(...)`, preventing iPadOS unanchored-popover exceptions.
- **tvOS Support (`netX.0-tvos`):** Because Apple omits `UIPrintInteractionController` from tvOS, `InstalledPrinters` defaults to empty on Apple TV hardware unless `"System.Drawing.Skia.iOS.PrintHandler"` is registered. Once registered, `"Apple System Print"` becomes active and delivers the generated multi-page vector PDF `byte[]` directly to your tvOS app (for QR-code companion handoff, AirDrop/iCloud upload, or on-screen preview). `PrintToFile = true` and `PreviewPrintController` also work out of the box on tvOS.
- **Optional `AppContext` Hooks:**
  - `"System.Drawing.Skia.iOS.PrintAnchorView"`: Pass a specific `UIKit.UIView` (such as a toolbar print button) to anchor the iPad / Mac Catalyst AirPrint popover directly to that control.
  - `"System.Drawing.Skia.iOS.PrintHandler"`: Pass an `Action<byte[], string>` receiving `(vectorPdfBytes, documentName)` on iOS, Mac Catalyst, or tvOS to intercept the generated vector PDF (for `UIActivityViewController` share sheets, custom viewers, or companion sharing).

```csharp
// Default on iPhone, iPad, and Mac Catalyst: opens Apple's native AirPrint sheet automatically!
doc.Print();

// Optional (iPad / Mac Catalyst): anchor the AirPrint popover to a specific UIView button
AppContext.SetData("System.Drawing.Skia.iOS.PrintAnchorView", myPrintButtonView);

// Optional (iOS, Mac Catalyst & tvOS): intercept generated vector PDF bytes directly
AppContext.SetData(
    "System.Drawing.Skia.iOS.PrintHandler",
    (Action<byte[], string>)((pdfBytes, docName) =>
    {
        File.WriteAllBytes(Path.Combine(Path.GetTempPath(), $"{docName}.pdf"), pdfBytes);
    }));
```

---

## Developer Code Examples

### 1. Discovering Installed Printers & Selecting a Queue

```csharp
using System.Drawing.Printing;

Console.WriteLine("Installed printers:");
foreach (string queue in PrinterSettings.InstalledPrinters)
{
    Console.WriteLine($" - {queue}");
}

using var doc = new PrintDocument();
Console.WriteLine($"Default printer: '{doc.PrinterSettings.PrinterName}' (Valid={doc.PrinterSettings.IsValid})");

// Target a specific printer and request 2 copies:
doc.PrinterSettings.PrinterName = "Office_LaserJet";
doc.PrinterSettings.Copies = 2;

if (doc.PrinterSettings.IsValid)
{
    doc.Print();
}
```

---

### 2. Generating Multi-Page Vector PDF or Multi-Page TIFF Files (`PrintToFile`)

Setting `PrinterSettings.PrintToFile = true` and `PrintFileName` routes `PrintDocument.Print()` directly to `System.Drawing.Skia`'s file exporter without requiring any installed printers or OS print spooler:

- **`.pdf`** (or `.prn` / custom extensions): Produces a **multi-page vector PDF** with selectable text and scalable vector geometry.
- **`.tif` / `.tiff`**: Produces a **multi-page Deflate-compressed TIFF** (`FrameDimension.Page`) containing every printed page.
- **`.png`, `.jpg`, `.bmp`, `.webp`, `.emf`**: Saves the rendered page in the corresponding image format.

```csharp
using System.Drawing;
using System.Drawing.Printing;

static void ExportDocument(string outputPath)
{
    using var doc = new PrintDocument();
    doc.PrinterSettings.PrintToFile = true;
    doc.PrinterSettings.PrintFileName = outputPath;
    doc.DefaultPageSettings.PaperSize = new PaperSize("A4", 827, 1169);

    int page = 0;
    doc.PrintPage += (_, e) =>
    {
        page++;
        using var font = new Font("Arial", 18f, FontStyle.Bold);
        e.Graphics!.DrawString($"Exported Page {page}", font, Brushes.Black, 72f, 72f);
        e.HasMorePages = page < 3;
    };

    doc.Print();
}

// 3-page vector PDF (crisp vector paths & searchable text):
ExportDocument("report.pdf");

// 3-page archival TIFF (verifiable via Image.GetFrameCount(FrameDimension.Page) == 3):
ExportDocument("report.tiff");
```

---

### 3. Fast In-Memory Print Preview (`PreviewPrintController`)

`PreviewPrintController` captures every page into a `PreviewPageInfo` array without touching any OS print spooler. Each `PreviewPageInfo.Image` is a vector-backed `Metafile` (`100` DPI) that can be drawn into any `Bitmap` or `SKCanvas` at arbitrary zoom levels:

```csharp
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Printing;

var previewController = new PreviewPrintController { UseAntiAlias = true };

using var doc = new PrintDocument
{
    PrintController = previewController,
};

int pageIndex = 0;
doc.PrintPage += (_, e) =>
{
    pageIndex++;
    using var font = new Font("Arial", 14f, FontStyle.Bold);
    e.Graphics!.DrawString($"Preview Page {pageIndex}", font, Brushes.DarkSlateBlue, 80f, 80f);
    e.HasMorePages = pageIndex < 2;
};

// Executes synchronously in memory (~1 ms, zero spooler calls):
doc.Print();

PreviewPageInfo[] pages = previewController.GetPreviewPageInfo();
for (int i = 0; i < pages.Length; i++)
{
    // Render a 150%-zoomed thumbnail or high-DPI preview surface cleanly:
    int previewWidth = (int)(pages[i].PhysicalSize.Width * 1.5f);
    int previewHeight = (int)(pages[i].PhysicalSize.Height * 1.5f);

    using var surface = new Bitmap(previewWidth, previewHeight);
    using (var g = Graphics.FromImage(surface))
    {
        g.SmoothingMode = SmoothingMode.HighQuality;
        g.DrawImage(pages[i].Image, new Rectangle(0, 0, previewWidth, previewHeight));
    }

    surface.Save($"preview_page_{i + 1}.png", ImageFormat.Png);
}
```

---

### 4. Per-Page Orientation & Paper Size (`QueryPageSettings`)

Use the `QueryPageSettings` event to switch orientation, margins, or paper size dynamically between pages (for example, a Portrait cover page followed by a Landscape wide data table):

```csharp
using System.Drawing;
using System.Drawing.Printing;

using var doc = new PrintDocument();
doc.PrinterSettings.PrintToFile = true;
doc.PrinterSettings.PrintFileName = "mixed-orientation.pdf";

int nextPage = 1;

doc.BeginPrint += (_, _) => nextPage = 1;

doc.QueryPageSettings += (_, e) =>
{
    // Page 1: Portrait, Page 2: Landscape
    e.PageSettings.Landscape = nextPage == 2;
};

doc.PrintPage += (_, e) =>
{
    using var font = new Font("Arial", 14f, FontStyle.Bold);
    string orientation = e.PageSettings.Landscape ? "Landscape" : "Portrait";
    e.Graphics!.DrawString(
        $"Page {nextPage} ({orientation}: {e.PageBounds.Width}x{e.PageBounds.Height})",
        font,
        Brushes.Black,
        60f,
        60f);

    nextPage++;
    e.HasMorePages = nextPage <= 2;
};

doc.Print();
```

---

### 5. `DEVMODEW` & `DEVNAMES` Native Handle Marshaling

For legacy Win32 print dialogs (`PrintDlgW` / `PrintDlgExW`) or serialization code that round-trips `HDEVMODE` and `HDEVNAMES` handles, `System.Drawing.Skia` marshals standard 220-byte Unicode `DEVMODEW` and variable-length `DEVNAMES` structures across **all** platforms:

- **On Windows:** Handles are allocated with Win32 `GlobalAlloc(GMEM_MOVEABLE, ...)` so they can be passed directly to Win32 common print dialogs and `CreateDCW`, and must be freed with Win32 `GlobalFree`.
- **On Linux, FreeBSD, macOS, Mobile & Browser:** Handles are allocated in unmanaged memory with the exact same binary `DEVMODEW` / `DEVNAMES` layout and must be freed with `Marshal.FreeHGlobal`.

```csharp
using System.Drawing.Printing;
using System.Runtime.InteropServices;

var settings = new PrinterSettings
{
    PrinterName = "PDF_Archive_Queue",
    Copies = 3,
    Collate = true,
    Duplex = Duplex.Vertical,
};
settings.DefaultPageSettings.Landscape = true;

IntPtr hDevMode = settings.GetHdevmode(settings.DefaultPageSettings);
IntPtr hDevNames = settings.GetHdevnames();
try
{
    // Update an existing HDEVMODE in-place from modified PageSettings:
    settings.DefaultPageSettings.Landscape = false;
    settings.DefaultPageSettings.CopyToHdevmode(hDevMode);

    // Restore settings into another PrinterSettings / PageSettings pair:
    var restored = new PrinterSettings();
    restored.SetHdevmode(hDevMode);
    restored.SetHdevnames(hDevNames);
    restored.DefaultPageSettings.SetHdevmode(hDevMode);
}
finally
{
    FreePrinterHandle(hDevMode);
    FreePrinterHandle(hDevNames);
}

static void FreePrinterHandle(IntPtr handle)
{
    if (handle == IntPtr.Zero)
    {
        return;
    }

    if (OperatingSystem.IsWindows())
    {
        GlobalFree(handle);
    }
    else
    {
        Marshal.FreeHGlobal(handle);
    }
}

[DllImport("kernel32.dll")]
static extern IntPtr GlobalFree(IntPtr hMem);
```

---

## Related Documentation

- [Cross-Platform & Target Framework (TFM) Support Guide](platform-support.md)
- [Cross-Platform Screen Capture Guide](screen-capture.md) (`Graphics.CopyFromScreen`)
- [Cross-Platform GDI Handle Interop Guide](gdi-handle-interop.md) (`HBITMAP`, `HICON`, `HFONT`, `HDC`, `HWND`, `HPALETTE`)
