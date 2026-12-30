using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Testing;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Linq;

namespace AslHelp.Options.Analyzers.Tests;

// `Refusals` needs 1 entry for each marked type that the reader throws for.
internal sealed record AnalyzerCase(
    string Name,
    string Source,
    ImmutableArray<DiagnosticResult> Expected,
    ImmutableArray<DiagnosticDescriptor> Refusals)
{
    public static IEnumerable<AnalyzerCase> All { get; } =
    [
        .. ScopeCases.All,
        .. MemberRuleCases.All,
        .. ChoiceCases.All,
        .. PresenceRuleCases.All,
        .. OptionTypeCases.All,
    ];

    public string PlainSource
    {
        get
        {
            TestFileMarkupParser.GetPositionsAndSpans(Source, out string plain, out _, out _);
            return plain;
        }
    }

    public static DiagnosticResult At(
        int location,
        DiagnosticDescriptor descriptor,
        params object[] arguments)
    {
        return new DiagnosticResult(descriptor).WithLocation(location).WithArguments(arguments);
    }

    public static AnalyzerCase Clean(
        string name,
        [StringSyntax("C#-test")] string source)
    {
        return new(name, source, [], Refusals: []);
    }

    // Needs 1 marked type per diagnostic, because the reader only throws 1 error for each type.
    public static AnalyzerCase Flagged(
        string name,
        [StringSyntax("C#-test")] string source,
        params DiagnosticResult[] expected)
    {
        return new(name, source, [.. expected], [.. expected.Select(DescriptorOf)]);
    }

    public override string ToString()
    {
        return Name;
    }

    private static DiagnosticDescriptor DescriptorOf(DiagnosticResult result)
    {
        return OptionsDescriptors.All.Single(descriptor => descriptor.MessageFormat.Equals(result.MessageFormat));
    }
}
