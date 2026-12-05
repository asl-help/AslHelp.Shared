using AslHelp.Options.Errors;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace AslHelp.Options.Tests;

public partial class OptionsReaderTests
{
    // A string member takes the text as it is, also text that looks like null or has quotes.
    [TestCase("null")]
    [TestCase("\"q\"")]
    [TestCase("")]
    public void Text_String_AsIs(string text)
    {
        Assert.That(FromText<Tool>(("output", text)).Unwrap().Output, Is.EqualTo(text));
    }

    // An integer takes a number in any JSON form or a hex string.
    [TestCase("58", 58)]
    [TestCase("0x3A", 58)]
    [TestCase("0X3A", 58)]
    [TestCase("1e2", 100)]
    public void Text_Int_Reads(string text, int expected)
    {
        Assert.That(FromText<Tool>(("output", "x"), ("size", text)).Unwrap().Size, Is.EqualTo(expected));
    }

    // An integer in quotes, past its range or of another kind fails with the kind a document gets.
    [TestCase("\"58\"", OptionsErrorKind.InvalidNumber)]
    [TestCase("5000", OptionsErrorKind.OutOfRange)]
    [TestCase("4294967296", OptionsErrorKind.OutOfRange)]
    [TestCase("big", OptionsErrorKind.InvalidNumber)]
    public void Text_Int_Fails(string text, OptionsErrorKind kind)
    {
        Assert.That(TextErrors<Tool>(("output", "x"), ("size", text)), Is.EqualTo([(kind, "size")]));
    }

    // A double takes only the number grammar of JSON.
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

    // A bool takes true or false in any ASCII letter case.
    [TestCase("true", true)]
    [TestCase("True", true)]
    [TestCase("TRUE", true)]
    [TestCase("false", false)]
    [TestCase("fALSE", false)]
    public void Text_Bool_AnyAsciiCase_Reads(string text, bool expected)
    {
        Assert.That(FromText<Tool>(("output", "x"), ("enabled", text)).Unwrap().Enabled, Is.EqualTo(expected));
    }

    // A bool fails for any other word, also for a letter outside ASCII that OrdinalIgnoreCase folds to a letter of false.
    [TestCase("yes")]
    [TestCase("tru")]
    [TestCase(" true")]
    [TestCase("fal\u017Fe")]
    public void Text_Bool_OtherText_IsTypeMismatch(string text)
    {
        Assert.That(TextErrors<Tool>(("output", "x"), ("enabled", text)), Is.EqualTo([(OptionsErrorKind.TypeMismatch, "enabled")]));
    }

    // An enum takes a name or an alias in any letter case.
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

    // A flags enum and a list of scalars take the key once per item, and replace the base list.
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

    // 1 pair is 1 item, and an item's error has its index.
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

    // A text that is a JSON array adds its items to the list, between the items of the texts around it.
    [Test]
    public void Text_List_JsonArrayText_AddsItsItems()
    {
        var tool = OptionsReader.Read<Tool>(
            OptionsSource.Json("""{"output":"x","profiles":["base"]}""", "settings.jsonc"),
            OptionsSource.Text([new("profiles", "a"), new("profiles", """["b", "c"]"""), new("profiles", "d")], "command line")).Unwrap();

        Assert.That(tool.Profiles, Is.EqualTo(["a", "b", "c", "d"]));
    }

    // A text that isn't a JSON array is 1 item as it is, also text that is other JSON or starts like an array.
    [TestCase("[a")]
    [TestCase("[\"a\"] [\"b\"]")]
    [TestCase("\"a\"")]
    [TestCase("{}")]
    [TestCase("1")]
    public void Text_List_OtherText_IsOneItem(string text)
    {
        Assert.That(FromText<Tool>(("output", "x"), ("profiles", text)).Unwrap().Profiles, Is.EqualTo([text]));
    }

    // An empty JSON array empties the list, because it doesn't add any items.
    [Test]
    public void Text_List_EmptyJsonArray_AddsNoItems()
    {
        var tool = OptionsReader.Read<Tool>(
            OptionsSource.Json("""{"output":"x","profiles":["base"]}""", "settings.jsonc"),
            OptionsSource.Text([new("profiles", "[]")], "command line")).Unwrap();

        Assert.That(tool.Profiles, Is.Empty);
    }

    // The items of a JSON array are JSON values, so numbers and nulls read as they do in a document.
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

