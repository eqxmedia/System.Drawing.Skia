# System.Drawing.Skia Repository Rules

## File & Namespace Organization
- **One Item Per File**: Every top-level type (`class`, `struct`, `enum`, `interface`, delegate/`EventHandler`, etc.) must live in its own separate `.cs` file whose file name matches the type name.
- **Unit Test Naming & Layout**: Place unit tests inside a test assembly/project named `[SubjectAssemblyName].Tests` (e.g., `System.Drawing.Skia.Tests`) located in a `tests/` directory next to `src/`. Define each test class using the `[TestSubjectClass]Tests` naming convention in its own separate `[TestSubjectClass]Tests.cs` file.
- **Sample Application & Redirection Layout**: Place dual-engine sample apps under `src/samples/<SampleName>/` and all third-party `System.Drawing.Common` redirection samples under `src/samples/RedirectSamples/<SampleName>/`. Reuse `src/samples/RedirectSamples/Shared/RedirectSample.Common` (`SkiaDrawingLoadContext`, preserving `<PrivateAssets>compile</PrivateAssets>` on its `System.Drawing.Skia` reference so hybrid WinForms hosts avoid `CS0433`) and `src/samples/RedirectSamples/Shared/System.Drawing.Common.Facade` rather than duplicating load contexts or facades. Keep shared sample package versions (such as `AvaloniaVersion`) centralized in `Directory.Build.props`.
- **Internal Sub-Namespaces**: Place internal top-level classes and helper types in `.Internals` sub-namespaces (e.g., `System.Drawing.Internals`).
- **File-Scoped Namespaces & `using` Directives**: Use file-scoped `namespace` declarations (`namespace System.Drawing;`). Place all `using` directives outside the namespace at the top of the file, sorted alphabetically with `System.*` namespaces first, and remove unused `using` directives.

## Microsoft .NET Coding Standard
Follow Microsoft's official C# Coding Conventions and the `dotnet/runtime` C# coding style across all source files:
- **Formatting & Allman Braces**:
  - Use 4 spaces per indentation level (never tabs), UTF-8 encoding, no trailing whitespace, and a final newline.
  - Place opening and closing braces (`{` and `}`) on their own lines (Allman style).
  - Always use braces `{ ... }` for every control-flow body (`if`, `else`, `for`, `foreach`, `while`, `do`, `lock`, `fixed`), even when the body is a single statement.
- **Naming Conventions**:
  - `PascalCase` for namespaces, types (`class`, `struct`, `record`, `enum`, `delegate`), enum members, methods, properties, events, and all `const` fields/locals.
  - `IPascalCase` (prefixed with `I`) for interfaces; `T` or `TPascalCase` for generic type parameters.
  - `camelCase` for method/constructor/indexer parameters and local variables.
  - `_camelCase` for `private` (and `private protected`) instance fields.
  - `s_camelCase` for `private` and `internal` `static` (non-`const`, non-`[ThreadStatic]`) fields.
  - `t_camelCase` for `[ThreadStatic]` fields.
  - *Compatibility Precedence*: Never rename `public` or `protected` types, members, fields (e.g., `LOGFONT`), or public parameter names when doing so would diverge from `System.Drawing.Common`.
- **Modifiers, Types & Expressions**:
  - Always specify explicit accessibility modifiers (`public`, `protected`, `internal`, `private`, etc.) on every type and non-interface member, following standard .NET modifier ordering (`accessibility` -> `static` -> `virtual`/`abstract`/`sealed`/`override` -> `readonly`/`volatile` -> `unsafe` -> `async`).
  - Mark fields `readonly` whenever they are not reassigned after construction.
  - Use C# predefined type keywords (`int`, `float`, `double`, `byte`, `bool`, `string`, `object`) instead of BCL type names (`Int32`, `String`, `Boolean`, etc.).
  - Omit unnecessary `this.` qualifications unless required to disambiguate an identifier.
  - Use `var` only when the type is clearly apparent from the right-hand side; prefer explicit types for built-in numeric primitives or non-obvious return types.
  - Prefer `nameof(...)` over string literals for parameter/member names and `is null` / `is not null` for null checks.

