using System.Drawing.Internals;
using Xunit;

namespace System.Drawing.Skia.Tests.Internals;

public sealed class UnixNativeLibraryResolverTests
{
    [Fact]
    public void TryLoadFirst_EmptyCandidates_ReturnsFalse()
    {
        bool loaded = UnixNativeLibraryResolver.TryLoadFirst(ReadOnlySpan<string>.Empty, out nint handle, out string loadedName);

        Assert.False(loaded);
        Assert.Equal(0, handle);
        Assert.Equal(string.Empty, loadedName);
    }

    [Fact]
    public void TryLoadFirst_NonExistentLibraries_ReturnsFalseAndCachesMiss()
    {
        string rootedMissing = Path.Combine(Path.GetTempPath(), "__sdskia_nonexistent_rooted_lib.so.99");
        ReadOnlySpan<string> missingCandidates =
        [
            "__sdskia_nonexistent_lib_a.so.99",
            "__sdskia_nonexistent_lib_b.so.99",
            rootedMissing,
        ];

        bool firstAttempt = UnixNativeLibraryResolver.TryLoadFirst(missingCandidates, out nint firstHandle, out string firstName);
        bool secondAttempt = UnixNativeLibraryResolver.TryLoadFirst(missingCandidates, out nint secondHandle);

        Assert.False(firstAttempt);
        Assert.Equal(0, firstHandle);
        Assert.Equal(string.Empty, firstName);
        Assert.False(secondAttempt);
        Assert.Equal(0, secondHandle);
    }

    [Fact]
    public void TryLoadFirst_ExistingSystemLibrary_ResolvesAndCachesHandle()
    {
        string[] candidates = OperatingSystem.IsWindows()
            ? ["__sdskia_missing_first.dll", "kernel32.dll"]
            : OperatingSystem.IsMacOS()
                ? ["__sdskia_missing_first.dylib", "libSystem.B.dylib"]
                : ["__sdskia_missing_first.so", "libc.so.7", "libc.so.6", "libc.so"];

        bool firstLoaded = UnixNativeLibraryResolver.TryLoadFirst(candidates, out nint firstHandle, out string loadedName);
        bool secondLoaded = UnixNativeLibraryResolver.TryLoadFirst(candidates, out nint secondHandle);

        Assert.True(firstLoaded);
        Assert.NotEqual(0, firstHandle);
        Assert.NotEmpty(loadedName);
        Assert.True(secondLoaded);
        Assert.Equal(firstHandle, secondHandle);
    }

    [Fact]
    public void TryGetCFunction_MissingSymbol_ReturnsFalse()
    {
        bool found = UnixNativeLibraryResolver.TryGetCFunction("__sdskia_definitely_missing_c_symbol_xyz", out nint address);

        Assert.False(found);
        Assert.Equal(0, address);
    }

    [Fact]
    public void TryGetCFunction_StandardSymbolOnUnix_ResolvesNonZeroAddress()
    {
        if (!OperatingSystem.IsLinux() && !OperatingSystem.IsMacOS() && !OperatingSystem.IsFreeBSD())
        {
            bool fallbackFound = UnixNativeLibraryResolver.TryGetCFunction("__sdskia_missing_win_symbol", out nint zeroAddr);
            Assert.False(fallbackFound);
            Assert.Equal(0, zeroAddr);
            return;
        }

        bool found = UnixNativeLibraryResolver.TryGetCFunction("strlen", out nint address);

        Assert.True(found);
        Assert.NotEqual(0, address);
    }
}