    // An item of a JSON array has the kind, path and message the same item has in a document, with its index in the whole list.
    [TestCase("[1, 11]")]
    [TestCase("[1, 1.5]")]
    [TestCase("[null]")]
    public void Text_List_JsonArrayItemErrors_EqualTheJsonOnes(string text)
    {
        var fromJson = ((OptionsErrors)OptionsReader.Read<Bounded>($$"""{"sizes":{{text}}}""", "x").UnwrapErr()).Errors.Single();
        var fromText = ((OptionsErrors)OptionsReader.Read<Bounded>(OptionsSource.Text([new("sizes", text)], "x")).UnwrapErr()).Errors.Single();

        Assert.That((fromText.Kind, fromText.Path, fromText.Message), Is.EqualTo((fromJson.Kind, fromJson.Path, fromJson.Message)));
    }

    // The index of an item in a JSON array counts the items of the texts before it.
    [Test]
    public void Text_List_JsonArrayAfterOtherTexts_ErrorHasTheIndexInTheList()
    {
        var errors = ((OptionsErrors)OptionsReader.Read<Bounded>(OptionsSource.Text([new("sizes", "1"), new("sizes", "[2, 11]")], "x")).UnwrapErr()).Errors;

        Assert.That(errors.Select(static error => (error.Kind, error.Path)), Is.EqualTo([(OptionsErrorKind.OutOfRange, "sizes[2]")]));
    }

    // An item of a JSON array that escapes half a surrogate pair is a Syntax error at the item.
    [Test]
    public void Text_List_JsonArrayItemWithAnUnpairedSurrogate_IsSyntaxAtTheItem()
    {
        Assert.That(
            TextErrors<Tool>(("output", "x"), ("profiles", "a"), ("profiles", """["b", "\ud800"]""")),
            Is.EqualTo([(OptionsErrorKind.Syntax, "profiles[2]")]));
    }

    // An item that escapes half a surrogate pair drops the list, so the items after it don't get errors at wrong indices.
    [Test]
    public void Text_List_JsonArrayWithAnUnpairedSurrogateBeforeABadItem_IsOnlySyntax()
    {
        var errors = ((OptionsErrors)OptionsReader.Read<Bounded>(
            OptionsSource.Text([new("sizes", """["\ud800", 11]"""), new("sizes", "12")], "x")).UnwrapErr()).Errors;

        Assert.That(errors.Select(static error => (error.Kind, error.Path)), Is.EqualTo([(OptionsErrorKind.Syntax, "sizes[0]")]));
    }

    // A JSON array that nests too deep is TooDeep, as the JSON text of any other member is, for a list of any item type.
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

    // The path of a JSON array that nests too deep counts the items of the texts before it.
    [Test]
    public void Text_List_JsonArrayTooDeepAfterOtherTexts_PathHasTheIndexInTheList()
    {
        string deep = "[1, " + new string('[', 300) + new string(']', 300) + "]";

        var errors = TextErrors<Tool>(("output", "x"), ("profiles", "a"), ("profiles", deep));

        Assert.That(errors.Single(), Is.EqualTo((OptionsErrorKind.TooDeep, "profiles[2]" + string.Concat(Enumerable.Repeat("[0]", 63)))));
    }

    // A JSON array follows the comment setting of the settings, so a comment under Disallow makes the text 1 item.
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

    // A JSON array follows the trailing comma setting of the settings, so a trailing comma under false makes the text 1 item.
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

    // An array or an object inside a JSON array is an item of the wrong kind, as it is in a document.
    [TestCase("""["a", ["b"]]""", "profiles[1]")]
    [TestCase("""[{"a": 1}, "b"]""", "profiles[0]")]
    public void Text_List_JsonArrayWithANestedItem_IsTypeMismatch(string text, string path)
    {
        Assert.That(TextErrors<Tool>(("output", "x"), ("profiles", text)), Is.EqualTo([(OptionsErrorKind.TypeMismatch, path)]));
    }

    // A null pair between texts and JSON arrays is 1 null item at its place in the list.
    [Test]
    public void Text_List_JsonArrayWithANullPair_AddsANullItem()
    {
        var lists = OptionsReader.Read<Lists>(OptionsSource.Text([new("maybe", "1"), new("maybe", null), new("maybe", "[2, 3]")], "x")).Unwrap();

        Assert.That(lists.Maybe, Is.EqualTo(new int?[] { 1, null, 2, 3 }));
    }

