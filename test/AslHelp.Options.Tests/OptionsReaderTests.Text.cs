using AslHelp.Options.Errors;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace AslHelp.Options.Tests;

public partial class OptionsReaderTests
{
    // A string option takes any text, even `null` or text in quotes.
    [TestCase("null")]
    [TestCase("\"q\"")]
    [TestCase("")]
    public void Text_String_AsIs(string text)
    {
        Assert.That(FromText<Tool>(("output", text)).Unwrap().Output, Is.EqualTo(text));
    }

    [TestCase("58", 58)]
    [TestCase("0x3A", 58)]
    [TestCase("0X3A", 58)]
    [TestCase("1e2", 100)]
    public void Text_Int_Reads(string text, int expected)
    {
        Assert.That(FromText<Tool>(("output", "x"), ("size", text)).Unwrap().Size, Is.EqualTo(expected));
    }

    [TestCase("\"58\"", OptionsErrorKind.InvalidNumber)]
    [TestCase("5000", OptionsErrorKind.OutOfRange)]
    [TestCase("4294967296", OptionsErrorKind.OutOfRange)]
    [TestCase("big", OptionsErrorKind.InvalidNumber)]
    public void Text_Int_Fails(string text, OptionsErrorKind kind)
    {
        Assert.That(TextErrors<Tool>(("output", "x"), ("size", text)), Is.EqualTo([(kind, "size")]));
    }