## Binary Compatibility & Pure Skia Architecture
- **Full Binary Compatibility**: Every public/protected class, struct, enum, interface, and delegate must remain 100% binary compatible with `System.Drawing.Common`:
  - Match exact namespace, type name, accessibility, `sealed`/`abstract`/`static` modifiers, base class hierarchy (`MarshalByRefObject`, `Component`, etc.), and implemented interfaces (`ICloneable`, `IDisposable`, `ISerializable`, etc.).
  - Match exact enum underlying types and numeric member values.
  - Match exact public/protected constructor, method, property, indexer, and event signatures (parameter types, parameter names, return types, modifiers, and virtual/override declarations).
- **Pure SkiaSharp Implementation**: Use pure SkiaSharp and modern .NET APIs only for all rendering, imaging, and typography, and never depend on `gdiplus.dll` or `libgdiplus`.
- **Lossless PNG Encoding & Allocation Hygiene**: Use `Image.EncodeFastPng` (`SKPngEncoderOptions(SKPngEncoderFilterFlags.Sub, zLibLevel: 1)`) rather than Skia's slower default PNG encoder for default/internal PNG saves (`Image`, `Icon`, `ImageConverter`) so output remains 100% lossless with low latency, and avoid redundant PNG encode/decode round-trips when an `SKBitmap` is already in memory (such as `SystemIcons`).
- **SOLID, DRY, KISS & Composition Over Inheritance**: Apply SOLID, DRY, and KISS principles across all code and favor composition over inheritance (e.g., composing focused internal helpers/caches/renderers inside shimmed classes) without ever compromising 100% binary compatibility with `System.Drawing.Common` (where public base classes such as `MarshalByRefObject`, `Component`, `Brush`, or `Image` are fixed by the shimmed contract).
- **OS Backend Separation**: Separate OS-specific backend logic (screen capture, print spoolers, DPI detection, GDI handle interop) into dedicated `.Internals` files/classes behind cohesive interfaces or dispatchers rather than mixing multiple OS implementations in a single file.
- **Linux & FreeBSD Distro & Native ABI Compatibility**: Support major Linux distributions (Debian/Ubuntu, RHEL/Fedora, SUSE, Arch, Alpine `musl`) and FreeBSD across `x64` and `ARM64` without assuming glibc-only ABIs or `-dev` unversioned `.so` symlinks. Always resolve optional OS libraries (X11, XCB, D-Bus/Wayland, CUPS, `libc`) through `UnixNativeLibraryResolver` and `UnixDllImportResolver` using versioned SONAMEs (e.g., `libcups.so.2`/`libcups.so.3`, `libX11.so.6`, `libxcb.so.1`, `libdbus-1.so.3`, `libc.so.7` on FreeBSD) and standard search paths (including `/usr/local/lib` on FreeBSD), use pointer-sized `nint`/`nuint` for ABI-dependent fields, and fail gracefully in headless containers where desktop or spooler libraries are absent.
- **NativeAOT & Trimming Compatibility**: Keep `<IsAotCompatible>true</IsAotCompatible>` enabled in `System.Drawing.Skia.csproj` and maintain 0 trim, AOT, and single-file analyzer warnings (`IL2xxx` / `IL3xxx`) across all target frameworks. Avoid unbounded reflection, `Activator.CreateInstance`, `Expression.Compile`, and dynamic code generation.
- **CSP-Safe WebAssembly & Host Opt-In Hooks**: Browser/WebAssembly interop must remain strictly Content-Security-Policy (CSP) safe using `[JSImport]` without `eval`, `new Function`, or inline `<script>` injection. Platform-specific host opt-in hooks (such as Android `MediaProjection`, iOS `ReplayKit`, Browser `ScreenCanvasId`, and vector-PDF `PrintHandler` callbacks) must be wired via `AppContext.SetData("System.Drawing.Skia.<Platform>.<Key>", ...)` so public `System.Drawing` API surfaces stay 100% binary compatible with `System.Drawing.Common`.