    // A JSON array after white space still adds its items, while a word that starts with a slash is 1 item.
    [Test]
    public void Text_List_WhiteSpaceBeforeAJsonArrayOrAWordWithASlash_ReadsAsJsonOrOneItem()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(FromText<Tool>(("output", "x"), ("profiles", " \t[\"a\"]")).Unwrap().Profiles, Is.EqualTo(["a"]));
            Assert.That(FromText<Tool>(("output", "x"), ("profiles", "/a")).Unwrap().Profiles, Is.EqualTo(["/a"]));
        }
    }

    // Any other member given twice takes the last text, as a key twice in a document does.
    [Test]
    public void Text_Scalar_Twice_TakesTheLast()
    {
        Assert.That(FromText<Tool>(("output", "a"), ("output", "b")).Unwrap().Output, Is.EqualTo("b"));
    }

    // A member given twice is a duplicate when the settings refuse repeated keys, while a list still takes the key once per item.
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

    // Every text of a member given twice is checked, as every occurrence of a key in a document is.
    [Test]
    public void Text_Scalar_Twice_FirstInvalid_IsChecked()
    {
        Assert.That(TextErrors<Tool>(("output", "x"), ("size", "x"), ("size", "1")), Is.EqualTo([(OptionsErrorKind.InvalidNumber, "size")]));
    }

    // A colon key reaches into a section or a dictionary.
    [Test]
    public void Text_ColonKeys()
    {
        var tool = FromText<Tool>(("output", "x"), ("log:level", "debug"), ("named:a", """{"version":"1","memorySize":2}""")).Unwrap();

        Assert.That((tool.Log.Level, tool.Named["a"].MemorySize), Is.EqualTo(((Mode?)Mode.Debug, (int?)2)));
    }

    // A list index isn't a colon key.
    [Test]
    public void Text_ListIndexKey_IsInvalid()
    {
        Assert.That(
            TextErrors<Tool>(("output", "x"), ("versions:0:hash", "a")),
            Is.EqualTo([(OptionsErrorKind.InvalidColonKey, "[\"versions:0:hash\"]")]));
    }

    // A section or a list of sections takes JSON text, and bad JSON is a Syntax error at the member's path.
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

    // A leaf type takes the text as a JSON string.
    [Test]
    public void Text_Guid()
    {
        Assert.That(
            FromText<Tool>(("output", "x"), ("id", "6f9619ff-8b86-d011-b42d-00cf4fc964ff")).Unwrap().Id,
            Is.EqualTo(new Guid("6f9619ff-8b86-d011-b42d-00cf4fc964ff")));
    }

    // A null value in a pair is a JSON null, while the text "null" is text.
    [Test]
    public void Text_NullValue_IsJsonNull()
    {
        var tool = OptionsReader.Read<Tool>(
            OptionsSource.Json("""{"output":"x","size":5}""", "settings.jsonc"),
            OptionsSource.Text([new("size", null)], "command line")).Unwrap();

        Assert.That(tool.Size, Is.Null);
    }

    // An unknown key and a key in the wrong case fail as in a document.
    [Test]
    public void Text_UnknownAndWrongCaseKeys()
    {
        Assert.That(
            TextErrors<Tool>(("output", "x"), ("sise", "1"), ("Size", "1")),
            Is.EqualTo([(OptionsErrorKind.UnknownKey, "sise"), (OptionsErrorKind.UnknownKey, "Size")]));
    }

    // A scalar given as text has the kind, path and message of its JSON form.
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

    // A text that isn't the JSON a scalar takes has an error about the text, not about a JSON string.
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

    // A null value in the pair is null for any member, a list and a flags enum included.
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

    // Half of a surrogate pair in a key or a text is the error the same escape is in a document.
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

    // Text converts the same under the Turkish culture.
    [Test]
    [SetCulture("tr-TR")]
    public void Text_UnderTurkishCulture_Same()
    {
        Assert.That(FromText<Tool>(("output", "x"), ("mode", "INFO"), ("ratio", "1.5")).Unwrap().Ratio, Is.EqualTo(1.5));
    }

    // JSON text of a pair that escapes half a surrogate pair or nests too deep gets the error a document gets for it.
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

    // Pairs whose keys reach 1 member in 2 letter cases join 1 list when keys match in any letter case.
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

    // The rest of a colon key into a dictionary keeps its letter case, while the name of the member matches in any case.
    // The same entry key after 2 spellings of the member is 1 entry and takes the last value.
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

    // The JSON text of a pair stops at the depth of the settings, with the path inside the member.
    [Test]
    public void Text_JsonPastTheMaxDepthOfTheSettings_ReturnsTooDeep()
    {
        OptionsReaderSettings settings = new(new JsonSerializerOptions(OptionsReaderSettings.Default.Json) { MaxDepth = 3 });

        var errors = ((OptionsErrors)FromText<Widget>(settings, ("size", "1"), ("any", "[[[1]]]")).UnwrapErr()).Errors;

        Assert.That(errors.Select(static error => (error.Kind, error.Path)), Is.EqualTo([(OptionsErrorKind.TooDeep, "any[0][0]")]));
    }

    // The JSON text of a pair follows the comment setting of the settings, as a document does.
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
