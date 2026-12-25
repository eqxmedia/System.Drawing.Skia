#if !WINDOWS && !BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS
using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace System.Drawing.Internals;

/// <summary>
/// Resolves and caches shared libraries across Linux distributions (glibc multiarch Debian/Ubuntu,
/// RHEL/Fedora/openSUSE lib64, Alpine/Wolfi musl, Arch/Void/Gentoo, NixOS, Guix, Snap/Flatpak)
/// and FreeBSD (/usr/local/lib and custom LOCALBASE), avoiding dlopen handle leaks and hardcoded paths.
/// </summary>
internal static class UnixNativeLibraryResolver
{
    private static readonly ConcurrentDictionary<string, nint> s_handleCache = new(StringComparer.Ordinal);
    private static readonly string[] s_searchDirectories = BuildSearchDirectories();

    public static bool TryLoadFirst(ReadOnlySpan<string> candidateNames, out nint handle, out string loadedName)
    {
        for (int i = 0; i < candidateNames.Length; i++)
        {
            string name = candidateNames[i];
            if (TryLoadSingle(name, out handle))
            {
                loadedName = name;
                return true;
            }
        }

        handle = 0;
        loadedName = string.Empty;
        return false;
    }

    public static bool TryLoadFirst(ReadOnlySpan<string> candidateNames, out nint handle)
        => TryLoadFirst(candidateNames, out handle, out _);

    public static bool TryGetCFunction(string symbolName, out nint address)
    {
        address = 0;
        try
        {
            nint mainHandle = NativeLibrary.GetMainProgramHandle();
            if (mainHandle != 0 && NativeLibrary.TryGetExport(mainHandle, symbolName, out address))
            {
                return true;
            }
        }
        catch
        {
            // Fall through to explicit libc probing.
        }

        ReadOnlySpan<string> libcCandidates =
        [
            "libc.so.7", // FreeBSD 13 / 14 / 15
            "libc.so.6", // glibc Linux (Debian, Ubuntu, RHEL, Fedora, SUSE, Arch)
            "libc.so",   // musl Linux (Alpine, Wolfi, Void musl)
        ];

        if (TryLoadFirst(libcCandidates, out nint libc) && NativeLibrary.TryGetExport(libc, symbolName, out address))
        {
            return true;
        }

        return false;
    }

    private static bool TryLoadSingle(string libraryName, out nint handle)
    {
        handle = s_handleCache.GetOrAdd(libraryName, LoadCore);
        return handle != 0;
    }

    private static nint LoadCore(string libraryName)
    {
        // 1. Standard dynamic linker search (LD_LIBRARY_PATH, /etc/ld.so.cache, musl path, dyld).
        if (NativeLibrary.TryLoad(libraryName, out nint directHandle))
        {
            return directHandle;
        }

        // 2. Explicit distro/BSD fallback directories when LD_LIBRARY_PATH or ldconfig omits them
        //    (e.g. FreeBSD /usr/local/lib in service/jail environments, NixOS NIX_LD_LIBRARY_PATH, multiarch).
        if (!Path.IsPathRooted(libraryName))
        {
            for (int i = 0; i < s_searchDirectories.Length; i++)
            {
                string candidatePath = Path.Combine(s_searchDirectories[i], libraryName);
                if (File.Exists(candidatePath) && NativeLibrary.TryLoad(candidatePath, out nint fullPathHandle))
                {
                    return fullPathHandle;
                }
            }
        }

        return 0;
    }

    private static string[] BuildSearchDirectories()
    {
        var dirs = new List<string>(20);
        var seen = new HashSet<string>(StringComparer.Ordinal);

        static void AddDir(List<string> list, HashSet<string> set, string? path)
        {
            if (!string.IsNullOrWhiteSpace(path) && set.Add(path))
            {
                list.Add(path);
            }
        }

        static void AddColonList(List<string> list, HashSet<string> set, string? colonPaths)
        {
            if (string.IsNullOrWhiteSpace(colonPaths))
            {
                return;
            }

            string[] parts = colonPaths.Split(':', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            for (int i = 0; i < parts.Length; i++)
            {
                AddDir(list, set, parts[i]);
            }
        }

        // Environment-driven non-FHS distributions (NixOS, Guix, FreeBSD custom LOCALBASE, Snap/Flatpak)
        AddColonList(dirs, seen, Environment.GetEnvironmentVariable("LD_LIBRARY_PATH"));
        AddColonList(dirs, seen, Environment.GetEnvironmentVariable("NIX_LD_LIBRARY_PATH"));

        string? guixEnv = Environment.GetEnvironmentVariable("GUIX_ENVIRONMENT");
        if (!string.IsNullOrWhiteSpace(guixEnv))
        {
            AddDir(dirs, seen, Path.Combine(guixEnv, "lib"));
        }

        string? localBase = Environment.GetEnvironmentVariable("LOCALBASE");
        if (!string.IsNullOrWhiteSpace(localBase))
        {
            AddDir(dirs, seen, Path.Combine(localBase, "lib"));
        }

        if (OperatingSystem.IsFreeBSD())
        {
            AddDir(dirs, seen, "/usr/local/lib");
            AddDir(dirs, seen, "/lib");
            AddDir(dirs, seen, "/usr/lib");
            return dirs.ToArray();
        }

        if (OperatingSystem.IsMacOS())
        {
            AddDir(dirs, seen, "/usr/lib");
            AddDir(dirs, seen, "/opt/homebrew/lib");
            AddDir(dirs, seen, "/usr/local/lib");
            return dirs.ToArray();
        }

        // Debian / Ubuntu / Mint / Raspberry Pi OS multiarch triplet for the active CPU architecture
        string? multiarch = RuntimeInformation.ProcessArchitecture switch
        {
            Architecture.X64 => "x86_64-linux-gnu",
            Architecture.Arm64 => "aarch64-linux-gnu",
            Architecture.Arm => "arm-linux-gnueabihf",
            Architecture.X86 => "i386-linux-gnu",
            Architecture.S390x => "s390x-linux-gnu",
            Architecture.Ppc64le => "powerpc64le-linux-gnu",
#if NET9_0_OR_GREATER
            Architecture.RiscV64 => "riscv64-linux-gnu",
#endif
            Architecture.LoongArch64 => "loongarch64-linux-gnu",
            _ => null,
        };

        if (multiarch is not null)
        {
            AddDir(dirs, seen, $"/usr/lib/{multiarch}");
            AddDir(dirs, seen, $"/lib/{multiarch}");
        }

        // RHEL / Fedora / Rocky / AlmaLinux / openSUSE / SLES / Amazon Linux (64-bit)
        if (Environment.Is64BitProcess)
        {
            AddDir(dirs, seen, "/usr/lib64");
            AddDir(dirs, seen, "/lib64");
        }

        // Alpine (musl), Arch, Manjaro, Gentoo, Void, Flatpak (/app/lib), NixOS system profile, local installs
        AddDir(dirs, seen, "/usr/lib");
        AddDir(dirs, seen, "/lib");
        AddDir(dirs, seen, "/usr/local/lib");
        AddDir(dirs, seen, "/app/lib");
        AddDir(dirs, seen, "/run/current-system/sw/lib");
        AddDir(dirs, seen, "/run/opengl-driver/lib");

        return dirs.ToArray();
    }
}
#endif
