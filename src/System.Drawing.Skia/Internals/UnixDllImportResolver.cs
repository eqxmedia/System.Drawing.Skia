#if !WINDOWS && !BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;

namespace System.Drawing.Internals;

/// <summary>
/// Routes logical <see cref="DllImportAttribute"/> library names to native library handles
/// resolved by <see cref="UnixNativeLibraryResolver"/> without requiring <c>unsafe</c> function pointers.
/// </summary>
internal static class UnixDllImportResolver
{
    private static readonly ConcurrentDictionary<string, nint> s_handles = new(StringComparer.Ordinal);
    private static int s_registered;

    public static void Register(string logicalName, nint handle)
    {
        if (handle == 0)
        {
            return;
        }

        s_handles[logicalName] = handle;
        EnsureRegistered();
    }

    private static void EnsureRegistered()
    {
        if (Interlocked.Exchange(ref s_registered, 1) == 0)
        {
            try
            {
                NativeLibrary.SetDllImportResolver(typeof(UnixDllImportResolver).Assembly, ResolveImport);
            }
            catch (InvalidOperationException ex)
            {
                Debug.WriteLine($"DllImportResolver was already registered for System.Drawing.Skia: {ex.Message}");
            }
        }
    }

    private static nint ResolveImport(string libraryName, Assembly assembly, DllImportSearchPath? searchPath)
        => s_handles.TryGetValue(libraryName, out nint handle) ? handle : 0;
}
#endif
