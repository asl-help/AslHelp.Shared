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

/// <summary>
///     Runs <see cref="OptionsAnalyzer"/> on a test source with the net11.0 reference assemblies and AslHelp.Options.
/// </summary>
internal static class AnalyzerVerifier
{
    /// <summary>
    ///     The usings that every test source compiles with. A case then only declares its types.
    /// </summary>
    public const string GlobalUsings = """
        global using AslHelp.Options;
        global using System;
        global using System.Collections.Generic;
        global using System.ComponentModel.DataAnnotations;
        global using System.Text.Json;
        global using System.Text.Json.Nodes;
        global using System.Text.Json.Serialization;
        """;

    /// <summary>
    ///     The net11.0 reference assemblies.
    /// </summary>
    /// <remarks>
    ///     They come from the Basic.Reference.Assemblies.Net110 package instead of a reference pack of the testing library,
    ///     because the testing library downloads its packs and the tests run without the network.
    /// </remarks>
    public static ImmutableArray<MetadataReference> FrameworkReferences { get; } = [.. Net110.References.All];

    /// <summary>
    ///     The framework assemblies, AslHelp.Options and the AslHelp.Results it references.
    /// </summary>
    public static ImmutableArray<MetadataReference> References { get; } =
    [
        .. FrameworkReferences,
        MetadataReference.CreateFromFile(typeof(OptionsAttribute).Assembly.Location),
        MetadataReference.CreateFromFile(typeof(Result).Assembly.Location),
    ];

    /// <summary>
    ///     Runs the analyzer on a source with <see cref="GlobalUsings"/> and checks that it reports exactly the expected
    ///     diagnostics.
    /// </summary>
    /// <param name="source">The source, with markup such as <c>{|#0:Name|}</c> at the expected locations.</param>
    /// <param name="expected">The expected diagnostics.</param>
    /// <param name="referencesOptions">Whether the compilation references AslHelp.Options.</param>
    /// <param name="librarySource">
    ///     The source of a library project that the compilation references as a project, or <see langword="null"/>.
    /// </param>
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

        // A project reference passes the library as a compilation, so its symbols have source locations in its own trees.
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
