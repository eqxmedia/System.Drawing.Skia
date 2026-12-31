using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.Loader;
using System.Xml.Linq;
using Xunit;

namespace System.Drawing.Skia.Tests;

public sealed class SystemDrawingSkiaFacadeTests
{
    private const string ExpectedFacadeFullName =
        "System.Drawing.Common, Version=10.0.0.0, Culture=neutral, PublicKeyToken=cc7b13ffcd2ddd51";

    [Fact]
    public void FacadeAssembly_HasExactSystemDrawingCommonIdentity_AndPortablePdb()
    {
        string facadeDllPath = GetBuiltFacadeDllPath();
        string facadePdbPath = Path.ChangeExtension(facadeDllPath, ".pdb");

        Assert.True(File.Exists(facadeDllPath), $"Expected built facade assembly at '{facadeDllPath}'.");
        Assert.True(File.Exists(facadePdbPath), $"Expected portable PDB symbols at '{facadePdbPath}'.");

        AssemblyName identity = AssemblyName.GetAssemblyName(facadeDllPath);
        Assert.Equal(ExpectedFacadeFullName, identity.FullName);

        byte[] pdbHeader = new byte[4];
        using (FileStream pdbStream = File.OpenRead(facadePdbPath))
        {
            int read = pdbStream.Read(pdbHeader, 0, pdbHeader.Length);
            Assert.Equal(4, read);
        }

        // Portable PDB magic signature: "BSJB" (0x42, 0x53, 0x4A, 0x42)
        Assert.Equal((byte)'B', pdbHeader[0]);
        Assert.Equal((byte)'S', pdbHeader[1]);
        Assert.Equal((byte)'J', pdbHeader[2]);
        Assert.Equal((byte)'B', pdbHeader[3]);
    }

    [Fact]
    public void FacadeAssembly_ForwardsEveryExportedTypeFromSystemDrawingSkia()
    {
        string facadeDllPath = GetBuiltFacadeDllPath();
        Assembly skiaAssembly = typeof(global::System.Drawing.Bitmap).Assembly;

        HashSet<string> expectedTopLevelTypes = new(StringComparer.Ordinal);
        HashSet<string> expectedAllExportedTypes = new(StringComparer.Ordinal);

        foreach (Type exportedType in skiaAssembly.GetExportedTypes())
        {
            string fullName = exportedType.FullName!;
            expectedAllExportedTypes.Add(fullName);
            if (!exportedType.IsNested)
            {
                expectedTopLevelTypes.Add(fullName);
            }
        }

        HashSet<string> forwardedTopLevelTypes = new(StringComparer.Ordinal);
        HashSet<string> allFacadeExportedTypes = new(StringComparer.Ordinal);

        using (FileStream stream = File.OpenRead(facadeDllPath))
        using (PEReader peReader = new(stream))
        {
            MetadataReader metadataReader = peReader.GetMetadataReader();
            foreach (ExportedTypeHandle handle in metadataReader.ExportedTypes)
            {
                ExportedType exportedType = metadataReader.GetExportedType(handle);
                string fullName = BuildExportedTypeFullName(metadataReader, exportedType);
                allFacadeExportedTypes.Add(fullName);

                if (exportedType.Implementation.Kind == HandleKind.AssemblyReference)
                {
                    Assert.True(exportedType.IsForwarder, $"Expected '{fullName}' to be marked as a type forwarder.");
                    AssemblyReference targetAssembly = metadataReader.GetAssemblyReference((AssemblyReferenceHandle)exportedType.Implementation);
                    Assert.Equal("System.Drawing.Skia", metadataReader.GetString(targetAssembly.Name));
                    forwardedTopLevelTypes.Add(fullName);
                }
            }
        }

        string[] missingTopLevel = expectedTopLevelTypes.Except(forwardedTopLevelTypes).OrderBy(static n => n, StringComparer.Ordinal).ToArray();
        string[] unexpectedTopLevel = forwardedTopLevelTypes.Except(expectedTopLevelTypes).OrderBy(static n => n, StringComparer.Ordinal).ToArray();
        string[] missingAny = expectedAllExportedTypes.Except(allFacadeExportedTypes).OrderBy(static n => n, StringComparer.Ordinal).ToArray();

        Assert.True(missingTopLevel.Length == 0, $"Missing top-level [TypeForwardedTo] entries: {string.Join(", ", missingTopLevel)}");
        Assert.True(unexpectedTopLevel.Length == 0, $"Unexpected top-level [TypeForwardedTo] entries: {string.Join(", ", unexpectedTopLevel)}");
        Assert.True(missingAny.Length == 0, $"Missing exported types (including nested types): {string.Join(", ", missingAny)}");
    }

    [Fact]
    public void FacadeAssembly_ResolvesForwardedTypesToSystemDrawingSkiaAtRuntime()
    {
        string facadeDllPath = GetBuiltFacadeDllPath();
        Assembly skiaAssembly = typeof(global::System.Drawing.Bitmap).Assembly;
        FacadeVerificationLoadContext loadContext = new(skiaAssembly);

        try
        {
            Assembly facadeAssembly = loadContext.LoadFromAssemblyPath(facadeDllPath);
            Type? resolvedBitmap = facadeAssembly.GetType("System.Drawing.Bitmap", throwOnError: true);
            Type? resolvedGraphics = facadeAssembly.GetType("System.Drawing.Graphics", throwOnError: true);
            Type? resolvedNested = facadeAssembly.GetType("System.Drawing.Printing.PrinterSettings+PaperSizeCollection", throwOnError: true);

            Assert.Same(typeof(global::System.Drawing.Bitmap), resolvedBitmap);
            Assert.Same(typeof(global::System.Drawing.Graphics), resolvedGraphics);
            Assert.Same(typeof(global::System.Drawing.Printing.PrinterSettings.PaperSizeCollection), resolvedNested);
        }
        finally
        {
            loadContext.Unload();
        }
    }