## C# Static Analysis (SonarQube)
All C# changes are analyzed by SonarQube Cloud in CI. Generate code that satisfies Sonar's C# quality profile on the first pass:
- **Must-Not-Break (Reliability, Nullability, `IDisposable` & Async)**:
  - *Nullability & Logic*: Guard nullable dereferences (`S2259`), check `Nullable<T>.HasValue` before reading `.Value` (`S3655`), avoid always-true/false conditions and unreachable branches (`S2583`, `S2589`), and keep `Equals` and `GetHashCode` paired (`S1206`).
  - *Resource Disposal*: Always dispose `IDisposable` instances (`SKBitmap`, `SKPaint`, `SKPath`, `SKCanvas`, `Stream`, native handles) on every code path via `using` or `try`/`finally` (`S2930`), and follow the standard `Dispose(bool)` + `GC.SuppressFinalize(this)` pattern on disposable types (`S3881`).
  - *Async & Threading*: Avoid `async void` outside event handlers (`S3168`), do not block on async tasks with `.Result` or `.Wait()` (`S4462`), and lock only on dedicated `private readonly` lock objects rather than `this`, `typeof(...)`, or strings (`S2551`).
  - *Exceptions*: Avoid empty `catch` blocks that silently swallow errors (`S108`, `S2486`), and preserve stack traces by rethrowing with `throw;` instead of `throw ex;` (`S3445`).
- **Maintainability (Complexity, Duplication & Dead Code)**:
  - *Complexity & Nesting*: Keep cognitive complexity low (<= 15 per method) by decomposing complex methods into focused private helpers or internal classes (`S3776`), avoid deeply nested control flow (`S134`), and keep internal parameter lists concise (`S107`).
  - *Duplication & Literals*: Extract repeated string literals (3+ occurrences) into `const string` fields (`S1192`), and share common logic in `.Internals` helpers instead of duplicating code across OS/TFM backends.
  - *Dead Code*: Remove unused private members, local variables, parameters, and `using` directives (`S1144`, `S1481`, `S1172`, `S1128`); do not leave commented-out code (`S125`), redundant casts (`S1905`), or empty statements (`S1116`).
- **Security & Hotspots**:
  - *Process & Path Safety*: When spawning OS binaries (e.g., `lp`, `screencapture`), use fixed executable names and `ProcessStartInfo.ArgumentList` instead of shell command strings (`S4036`), and validate file paths before I/O (`S2083`).
  - *Interop & Bounds*: Keep P/Invoke declarations `private`/`internal`, avoid `unsafe` blocks in portable builds (`S6640`) by using `Span<byte>` (`GetPixelSpan()`), `GCHandle`, `[InlineArray]`, generic `Marshal.PtrToStructure<T>`/`Marshal.SizeOf<T>()`, and `UnixDllImportResolver`, validate buffer sizes and pointer bounds before native or Skia memory copies, and never hardcode credentials or secrets (`S2068`).
  - *Crypto & Randomness*: Avoid weak hash/crypto algorithms (`S4790`) and do not use `System.Random` for security-sensitive values (`S2245`).
- **Tests**:
  - Maintain **> 80% code coverage** for both overall code and newly introduced code (measured via OpenCover / SonarQube Cloud).
  - Organize unit tests in `tests/[SubjectAssemblyName].Tests/` with one `[TestSubjectClass]Tests` class per `[TestSubjectClass]Tests.cs` file matching the subject class under test.
  - Include at least one meaningful assertion in every test method (`S2699`) and avoid tautological assertions.
  - Keep tests deterministic (fixed seeds, invariant culture, disposed `Bitmap`/`Stream` resources) and do not leave skipped tests without a linked issue (`S1607`).
  - **Visual Parity & Speed Regression Gate**: After any rendering, text layout, imaging, or interop change, run `tests/System.Drawing.Skia.ParityGate` (`Release`) against `parity-baselines.json` on Windows to verify zero pixel-parity, match-level, or speed regressions across all 7 sample suites (52 views). Refresh baselines only for intentional improvements or new scenes via `scripts/Update-ParityBaselines.ps1` (never pass `-Force` to mask a regression).
- **Suppression Policy**:
  - Do not add `#pragma warning disable Sxxxx` or `[SuppressMessage]` to silence SonarQube issues; fix the root cause instead.
  - Only suppress a rule when `System.Drawing.Common` binary compatibility (e.g., fixed public signature, `ISerializable`/`MarshalByRefObject` contract, or platform-obsoleted OS API bridge) prevents refactoring, and document a one-line justification both at the suppression site and in the PR/commit message.

