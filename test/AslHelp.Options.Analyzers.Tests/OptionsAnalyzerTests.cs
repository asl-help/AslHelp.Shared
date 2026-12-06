using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Testing;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace AslHelp.Options.Analyzers.Tests;

[TestFixture]
public class OptionsAnalyzerTests
{
    private const string ReadmePath = "src/AslHelp.Options/readme.md";
    private const string RepositoryFiles = "https://github.com/asl-help/AslHelp.Shared/blob/main/";

    private static readonly string[] _ids =
    [
        "ASLOPT001", "ASLOPT002", "ASLOPT003", "ASLOPT004", "ASLOPT005",
        "ASLOPT006", "ASLOPT007", "ASLOPT008", "ASLOPT009", "ASLOPT010",
    ];

    // The build of this project writes the repo folder into its RootFolder metadata.
    private static readonly string _rootFolder = typeof(OptionsAnalyzerTests).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(static attribute => attribute.Key == "RootFolder")
        .Value!;

    private static IEnumerable<TestCaseData> Cases => AnalyzerCase.All.Select(static @case => new TestCaseData(@case).SetName(@case.Name));

    // Each case reports exactly its diagnostics, with their messages, at their locations.
    [TestCaseSource(nameof(Cases))]
    public async Task Analyze_Case_ReportsTheExpectedDiagnostics(object testCase)
    {
        var @case = (AnalyzerCase)testCase;

        await AnalyzerVerifier.VerifyAsync(@case.Source, @case.Expected).ConfigureAwait(false);
    }

    // A compilation without AslHelp.Options can't mark a type, so nothing is reported and nothing fails.
    [Test]
    public async Task Analyze_OptionsAttributeMissingFromCompilation_ReportsNothing()
    {
        await AnalyzerVerifier.VerifyAsync("""
            public sealed class Settings
            {
                [Range(1, 2)]
                public string Name { get; set; }
            }
            """,
            [],
            referencesOptions: false).ConfigureAwait(false);
    }

    // An attribute argument that doesn't compile is left to the compiler, which reports it already.
    [Test]
    public async Task Analyze_AttributesThatDoNotCompile_ReportOnlyCompilerErrors()
    {
        await AnalyzerVerifier.VerifyAsync("""
            public enum Color
            {
                Red,
            }

            [Options]
            [RequiredAnyOf({|CS0103:Missing|})]
            public sealed class Broken
            {
                [Range(1, {|CS0103:Missing|})]
                public int A { get; set; }

                [RegularExpression({|CS0103:Missing|})]
                public string B { get; set; }

                [ChoiceAlias({|CS0103:Missing|}, "x")]
                public Color C { get; set; }

                [RequiredWhen({|CS0103:Missing|}, true)]
                public string D { get; set; }

                [JsonPropertyName({|CS0103:Missing|})]
                public int E { get; set; }

                [MinLength({|CS0103:Missing|})]
                public string F { get; set; }

                [JsonNumberHandling({|CS0103:Missing|})]
                public int G { get; set; }

                public bool On { get; set; }

                [RequiredWhen(nameof(On), {|CS0103:Missing|})]
                public string H { get; set; }

                [RequiredWhen(nameof(On), new[] { {|CS0103:Missing|} })]
                public string I { get; set; }

                [ChoiceAlias(new[] { {|CS0103:Missing|} }, "x")]
                public Color J { get; set; }
            }
            """,
            []).ConfigureAwait(false);
    }

    // The readme sample reports the warning of the readme at line 7, column 6, which is where the attribute starts.
    [Test]
    public async Task Analyze_ReadmeSample_ReportsTheReadmeWarning()
    {
        await AnalyzerVerifier.VerifyAsync("""
            using AslHelp.Options;
            using System.ComponentModel.DataAnnotations;

            [Options]
            public sealed class Settings
            {
                [Range(1, 10)]
                public string? Name { get; set; }
            }
            """,
            [new DiagnosticResult(OptionsDescriptors.RuleDoesNotFit).WithSpan(7, 6, 7, 18).WithArguments("Range", "string")]).ConfigureAwait(false);
    }

