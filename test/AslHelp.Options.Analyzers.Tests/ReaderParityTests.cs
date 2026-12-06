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

    // The analyzer messages that differ from the reader messages on purpose. ChoiceNameEmpty and EnumWithoutMembers name
    // the enum member or enum that the label of the reader names. PatternInvalid leaves out the parse error of the host.
    private static readonly string[] _ownMessages =
    [
        nameof(SR.ChoiceNameEmpty),
        nameof(SR.EnumWithoutMembers),
        nameof(SR.PatternInvalid),
    ];

    // The descriptors whose reader error uses a key other than the descriptor name with the reader prefix.
    private static readonly Dictionary<string, string> _readerKeys = new(StringComparer.Ordinal)
    {
        [nameof(OptionsDescriptors.PopulatedArray)] = "ContractRefusedBySerializer",
    };

    private static readonly Dictionary<string, string> _readerMessages =
        ReadMessages(new ResourceManager("AslHelp.Options.SR", typeof(OptionsAttribute).Assembly));

    private static IEnumerable<TestCaseData> Cases => AnalyzerCase.All.Select(static @case => new TestCaseData(@case).SetName(@case.Name));

    // The reader throws the error of each diagnostic of the case. A type that the reader throws a different error for
    // fails the test.
    [TestCaseSource(nameof(Cases))]
    public void Export_MarkedTypesOfACase_ThrowTheErrorsOfTheDiagnostics(object testCase)
    {
        var @case = (AnalyzerCase)testCase;

        // Loads each case into a context of its own, because every case declares types of the same names. The context
        // isn't collectible, because the contract cache of OptionsReaderSettings.Default keeps the types.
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

    // Each analyzer message is the reader message of the same key without its label.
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

    // The name of each descriptor field is the key of its message.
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

    // Matches a placeholder that Regex.Escape escaped, such as \{1}.
    [GeneratedRegex(@"\\\{\d+}")]
    private static partial Regex EscapedPlaceholder();

    // Matches a placeholder such as {1} and captures its number.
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

    // Returns the key of the reader message that matches a thrown message, or the message itself. The longest format
    // wins, because a placeholder at the end of a shorter format matches the rest of a longer format.
    private static string ReaderKeyOf(string message)
    {
        return _readerMessages
            .Where(entry => Regex.IsMatch(message, ToPattern(entry.Value), RegexOptions.Singleline))
            .OrderByDescending(static entry => entry.Value.Length)
            .Select(static entry => entry.Key)
            .FirstOrDefault() ?? message;
    }

    // Returns the message of the contract error of a type, or null when the reader takes the type.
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

    // Turns a format into a pattern that matches the whole message, with any text in place of each placeholder.
    private static string ToPattern(string format)
    {
        return $"^{EscapedPlaceholder().Replace(Regex.Escape(format), ".*")}$";
    }

    // Drops the "{0}: " label, moves the other placeholders down by 1 and starts the text with a capital letter.
    private static string WithoutLabel(string format)
    {
        string text = Placeholder().Replace(
            format["{0}: ".Length..],
            static match => $"{{{int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) - 1}}}");
        return char.ToUpperInvariant(text[0]) + text[1..];
    }
}
