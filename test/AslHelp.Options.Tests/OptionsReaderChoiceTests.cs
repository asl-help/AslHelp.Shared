using AslHelp.Options.Errors;
using Json.Schema;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace AslHelp.Options.Tests;

[TestFixture]
public class OptionsReaderChoiceTests
{
    private static readonly OptionsReaderSettings _csharpNames = new() { ChoiceNamingPolicy = null };

    private static readonly JsonSerializerOptions _csharpNamesConverter = new() { Converters = { new JsonStringEnumConverter() } };

    private static readonly JsonSerializerOptions _kebabConverter = new()
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.KebabCaseLower) },
    };

    private static readonly JsonSerializerOptions _plain = new();

    private static readonly OptionsReaderSettings _withoutMemberNames = new() { AllowChoiceMemberNames = false };

    private static readonly OptionsReaderSettings _withoutNumbers = new() { AllowChoiceNumbers = false };

    // Spellings that JsonStringEnumConverter reads under both naming policies, for a flags enum and for any other enum.
    private static readonly string[] _stringConverterReads =
    [
        "\"Read, Write\"", "\"read,write\"", "\"Read ,  Write\"", "\" Read \"", "\"Read,\"", "\"Read, \"", "\"Read,Write,\"",
        "\"Read,Read\"", "\"\\tRead\"", "\"Read,\\tWrite\"", "\"READ\"", "\"ReadOnly\"", "\"READONLY\"", "\"None\"", "\"3\"",
        "\" 3\"", "\"3 \"", "\"+3\"", "\" +3 \"", "\"-1\"", "\"01\"", "\"0\"", "\"-0\"", "\"99\"", "3", "99", "-1", "0",
    ];

    // Spellings that JsonStringEnumConverter fails to read under both naming policies and the reader fails to read too.
    private static readonly string[] _stringConverterRefuses =
    [
        "\",Read\"", "\"Read,,Write\"", "\" , Read\"", "\"0x3\"", "\"Read, 2\"", "\"3, Read\"", "\"3,\"", "\"1 2\"", "\"- 1\"",
        "\"\"", "\" \"", "\"1e1\"", "\"Read Write\"", "\"read_only\"", "\"99999999999\"",
        "99999999999", "1.5", "true", "null",
    ];

    // Spellings at the edges of the underlying types, of white space and of names that look like other names.
    private static readonly (Type EnumType, string Spelling)[] _edgeSpellings =
    [
        (typeof(Wide), "-9223372036854775808"), (typeof(Wide), "9223372036854775807"), (typeof(Wide), "-9223372036854775809"),
        (typeof(Wide), "9223372036854775808"), (typeof(Wide), "\"-9223372036854775808\""), (typeof(Wide), "\"9223372036854775808\""),
        (typeof(Huge), "18446744073709551615"), (typeof(Huge), "18446744073709551616"), (typeof(Huge), "-1"),
        (typeof(Huge), "\"18446744073709551615\""), (typeof(Huge), "\"-1\""), (typeof(Huge), "\"-0\""),
        (typeof(Small), "-128"), (typeof(Small), "127"), (typeof(Small), "128"), (typeof(Small), "-129"),
        (typeof(Small), "\"-128\""), (typeof(Small), "\"128\""),
        (typeof(Access), "\"0000000000000000000000000003\""), (typeof(Access), "\"-00000000000000000000000000001\""),
        (typeof(Masks), "\"a, all\""), (typeof(Masks), "-1"), (typeof(Masks), "\"-1\""), (typeof(Masks), "\"All\""),
        (typeof(Masks), "\"none, a\""),
        (typeof(Swapped), "\"first\""), (typeof(Swapped), "\"second\""),
        (typeof(Digits), "\"2\""), (typeof(Digits), "2"), (typeof(Digits), "\"two\""), (typeof(Access), "\"\u180ERead\""),
        (typeof(Access), "\",\""), (typeof(Access), "\"Read, ,\""), (typeof(Access), "\"Read,,\""), (typeof(Access), "\" , \""),
        (typeof(Access), "\"\\u00A0Read\""), (typeof(Access), "\"Read\\u0085\""), (typeof(Access), "\"\\u3000Read, Write\""),
        (typeof(Access), "\"Read\\u200B\""), (typeof(Access), "\"\\uFEFFRead\""), (typeof(Access), "\"\\u00A03\""),
        (typeof(Access), "\"\\u0663\""), (typeof(Access), "\"r\\u0131ad\""), (typeof(Access), "\"READ\\u017F\""),
    ];

    // Spellings for the reader without numbers, against JsonStringEnumConverter without integer values.
    private static readonly string[] _withoutNumbersSpellings =
    [
        "\"Read\"", "\"read\"", "\"Read, Write\"", "\"Read, ReadOnly\"", "\"Read,\"", "\"None\"", "\"3\"", "\" 1 \"", "\"99\"",
        "3", "0", "\"Read, 2\"",
    ];

    /// <summary>
    ///     Gets each spelling that the string converter reads, for both enums and both naming policies.
    /// </summary>
    public static IEnumerable<TestCaseData> StringConverterReads
        => Cases(_stringConverterReads).Append(Case(typeof(Access), JsonNamingPolicy.KebabCaseLower, "\"read-only, write\""));

    /// <summary>
    ///     Gets each spelling that the string converter and the reader fail to read, for both enums and both naming policies.
    /// </summary>
    public static IEnumerable<TestCaseData> StringConverterRefuses => Cases(_stringConverterRefuses);

    /// <summary>
    ///     Gets each spelling at an edge, with its enum.
    /// </summary>
    public static IEnumerable<TestCaseData> EdgeSpellings
        => _edgeSpellings.Select(static edge => new TestCaseData(edge.EnumType, edge.Spelling).SetArgDisplayNames(edge.EnumType.Name, edge.Spelling));

    /// <summary>
    ///     Gets each spelling for the reader without numbers, for both enums and both naming policies.
    /// </summary>
    public static IEnumerable<TestCaseData> WithoutNumbersSpellings => Cases(_withoutNumbersSpellings);

    // The preset reads kebab case names, C# names and numbers, as the string converter of System.Text.Json reads them.
    [Test]
    public void Default_ChoiceSettings_ReadNamesMemberNamesAndNumbers()
    {
        var settings = OptionsReaderSettings.Default;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(settings.ChoiceNamingPolicy, Is.SameAs(JsonNamingPolicy.KebabCaseLower));
            Assert.That(settings.AllowChoiceMemberNames, Is.True);
            Assert.That(settings.AllowChoiceNumbers, Is.True);
        }
    }

    // Every spelling that JsonStringEnumConverter reads, the reader reads as the same value, on every framework.
    [TestCaseSource(nameof(StringConverterReads))]
    public void Read_SpellingTheStringConverterReads_ReadsTheSameValue(Type enumType, JsonNamingPolicy? policy, string spelling)
    {
        var converted = Deserialize(enumType, spelling, ConverterFor(policy));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(converted, Is.Not.Null, "JsonStringEnumConverter refuses the spelling, so it doesn't belong in the table.");
            Assert.That(ReadValue(enumType, spelling, SettingsFor(policy)), Is.EqualTo(converted));
        }
    }

    // A spelling that JsonStringEnumConverter fails to read fails in the reader too, unless the reader adds it on purpose.
    [TestCaseSource(nameof(StringConverterRefuses))]
    public void Read_SpellingTheStringConverterFailsToRead_Fails(Type enumType, JsonNamingPolicy? policy, string spelling)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Deserialize(enumType, spelling, ConverterFor(policy)), Is.Null, "JsonStringEnumConverter reads the spelling.");
            Assert.That(ReadValue(enumType, spelling, SettingsFor(policy)), Is.Null);
        }
    }

    // Every number that the default enum converter of System.Text.Json reads, the reader reads under plain options.
    [TestCase("0")]
    [TestCase("3")]
    [TestCase("99")]
    [TestCase("-1")]
    [TestCase("2147483647")]
    public void Read_NumberTheDefaultConverterReads_ReadsTheSameValue(string spelling)
    {
        var converted = Deserialize(typeof(Access), spelling, _plain);

        Assert.That(ReadValue(typeof(Access), spelling, OptionsProfiles.Stj.Settings), Is.EqualTo(converted).And.Not.Null);
    }

    // A number past the underlying type is out of range, with the bounds of that type.
    [Test]
    public void Read_NumberPastTheUnderlyingType_ReturnsOutOfRange()
    {
        var error = SingleError<Choices>("""{"tiny":256}""");

        Assert.That((error.Kind, error.Message), Is.EqualTo((OptionsErrorKind.OutOfRange, "'tiny' must be between 0 and 255, not 256.")));
    }

    // A number with a fraction isn't a value of the underlying type.
    [Test]
    public void Read_NumberWithAFraction_ReturnsInvalidNumber()
    {
        var error = SingleError<Choices>("""{"level":1.5}""");

        Assert.That((error.Kind, error.Message), Is.EqualTo((OptionsErrorKind.InvalidNumber, "'level' must be a whole number, not 1.5.")));
    }

    // A number without a member reads, as System.Text.Json reads it.
    [Test]
    public void Read_NumberWithoutAMember_BindsIt()
    {
        Assert.That(OptionsReader.Read<Choices>("""{"level":99}""", "a.jsonc").Unwrap().Level, Is.EqualTo((Mode)99));
    }

    // Without numbers, a JSON number is a mismatch and a string of digits is an unknown name.
    [TestCase("""{"level":1}""", OptionsErrorKind.TypeMismatch)]
    [TestCase("""{"level":"1"}""", OptionsErrorKind.UnknownChoice)]
    [TestCase("""{"sinks":1}""", OptionsErrorKind.TypeMismatch)]
    [TestCase("""{"sinks":[1]}""", OptionsErrorKind.TypeMismatch)]
    public void Read_NumberWithAllowChoiceNumbersOff_Fails(string json, OptionsErrorKind kind)
    {
        Assert.That(SingleError<Choices>(json, _withoutNumbers).Kind, Is.EqualTo(kind));
    }

    // Without member names, only the names of the policy and the aliases read.
    [Test]
    public void Read_MemberNameWithAllowChoiceMemberNamesOff_ReturnsUnknownChoice()
    {
        Assert.That(SingleError<Choices>("""{"level":"DebugGame"}""", _withoutMemberNames).Kind, Is.EqualTo(OptionsErrorKind.UnknownChoice));
    }

    // A C# name reads in any ASCII letter case.
    [TestCase("DebugGame")]
    [TestCase("DEBUGGAME")]
    [TestCase("debuggame")]
    public void Read_MemberName_BindsTheMember(string name)
    {
        Assert.That(OptionsReader.Read<Choices>($$"""{"level":"{{name}}"}""", "a.jsonc").Unwrap().Level, Is.EqualTo(Mode.DebugGame));
    }

    // Without a policy the names are the C# names, which the message lists.
    [Test]
    public void Read_ChoiceNamingPolicyNull_ListsTheCSharpNames()
    {
        var error = SingleError<Choices>("""{"level":"verbose"}""", _csharpNames);

        Assert.That(error.Message, Is.EqualTo("""'level' must be one of Trace, Debug, Information, DebugGame, info, not "verbose"."""));
    }

    // Another policy converts every name. The message lists the converted names.
    [Test]
    public void Read_SnakeCaseUpperPolicy_ReadsTheConvertedName()
    {
        OptionsReaderSettings settings = new() { ChoiceNamingPolicy = JsonNamingPolicy.SnakeCaseUpper, AllowChoiceMemberNames = false };

        using (Assert.EnterMultipleScope())
        {
            Assert.That(OptionsReader.Read<Choices>("""{"level":"DEBUG_GAME"}""", "a.jsonc", settings).Unwrap().Level, Is.EqualTo(Mode.DebugGame));
            Assert.That(SingleError<Choices>("""{"level":"debug-game"}""", settings).Kind, Is.EqualTo(OptionsErrorKind.UnknownChoice));
        }
    }

    // A flags enum takes 1 string with the names joined by commas, a number, or a list of names and numbers.
    [TestCase("""{"sinks":"console, pipe"}""")]
    [TestCase("""{"sinks":"CONSOLE,Pipe"}""")]
    [TestCase("""{"sinks":5}""")]
    [TestCase("""{"sinks":"5"}""")]
    [TestCase("""{"sinks":["console",4]}""")]
    [TestCase("""{"sinks":["console, pipe"]}""")]
    public void Read_FlagsSpelling_BindsTheCombination(string json)
    {
        Assert.That(OptionsReader.Read<Choices>(json, "a.jsonc").Unwrap().Sinks, Is.EqualTo(Sinks.Console | Sinks.Pipe));
    }

    // A name that doesn't read fails with the whole text, because the text is 1 value.
    [Test]
    public void Read_FlagsWithAnUnknownName_ReturnsTheWholeText()
    {
        var error = SingleError<Choices>("""{"sinks":"file, disk"}""");

        Assert.That(error.Message, Is.EqualTo("""'sinks' must be one of none, console, file, both, pipe, not "file, disk"."""));
    }

    // A flags enum only refuses a value that is neither a string, a number nor a list.
    [Test]
    public void Read_FlagsWithABoolean_ReturnsTypeMismatch()
    {
        var error = SingleError<Choices>("""{"sinks":true}""");

        Assert.That(error.Message, Is.EqualTo("'sinks' must be a name, a list of names or names separated by commas, not a boolean."));
    }

    // A text source reads a flags text with commas and a number text like a document does.
    [Test]
    public void Read_TextSourceWithCommasAndANumber_BindsBoth()
    {
        var choices = OptionsReader.Read<Choices>(
            OptionsSource.Text([new("sinks", "console,pipe"), new("level", "3")], "command line")).Unwrap();

        Assert.That((choices.Sinks, choices.Level), Is.EqualTo((Sinks.Console | Sinks.Pipe, Mode.DebugGame)));
    }

    // An object source writes a value without a member as a number, which reads when the settings take numbers.
    [Test]
    public void Read_ObjectSourceWithAValueWithoutAMember_ReadsItOnlyWithNumbers()
    {
        NullableHolder<Mode> instance = new() { Value = (Mode)99 };

        using (Assert.EnterMultipleScope())
        {
            Assert.That(OptionsReader.Read<NullableHolder<Mode>>(OptionsSource.Object(instance, "code")).Unwrap().Value, Is.EqualTo((Mode)99));
            Assert.That(OptionsReader.Read<NullableHolder<Mode>>(_withoutNumbers, OptionsSource.Object(instance, "code")).IsErr, Is.True);
        }
    }

    // A decider written as a number or a C# name makes the member required, like its name.
    [TestCase("1")]
    [TestCase("\"1\"")]
    [TestCase("\"File\"")]
    [TestCase("\" file \"")]
    [TestCase("\"file,\"")]
    [TestCase("\"console, file\"")]
    public void Read_DeciderInAnotherSpelling_MakesTheMemberRequired(string kind)
    {
        var error = SingleError<Widget>($$$"""{"size":1,"output":{"kind":{{{kind}}}}}""");

        Assert.That((error.Kind, error.Path), Is.EqualTo((OptionsErrorKind.MissingRequired, "output.path")));
    }

    // The schema makes the member required for the name and the number of the decider's value, as the reader does.
    [TestCase("\"file\"")]
    [TestCase("1")]
    [TestCase("1.0")]
    public void Export_DeciderAsANameOrNumber_MakesTheMemberRequired(string kind)
    {
        string json = $$$"""{"size":1,"output":{"kind":{{{kind}}}}}""";

        var schema = OptionsSchemaExporter.Export<Widget>("Widget");

        Assert.That((Accepts(schema, json), OptionsReader.Read<Widget>(json, "a.jsonc").IsOk), Is.EqualTo((false, false)));
    }

    // The schema leaves the member optional for a decider in any other spelling, which only the reader reads as its value.
    [TestCase("\"1\"")]
    [TestCase("\"File\"")]
    [TestCase("\" file \"")]
    [TestCase("\"console, file\"")]
    public void Export_DeciderInAnotherSpelling_LeavesTheMemberOptional(string kind)
    {
        string json = $$$"""{"size":1,"output":{"kind":{{{kind}}}}}""";

        var schema = OptionsSchemaExporter.Export<Widget>("Widget");

        Assert.That((Accepts(schema, json), OptionsReader.Read<Widget>(json, "a.jsonc").IsOk), Is.EqualTo((true, false)));
    }

    // The schema leaves the member optional for each spelling of the decider that the reader reads as another value.
    [TestCase("0")]
    [TestCase("\"-0\"")]
    [TestCase("\"Console\"")]
    [TestCase("\" console ,\"")]
    [TestCase("\"console, console\"")]
    public void Export_DeciderOfAnotherValue_LeavesTheMemberOptional(string kind)
    {
        string json = $$$"""{"size":1,"output":{"kind":{{{kind}}}}}""";

        var schema = OptionsSchemaExporter.Export<Widget>("Widget");

        Assert.That((Accepts(schema, json), OptionsReader.Read<Widget>(json, "a.jsonc").IsOk), Is.EqualTo((true, true)));
    }

    // The schema matches a decider of a combination by the name and the number of the combination, as the reader does.
    [TestCase("\"both\"", false)]
    [TestCase("3", false)]
    [TestCase("\"read\"", true)]
    [TestCase("\"read, readonly\"", true)]
    [TestCase("\"both, readonly\"", true)]
    [TestCase("7", true)]
    public void Export_DeciderOfACombination_MatchesLikeTheReader(string rights, bool isOptional)
    {
        string json = $$"""{"rights":{{rights}}}""";

        var schema = OptionsSchemaExporter.Export<CombinedDecider>("CombinedDecider");

        Assert.That((Accepts(schema, json), OptionsReader.Read<CombinedDecider>(json, "a.jsonc").IsOk), Is.EqualTo((isOptional, isOptional)));
    }

    // The schema matches a decider of a negative value by its name and its number, as the reader does.
    [TestCase("\"low\"")]
    [TestCase("-128")]
    public void Export_DeciderOfANegativeValue_MakesTheMemberRequired(string shift)
    {
        string json = $$"""{"shift":{{shift}}}""";

        var schema = OptionsSchemaExporter.Export<NegativeDecider>("NegativeDecider");

        Assert.That((Accepts(schema, json), OptionsReader.Read<NegativeDecider>(json, "a.jsonc").IsOk), Is.EqualTo((false, false)));
    }

    // The schema matches a decider of the largest ulong value by its name and its number, as the reader does.
    [TestCase("\"high\"")]
    [TestCase("18446744073709551615")]
    public void Export_DeciderOfTheLargestULong_MakesTheMemberRequired(string value)
    {
        string json = $$"""{"value":{{value}}}""";

        var schema = OptionsSchemaExporter.Export<HugeDecider>("HugeDecider");

        Assert.That((Accepts(schema, json), OptionsReader.Read<HugeDecider>(json, "a.jsonc").IsOk), Is.EqualTo((false, false)));
    }

    // The schema matches a decider by an alias that the option adds, as the reader does.
    [Test]
    public void Export_DeciderAsAnOptionAlias_MakesTheMemberRequired()
    {
        const string Json = """{"kind":"disk"}""";

        var schema = OptionsSchemaExporter.Export<OptionAliasDecider>("OptionAliasDecider");

        Assert.That((Accepts(schema, Json), OptionsReader.Read<OptionAliasDecider>(Json, "a.jsonc").IsOk), Is.EqualTo((false, false)));
    }

    // Without numbers, the schema of a decider lists only the names and aliases of its value.
    [Test]
    public void Export_DeciderWithoutNumbers_ListsOnlyTheNames()
    {
        var schema = OptionsSchemaExporter.Export<OptionAliasDecider>("OptionAliasDecider", _withoutNumbers);

        Assert.That(schema["allOf"]![0]!["if"]!["properties"]!["kind"]!.ToJsonString(), Is.EqualTo("""{"enum":["file","disk"]}"""));
    }

    // A dictionary key reads from the C# name of a member too.
    [Test]
    public void Read_DictionaryKeyByMemberName_BindsTheMember()
    {
        Assert.That(OptionsReader.Read<Keys>("""{"levels":{"DebugGame":1}}""", "a.jsonc").Unwrap().Levels[Mode.DebugGame], Is.EqualTo(1));
    }

    // An alias on an enum member can stand for another member of the same enum.
    [Test]
    public void Read_AliasOnAMemberForAnotherMember_BindsTheOtherMember()
    {
        Assert.That(OptionsReader.Read<Redirected>("""{"value":"former"}""", "a.jsonc").Unwrap().Value, Is.EqualTo(Moved.New));
    }

    // An alias on a member of a flags enum can stand for a combination that no member has.
    [Test]
    public void Read_AliasOnAFlagsMemberForACombination_BindsTheCombination()
    {
        Assert.That(OptionsReader.Read<Redirected>("""{"rights":"all"}""", "a.jsonc").Unwrap().Rights, Is.EqualTo(Rights.Read | Rights.Write));
    }

    // An alias on an option of a flags enum can stand for a combination that no member has.
    [Test]
    public void Read_OptionAliasOnAFlagsEnumForACombination_BindsTheCombination()
    {
        Assert.That(OptionsReader.Read<Redirected>("""{"sinks":"cp"}""", "a.jsonc").Unwrap().Sinks, Is.EqualTo(Sinks.Console | Sinks.Pipe));
    }

    // An alias on an enum member that stands for a value of another enum throws.
    [Test]
    public void GetNames_AliasOnAMemberForAnotherEnum_Throws()
    {
        Assert.That(
            Choice.GetNames<Stray>,
            Throws.InvalidOperationException.With.Message.Contains(": the alias stands for 'Trace', which isn't a value of "));
    }

    // An alias can stand for a value that no member has, also in an enum without [Flags].
    [Test]
    public void Read_AliasForAValueWithoutAMember_BindsTheValue()
    {
        Assert.That(OptionsReader.Read<Holder<Unnamed>>("""{"value":"five"}""", "a.jsonc").Unwrap().Value, Is.EqualTo((Unnamed)5));
    }

    // An object source writes a value that only an alias has as that alias, so the value reads back also without numbers.
    [Test]
    public void Read_ObjectSourceWithAValueOfAnAlias_ReadsItWithoutNumbers()
    {
        NullableHolder<Unnamed> instance = new() { Value = (Unnamed)5 };

        var holder = OptionsReader.Read<NullableHolder<Unnamed>>(_withoutNumbers, OptionsSource.Object(instance, "code")).Unwrap();

        Assert.That(holder.Value, Is.EqualTo((Unnamed)5));
    }

    // The schema takes any string for an enum. It fails a JSON number when the settings don't take numbers.
    [TestCase("""{"level":"DebugGame"}""", true, true)]
    [TestCase("""{"level":" info "}""", true, true)]
    [TestCase("""{"level":3}""", true, false)]
    [TestCase("""{"level":"3"}""", true, true)]
    [TestCase("""{"level":" +3 "}""", true, true)]
    [TestCase("""{"level":1.5}""", false, false)]
    [TestCase("""{"tiny":256}""", false, false)]
    [TestCase("""{"tiny":255}""", true, false)]
    [TestCase("""{"sinks":"console, pipe,"}""", true, true)]
    [TestCase("""{"sinks":5}""", true, false)]
    [TestCase("""{"sinks":["console, pipe", 4]}""", true, false)]
    [TestCase("""{"sinks":",console"}""", true, true)]
    [TestCase("""{"sinks":true}""", false, false)]
    public void Export_ChoiceSpellings_SchemaFollowsTheSettings(string json, bool withNumbers, bool withoutNumbers)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Accepts(OptionsSchemaExporter.Export<Choices>("Choices"), json), Is.EqualTo(withNumbers));
            Assert.That(Accepts(OptionsSchemaExporter.Export<Choices>("Choices", _withoutNumbers), json), Is.EqualTo(withoutNumbers));
        }
    }

    // The schema of a dictionary key takes the C# names, as the reader does.
    [Test]
    public void Export_DictionaryKeyByMemberName_SchemaTakesIt()
    {
        Assert.That(Accepts(OptionsSchemaExporter.Export<Keys>("Keys"), """{"levels":{"DebugGame":1}}"""), Is.True);
    }

    // The bounds of a number are the bounds of the underlying type.
    [Test]
    public void Export_ByteBackedEnum_StatesTheBoundsOfByte()
    {
        var schema = OptionsSchemaExporter.Export<Choices>("Choices");
        var number = schema["properties"]!["tiny"]!["anyOf"]!.AsArray().Single(static part => part?["type"]?.GetValue<string>() == "integer")!;

        Assert.That((number["minimum"]!.GetValue<long>(), number["maximum"]!.GetValue<ulong>()), Is.EqualTo((0L, 255UL)));
    }

    // At an edge, the reader reads what JsonStringEnumConverter reads as the same value and fails where it fails.
    [TestCaseSource(nameof(EdgeSpellings))]
    public void Read_EdgeSpelling_MatchesTheStringConverter(Type enumType, string spelling)
    {
        Assert.That(ReadValue(enumType, spelling, OptionsReaderSettings.Default), Is.EqualTo(Deserialize(enumType, spelling, _kebabConverter)));
    }

    // At an edge, the schema takes every spelling that the reader reads.
    [TestCaseSource(nameof(EdgeSpellings))]
    public void Export_EdgeSpellingTheReaderReads_SchemaTakesIt(Type enumType, string spelling)
    {
        Assume.That(ReadValue(enumType, spelling, OptionsReaderSettings.Default), Is.Not.Null);

        var schema = (JsonObject)typeof(OptionsSchemaExporter).GetMethod(nameof(OptionsSchemaExporter.Export), [typeof(string)])!
            .MakeGenericMethod(typeof(Holder<>).MakeGenericType(enumType))
            .Invoke(null, ["Holder"])!;

        Assert.That(Accepts(schema, $$"""{"value":{{spelling}}}"""), Is.True);
    }

    // The reader trims exactly the characters where char.IsWhiteSpace is true around a number, on every framework.
    [Test]
    public void Read_WhiteSpaceAroundANumber_TrimsTheCharactersOfIsWhiteSpace()
    {
        List<string> mismatches = [];

        for (int code = char.MinValue; code <= char.MaxValue; code++)
        {
            char c = (char)code;
            bool isWhiteSpace = char.IsWhiteSpace(c);

            if ((isWhiteSpace || c is '\u180E' or '\u200B' or '\uFEFF')
                && (ReadValue(typeof(Access), JsonSerializer.Serialize(c + "1"), OptionsReaderSettings.Default) is Access.Read) != isWhiteSpace)
            {
                mismatches.Add($"U+{code:X4}");
            }
        }

        Assert.That(mismatches, Is.Empty);
    }

    // Without numbers, the reader reads what JsonStringEnumConverter reads without integer values, as the same value.
    [TestCaseSource(nameof(WithoutNumbersSpellings))]
    public void Read_WithoutNumbers_MatchesTheStringConverterWithoutIntegers(Type enumType, JsonNamingPolicy? policy, string spelling)
    {
        JsonSerializerOptions options = new() { Converters = { new JsonStringEnumConverter(policy, allowIntegerValues: false) } };
        OptionsReaderSettings settings = new() { ChoiceNamingPolicy = policy, AllowChoiceNumbers = false };

        Assert.That(ReadValue(enumType, spelling, settings), Is.EqualTo(Deserialize(enumType, spelling, options)));
    }

    // A name comes before a C# name that matches it in another letter case, so the C# name of 1 member can read as another.
    [TestCase("First", Swapped.Second)]
    [TestCase("SECOND", Swapped.First)]
    public void Read_CSharpNameEqualToTheNameOfAnotherMember_ReadsTheOtherMember(string name, object expected)
    {
        Assert.That(ReadValue(typeof(Swapped), $"\"{name}\"", OptionsReaderSettings.Default), Is.EqualTo(expected));
    }

    // A JSON number reads for an enum as it reads for an integer of the underlying type, also where System.Text.Json fails.
    [TestCase("1.0")]
    [TestCase("1e0")]
    [TestCase("-0")]
    [TestCase("256")]
    public void Read_NumberForAnEnum_ReadsAsForItsUnderlyingType(string number)
    {
        var integer = OptionsReader.Read<Scalars>($$"""{"u8":{{number}}}""", "a.jsonc").Map(static scalars => (ulong?)scalars.U8).UnwrapOr(null);
        var choice = OptionsReader.Read<Choices>($$"""{"tiny":{{number}}}""", "a.jsonc").Map(static choices => (ulong?)choices.Tiny).UnwrapOr(null);

        Assert.That(choice, Is.EqualTo(integer));
    }

    // [RequiredWhen] takes a value that only an alias has. It fires for each spelling of the value with a message that shows the alias.
    [TestCase("\"five\"")]
    [TestCase("5")]
    public void Read_RequiredWhenValueOfAnAlias_NamesTheAlias(string value)
    {
        var error = SingleError<AliasDecider>($$"""{"value":{{value}}}""");

        Assert.That((error.Kind, error.Message), Is.EqualTo((OptionsErrorKind.MissingRequired, "'note' is required when 'value' is \"five\".")));
    }

    // Without a policy and without member names, the C# names still read, because they are the names of the members.
    [Test]
    public void Read_ChoiceNamingPolicyNullWithoutMemberNames_ReadsTheCSharpNames()
    {
        OptionsReaderSettings settings = new() { ChoiceNamingPolicy = null, AllowChoiceMemberNames = false };

        Assert.That(OptionsReader.Read<Choices>("""{"level":"debuggame"}""", "a.jsonc", settings).Unwrap().Level, Is.EqualTo(Mode.DebugGame));
    }

    // An object source writes a negative flags value by its name, which reads back without numbers.
    [Test]
    public void Read_ObjectSourceWithANegativeFlagsValue_ReadsItWithoutNumbers()
    {
        NullableHolder<Masks> instance = new() { Value = Masks.All };

        var holder = OptionsReader.Read<NullableHolder<Masks>>(_withoutNumbers, OptionsSource.Object(instance, "code")).Unwrap();

        Assert.That(holder.Value, Is.EqualTo(Masks.All));
    }

    // An object source writes the bits of a negative flags value that no member has as a number of the underlying type.
    [Test]
    public void Read_ObjectSourceWithANegativeFlagsValueWithoutAName_ReadsItBack()
    {
        NullableHolder<Masks> instance = new() { Value = (Masks)(-2) };

        Assert.That(OptionsReader.Read<NullableHolder<Masks>>(OptionsSource.Object(instance, "code")).Unwrap().Value, Is.EqualTo((Masks)(-2)));
    }

    // An object source writes the largest value of an unsigned 64-bit enum as a number that reads back.
    [Test]
    public void Read_ObjectSourceWithTheLargestUnsignedValue_ReadsItBack()
    {
        NullableHolder<Huge> instance = new() { Value = (Huge)(ulong.MaxValue - 1) };

        Assert.That(OptionsReader.Read<NullableHolder<Huge>>(OptionsSource.Object(instance, "code")).Unwrap().Value, Is.EqualTo(instance.Value));
    }

    // An object source writes the smallest value of a signed 64-bit enum as a number that reads back.
    [Test]
    public void Read_ObjectSourceWithTheSmallestSignedValue_ReadsItBack()
    {
        NullableHolder<Wide> instance = new() { Value = (Wide)(long.MinValue + 1) };

        Assert.That(OptionsReader.Read<NullableHolder<Wide>>(OptionsSource.Object(instance, "code")).Unwrap().Value, Is.EqualTo(instance.Value));
    }

    private static IEnumerable<TestCaseData> Cases(string[] spellings)
    {
        foreach (var enumType in new[] { typeof(Access), typeof(Day) })
        {
            foreach (var policy in new[] { JsonNamingPolicy.KebabCaseLower, null })
            {
                foreach (string spelling in spellings)
                {
                    yield return Case(enumType, policy, spelling);
                }
            }
        }
    }

    private static TestCaseData Case(Type enumType, JsonNamingPolicy? policy, string spelling)
    {
        return new TestCaseData(enumType, policy, spelling).SetArgDisplayNames(enumType.Name, policy is null ? "none" : "kebab", spelling);
    }

    private static OptionsReaderSettings SettingsFor(JsonNamingPolicy? policy)
    {
        return policy is null ? _csharpNames : OptionsReaderSettings.Default;
    }

    private static JsonSerializerOptions ConverterFor(JsonNamingPolicy? policy)
    {
        return policy is null ? _csharpNamesConverter : _kebabConverter;
    }

    // Returns the value System.Text.Json reads, or null when it fails to read the spelling.
    private static object? Deserialize(Type enumType, string spelling, JsonSerializerOptions options)
    {
        try
        {
            return JsonSerializer.Deserialize(spelling, enumType, options);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // Returns the value the reader reads for the spelling as the value of a member, or null when the read fails.
    private static object? ReadValue(Type enumType, string spelling, OptionsReaderSettings settings)
    {
        return typeof(OptionsReaderChoiceTests).GetMethod(nameof(ReadHolder), BindingFlags.NonPublic | BindingFlags.Static)!
            .MakeGenericMethod(enumType)
            .Invoke(null, [spelling, settings]);
    }

    private static object? ReadHolder<TEnum>(string spelling, OptionsReaderSettings settings)
        where TEnum : struct, Enum
    {
        string key = settings.Json.PropertyNamingPolicy?.ConvertName("Value") ?? "Value";
        string json = $$"""{"{{key}}":{{spelling}}}""";

        return OptionsReader.Read<Holder<TEnum>>(json, "a.jsonc", settings).Map(static holder => (object?)holder.Value).UnwrapOr(null);
    }

    private static OptionsError SingleError<T>(string json, OptionsReaderSettings? settings = null)
    {
        return ((OptionsErrors)OptionsReader.Read<T>(json, "a.jsonc", settings ?? OptionsReaderSettings.Default).UnwrapErr()).Errors.Single();
    }

    private static bool Accepts(JsonObject schema, string json)
    {
        using var document = JsonDocument.Parse(json);
        return JsonSchema.FromText(schema.ToJsonString()).Evaluate(document.RootElement, new EvaluationOptions()).IsValid;
    }
}

[Flags]
file enum Access
{
    None = 0,

    Read = 1,

    Write = 2,

    ReadOnly = 4,
}

// The members of Access without [Flags], because System.Text.Json reads both alike.
file enum Day
{
    None = 0,

    Read = 1,

    Write = 2,

    ReadOnly = 4,
}

// A name that's a number of another member.
file enum Digits
{
    [JsonStringEnumMemberName("2")]
    One = 1,

    Two = 2,
}

file enum Grant
{
    None = 0,

    Read = 1,

    Write = 2,

    Both = 3,

    ReadOnly = 4,
}

file enum Huge : ulong
{
    High = ulong.MaxValue,
}

[Flags]
file enum Masks
{
    None = 0,

    A = 1,

    All = -1,
}

file enum Moved
{
    [ChoiceAlias(New, "former")]
    Old,

    New,
}

[Flags]
file enum Rights
{
    None = 0,

    [ChoiceAlias(Read | Write, "all")]
    Read = 1,

    Write = 2,
}

file enum Small : sbyte
{
    Low = sbyte.MinValue,

    High = sbyte.MaxValue,
}

file enum Stray
{
    [ChoiceAlias(Mode.Trace, "t")]
    First,
}

// Names that swap the C# names, so a C# name in another letter case matches the name of the other member.
file enum Swapped
{
    [JsonStringEnumMemberName("second")]
    First = 1,

    [JsonStringEnumMemberName("first")]
    Second = 2,
}

file enum Unnamed
{
    [ChoiceAlias((Unnamed)5, "five")]
    First,
}

file enum Wide : long
{
    Low = long.MinValue,

    High = long.MaxValue,
}

file sealed class AliasDecider
{
    [RequiredWhen(nameof(Value), (Unnamed)5)]
    public string? Note { get; set; }

    public Unnamed Value { get; set; }
}

file sealed class CombinedDecider
{
    [RequiredWhen(nameof(Rights), Grant.Both)]
    public string? Note { get; set; }

    public Grant Rights { get; set; }
}

file sealed class Holder<TEnum>
    where TEnum : struct, Enum
{
    public TEnum Value { get; set; }
}

file sealed class HugeDecider
{
    [RequiredWhen(nameof(Value), Huge.High)]
    public string? Note { get; set; }

    public Huge Value { get; set; }
}

file sealed class NegativeDecider
{
    [RequiredWhen(nameof(Shift), Small.Low)]
    public string? Note { get; set; }

    public Small Shift { get; set; }
}

file sealed class NullableHolder<TEnum>
    where TEnum : struct, Enum
{
    public TEnum? Value { get; set; }
}

file sealed class OptionAliasDecider
{
    [ChoiceAlias(OutputKind.File, "disk")]
    public OutputKind Kind { get; set; }

    [RequiredWhen(nameof(Kind), OutputKind.File)]
    public string? Note { get; set; }
}

file sealed class Redirected
{
    public Rights Rights { get; set; }

    [ChoiceAlias(Sinks.Console | Sinks.Pipe, "cp")]
    public Sinks Sinks { get; set; }

    public Moved Value { get; set; }
}
