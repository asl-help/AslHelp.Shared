using Basic.Reference.Assemblies;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Threading.Tasks;

namespace AslHelp.Options.Analyzers.Tests;

internal static class AnalyzerVerifier
{
    public const string GlobalUsings = """
        global using AslHelp.Options;
        global using System;
        global using System.Collections.Generic;
        global using System.ComponentModel.DataAnnotations;
        global using System.Text.Json;
        global using System.Text.Json.Nodes;
        global using System.Text.Json.Serialization;
        """;

    // Uses the package `Basic.Reference.Assemblies.Net110`, because the testing library downloads its packs and the tests run without the network.
    public static ImmutableArray<MetadataReference> FrameworkReferences { get; } = [.. Net110.References.All];

    public static ImmutableArray<MetadataReference> References { get; } =
    [
        .. FrameworkReferences,
        MetadataReference.CreateFromFile(typeof(OptionsAttribute).Assembly.Location),
        MetadataReference.CreateFromFile(typeof(Result).Assembly.Location),
    ];

    public static Task VerifyAsync(
        [StringSyntax("C#-test")] string source,
        IEnumerable<DiagnosticResult> expected,
        bool referencesOptions = true,
        [StringSyntax("C#-test")] string? librarySource = null)
    {
        CSharpAnalyzerTest<OptionsAnalyzer, DefaultVerifier> test = new()
        {
            ReferenceAssemblies = new ReferenceAssemblies("net11.0"),
            TestCode = source,
        };

        string globalUsings = referencesOptions ? GlobalUsings : GlobalUsings.Replace("global using AslHelp.Options;", "", StringComparison.Ordinal);

        test.TestState.Sources.Add(("GlobalUsings.cs", globalUsings));
        test.TestState.AdditionalReferences.AddRange(referencesOptions ? References : FrameworkReferences);
        test.TestState.ExpectedDiagnostics.AddRange(expected);

        // Adds the library as a project, so its symbols have source locations in a tree of another compilation.
        if (librarySource is not null)
        {
            var library = test.TestState.AdditionalProjects["Library"];
            library.Sources.Add(("Library.cs", librarySource));
            library.Sources.Add(("GlobalUsings.cs", globalUsings));
            library.AdditionalReferences.AddRange(References);
            test.TestState.AdditionalProjectReferences.Add("Library");
        }

        return test.RunAsync();
    }
}
