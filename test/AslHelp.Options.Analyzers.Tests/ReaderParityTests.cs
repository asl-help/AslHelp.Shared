using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Resources;
using System.Runtime.Loader;
using System.Text.RegularExpressions;

namespace AslHelp.Options.Analyzers.Tests;

[TestFixture]
public partial class ReaderParityTests
{
    private const string ReaderPrefix = "Contract";

    private static readonly MethodInfo _export = typeof(OptionsSchemaExporter).GetMethod(nameof(OptionsSchemaExporter.Export), [typeof(string)])!;

    // Lists the messages that differ on purpose, because they name the enum or member themselves or leave out the parse error.
    private static readonly string[] _ownMessages =
    [
        nameof(SR.ChoiceNameEmpty),
        nameof(SR.EnumWithoutMembers),
        nameof(SR.PatternInvalid),
    ];

    // Maps the descriptors whose reader message has another key than `ReaderPrefix` followed by the name of the descriptor.
    private static readonly Dictionary<string, string> _readerKeys = new(StringComparer.Ordinal)
    {
        [nameof(OptionsDescriptors.PopulatedArray)] = "ContractRefusedBySerializer",
    };

    private static readonly Dictionary<string, string> _readerMessages =
        ReadMessages(new ResourceManager("AslHelp.Options.SR", typeof(OptionsAttribute).Assembly));

    private static IEnumerable<TestCaseData> Cases => AnalyzerCase.All.Select(static @case => new TestCaseData(@case).SetName(@case.Name));

    [TestCaseSource(nameof(Cases))]
    public void Export_MarkedTypesOfACase_ThrowTheErrorsOfTheDiagnostics(object testCase)
    {
        var @case = (AnalyzerCase)testCase;

        // Loads each case into its own context, because the cases reuse type names. The contract cache keeps the types, so it can't be collectible.
        var assembly = new AssemblyLoadContext(@case.Name).LoadFromStream(Compile(@case));

        string[] thrown =
        [
            .. assembly.GetTypes()
                .Where(static type => type.IsDefined(typeof(OptionsAttribute), inherit: false))
                .Select(Refusal)
                .OfType<string>()
                .Select(ReaderKeyOf)
                .Order(StringComparer.Ordinal),
        ];

        string[] expected = [.. @case.Refusals.Select(ReaderKeyOf).Order(StringComparer.Ordinal)];

        Assert.That(thrown, Is.EqualTo(expected));
    }

    // An analyzer message is the reader message without its label.
    [Test]
    public void Messages_SharedKeys_MatchTheReader()
    {
        var analyzerMessages = ReadMessages(SR.ResourceManager);
        string[] keys = [.. DescriptorFields().Select(static field => field.Name)];
        string[] analyzerOnly = [nameof(SR.PopulatedArray), nameof(SR.RequiredAnyOfWithoutMembers)];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(keys.Where(static key => !_readerMessages.ContainsKey(ReaderPrefix + key)), Is.EquivalentTo(analyzerOnly));

            foreach (string key in keys.Where(static key => _readerMessages.ContainsKey(ReaderPrefix + key)).Except(_ownMessages))
            {
                Assert.That(analyzerMessages[key], Is.EqualTo(WithoutLabel(_readerMessages[ReaderPrefix + key])), key);
            }
        }
    }

    [Test]
    public void Descriptors_EveryField_IsNamedAfterItsMessage()
    {
        using (Assert.EnterMultipleScope())
        {
            foreach (var field in DescriptorFields())
            {
                var descriptor = (DiagnosticDescriptor)field.GetValue(null)!;
                string? message = SR.ResourceManager.GetString(field.Name, CultureInfo.InvariantCulture);

                Assert.That(descriptor.MessageFormat.ToString(CultureInfo.InvariantCulture), Is.EqualTo(message), field.Name);
            }
        }
    }

    private static MemoryStream Compile(AnalyzerCase @case)
    {
        var compilation = CSharpCompilation.Create(
            "Case",
            [CSharpSyntaxTree.ParseText(@case.PlainSource), CSharpSyntaxTree.ParseText(AnalyzerVerifier.GlobalUsings)],
            AnalyzerVerifier.References,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        MemoryStream image = new();
        var result = compilation.Emit(image);

        Assert.That(result.Diagnostics.Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error), Is.Empty);

        image.Position = 0;
        return image;
    }

    private static IEnumerable<FieldInfo> DescriptorFields()
    {
        return typeof(OptionsDescriptors)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(static field => field.FieldType == typeof(DiagnosticDescriptor));
    }

    // Matches a placeholder after `Regex.Escape`, such as `\{1}`.
    [GeneratedRegex(@"\\\{\d+}")]
    private static partial Regex EscapedPlaceholder();

    // Matches a placeholder such as `{1}` and captures its number.
    [GeneratedRegex(@"\{(\d+)}")]
    private static partial Regex Placeholder();

    private static Dictionary<string, string> ReadMessages(ResourceManager resources)
    {
        var set = resources.GetResourceSet(CultureInfo.InvariantCulture, createIfNotExists: true, tryParents: true)!;
        return set.Cast<DictionaryEntry>().ToDictionary(
            static entry => (string)entry.Key,
            static entry => (string)entry.Value!,
            StringComparer.Ordinal);
    }

    private static string ReaderKeyOf(DiagnosticDescriptor descriptor)
    {
        string name = DescriptorFields().Single(field => ReferenceEquals(field.GetValue(null), descriptor)).Name;
        return _readerKeys.TryGetValue(name, out string? key) ? key : ReaderPrefix + name;
    }

    // Takes the longest format that matches, because a placeholder at the end of a shorter format also matches a longer message.
    private static string ReaderKeyOf(string message)
    {
        return _readerMessages
            .Where(entry => Regex.IsMatch(message, ToPattern(entry.Value), RegexOptions.Singleline))
            .OrderByDescending(static entry => entry.Value.Length)
            .Select(static entry => entry.Key)
            .FirstOrDefault() ?? message;
    }

    // Returns `null` when the reader takes the type.
    private static string? Refusal(Type type)
    {
        try
        {
            _ = _export.MakeGenericMethod(type).Invoke(null, ["x"]);
            return null;
        }
        catch (TargetInvocationException exception) when (exception.InnerException is InvalidOperationException refusal)
        {
            return refusal.Message;
        }
    }

    private static string ToPattern(string format)
    {
        return $"^{EscapedPlaceholder().Replace(Regex.Escape(format), ".*")}$";
    }

    // Removes the `{0}: ` label, lowers the other placeholders by 1 and capitalizes the first letter.
    private static string WithoutLabel(string format)
    {
        string text = Placeholder().Replace(
            format["{0}: ".Length..],
            static match => $"{{{int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) - 1}}}");
        return char.ToUpperInvariant(text[0]) + text[1..];
    }
}
