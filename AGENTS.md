# System.Drawing.Skia Repository Rules

## File & Namespace Organization
- **One Item Per File**: Every top-level type (`class`, `struct`, `enum`, `interface`, delegate/`EventHandler`, etc.) must live in its own separate `.cs` file whose file name matches the type name.
- **Unit Test Naming & Layout**: Place unit tests inside a test assembly/project named `[SubjectAssemblyName].Tests` (e.g., `System.Drawing.Skia.Tests`) located in a `tests/` directory next to `src/`. Define each test class using the `[TestSubjectClass]Tests` naming convention in its own separate `[TestSubjectClass]Tests.cs` file.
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
- **NativeAOT & Trimming Compatibility**: Keep `<IsAotCompatible>true</IsAotCompatible>` enabled in `System.Drawing.Skia.csproj` and maintain 0 trim, AOT, and single-file analyzer warnings (`IL2xxx` / `IL3xxx`) across all target frameworks. Avoid unbounded reflection, `Activator.CreateInstance`, `Expression.Compile`, and dynamic code generation.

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
  - *Interop & Bounds*: Keep P/Invoke declarations `private`/`internal`, validate buffer sizes and pointer bounds before native or Skia memory copies, and never hardcode credentials or secrets (`S2068`).
  - *Crypto & Randomness*: Avoid weak hash/crypto algorithms (`S4790`) and do not use `System.Random` for security-sensitive values (`S2245`).
- **Tests**:
  - Maintain **> 80% code coverage** for both overall code and newly introduced code (measured via OpenCover / SonarQube Cloud).
  - Organize unit tests in `tests/[SubjectAssemblyName].Tests/` with one `[TestSubjectClass]Tests` class per `[TestSubjectClass]Tests.cs` file matching the subject class under test.
  - Include at least one meaningful assertion in every test method (`S2699`) and avoid tautological assertions.
  - Keep tests deterministic (fixed seeds, invariant culture, disposed `Bitmap`/`Stream` resources) and do not leave skipped tests without a linked issue (`S1607`).
- **Suppression Policy**:
  - Do not add `#pragma warning disable Sxxxx` or `[SuppressMessage]` to silence SonarQube issues; fix the root cause instead.
  - Only suppress a rule when `System.Drawing.Common` binary compatibility (e.g., fixed public signature, `ISerializable`/`MarshalByRefObject` contract, or platform-obsoleted OS API bridge) prevents refactoring, and document a one-line justification both at the suppression site and in the PR/commit message.
