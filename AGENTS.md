# System.Drawing.Skia Repository Rules

## File & Namespace Organization
- **One Item Per File**: Every top-level type (`class`, `struct`, `enum`, `interface`, delegate/`EventHandler`, etc.) must live in its own separate `.cs` file.
- **Internal Sub-Namespaces**: Place internal classes and helper types in `.Internals` sub-namespaces (e.g., `System.Drawing.Internals`).

## Binary Compatibility & Pure Skia Architecture
- **Full Binary Compatibility**: Every public/protected class, struct, enum, interface, and delegate must remain 100% binary compatible with `System.Drawing.Common`:
  - Match exact namespace, type name, accessibility, `sealed`/`abstract`/`static` modifiers, base class hierarchy (`MarshalByRefObject`, `Component`, etc.), and implemented interfaces (`ICloneable`, `IDisposable`, `ISerializable`, etc.).
  - Match exact enum underlying types and numeric member values.
  - Match exact public/protected constructor, method, property, indexer, and event signatures (parameter types, return types, modifiers, and virtual/override declarations).
- **Pure SkiaSharp Implementation**: Use pure SkiaSharp and modern .NET APIs only—never call platform-specific GDI+ (`gdiplus.dll`), Win32 GDI, or `libgdiplus` APIs.