## Documentation & NuGet Packaging
- **Documentation Layout & Public-Only Abstraction**: Place all documentation markdown files in `docs/` (`docs/*.md`) and all sample/README images in `docs/images/` (with sample comparison screenshots under `docs/images/<Sample>/sample-<name>.png`). In public user-facing guides, document public `System.Drawing` APIs, `AppContext` keys, and OS requirements without exposing internal `.Internals` class names (such as `GdiHandleInterop`).
- **Absolute Tag-Pinned URLs in `README.md`**: Because `README.md` is embedded in the published NuGet package, it must never contain relative file or directory links (such as `docs/...` or `src/...`). Always use absolute GitHub URLs pinned to the current or upcoming release tag (`vX.Y.Z` or `vX.Y.Z.W`, e.g., `https://github.com/eqxmedia/System.Drawing.Skia/blob/v1.1.0.1/docs/samples.md`), with the latest/upcoming package version taking precedence. For embedded images, use NuGet-allowlisted `https://raw.githubusercontent.com/eqxmedia/System.Drawing.Skia/<tag>/...` URLs.
- **Version & Packaging Synchronization**: Whenever bumping the package version, keep `System.Drawing.Skia.nuspec`, `System.Drawing.Skia.symbols.nuspec` (`.snupkg`), and all tag-pinned URLs in `README.md` synchronized to the exact same version.
- **Reproducible Hero Banner Generation**: Maintain `docs/images/readme-banner.png` using `tools/BannerGenerator/` (rendered 100% by `System.Drawing.Skia` itself). Whenever headline KPIs, supported targets, or hero messaging change, update `tools/BannerGenerator/BannerRenderer.cs` and regenerate the PNG via `dotnet run -c Release --project tools/BannerGenerator/BannerGenerator.csproj` rather than hand-editing the image.
- **`README.md` Audience, Structure & Non-Repetition**:
  - Write for both **developers** (fast onboarding, copy-paste code, SkiaSharp interop) and **technical decision-makers** (CTOs and Technical Leads evaluating migration risk, 100% API parity, making Windows-only/WinForms third-party NuGet libraries cross-platform, CI-enforced parity/speed gates, NativeAOT, and zero `libgdiplus`).
  - Keep the high-conversion section order: Hero Banner & KPI Bar -> Why Engineering Teams Choose `System.Drawing.Skia` -> Quick Start -> Ideal Use Cases -> Third-Party & WinForms NuGet Redirection -> Capabilities, Platforms & Guides -> Visual Parity & Performance Benchmarks (summary table upfront, detailed breakdowns in collapsible `<details>`) -> SkiaSharp Interoperability -> License.
  - **Do not repeat information across sections**: Each section owns its facts once (never duplicate platform lists, third-party package lists, printing/capture backend lists, or KPI numbers across multiple sections).
  - Keep `README.md` scannable on GitHub and NuGet.org by keeping only concise introductions in `README.md` and placing lengthy code walkthroughs and deep-dive guides in `docs/*.md` linked via tag-pinned URLs.
  - Avoid em-dashes in documentation prose and keep all repository text files UTF-8 with CRLF line endings.

## Pre-Commit Verification Checklist
Before finishing any code change or PR:
- Build `src/System.Drawing.Skia/System.Drawing.Skia.csproj` and `tests/System.Drawing.Skia.Tests/System.Drawing.Skia.Tests.csproj` in `Release` mode with `-warnaserror` (`0` warnings, `0` errors).
- Run `dotnet test tests/System.Drawing.Skia.Tests/System.Drawing.Skia.Tests.csproj -c Release` and verify > 80% coverage on both overall and new code.
- Run `dotnet format src/System.Drawing.Skia/System.Drawing.Skia.csproj --verify-no-changes` and ensure CRLF line endings across all modified text files.
- On Windows, run `tests/System.Drawing.Skia.ParityGate` (`Release`) whenever rendering, typography, imaging, or interop behavior is touched.
