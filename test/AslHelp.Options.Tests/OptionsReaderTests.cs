using AslHelp.Options.Errors;
using NUnit.Framework;
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AslHelp.Options.Tests;

[TestFixture]
public partial class OptionsReaderTests
{
    [TestCaseSource(typeof(OptionsCases), nameof(OptionsCases.Declared))]
    public void Read_Case_MatchesTheExpectation(OptionsCase @case)
    {
        foreach (var profile in @case.Profiles.DefaultIfEmpty(OptionsProfiles.Default))
        {
            var (value, errors) = TypedReader.Read(@case.Type, @case.Json, profile.Settings);

            switch (@case.Expect)
            {
                case ExpectOk ok:
                {
                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(errors?.Message, Is.Null, profile.Name);
                        Assert.That(ok.Check(value), Is.True, profile.Name);
                    }

                    break;
                }
                case ExpectFail fail:
                {
                    Assert.That(errors, Is.Not.Null, profile.Name);
                    Assert.That(errors!.Errors.Select(static error => (error.Kind, error.Path)), Is.EqualTo(fail.Errors), errors.Message);
                    break;
                }
            }
        }
    }

    [TestCaseSource(typeof(OptionsProfiles), nameof(OptionsProfiles.All))]
    public void Read_CorpusUnderEachProfile_MatchesItsExpectedFile(OptionsProfile profile)
    {
        AssertCorpusMatchesTheExpectedFile(profile);
    }

    [TestCaseSource(typeof(OptionsProfiles), nameof(OptionsProfiles.All))]
    [SetCulture("tr-TR")]
    [SetUICulture("de-DE")]
    public void Read_UnderTurkishAndGermanCulture_SameResultAndText(OptionsProfile profile)
    {
        AssertCorpusMatchesTheExpectedFile(profile);
    }

    // The comparison ignores the culture, so `I` still matches `i` under the Turkish culture.
    [TestCase("INFO")]
    [TestCase("Info")]
    [TestCase("INFORMATION")]
    [SetCulture("tr-TR")]
    public void Choice_TurkishI_UnderTurkishCulture(string text)
    {
        Assert.That(Read<Choices>($$"""{"level":"{{text}}"}""").Unwrap().Level, Is.EqualTo(Mode.Information));
    }

    // Only ASCII letters match in any letter case, so `İ` doesn't match `i`.
    [Test]
    [SetCulture("tr-TR")]
    public void Choice_DottedCapitalI_IsNoMatch()
    {
        Assert.That(((OptionsErrors)Read<Choices>("""{"level":"İNFO"}""").UnwrapErr()).Errors[0].Kind, Is.EqualTo(OptionsErrorKind.UnknownChoice));
    }

    [Test]
    public void Read_AnyBadDocument_NeverThrows()
    {
        foreach (var @case in OptionsCases.All.Where(static @case => @case.Expect is ExpectFail))
        {
            Assert.That(() => TypedReader.Read(@case.Type, @case.Json), Throws.Nothing, @case.Name);
        }
    }

    // A message doesn't contain .NET type names or the position text of System.Text.Json.
    [Test]
    public void Read_NoMessage_NamesADotNetType()
    {
        foreach (var @case in OptionsCases.All.Where(static @case => @case.Expect is ExpectFail))
        {
            string message = TypedReader.Read(@case.Type, @case.Json).Errors!.Message;

            Assert.That(
                message,
                Does.Not.Contain("System.").And.Not.Contain("`").And.Not.Contain("Path: $").And.Not.Contain("LineNumber"),
                @case.Name);
        }
    }

    // The rules of an object come after its keys.
    [Test]
    public void Read_SeveralProblems_ReturnsAllInDocumentOrder()
    {
        const string Json = """
            {
              "sise": 1,
              "level": "verbose",
              "output": { "kind": "file", "pth": "x" },
              "versions": [{ "version": 1 }],
              "named": { "a": null },
              "any": { "b": 1, "b": 2 }
            }
            """;

        var errors = Read<Widget>(Json).UnwrapErr() as OptionsErrors;

        Assert.That(errors!.Errors.Select(static error => (error.Kind, error.Path)), Is.EqualTo(
        [
            (OptionsErrorKind.UnknownKey, "sise"),
            (OptionsErrorKind.UnknownChoice, "level"),
            (OptionsErrorKind.UnknownKey, "output.pth"),
            (OptionsErrorKind.MissingRequired, "output.path"),
            (OptionsErrorKind.TypeMismatch, "versions[0].version"),
            (OptionsErrorKind.MissingRequired, "versions[0]"),
            (OptionsErrorKind.NullNotAllowed, "named.a"),
            (OptionsErrorKind.MissingRequired, "size"),
        ]));
    }

    [TestCase("""{"sise":1,"size":1}""", "'sise' isn't an option. Options: level, size, output, versions, named, any.")]
    [TestCase("""{"size":1,"output":{"knd":1}}""", "'output.knd' isn't an option. Options of 'output': kind, path.")]
    [TestCase("{}", "'size' is required.")]
    [TestCase("""{"size":null}""", "'size' can't be null.")]
    [TestCase("null", "The document can't be null.")]
    [TestCase("[]", "The document must be an object, not a list.")]
    [TestCase("""{"size":1.5}""", "'size' must be a whole number, not 1.5.")]
    [TestCase("""{"size":"0x4G"}""", "'size' has the text \"0x4G\", which isn't a \"0x\" hex string.")]
    [TestCase("""{"size":4294967296}""", "'size' must be between -2147483648 and 2147483647, not 4294967296.")]
    [TestCase("""{"size":true}""", "'size' must be a whole number or a \"0x\" hex string, not a boolean.")]
    [TestCase("""{"size":1,"level":"verbose"}""", "'level' must be one of trace, debug, information, debug-game, info, not \"verbose\".")]
    [TestCase("""{"size":1,"output":{"kind":"file"}}""", "'output.path' is required when 'output.kind' is \"file\".")]
    [TestCase("""{"size":1,"versions":[{"version":"1"}]}""", "'versions[0]' requires one of hash, memorySize.")]
    [TestCase("""{"size":1,"output":{},"output:kind":"file"}""", "'output' is set as a section and also through 'output:kind'.")]
    [TestCase("""{"size:x":1,"size":1}""", "The key 'size:x' reaches into 'size', which isn't a section.")]
    public void Message_OfEachKind_HasItsForm(string json, string message)
    {
        Assert.That(((OptionsErrors)Read<Widget>(json, "").UnwrapErr()).Errors[0].Message, Is.EqualTo(message));
    }

    [Test]
    public void Message_LongValue_IsWhole()
    {
        string text = new('x', 200);
        string message = Read<Choices>($$"""{"level":"{{text}}"}""").UnwrapErr().Message;

        Assert.That(message, Does.EndWith($"not \"{text}\"."));
    }

    // A pattern matches the same characters as in JavaScript, where `\s` and `.` differ from .NET.
    [Test]
    public void Pattern_TakesTheCharactersOfJavaScript()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Read<Bounded>("{\"spaced\":\"a\u00A0b\"}").IsOk, Is.True);
            Assert.That(
                ((OptionsErrors)Read<Bounded>("{\"dotted\":\"a\\rb\"}").UnwrapErr()).Errors.Select(static error => error.Kind),
                Is.EqualTo([OptionsErrorKind.PatternMismatch]));
        }
    }

    [Test]
    public void Message_LongUnknownKey_IsWhole()
    {
        string key = new('k', 300);
        var error = ((OptionsErrors)Read<Choices>($$"""{"{{key}}":1}""").UnwrapErr()).Errors.Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(error.Path, Is.EqualTo(key));
            Assert.That(error.Message, Does.StartWith($"'{key}' isn't an option."));
        }
    }

    [Test]
    public void Message_LongInvalidKey_IsWhole()
    {
        string key = new('k', 300);
        var errors = ((OptionsErrors)Read<Keys>($$$"""{"ports":{"{{{key}}}":"a"},"ids":{"{{{key}}}":"b"}}""").UnwrapErr()).Errors;

        Assert.That(
            errors.Select(static error => error.Message),
            Is.EqualTo(
            [
                $"'ports' has the key \"{key}\", which must be a whole number or a \"0x\" hex string.",
                $"'ids' has the key \"{key}\", which isn't a valid Guid.",
            ]));
    }

    [Test]
    public void Message_LongTextValue_IsWhole()
    {
        string text = new('x', 300);
        var result = OptionsReader.Read<Widget>(OptionsSource.Text([new("size", text)], "command line"));

        Assert.That(
            ((OptionsErrors)result.UnwrapErr()).Errors.Single().Message,
            Is.EqualTo($"'size' has the text \"{text}\", which isn't a whole number or a \"0x\" hex string."));
    }

    [Test]
    public void Message_ConverterOwnText_IsKept()
    {
        Assert.That(((OptionsErrors)Read<Leaves>("""{"converted":"bad"}""", "").UnwrapErr()).Errors[0].Message, Is.EqualTo("my own message"));
    }

    [Test]
    public void Custom_MessageUsesThePath()
    {
        Assert.That(((OptionsErrors)Read<Ruled>("""{"title":"t","even":3}""", "").UnwrapErr()).Errors[0].Message, Is.EqualTo("'even' must be even."));
    }

    [Test]
    public void Message_WithPosition_IsOriginLineColumn()
    {
        var error = Read<Widget>("{\n  \"size\": 1,\n  \"sise\": 2\n}", "settings.jsonc").UnwrapErr();

        Assert.That(error.Message, Is.EqualTo("settings.jsonc(3,3): 'sise' isn't an option. Options: level, size, output, versions, named, any."));
    }

    [Test]
    public void Message_FromAJsonElement_HasNoPosition()
    {
        using var document = JsonDocument.Parse("""{"sise":1,"size":1}""");
        var errors = (OptionsErrors)OptionsReader.Read<Widget>(document.RootElement, "settings.jsonc").UnwrapErr();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(errors.Message, Does.StartWith("settings.jsonc: 'sise'"));
            Assert.That(errors.Errors[0].Line, Is.Null);
        }
    }

    [Test]
    public void Message_EmptyOrigin_IsTheBareMessage()
    {
        Assert.That(Read<Widget>("{}", "").UnwrapErr().Message, Is.EqualTo("'size' is required."));
    }

    [Test]
    public void Message_LineSeparator_IsLineFeed()
    {
        string message = Read<Widget>("""{"sise":1}""").UnwrapErr().Message;

        Assert.That(message, Does.Contain("\n").And.Not.Contain("\r"));
    }

    [TestCase("D:\\cfg\\a.jsonc")]
    [TestCase("/etc/a.jsonc")]
    [TestCase("//nas/share/a.jsonc")]
    [TestCase("command line")]
    public void Origin_IsUsedAsGiven(string origin)
    {
        Assert.That(Read<Widget>("{}", origin).UnwrapErr().Message, Does.StartWith(origin + "(1,1): "));
    }

    [Test]
    public void Value_ThatLooksLikeAPath_IsUntouched()
    {
        var keys = Read<Keys>("""{"settings":{"C:\\Games":"D:/players","x":"//nas/share/players"}}""").Unwrap();

        Assert.That(
            keys.Settings,
            Is.EquivalentTo(new[]
            {
                new System.Collections.Generic.KeyValuePair<string, string>("C:\\Games", "D:/players"),
                new("x", "//nas/share/players"),
            }));
    }

    // A key error points at the key, a value error at the value and a missing option at the object.
    [TestCase("{\n  \"sise\": 1, \"size\": 1\n}", 2, 3)]
    [TestCase("{\n  \"size\": \"x\"\n}", 2, 11)]
    [TestCase("{\n  \"level\": \"info\" }", 1, 1)]
    [TestCase("{ \"size\": 1,\n    \"output:knd\": 1 }", 2, 5)]
    public void Position_PointsAtTheToken(string json, int line, int column)
    {
        var error = ((OptionsErrors)Read<Widget>(json).UnwrapErr()).Errors[0];

        Assert.That((error.Line, error.Column), Is.EqualTo((line, column)));
    }

    // Comments and CRLF line endings don't shift a position. A column counts UTF-16 units.
    [Test]
    public void Position_AfterCommentsCrLfAndWideCharacters_IsExact()
    {
        string lf = "{\n  // comment\n  \"name\": \"\U0001F600\", \"zz\": 1\n}";
        string crlf = string.Join("\r\n", lf.Split('\n'));

        var fromLf = ((OptionsErrors)Read<Scalars>(lf).UnwrapErr()).Errors[0];
        var fromCrLf = ((OptionsErrors)Read<Scalars>(crlf).UnwrapErr()).Errors[0];

        using (Assert.EnterMultipleScope())
        {
            Assert.That((fromLf.Line, fromLf.Column), Is.EqualTo((3, 17)));
            Assert.That((fromCrLf.Line, fromCrLf.Column), Is.EqualTo((fromLf.Line, fromLf.Column)));
        }
    }

    // A syntax error doesn't contain the position text of System.Text.Json.
    [TestCase("{\"size\": tru}", 1, 13)]
    [TestCase("", 1, 1)]
    [TestCase("{\"size\": 1} x", 1, 13)]
    [TestCase("{\"size\": 1 /* open", 1, 12)]
    public void Syntax_BadText_IsOneErrorWithPosition(string json, int line, int column)
    {
        var errors = ((OptionsErrors)Read<Widget>(json).UnwrapErr()).Errors;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(errors.Select(static error => error.Kind), Is.EqualTo([OptionsErrorKind.Syntax]));
            Assert.That((errors[0].Line, errors[0].Column), Is.EqualTo((line, column)));
            Assert.That(errors[0].Message, Does.Not.Contain("LineNumber").And.Not.Contain("Path:"));
        }
    }

    // A message is always 1 line.
    [TestCase("{\"i32\":\"a\\nb\\u0000c\\u001b[31m\"}", "'i32' has the text \"a\\nb\\u0000c\\u001B[31m\", which isn't a \"0x\" hex string.")]
    [TestCase("{\"i32\": tru\n}", "'tru\\n}' is an invalid JSON literal. Expected the literal 'true'.")]
    public void Message_ControlCharacters_AreEscaped(string json, string message)
    {
        Assert.That(((OptionsErrors)Read<Scalars>(json).UnwrapErr()).Errors.Single().Message, Is.EqualTo(message));
    }

    [TestCase("{}")]
    [TestCase("""{"title":null}""")]
    [TestCase("""{"title":" "}""")]
    public void Message_RequiredWithAuthorText_IsUsedForMissingNullAndBlank(string json)
    {
        Assert.That(((OptionsErrors)Read<AuthorRequired>(json).UnwrapErr()).Errors.Single().Message, Is.EqualTo("'title' needs a title."));
    }

    [TestCase(typeof(NoOptions), """{"y":1}""", "'y' isn't an option, because the document has no options.")]
    [TestCase(typeof(HoldsNoOptions), """{"inner":{"y":1}}""", "'inner.y' isn't an option, because 'inner' has no options.")]
    public void Message_UnknownKeyOfAnObjectWithoutOptions(Type type, string json, string message)
    {
        Assert.That(TypedReader.Read(type, json).Errors!.Errors.Single().Message, Is.EqualTo(message));
    }

    [Test]
    public void Bytes_WithBom_Read()
    {
        byte[] bytes = [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes("""{"size":3}""")];

        Assert.That(OptionsReader.Read<Widget>(bytes, "a.jsonc").Unwrap().Size, Is.EqualTo(3));
    }

    [Test]
    public void Bytes_InvalidUtf8_IsSyntax()
    {
        byte[] bytes = [.. Encoding.UTF8.GetBytes("""{"name":" """), 0xFF, .. Encoding.UTF8.GetBytes("\"}")];

        Assert.That(((OptionsErrors)OptionsReader.Read<Scalars>(bytes, "a.jsonc").UnwrapErr()).Errors[0].Kind, Is.EqualTo(OptionsErrorKind.Syntax));
    }

    // The position is the same on every framework.
    [TestCase(new byte[] { 0xFF }, 1, 1)]
    [TestCase(new byte[] { 0xFF, 0xFE, 0x7B, 0x00, 0x7D, 0x00 }, 1, 1)]
    [TestCase(new byte[] { 0x7B, 0xFF, 0x7D }, 1, 2)]
    [TestCase(new byte[] { 0x22, 0xED, 0xA0, 0x80, 0x22 }, 1, 2)]
    [TestCase(new byte[] { 0x22, 0xF0, 0x9F, 0x98, 0x22 }, 1, 2)]
    [TestCase(new byte[] { 0x22, 0xC0, 0xAF, 0x22 }, 1, 2)]
    [TestCase(new byte[] { 0x7B, 0x0A, 0x22, 0xC3, 0xA9, 0x22, 0xF5, 0x7D }, 2, 4)]
    public void Bytes_InvalidUtf8_IsSyntaxAtTheFirstBadByte(byte[] bytes, int line, int column)
    {
        var errors = ((OptionsErrors)OptionsReader.Read<Scalars>(bytes, "a.jsonc").UnwrapErr()).Errors;

        Assert.That(errors.Select(static error => (error.Kind, error.Message, error.Line, error.Column)), Is.EqualTo(
        [
            (OptionsErrorKind.Syntax, "The text isn't valid UTF-8.", (int?)line, (int?)column),
        ]));
    }

    // Half of a surrogate pair can't be decoded, so the error is at the string or key.
    [TestCase(typeof(Scalars), """{"name":"\ud800"}""", "name", 9)]
    [TestCase(typeof(Scalars), """{"name":"\ud800A"}""", "name", 9)]
    [TestCase(typeof(Scalars), """{"name":"a\udc00"}""", "name", 9)]
    [TestCase(typeof(Scalars), """{"\ud800":1}""", "", 2)]
    [TestCase(typeof(Scalars), """{"i32":"\ud800"}""", "i32", 8)]
    [TestCase(typeof(Choices), """{"level":"\udc00"}""", "level", 10)]
    [TestCase(typeof(Leaves), """{"id":"\ud800"}""", "id", 7)]
    [TestCase(typeof(Keys), """{"settings":{"\ud800":"x"}}""", "settings", 14)]
    [TestCase(typeof(Lists), """{"names":["a","\ud800"]}""", "names[1]", 15)]
    [TestCase(typeof(Untyped), """{"value":{"a":["\ud800"]}}""", "value.a[0]", 16)]
    [TestCase(typeof(Open), """{"\ud800":1}""", "", 2)]
    [TestCase(typeof(Widget), """{"$schema":"\ud800","size":1}""", "$schema", 12)]
    public void UnpairedSurrogate_IsSyntaxAtTheToken(Type type, string json, string path, int column)
    {
        var (_, errors) = TypedReader.Read(type, json);

        Assert.That(errors!.Errors.Select(static error => (error.Kind, error.Path, error.Line, error.Column)), Is.EqualTo(
        [
            (OptionsErrorKind.Syntax, path, (int?)1, (int?)column),
        ]));
    }

    [Test]
    public void UnpairedSurrogate_InAnElement_IsSyntax()
    {
        using var document = JsonDocument.Parse("""{"name":"\ud800"}""");
        var errors = ((OptionsErrors)OptionsReader.Read<Scalars>(document.RootElement, "e").UnwrapErr()).Errors;

        Assert.That(errors.Select(static error => (error.Kind, error.Path, error.Line)), Is.EqualTo([(OptionsErrorKind.Syntax, "name", (int?)null)]));
    }

    // The default depth is 64 levels, and deeper levels only return 1 error.
    [TestCase(64, 0)]
    [TestCase(65, 1)]
    [TestCase(200, 1)]
    [TestCase(5000, 1)]
    public void Depth_PastSixtyFour_IsReportedOnce(int levels, int errors)
    {
        string json = """{"value":""" + new string('[', levels - 1) + new string(']', levels - 1) + "}";
        var result = Read<Untyped>(json);

        Assert.That(
            result.IsOk ? 0 : ((OptionsErrors)result.UnwrapErr()).Errors.Count(static error => error.Kind == OptionsErrorKind.TooDeep),
            Is.EqualTo(errors));
    }

    // A converter has the same depth limit. Its value doesn't return other errors.
    [TestCase(200)]
    [TestCase(5000)]
    public void Depth_OfAConverterValue_IsTooDeep(int levels)
    {
        string json = """{"converted":""" + new string('[', levels) + new string(']', levels) + "}";

        Assert.That(
            ((OptionsErrors)Read<Leaves>(json).UnwrapErr()).Errors.Select(static error => error.Kind),
            Is.EqualTo([OptionsErrorKind.TooDeep]));
    }

    // Parsing time grows with the square of the depth, so the reader has to stop before it parses all of the text.
    [Test]
    public void Depth_OfAFileOfBrackets_IsReportedOnceAndQuickly()
    {
        string json = new('[', 400_000);

        // Builds the contract first, so the measured time doesn't include it.
        _ = Read<Untyped>("{}");

        var watch = Stopwatch.StartNew();
        var errors = ((OptionsErrors)Read<Untyped>(json).UnwrapErr()).Errors;
        watch.Stop();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(errors.Select(static error => error.Kind), Is.EqualTo([OptionsErrorKind.TooDeep]));
            Assert.That(watch.Elapsed, Is.LessThan(TimeSpan.FromSeconds(1)));
        }
    }

    // A text past the limit of the parser gets the same error as a text past 64 levels.
    [Test]
    public void Depth_PastTheParserLimit_IsTheErrorOfTheSixtyFifthLevel()
    {
        string tooDeep = """{"value":""" + new string('[', 300) + new string(']', 300) + "}";
        string brokenBeforeTheLimit = """{"value":""" + new string('[', 100) + new string(']', 100) + " x}";

        var deep = ((OptionsErrors)Read<Untyped>(tooDeep).UnwrapErr()).Errors.Single();
        var broken = ((OptionsErrors)Read<Untyped>(brokenBeforeTheLimit).UnwrapErr()).Errors.Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                (deep.Kind, deep.Path, deep.Line, deep.Column),
                Is.EqualTo((OptionsErrorKind.TooDeep, "value" + string.Concat(Enumerable.Repeat("[0]", 63)), (int?)1, (int?)73)));
            Assert.That(broken.Kind, Is.EqualTo(OptionsErrorKind.Syntax));
        }
    }

    // A .NET string can contain half of a surrogate pair without an escape, which doesn't have a UTF-8 form.
    [Test]
    public void Read_ATextWithARawUnpairedSurrogate_IsSyntax()
    {
        var error = ((OptionsErrors)Read<Widget>("{\"size\":1,\n\"any\":\"a\ud800\"}").UnwrapErr()).Errors.Single();

        Assert.That((error.Kind, error.Path, error.Line, error.Column), Is.EqualTo((OptionsErrorKind.Syntax, "", (int?)2, (int?)9)));
    }

    [Test]
    public void Errors_OfColonKeysAndCounts_AreInDocumentOrder()
    {
        var colonKeys = ((OptionsErrors)Read<Widget>("{\"output:kind\":true,\n\"zz\":1,\n\"output:path\":5,\"size\":1}").UnwrapErr()).Errors;
        var count = ((OptionsErrors)Read<Ruled>("{\"title\":\"t\",\"items\":[\"x\",\n2,3,4]}").UnwrapErr()).Errors;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(colonKeys.Select(static error => error.Path), Is.EqualTo(["output.kind", "zz", "output.path"]));
            Assert.That(count.Select(static error => error.Path), Is.EqualTo(["items", "items[0]"]));
        }
    }

    // Only a `JsonException` is an error of the document. Any other exception is a bug in the converter.
    [Test]
    public void Converter_OtherException_Propagates()
    {
        Assert.That(() => Read<Throwing>("""{"value":"x"}"""), Throws.TypeOf<FormatException>());
    }

    [Test]
    public void Read_ASetterThatThrows_Propagates()
    {
        Assert.That(() => Read<SetterThrows>("""{"value":1}""").Unwrap(), Throws.TypeOf<ArgumentOutOfRangeException>());
    }

    [Test]
    public void Read_NullArguments_Throw()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => OptionsReader.Read<Widget>((string)null!, "a"), Throws.ArgumentNullException);
            Assert.That(() => OptionsReader.Read<Widget>("{}", null!), Throws.ArgumentNullException);
            Assert.That(() => OptionsReader.Read<Widget>(default(JsonElement), "a"), Throws.ArgumentException);
        }
    }

    [Test]
    public void Read_InvalidContract_Throws()
    {
        Assert.That(() => Read<BrokenContract>("{}"), Throws.InvalidOperationException.With.Message.StartsWith("BrokenContract.Value: "));
    }

    [Test]
    public void Errors_AreRecords_WithValueEquality()
    {
        var first = Read<Widget>("{}").UnwrapErr();
        var second = Read<Widget>("{}").UnwrapErr();

        Assert.That(second, Is.EqualTo(first));
    }

    [Test]
    public void OptionsErrors_ToString_IsTypeAndMessage()
    {
        Assert.That(Read<Widget>("{}", "").UnwrapErr().ToString(), Is.EqualTo("AslHelp.Options.Errors.OptionsErrors: 'size' is required."));
    }

    // The bounds are fixed texts, because the frameworks format numbers differently.
    [TestCase("""{"ratio":1e400}""", "'ratio' must be between -1.7976931348623157E+308 and 1.7976931348623157E+308, not 1e400.")]
    [TestCase("""{"single":1e40}""", "'single' must be between -3.4028235E+38 and 3.4028235E+38, not 1e40.")]
    [TestCase("""{"money":1e30}""", "'money' must be between -79228162514264337593543950335 and 79228162514264337593543950335, not 1e30.")]
    public void Messages_ForFloatBounds_AreEqualOnBothFrameworks(string json, string message)
    {
        Assert.That(Read<Scalars>(json, "").UnwrapErr().Message, Is.EqualTo(message));
    }

    // The bound keeps all of its digits and uses the invariant culture.
    [Test]
    public void Messages_ForDoubleRangeBounds_AreRoundTrip()
    {
        Assert.That(Read<Ruled>("""{"title":"t","ratio":3}""", "").UnwrapErr().Message, Is.EqualTo("'ratio' must be between 0.1 and 2.5, not 3."));
    }

    [Test]
    public void Pattern_Timeout_IsItsOwnKind()
    {
        var error = ((OptionsErrors)Read<Bounded>("""{"slow":"xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx"}""", "").UnwrapErr()).Errors[0];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(error.Kind, Is.EqualTo(OptionsErrorKind.PatternTimeout));
            Assert.That(error.Message, Is.EqualTo("'slow' took too long to match (x+x+)+y."));
        }
    }

    [Test]
    public void Pattern_CustomErrorMessage_IsTheAuthors()
    {
        Assert.That(Read<Bounded>("""{"lower":"ABC"}""", "").UnwrapErr().Message, Is.EqualTo("'lower' must be lowercase."));
    }

    // The aliases on the option come after the names and aliases of the enum.
    [Test]
    public void ForeignAlias_ErrorListsThem()
    {
        Assert.That(
            Read<Foreign>("""{"day":"someday"}""", "").UnwrapErr().Message,
            Is.EqualTo("'day' must be one of sunday, monday, tuesday, wednesday, thursday, friday, saturday, mon, tue, not \"someday\"."));
    }

