using NUnit.Framework;
using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace AslHelp.Options.Analyzers.Tests;

[TestFixture]
public class PackageTests
{
    // The build of this project writes AnalyzerCompilerVersion into its metadata. Roslyn assembly versions end in .0.
    private static readonly Version _analyzerCompilerVersion = Version.Parse(typeof(PackageTests).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(static attribute => attribute.Key == "AnalyzerCompilerVersion")
        .Value + ".0");

    // The build of this project packs AslHelp.Options into the folder in its PackageFolder metadata.
    private static readonly string _packageFolder = typeof(PackageTests).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(static attribute => attribute.Key == "PackageFolder")
        .Value!;

    // NuGet passes every DLL under analyzers/dotnet/cs to the C# compiler of a project that references the package. The
    // analyzer doesn't have a package of its own, so the package doesn't depend on one.
    [Test]
    public void Package_AfterPack_HasTheAnalyzerUnderAnalyzersDotnetCs()
    {
        using var archive = OpenPackage();
        string[] entries = [.. archive.Entries.Select(static entry => entry.FullName)];

        using var nuspec = new StreamReader(archive.GetEntry("AslHelp.Options.nuspec")!.Open());
        string manifest = nuspec.ReadToEnd();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(entries, Does.Contain("analyzers/dotnet/cs/AslHelp.Options.Analyzers.dll"));
            Assert.That(entries.Count(static entry => entry.EndsWith("AslHelp.Options.Analyzers.dll", StringComparison.Ordinal)), Is.EqualTo(1));
            Assert.That(entries, Does.Contain("lib/netstandard2.0/AslHelp.Options.dll"));
            Assert.That(entries, Does.Contain("lib/net481/AslHelp.Options.dll"));
            Assert.That(entries, Does.Contain("lib/net11.0/AslHelp.Options.dll"));
            Assert.That(entries.Where(static entry => entry.StartsWith("lib/", StringComparison.Ordinal)), Has.None.Contains("Analyzers"));
            Assert.That(manifest, Does.Not.Contain("AslHelp.Options.Analyzers"));
        }
    }

    // Visual Studio runs the compiler on .NET Framework and only loads an analyzer built against its compiler or an older
    // one. So the package ships the netstandard2.0 build, compiled against AnalyzerCompilerVersion.
    [Test]
    public void Package_AfterPack_HasTheNetStandardAnalyzerOfTheCompilerVersion()
    {
        using var archive = OpenPackage();
        using MemoryStream analyzer = new();

        using (var entry = archive.GetEntry("analyzers/dotnet/cs/AslHelp.Options.Analyzers.dll")!.Open())
        {
            entry.CopyTo(analyzer);
        }

        analyzer.Position = 0;

        using PEReader pe = new(analyzer);
        var metadata = pe.GetMetadataReader();
        var references = metadata.AssemblyReferences
            .Select(metadata.GetAssemblyReference)
            .Select(reference => (Name: metadata.GetString(reference.Name), reference.Version))
            .ToArray();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(references.Select(static reference => reference.Name), Does.Contain("netstandard").And.No.EqualTo("System.Runtime"));
            Assert.That(
                references.Where(static reference => reference.Name.StartsWith("Microsoft.CodeAnalysis", StringComparison.Ordinal))
                    .Select(static reference => reference.Version),
                Is.Not.Empty.And.All.EqualTo(_analyzerCompilerVersion));
        }
    }

    private static ZipArchive OpenPackage()
    {
        var package = new DirectoryInfo(_packageFolder)
            .GetFiles("AslHelp.Options.*.nupkg")
            .OrderByDescending(static file => file.LastWriteTimeUtc)
            .First();

        return ZipFile.OpenRead(package.FullName);
    }
}