    [Test]
    public void Text_Double()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(FromText<Tool>(("output", "x"), ("ratio", "1.5")).Unwrap().Ratio, Is.EqualTo(1.5));
            Assert.That(TextErrors<Tool>(("output", "x"), ("ratio", "1,5")), Is.EqualTo([(OptionsErrorKind.InvalidNumber, "ratio")]));
            Assert.That(TextErrors<Tool>(("output", "x"), ("ratio", "NaN")), Is.EqualTo([(OptionsErrorKind.InvalidNumber, "ratio")]));
        }
    }

    [TestCase("true", true)]
    [TestCase("True", true)]
    [TestCase("TRUE", true)]
    [TestCase("false", false)]
    [TestCase("fALSE", false)]
    public void Text_Bool_AnyAsciiCase_Reads(string text, bool expected)
    {
        Assert.That(FromText<Tool>(("output", "x"), ("enabled", text)).Unwrap().Enabled, Is.EqualTo(expected));
    }

    // `StringComparison.OrdinalIgnoreCase` matches U+017F and `s`, but only ASCII letters match in any letter case here.
    [TestCase("yes")]
    [TestCase("tru")]
    [TestCase(" true")]
    [TestCase("fal\u017Fe")]
    public void Text_Bool_OtherText_IsTypeMismatch(string text)
    {
        Assert.That(TextErrors<Tool>(("output", "x"), ("enabled", text)), Is.EqualTo([(OptionsErrorKind.TypeMismatch, "enabled")]));
    }

    [Test]
    public void Text_Choice()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(FromText<Tool>(("output", "x"), ("mode", "debug-game")).Unwrap().Mode, Is.EqualTo(Mode.DebugGame));
            Assert.That(FromText<Tool>(("output", "x"), ("mode", "INFO")).Unwrap().Mode, Is.EqualTo(Mode.Information));
            Assert.That(TextErrors<Tool>(("output", "x"), ("mode", "verbose")), Is.EqualTo([(OptionsErrorKind.UnknownChoice, "mode")]));
        }
    }

    // A repeated key adds an item, and the items replace the list of the base.
    [Test]
    public void Text_RepeatedKey_IsTheItems()
    {
        var tool = OptionsReader.Read<Tool>(
            OptionsSource.Json("""{"output":"x","profiles":["base"]}""", "settings.jsonc"),
            OptionsSource.Text([new("profiles", "a"), new("profiles", "b"), new("sinks", "console"), new("sinks", "pipe")], "command line")).Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(tool.Profiles, Is.EqualTo(["a", "b"]));
            Assert.That(tool.Sinks, Is.EqualTo(Sinks.Console | Sinks.Pipe));
        }
    }

    // A comma doesn't split a text into items.
    [Test]
    public void Text_List_OnceIsOneItem_AndErrorsHaveTheIndex()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(FromText<Tool>(("output", "x"), ("profiles", "a,b")).Unwrap().Profiles, Is.EqualTo(["a,b"]));
            Assert.That(
                TextErrors<Tool>(("output", "x"), ("sinks", "file"), ("sinks", "disk")),
                Is.EqualTo([(OptionsErrorKind.UnknownChoice, "sinks[1]")]));
        }
    }

    // The items of a JSON array keep their place between the other texts.
    [Test]
    public void Text_List_JsonArrayText_AddsItsItems()
    {
        var tool = OptionsReader.Read<Tool>(
            OptionsSource.Json("""{"output":"x","profiles":["base"]}""", "settings.jsonc"),
            OptionsSource.Text([new("profiles", "a"), new("profiles", """["b", "c"]"""), new("profiles", "d")], "command line")).Unwrap();

        Assert.That(tool.Profiles, Is.EqualTo(["a", "b", "c", "d"]));
    }

    // Only a complete JSON array adds several items.
    [TestCase("[a")]
    [TestCase("[\"a\"] [\"b\"]")]
    [TestCase("\"a\"")]
    [TestCase("{}")]
    [TestCase("1")]
    public void Text_List_OtherText_IsOneItem(string text)
    {
        Assert.That(FromText<Tool>(("output", "x"), ("profiles", text)).Unwrap().Profiles, Is.EqualTo([text]));
    }

    [Test]
    public void Text_List_EmptyJsonArray_AddsNoItems()
    {
        var tool = OptionsReader.Read<Tool>(
            OptionsSource.Json("""{"output":"x","profiles":["base"]}""", "settings.jsonc"),
            OptionsSource.Text([new("profiles", "[]")], "command line")).Unwrap();

        Assert.That(tool.Profiles, Is.Empty);
    }

    // The items of a JSON array are JSON values, not texts.
    [Test]
    public void Text_List_JsonArrayItems_ReadAsJson()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(OptionsReader.Read<Bounded>(OptionsSource.Text([new("sizes", "[1, 2]")], "x")).Unwrap().Sizes, Is.EqualTo([1, 2]));
            Assert.That(
                OptionsReader.Read<Lists>(OptionsSource.Text([new("maybe", "[1, null]")], "x")).Unwrap().Maybe,
                Is.EqualTo(new int?[] { 1, null }));
        }
    }

    [TestCase("[1, 11]")]
    [TestCase("[1, 1.5]")]
    [TestCase("[null]")]
    public void Text_List_JsonArrayItemErrors_EqualTheJsonOnes(string text)
    {
        var fromJson = ((OptionsErrors)OptionsReader.Read<Bounded>($$"""{"sizes":{{text}}}""", "x").UnwrapErr()).Errors.Single();
        var fromText = ((OptionsErrors)OptionsReader.Read<Bounded>(OptionsSource.Text([new("sizes", text)], "x")).UnwrapErr()).Errors.Single();

        Assert.That((fromText.Kind, fromText.Path, fromText.Message), Is.EqualTo((fromJson.Kind, fromJson.Path, fromJson.Message)));
    }

    [Test]
    public void Text_List_JsonArrayAfterOtherTexts_ErrorHasTheIndexInTheList()
    {
        var errors = ((OptionsErrors)OptionsReader.Read<Bounded>(OptionsSource.Text([new("sizes", "1"), new("sizes", "[2, 11]")], "x")).UnwrapErr()).Errors;

        Assert.That(errors.Select(static error => (error.Kind, error.Path)), Is.EqualTo([(OptionsErrorKind.OutOfRange, "sizes[2]")]));
    }

    [Test]
    public void Text_List_JsonArrayItemWithAnUnpairedSurrogate_IsSyntaxAtTheItem()
    {
        Assert.That(
            TextErrors<Tool>(("output", "x"), ("profiles", "a"), ("profiles", """["b", "\ud800"]""")),
            Is.EqualTo([(OptionsErrorKind.Syntax, "profiles[2]")]));
    }

    // An invalid escape drops the whole list, so later items don't get an error with a wrong index.
    [Test]
    public void Text_List_JsonArrayWithAnUnpairedSurrogateBeforeABadItem_IsOnlySyntax()
    {
        var errors = ((OptionsErrors)OptionsReader.Read<Bounded>(
            OptionsSource.Text([new("sizes", """["\ud800", 11]"""), new("sizes", "12")], "x")).UnwrapErr()).Errors;

        Assert.That(errors.Select(static error => (error.Kind, error.Path)), Is.EqualTo([(OptionsErrorKind.Syntax, "sizes[0]")]));
    }

    [Test]
    public void Text_List_JsonArrayTooDeep_IsTooDeep()
    {
        string deep = new string('[', 300) + new string(']', 300);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(TextErrors<Tool>(("output", "x"), ("profiles", deep)).Select(static error => error.Kind), Is.EqualTo([OptionsErrorKind.TooDeep]));
            Assert.That(
                ((OptionsErrors)OptionsReader.Read<Bounded>(OptionsSource.Text([new("sizes", deep)], "x")).UnwrapErr()).Errors.Single().Kind,
                Is.EqualTo(OptionsErrorKind.TooDeep));
        }
    }

    [Test]
    public void Text_List_JsonArrayTooDeepAfterOtherTexts_PathHasTheIndexInTheList()
    {
        string deep = "[1, " + new string('[', 300) + new string(']', 300) + "]";

        var errors = TextErrors<Tool>(("output", "x"), ("profiles", "a"), ("profiles", deep));

        Assert.That(errors.Single(), Is.EqualTo((OptionsErrorKind.TooDeep, "profiles[2]" + string.Concat(Enumerable.Repeat("[0]", 63)))));
    }

    // The text isn't a valid JSON array without comments, so it's a single item.
    [Test]
    public void Text_List_JsonArrayWithAComment_FollowsTheSettings()
    {
        JsonSerializerOptions json = new(OptionsReaderSettings.Default.Json) { ReadCommentHandling = JsonCommentHandling.Disallow };
        string text = """["a" /* c */]""";

        using (Assert.EnterMultipleScope())
        {
            Assert.That(FromText<Tool>(("output", "x"), ("profiles", text)).Unwrap().Profiles, Is.EqualTo(["a"]));
            Assert.That(FromText<Tool>(new OptionsReaderSettings(json), ("output", "x"), ("profiles", text)).Unwrap().Profiles, Is.EqualTo([text]));
        }
    }

    // The text isn't a valid JSON array without trailing commas, so it's a single item.
    [Test]
    public void Text_List_JsonArrayWithATrailingComma_FollowsTheSettings()
    {
        JsonSerializerOptions json = new(OptionsReaderSettings.Default.Json) { AllowTrailingCommas = false };
        string text = """["a", "b",]""";

        using (Assert.EnterMultipleScope())
        {
            Assert.That(FromText<Tool>(("output", "x"), ("profiles", text)).Unwrap().Profiles, Is.EqualTo(["a", "b"]));
            Assert.That(FromText<Tool>(new OptionsReaderSettings(json), ("output", "x"), ("profiles", text)).Unwrap().Profiles, Is.EqualTo([text]));
        }
    }

    [TestCase("""["a", ["b"]]""", "profiles[1]")]
    [TestCase("""[{"a": 1}, "b"]""", "profiles[0]")]
    public void Text_List_JsonArrayWithANestedItem_IsTypeMismatch(string text, string path)
    {
        Assert.That(TextErrors<Tool>(("output", "x"), ("profiles", text)), Is.EqualTo([(OptionsErrorKind.TypeMismatch, path)]));
    }

    [Test]
    public void Text_List_JsonArrayWithANullPair_AddsANullItem()
    {
        var lists = OptionsReader.Read<Lists>(OptionsSource.Text([new("maybe", "1"), new("maybe", null), new("maybe", "[2, 3]")], "x")).Unwrap();

        Assert.That(lists.Maybe, Is.EqualTo(new int?[] { 1, null, 2, 3 }));
    }

    // White space can precede a JSON array, while other text is a single item.
    [Test]
    public void Text_List_WhiteSpaceBeforeAJsonArrayOrAWordWithASlash_ReadsAsJsonOrOneItem()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(FromText<Tool>(("output", "x"), ("profiles", " \t[\"a\"]")).Unwrap().Profiles, Is.EqualTo(["a"]));
            Assert.That(FromText<Tool>(("output", "x"), ("profiles", "/a")).Unwrap().Profiles, Is.EqualTo(["/a"]));
        }
    }

    [Test]
    public void Text_Scalar_Twice_TakesTheLast()
    {
        Assert.That(FromText<Tool>(("output", "a"), ("output", "b")).Unwrap().Output, Is.EqualTo("b"));
    }

    // A list still takes a repeated key, because each pair adds an item.
    [Test]
    public void Text_Scalar_Twice_Refused_IsADuplicate()
    {
        var settings = OptionsProfiles.Strict.Settings;
        var errors = ((OptionsErrors)FromText<Tool>(settings, ("Output", "a"), ("Output", "b")).UnwrapErr()).Errors;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(errors.Select(static error => (error.Kind, error.Path)), Is.EqualTo([(OptionsErrorKind.DuplicateKey, "Output")]));
            Assert.That(FromText<Tool>(settings, ("Output", "x"), ("Profiles", "a"), ("Profiles", "b")).Unwrap().Profiles, Is.EqualTo(["a", "b"]));
        }
    }

    [Test]
    public void Text_Scalar_Twice_FirstInvalid_IsChecked()
    {
        Assert.That(TextErrors<Tool>(("output", "x"), ("size", "x"), ("size", "1")), Is.EqualTo([(OptionsErrorKind.InvalidNumber, "size")]));
    }

    [Test]
    public void Text_ColonKeys()
    {
        var tool = FromText<Tool>(("output", "x"), ("log:level", "debug"), ("named:a", """{"version":"1","memorySize":2}""")).Unwrap();

        Assert.That((tool.Log.Level, tool.Named["a"].MemorySize), Is.EqualTo(((Mode?)Mode.Debug, (int?)2)));
    }

    [Test]
    public void Text_ListIndexKey_IsInvalid()
    {
        Assert.That(
            TextErrors<Tool>(("output", "x"), ("versions:0:hash", "a")),
            Is.EqualTo([(OptionsErrorKind.InvalidColonKey, "[\"versions:0:hash\"]")]));
    }

    // A section and a list of sections take JSON text.
    [Test]
    public void Text_JsonText()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(FromText<Tool>(("output", "x"), ("log", """{"path":"p"}""")).Unwrap().Log.Path, Is.EqualTo("p"));
            Assert.That(
                FromText<Tool>(("output", "x"), ("versions", """[{"version":"1","memorySize":1}]""")).Unwrap().Versions,
                Has.Count.EqualTo(1));
            Assert.That(TextErrors<Tool>(("output", "x"), ("log", "{nope")), Is.EqualTo([(OptionsErrorKind.Syntax, "log")]));
        }
    }

    [Test]
    public void Text_Guid()
    {
        Assert.That(
            FromText<Tool>(("output", "x"), ("id", "6f9619ff-8b86-d011-b42d-00cf4fc964ff")).Unwrap().Id,
            Is.EqualTo(new Guid("6f9619ff-8b86-d011-b42d-00cf4fc964ff")));
    }

    // A `null` value is a JSON `null`, while the text `null` is a string.
    [Test]
    public void Text_NullValue_IsJsonNull()
    {
        var tool = OptionsReader.Read<Tool>(
            OptionsSource.Json("""{"output":"x","size":5}""", "settings.jsonc"),
            OptionsSource.Text([new("size", null)], "command line")).Unwrap();

        Assert.That(tool.Size, Is.Null);
    }

    [Test]
    public void Text_UnknownAndWrongCaseKeys()
    {
        Assert.That(
            TextErrors<Tool>(("output", "x"), ("sise", "1"), ("Size", "1")),
            Is.EqualTo([(OptionsErrorKind.UnknownKey, "sise"), (OptionsErrorKind.UnknownKey, "Size")]));
    }

    [TestCase("i32", "1.5", "1.5")]
    [TestCase("u8", "256", "256")]
    [TestCase("single", "1e40", "1e40")]
    [TestCase("money", "1e30", "1e30")]
    [TestCase("ratio", "1e-2147483648", "1e-2147483648")]
    public void Text_Messages_EqualTheJsonOnes(string key, string text, string json)
    {
        var fromJson = ((OptionsErrors)OptionsReader.Read<Scalars>($$"""{"{{key}}":{{json}}}""", "x").UnwrapErr()).Errors.Single();
        var fromText = ((OptionsErrors)OptionsReader.Read<Scalars>(OptionsSource.Text([new(key, text)], "x")).UnwrapErr()).Errors.Single();

        Assert.That((fromText.Kind, fromText.Path, fromText.Message), Is.EqualTo((fromJson.Kind, fromJson.Path, fromJson.Message)));
    }

    // The message describes the text, because the caller didn't write JSON.
    [TestCase("i32", "0x4G", OptionsErrorKind.InvalidNumber, "'i32' has the text \"0x4G\", which isn't a whole number or a \"0x\" hex string.")]
    [TestCase("u32", "+58", OptionsErrorKind.InvalidNumber, "'u32' has the text \"+58\", which isn't a whole number or a \"0x\" hex string.")]
    [TestCase("ratio", "1,5", OptionsErrorKind.InvalidNumber, "'ratio' has the text \"1,5\", which isn't a number.")]
    [TestCase("money", "NaN", OptionsErrorKind.InvalidNumber, "'money' has the text \"NaN\", which isn't a number.")]
    [TestCase("enabled", "yes", OptionsErrorKind.TypeMismatch, "'enabled' must be true or false, not \"yes\".")]
    public void Text_Messages_TalkAboutTheText(string key, string text, OptionsErrorKind kind, string message)
    {
        var error = ((OptionsErrors)OptionsReader.Read<Scalars>(OptionsSource.Text([new(key, text)], "x")).UnwrapErr()).Errors.Single();

        Assert.That((error.Kind, error.Message), Is.EqualTo((kind, message)));
    }

    [Test]
    public void Text_NullValue_IsNullForAListAndFlags()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(TextErrors<Tool>(("output", "x"), ("profiles", null)), Is.EqualTo([(OptionsErrorKind.NullNotAllowed, "profiles")]));
            Assert.That(TextErrors<Tool>(("output", "x"), ("sinks", null)), Is.EqualTo([(OptionsErrorKind.NullNotAllowed, "sinks")]));
            Assert.That(FromText<Flags>(("output", "x"), ("profiles", null)).Unwrap().Profiles, Is.Null);
        }
    }

    [Test]
    public void Text_UnpairedSurrogate_IsSyntax()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                TextErrors<Tool>(("output", "a\ud800")),
                Is.EqualTo([(OptionsErrorKind.Syntax, "output"), (OptionsErrorKind.MissingRequired, "output")]));
            Assert.That(TextErrors<Tool>(("output", "x"), ("\udc00", "y")), Is.EqualTo([(OptionsErrorKind.Syntax, "")]));
        }
    }

    [Test]
    [SetCulture("tr-TR")]
    public void Text_UnderTurkishCulture_Same()
    {
        Assert.That(FromText<Tool>(("output", "x"), ("mode", "INFO"), ("ratio", "1.5")).Unwrap().Ratio, Is.EqualTo(1.5));
    }

    [Test]
    public void Text_JsonTextWithAnUnpairedSurrogateOrTooDeep_IsAnError()
    {
        string deep = new string('[', 5000) + new string(']', 5000);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                TextErrors<Widget>(("size", "1"), ("output", """{"path":"\ud800"}""")),
                Is.EqualTo([(OptionsErrorKind.Syntax, "output.path")]));
            Assert.That(TextErrors<Widget>(("size", "1"), ("any", deep)).Select(static error => error.Kind), Is.EqualTo([OptionsErrorKind.TooDeep]));
        }
    }

    // 2 letter cases of a key are the same key, so their items form 1 list.
    [Test]
    public void Text_CaseInsensitivePairsOfOneMember_JoinOneList()
    {
        var settings = OptionsProfiles.AnyCase.Settings;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(FromText<Tool>(settings, ("output", "x"), ("Profiles", "a"), ("profiles", "b")).Unwrap().Profiles, Is.EqualTo(["a", "b"]));
            Assert.That(
                TextErrors<Tool>(("output", "x"), ("Profiles", "a"), ("profiles", "b")),
                Is.EqualTo([(OptionsErrorKind.UnknownKey, "Profiles")]));
        }
    }

    // Only the name of the member matches in any letter case, not the key of the entry.
    [Test]
    public void Text_CaseInsensitivePairsIntoADictionary_KeepEntryKeysApart()
    {
        var settings = OptionsProfiles.AnyCase.Settings;
        var entry = """{"version":"1","memorySize":1}""";
        var tool = FromText<Tool>(settings, ("output", "x"), ("Named:a", entry), ("named:A", entry)).Unwrap();
        var repeated = FromText<Tool>(settings, ("output", "x"), ("Named:a", entry), ("named:a", """{"version":"2","memorySize":2}""")).Unwrap();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(tool.Named.Keys, Is.EquivalentTo(["a", "A"]));
            Assert.That(repeated.Named.Select(static pair => (pair.Key, pair.Value.Version)), Is.EqualTo([("a", "2")]));
        }
    }

    [Test]
    public void Text_JsonPastTheMaxDepthOfTheSettings_ReturnsTooDeep()
    {
        OptionsReaderSettings settings = new(new JsonSerializerOptions(OptionsReaderSettings.Default.Json) { MaxDepth = 3 });

        var errors = ((OptionsErrors)FromText<Widget>(settings, ("size", "1"), ("any", "[[[1]]]")).UnwrapErr()).Errors;

        Assert.That(errors.Select(static error => (error.Kind, error.Path)), Is.EqualTo([(OptionsErrorKind.TooDeep, "any[0][0]")]));
    }

    [Test]
    public void Text_JsonWithACommentUnderDisallow_ReturnsSyntax()
    {
        JsonSerializerOptions json = new(OptionsReaderSettings.Default.Json) { ReadCommentHandling = JsonCommentHandling.Disallow };
        OptionsReaderSettings settings = new(json);

        var errors = ((OptionsErrors)FromText<Widget>(settings, ("size", "1"), ("any", "[1 /* c */]")).UnwrapErr()).Errors;

        Assert.That(errors.Select(static error => (error.Kind, error.Path)), Is.EqualTo([(OptionsErrorKind.Syntax, "any")]));
    }

    private static Result<T> FromText<T>(params (string Key, string? Text)[] pairs)
    {
        return FromText<T>(OptionsReaderSettings.Default, pairs);
    }

    private static Result<T> FromText<T>(OptionsReaderSettings settings, params (string Key, string? Text)[] pairs)
    {
        return OptionsReader.Read<T>(
            settings,
            OptionsSource.Text([.. pairs.Select(static pair => new KeyValuePair<string, string?>(pair.Key, pair.Text))], "command line"));
    }

    private static (OptionsErrorKind Kind, string Path)[] TextErrors<T>(params (string Key, string? Text)[] pairs)
    {
        return [.. ((OptionsErrors)FromText<T>(pairs).UnwrapErr()).Errors.Select(static error => (error.Kind, error.Path))];
    }
}