#if NET
    // `MinimumIsExclusive` and `MaximumIsExclusive` only exist on .NET 8 and later.
    [TestCase(typeof(ExclusiveMinimum), """{"size":1}""", "'size' must be greater than 1 and at most 10, not 1.")]
    [TestCase(typeof(ExclusiveMaximum), """{"size":10}""", "'size' must be at least 1 and less than 10, not 10.")]
    public void Range_Exclusive_LeavesTheBoundOut(Type type, string json, string message)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(TypedReader.Read(type, json, "").Errors?.Message, Is.EqualTo(message));
            Assert.That(TypedReader.Read(type, """{"size":5}""").Errors, Is.Null);
        }
    }
#endif

    // A converter with its own state can pass the check and still fail when System.Text.Json binds the document.
    [Test]
    public void FinalBind_ConverterFailsTheSecondTime_IsInvalidValue()
    {
        var errors = ((OptionsErrors)Read<SecondTime>("""{"value":"x"}""", "a.jsonc").UnwrapErr()).Errors;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                errors.Select(static error => (error.Kind, error.Path, error.Message)),
                Is.EqualTo([(OptionsErrorKind.InvalidValue, "value", "failed the second time")]));
            Assert.That((errors[0].Origin, errors[0].Line), Is.EqualTo(("a.jsonc", (int?)null)));
        }
    }

    private static Result<T> Read<T>(string json, string origin = "case.jsonc")
    {
        return OptionsReader.Read<T>(json, origin);
    }

    private static void AssertCorpusMatchesTheExpectedFile(OptionsProfile profile)
    {
        string name = profile == OptionsProfiles.Default ? "corpus" : "corpus." + profile.Name;
        string path = Path.Combine(TestContext.CurrentContext.TestDirectory, "expected", name + ".txt");

        // Normalizes line endings, because Git can check the file out with CRLF.
        string? expected = File.Exists(path) ? File.ReadAllText(path).Replace("\r\n", "\n", StringComparison.Ordinal) : null;
        string actual = CorpusText(profile);

        if (actual != expected)
        {
            File.WriteAllText(Path.Combine(TestContext.CurrentContext.WorkDirectory, name + ".actual.txt"), actual);
        }

        if (expected is null)
        {
            Assert.Fail($"{path} doesn't exist.");
        }

        Assert.That(actual, Is.EqualTo(expected));
    }

    // Writes 1 line for a case that reads, or 1 line for each error of a case that fails.
    private static string CorpusText(OptionsProfile profile)
    {
        StringBuilder builder = new();

        foreach (var @case in OptionsCases.For(profile))
        {
            var (_, errors) = TypedReader.Read(@case.Type, @case.Json, profile.Settings);

            if (errors is null)
            {
                builder.Append(@case.Name).Append(" | ok\n");
                continue;
            }

            foreach (var error in errors.Errors)
            {
                string message = error.Message.Replace("\r", "\\r", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal);
                builder.Append(string.Format(
                    CultureInfo.InvariantCulture,
                    "{0} | {1} | {2} | {3},{4} | {5}\n",
                    @case.Name,
                    error.Kind,
                    error.Path,
                    error.Line,
                    error.Column,
                    message));
            }
        }

        return builder.ToString();
    }
}

#pragma warning disable CA1812 // The reader creates these types.

file sealed class Throwing
{
    [JsonConverter(typeof(FormatThrowingConverter))]
    public string? Value { get; set; }
}

file sealed class FormatThrowingConverter : JsonConverter<string>
{
    public override string Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        throw new FormatException("a bug");
    }

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(value);
    }
}

file sealed class BrokenContract
{
    [JsonPropertyName("a:b")]
    public int Value { get; set; }
}

file sealed class SecondTime
{
    [JsonConverter(typeof(SecondTimeConverter))]
    public string? Value { get; set; }
}

file sealed class SecondTimeConverter : JsonConverter<string>
{
    private int _reads;

    public override string Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return ++_reads == 1 ? reader.GetString()! : throw new JsonException("failed the second time");
    }

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(value);
    }
}

#if NET
file sealed class ExclusiveMinimum
{
    [System.ComponentModel.DataAnnotations.Range(1, 10, MinimumIsExclusive = true)]
    public int Size { get; set; }
}

file sealed class ExclusiveMaximum
{
    [System.ComponentModel.DataAnnotations.Range(1, 10, MaximumIsExclusive = true)]
    public int Size { get; set; }
}
#endif