    // A base type of a project reference has source locations in a tree of the other project. Each diagnostic for it is
    // reported at the marked type, because Roslyn throws for a diagnostic in a tree outside the compilation.
    [Test]
    public async Task Analyze_BaseTypeFromProjectReference_ReportsAtTheMarkedType()
    {
        await AnalyzerVerifier.VerifyAsync("""
            [Options]
            public sealed class {|#0:Derived|} : Base;
            """,
            [
                AnalyzerCase.At(0, OptionsDescriptors.RuleDoesNotFit, "Range", "string"),
                AnalyzerCase.At(0, OptionsDescriptors.RequiredAnyOfUnknownMember, "Missing"),
            ],
            librarySource: """
            [RequiredAnyOf("Missing")]
            public class Base
            {
                [Range(1, 2)]
                public string Name { get; set; }
            }
            """).ConfigureAwait(false);
    }

    // An enum of a project reference has source locations in a tree of the other project, so each marked type reports
    // the enum at its own option.
    [Test]
    public async Task Analyze_EnumFromProjectReference_ReportsAtEachOption()
    {
        await AnalyzerVerifier.VerifyAsync("""
            [Options]
            public sealed class A
            {
                public Twice {|#0:Value|} { get; set; }
            }

            [Options]
            public sealed class B
            {
                public List<Twice> {|#1:Values|} { get; set; }
            }
            """,
            [
                AnalyzerCase.At(0, OptionsDescriptors.ChoiceNameClash, "a", "A"),
                AnalyzerCase.At(1, OptionsDescriptors.ChoiceNameClash, "a", "A"),
            ],
            librarySource: """
            public enum Twice
            {
                [JsonStringEnumMemberName("A")]
                First,

                [JsonStringEnumMemberName("a")]
                Second,
            }
            """).ConfigureAwait(false);
    }

    // A collection whose item type grows at every level never repeats a type. The depth limit ends its checks.
    [Test]
    public async Task Analyze_CollectionThatGrowsWithoutEnd_Returns()
    {
        await AnalyzerVerifier.VerifyAsync("""
            public enum Color
            {
                Red,
            }

            public class Nest<T> : List<Nest<Nest<T>>>;

            [Options]
            public sealed class Holder
            {
                [MinLength(1)]
                [Range(1, 2)]
                public Nest<int> Items { get; set; }

                public Dictionary<Color, Nest<Color>> Map { get; set; }
            }
            """,
            []).ConfigureAwait(false);
    }

    // The type argument of a type parameter only shows in a read, so a rule on it isn't checked against its constraints.
    [Test]
    public async Task Analyze_RuleOnTypeParameter_ReportsNothing()
    {
        await AnalyzerVerifier.VerifyAsync("""
            [Options]
            public sealed class Box<T>
                where T : IEnumerable<char>
            {
                [StringLength(5)]
                public T Text { get; set; }
            }
            """,
            []).ConfigureAwait(false);
    }

    // The 10 IDs are warnings of 1 category. Each descriptor has a case, also when it shares its ID with other descriptors.
    [Test]
    public void Descriptors_EveryDescriptor_IsAWarningWithACase()
    {
        var descriptors = new OptionsAnalyzer().SupportedDiagnostics;

        var covered = AnalyzerCase.All
            .SelectMany(static @case => @case.Expected)
            .Select(static result => result.MessageFormat?.ToString(CultureInfo.InvariantCulture))
            .ToHashSet();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(descriptors.Select(static descriptor => descriptor.Id).Distinct(), Is.EqualTo(_ids));
            Assert.That(descriptors.Select(static descriptor => descriptor.DefaultSeverity), Is.All.EqualTo(DiagnosticSeverity.Warning));
            Assert.That(descriptors.Select(static descriptor => descriptor.Category), Is.All.EqualTo("AslHelp.Options"));
            Assert.That(
                descriptors.Select(static descriptor => descriptor.MessageFormat.ToString(CultureInfo.InvariantCulture)),
                Is.SubsetOf(covered));
        }
    }

    // Each ID links to the anchor GitHub builds for its 1 heading in the package readme.
    [Test]
    public void Descriptors_EveryDescriptor_LinksToTheReadmeHeadingOfItsId()
    {
        var descriptors = new OptionsAnalyzer().SupportedDiagnostics;
        string readme = File.ReadAllText(Path.Combine(_rootFolder, ReadmePath));

        using (Assert.EnterMultipleScope())
        {
#pragma warning disable CA1308
            Assert.That(
                descriptors.Select(static descriptor => descriptor.HelpLinkUri),
                Is.EqualTo(descriptors.Select(static descriptor => $"{RepositoryFiles}{ReadmePath}#{descriptor.Id.ToLowerInvariant()}")));
#pragma warning restore CA1308

            Assert.That(_ids.Select(id => Regex.Count(readme, $"^#+ {id}\r?$", RegexOptions.Multiline)), Is.All.EqualTo(1));
        }
    }
}