    [Fact]
    public void FacadeNuspecs_StaySynchronizedWithPrimaryNuspecVersionAndTargetFrameworks()
    {
        string repoRoot = FindRepoRoot();
        XDocument mainNuspec = XDocument.Load(Path.Combine(repoRoot, "System.Drawing.Skia.nuspec"));
        XDocument facadeNuspec = XDocument.Load(Path.Combine(repoRoot, "System.Drawing.Skia.Facade.nuspec"));
        XDocument facadeSymbolsNuspec = XDocument.Load(Path.Combine(repoRoot, "System.Drawing.Skia.Facade.symbols.nuspec"));

        string mainVersion = GetSingleElementValue(mainNuspec, "version");
        Assert.Equal("EQXMedia.System.Drawing.Skia.Facade", GetSingleElementValue(facadeNuspec, "id"));
        Assert.Equal("EQXMedia.System.Drawing.Skia.Facade", GetSingleElementValue(facadeSymbolsNuspec, "id"));
        Assert.Equal(mainVersion, GetSingleElementValue(facadeNuspec, "version"));
        Assert.Equal(mainVersion, GetSingleElementValue(facadeSymbolsNuspec, "version"));

        string[] mainLibTargets = GetLibTargetFolders(mainNuspec);
        string[] facadeLibTargets = GetLibTargetFolders(facadeNuspec);
        string[] facadeSymbolTargets = GetLibTargetFolders(facadeSymbolsNuspec);

        Assert.Equal(mainLibTargets, facadeLibTargets);
        Assert.Equal(mainLibTargets, facadeSymbolTargets);

        string[] dependencyVersions = facadeNuspec
            .Descendants()
            .Where(static e => string.Equals(e.Name.LocalName, "dependency", StringComparison.Ordinal) &&
                               string.Equals((string?)e.Attribute("id"), "EQXMedia.System.Drawing.Skia", StringComparison.Ordinal))
            .Select(static e => (string?)e.Attribute("version") ?? string.Empty)
            .ToArray();

        Assert.Equal(mainLibTargets.Length, dependencyVersions.Length);
        Assert.All(dependencyVersions, version => Assert.Equal(mainVersion, version));
    }

    private static string BuildExportedTypeFullName(MetadataReader reader, ExportedType exportedType)
    {
        string name = reader.GetString(exportedType.Name);
        if (exportedType.Implementation.Kind == HandleKind.ExportedType)
        {
            ExportedType parent = reader.GetExportedType((ExportedTypeHandle)exportedType.Implementation);
            return $"{BuildExportedTypeFullName(reader, parent)}+{name}";
        }

        string ns = reader.GetString(exportedType.Namespace);
        return string.IsNullOrEmpty(ns) ? name : $"{ns}.{name}";
    }

    private static string GetSingleElementValue(XDocument document, string localName)
    {
        XElement? element = document
            .Descendants()
            .FirstOrDefault(e => string.Equals(e.Name.LocalName, localName, StringComparison.Ordinal));
        Assert.NotNull(element);
        return element.Value.Trim();
    }

    private static string[] GetLibTargetFolders(XDocument document)
    {
        return document
            .Descendants()
            .Where(static e => string.Equals(e.Name.LocalName, "file", StringComparison.Ordinal))
            .Select(static e => ((string?)e.Attribute("target") ?? string.Empty).Replace('/', '\\'))
            .Where(static t => t.StartsWith("lib\\", StringComparison.OrdinalIgnoreCase))
            .Select(static t => Path.GetDirectoryName(t)!)
            .OrderBy(static t => t, StringComparer.Ordinal)
            .ToArray();
    }

    private static string GetBuiltFacadeDllPath()
    {
        string repoRoot = FindRepoRoot();
        string baseDir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string tfm = Path.GetFileName(baseDir);
        string? parentDir = Path.GetDirectoryName(baseDir);
        string configuration = parentDir is not null &&
                               string.Equals(Path.GetFileName(parentDir), "Debug", StringComparison.OrdinalIgnoreCase)
            ? "Debug"
            : "Release";

        return Path.Combine(repoRoot, "bin", "Facade", configuration, tfm, "System.Drawing.Common.dll");
    }

    private static string FindRepoRoot()
    {
        string? current = AppContext.BaseDirectory;
        while (!string.IsNullOrEmpty(current))
        {
            if (File.Exists(Path.Combine(current, "System.Drawing.Skia.slnx")))
            {
                return current;
            }

            current = Path.GetDirectoryName(current);
        }

        throw new DirectoryNotFoundException("Could not locate System.Drawing.Skia.slnx above test base directory.");
    }

    private sealed class FacadeVerificationLoadContext : AssemblyLoadContext
    {
        private readonly Assembly _skiaAssembly;

        public FacadeVerificationLoadContext(Assembly skiaAssembly)
            : base(nameof(FacadeVerificationLoadContext), isCollectible: true)
        {
            _skiaAssembly = skiaAssembly;
        }

        protected override Assembly? Load(AssemblyName assemblyName)
        {
            if (string.Equals(assemblyName.Name, "System.Drawing.Skia", StringComparison.OrdinalIgnoreCase))
            {
                return _skiaAssembly;
            }

            return null;
        }
    }
}
