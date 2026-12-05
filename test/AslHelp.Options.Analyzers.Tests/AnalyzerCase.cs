using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Testing;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Linq;

namespace AslHelp.Options.Analyzers.Tests;

/// <summary>
///     A test source for the analyzer, with the diagnostics it reports and the errors the reader throws for its marked
///     types.
/// </summary>
/// <param name="Name">The name of the case in the test output.</param>
/// <param name="Source">The source, with markup such as <c>{|#0:Name|}</c> at the locations of the diagnostics.</param>
/// <param name="Expected">The diagnostics that the analyzer reports.</param>
/// <param name="Refusals">
///     The diagnostics whose reader errors <c>OptionsSchemaExporter.Export</c> throws, 1 for each marked type it throws for.
///     They're the expected diagnostics, unless the case sets them.
/// </param>
internal sealed record AnalyzerCase(
    string Name,
    string Source,
    ImmutableArray<DiagnosticResult> Expected,
    ImmutableArray<DiagnosticDescriptor> Refusals)
{
    /// <summary>
    ///     Every case.
    /// </summary>
    public static IEnumerable<AnalyzerCase> All { get; } =
    [
        .. ScopeCases.All,
        .. MemberRuleCases.All,
        .. ChoiceCases.All,
        .. PresenceRuleCases.All,
        .. OptionTypeCases.All,
    ];

    /// <summary>
    ///     The source without markup, as the testing library reads it.
    /// </summary>
    public string PlainSource
    {
        get
        {
            TestFileMarkupParser.GetPositionsAndSpans(Source, out string plain, out _, out _);
            return plain;
        }
    }

    /// <summary>
    ///     Returns a diagnostic at a markup location, with the arguments of its message.
    /// </summary>
    public static DiagnosticResult At(
        int location,
        DiagnosticDescriptor descriptor,
        params object[] arguments)
    {
        return new DiagnosticResult(descriptor).WithLocation(location).WithArguments(arguments);
    }

    /// <summary>
    ///     Returns a case that the analyzer doesn't report anything for and the reader reads.
    /// </summary>
    public static AnalyzerCase Clean(
        string name,
        [StringSyntax("C#-test")] string source)
    {
        return new(name, source, [], Refusals: []);
    }

    /// <summary>
    ///     Returns a case that the analyzer reports and the reader throws for, with 1 marked type per diagnostic.
    /// </summary>
    public static AnalyzerCase Flagged(
        string name,
        [StringSyntax("C#-test")] string source,
        params DiagnosticResult[] expected)
    {
        return new(name, source, [.. expected], [.. expected.Select(DescriptorOf)]);
    }

    /// <inheritdoc/>
    public override string ToString()
    {
        return Name;
    }

    private static DiagnosticDescriptor DescriptorOf(DiagnosticResult result)
    {
        return OptionsDescriptors.All.Single(descriptor => descriptor.MessageFormat.Equals(result.MessageFormat));
    }
}
