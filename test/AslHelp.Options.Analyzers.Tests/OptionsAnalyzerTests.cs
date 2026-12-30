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

    // Reads the repo folder that the build writes into the metadata.
    private static readonly string _rootFolder = typeof(OptionsAnalyzerTests).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(static attribute => attribute.Key == "RootFolder")
        .Value!;

    private static IEnumerable<TestCaseData> Cases => AnalyzerCase.All.Select(static @case => new TestCaseData(@case).SetName(@case.Name));

    [TestCaseSource(nameof(Cases))]
    public async Task Analyze_Case_ReportsTheExpectedDiagnostics(object testCase)
    {
        var @case = (AnalyzerCase)testCase;

        await AnalyzerVerifier.VerifyAsync(@case.Source, @case.Expected).ConfigureAwait(false);
    }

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

    // The compiler already reports an argument that doesn't compile, so the analyzer ignores it.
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

    // The warning in the readme is at line 7, column 6, where the attribute starts.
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

    // Roslyn throws for a diagnostic in a tree of another project, so a base type from there is reported at the marked type.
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

    // An enum of another project is reported at the option of each marked type, because its own tree isn't in the compilation.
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

    // The item type grows at every level and never repeats, so only the depth limit ends the check.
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

    // A type parameter only gets its type argument in a read, so the analyzer doesn't check a rule on it.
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

    // Each descriptor needs a case, even if it shares its ID with other descriptors.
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

    // The link needs the anchor that GitHub creates for the heading of the ID.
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
