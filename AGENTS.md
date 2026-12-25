# System.Drawing.Skia Repository Rules

## File & Namespace Organization
- **One Item Per File**: Every top-level type (`class`, `struct`, `enum`, `interface`, delegate/`EventHandler`, etc.) must live in its own separate `.cs` file whose file name matches the type name.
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
