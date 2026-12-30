using AslHelp.Options.Errors;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace AslHelp.Options.Tests;

public partial class OptionsReaderTests
{
    [Test]
    public void Layers_OverrideScalar_Wins()
    {
        Assert.That(Layered<Tool>("""{"output":"D:/players"}""", """{"output":"//nas/share"}""").Unwrap().Output, Is.EqualTo("//nas/share"));
    }

    // A source with a syntax error could set any option, so no option counts as missing.
    [Test]
    public void Layers_SyntaxErrorInOneSource_OthersAreStillChecked()
    {
        var errors = (OptionsErrors)Layered<Tool>("""{"size":""", """{"size":"x","zz":1}""").UnwrapErr();

        Assert.That(errors.Errors.Select(static error => (error.Kind, error.Path)), Is.EqualTo(
        [
            (OptionsErrorKind.Syntax, ""),
            (OptionsErrorKind.InvalidNumber, "size"),
            (OptionsErrorKind.UnknownKey, "zz"),
        ]));
    }

    // A later source replaces the value, so the rule only checks the new value.
    [TestCase("""{"title":" "}""")]
    [TestCase("""{"title":null}""")]
    public void Layers_RequiredStringReplaced_Passes(string baseJson)
    {
        Assert.That(Layered<Ruled>(baseJson, """{"title":"x"}""").Unwrap().Title, Is.EqualTo("x"));
    }

    [Test]
    public void Layers_Section_MergesByMember()
    {
        var log = Layered<Tool>("""{"output":"x","log":{"level":"info","path":"a"}}""", """{"log":{"level":"debug"}}""").Unwrap().Log;

        Assert.That((log.Level, log.Path), Is.EqualTo(((Mode?)Mode.Debug, "a")));
    }

    [Test]
    public void Layers_List_IsReplaced()
    {
        Assert.That(Layered<Tool>("""{"output":"x","profiles":["a","b"]}""", """{"profiles":["c"]}""").Unwrap().Profiles, Is.EqualTo(["c"]));
    }

    // The members of an entry merge too.
    [Test]
    public void Layers_Dictionary_MergesByEntry()
    {
        var named = Layered<Tool>(
            """{"output":"x","named":{"a":{"version":"1","memorySize":1},"b":{"version":"2","memorySize":2}}}""",
            """{"named":{"b":{"memorySize":3},"c":{"version":"4","memorySize":4}}}""").Unwrap().Named;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(named.Keys.OrderBy(static key => key, StringComparer.Ordinal), Is.EqualTo(["a", "b", "c"]));
            Assert.That((named["b"].Version, named["b"].MemorySize), Is.EqualTo(("2", (int?)3)));
        }
    }

    [Test]
    public void Layers_Absent_KeepsTheBase()
    {
        var tool = Layered<Tool>("""{"output":"x","size":5}""", "{}").Unwrap();

        Assert.That((tool.Output, tool.Size), Is.EqualTo(("x", (int?)5)));
    }

    // `null` is a value, so it replaces the value of the base.
    [Test]
    public void Layers_Null_ReplacesANullableValue()
    {
        Assert.That(Layered<Tool>("""{"output":"x","size":5}""", """{"size":null}""").Unwrap().Size, Is.Null);
    }

    [Test]
    public void Layers_Null_IntoNonNullable_NamesTheOverride()
    {
        var error = ((OptionsErrors)OptionsReader.Read<Tool>(
            OptionsSource.Json("""{"output":"x"}""", "settings.jsonc"),
            OptionsSource.Json("""{"output":null}""", "command line")).UnwrapErr()).Errors.Single();

        Assert.That((error.Kind, error.Path, error.Origin), Is.EqualTo((OptionsErrorKind.NullNotAllowed, "output", "command line")));
    }

    [Test]
    public void Layers_RequiredOnlyInOverride_Passes()
    {
        Assert.That(Layered<Tool>("{}", """{"output":"x"}""").Unwrap().Output, Is.EqualTo("x"));
    }

    // The error names every source and doesn't have a position.
    [Test]
    public void Layers_RequiredNowhere_NamesEverySource()
    {
        var errors = (OptionsErrors)OptionsReader.Read<Tool>(
            OptionsSource.Json("{}", "settings.jsonc"),
            OptionsSource.Json("{}", "command line")).UnwrapErr();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(errors.Message, Is.EqualTo("settings.jsonc, command line: 'output' is required."));
            Assert.That(errors.Errors[0].Line, Is.Null);
        }
    }

    [Test]
    public void Layers_RequiredWhen_ReadsTheMergedSibling()
    {
        var errors = (OptionsErrors)Layered<Widget>("""{"size":1,"output":{"kind":"console"}}""", """{"output":{"kind":"file"}}""").UnwrapErr();

        Assert.That(errors.Errors.Select(static error => (error.Kind, error.Path)), Is.EqualTo([(OptionsErrorKind.MissingRequired, "output.path")]));
    }

    [Test]
    public void Layers_AnyOf_SatisfiedAcrossSources()
    {
        var named = Layered<Tool>("""{"output":"x","named":{"a":{"version":"1"}}}""", """{"named":{"a":{"memorySize":2}}}""").Unwrap().Named;

        Assert.That(named["a"].MemorySize, Is.EqualTo(2));
    }

    [Test]
    public void Layers_BadValueInBase_ReplacedByOverride_IsNotChecked()
    {
        var tool = OptionsReader.Read<Tool>(
            OptionsSource.Json("{\"output\":\"x\",\n\"size\":\"big\"}", "settings.jsonc"),
            OptionsSource.Json("""{"size":5}""", "command line")).Unwrap();

        Assert.That(tool.Size, Is.EqualTo(5));
    }

    [Test]
    public void Layers_RepeatedKeyInBase_ReplacedByOverride_NoneIsChecked()
    {
        Assert.That(Layered<Tool>("""{"output":"x","size":"x","size":"y"}""", """{"size":5}""").Unwrap().Size, Is.EqualTo(5));
    }

    [Test]
    public void Layers_RepeatedKeyInOverride_EveryOccurrenceIsChecked()
    {
        var error = ((OptionsErrors)Layered<Tool>("""{"output":"x","size":1}""", """{"size":"x","size":5}""").UnwrapErr()).Errors.Single();

        Assert.That((error.Kind, error.Path, error.Origin), Is.EqualTo((OptionsErrorKind.InvalidNumber, "size", "source1")));
    }

    [Test]
    public void Layers_ReplacedList_IsNotChecked()
    {
        Assert.That(Layered<Tool>("""{"output":"x","profiles":["a",1]}""", """{"profiles":["b"]}""").Unwrap().Profiles, Is.EqualTo(["b"]));
    }

    [Test]
    public void Layers_ReplacedDictionaryEntry_IsNotChecked()
    {
        var counts = Layered<Lists>("""{"counts":{"a":"x","b":1}}""", """{"counts":{"a":2}}""").Unwrap().Counts;

        Assert.That((counts["a"], counts["b"]), Is.EqualTo(((int?)2, (int?)1)));
    }

    // The override doesn't set the member, so its value in the base is still checked.
    [Test]
    public void Layers_MergedSection_UnreplacedMemberIsStillChecked()
    {
        var result = Layered<Tool>("""{"output":"x","log":{"level":"verbose","path":1}}""", """{"log":{"level":"debug"}}""");

        Assert.That(
            ((OptionsErrors)result.UnwrapErr()).Errors.Select(static error => (error.Kind, error.Path, error.Origin)),
            Is.EqualTo([(OptionsErrorKind.TypeMismatch, "log.path", "source0")]));
    }

    [Test]
    public void Layers_SectionBeforeANull_IsNotChecked()
    {
        Assert.That(Layered<Tree>("""{"child":{"name":1}}""", """{"child":null}""").Unwrap().Child, Is.Null);
    }

    // With several sources, a replaced occurrence doesn't need its required members, because another source can set them.
    [Test]
    public void Layers_RepeatedSectionInOverride_ReplacedOccurrenceSkipsPresenceRules()
    {
        var output = Layered<Widget>("""{"size":1,"output":{"path":"p"}}""", """{"output":{"kind":"file"},"output":{"kind":"file"}}""")
            .Unwrap().Output;

        Assert.That((output.Kind, output.Path), Is.EqualTo((OutputKind.File, "p")));
    }

    // An override only replaces a value, so an error in a key of the base stays.
    [Test]
    public void Layers_KeyErrorsOfABase_StayWhenTheOverrideSetsTheKey()
    {
        var settings = OptionsProfiles.Strict.Settings;
        var keyErrors = ((OptionsErrors)Layered<Tool>(settings, """{"Output":"x","zz":1,"Size":1,"Size":2}""", """{"Size":5,"zz":2}""").UnwrapErr())
            .Errors;
        var syntaxError = ((OptionsErrors)Layered<Tool>("""{"output":""", """{"output":"y"}""").UnwrapErr()).Errors.Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                keyErrors.Select(static error => (error.Kind, error.Path, error.Origin)),
                Is.EqualTo(
                [
                    (OptionsErrorKind.UnknownKey, "zz", "source0"),
                    (OptionsErrorKind.DuplicateKey, "Size", "source0"),
                    (OptionsErrorKind.UnknownKey, "zz", "source1"),
                ]));
            Assert.That((syntaxError.Kind, syntaxError.Origin), Is.EqualTo((OptionsErrorKind.Syntax, "source0")));
        }
    }

    [Test]
    public void Layers_BadValueInOverride_NamesTheOverride()
    {
        var error = ((OptionsErrors)OptionsReader.Read<Tool>(
            OptionsSource.Json("""{"output":"x"}""", "settings.jsonc"),
            OptionsSource.Text([new("size", "0")], "command line")).UnwrapErr()).Errors.Single();

        Assert.That((error.Kind, error.Origin, error.Line), Is.EqualTo((OptionsErrorKind.OutOfRange, "command line", (int?)null)));
    }

    [Test]
    public void Layers_UnknownKey_PerSource()
    {
        var errors = (OptionsErrors)OptionsReader.Read<Tool>(
            OptionsSource.Json("""{"output":"x","sise":1}""", "settings.jsonc"),
            OptionsSource.Json("""{"zz":1}""", "command line")).UnwrapErr();

        Assert.That(
            errors.Errors.Select(static error => (error.Path, error.Origin)),
            Is.EqualTo([("sise", "settings.jsonc"), ("zz", "command line")]));
    }

    [Test]
    public void Layers_SameKeyIn2Sources_IsNotADuplicate()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Layered<Tool>("""{"output":"a"}""", """{"output":"b"}""").Unwrap().Output, Is.EqualTo("b"));
            Assert.That(Layered<Tool>(OptionsProfiles.Strict.Settings, """{"Output":"a"}""", """{"Output":"b"}""").Unwrap().Output, Is.EqualTo("b"));
        }
    }

    [Test]
    public void Layers_KeyTwiceIn1Source_TakesTheLast()
    {
        Assert.That(Layered<Tool>("""{"output":"a"}""", """{"output":"b","output":"c"}""").Unwrap().Output, Is.EqualTo("c"));
    }

    [Test]
    public void Layers_KeyTwiceIn1Source_Refused_IsADuplicate()
    {
        var result = Layered<Tool>(OptionsProfiles.Strict.Settings, """{"Output":"a"}""", """{"Output":"b","Output":"c"}""");
        var error = ((OptionsErrors)result.UnwrapErr()).Errors.Single();

        Assert.That((error.Kind, error.Path, error.Origin), Is.EqualTo((OptionsErrorKind.DuplicateKey, "Output", "source1")));
    }

    // A section and its colon keys only conflict in the same source.
    [Test]
    public void Layers_SpelledInBase_ColonInOverride_IsNoConflict()
    {
        var log = Layered<Tool>("""{"output":"x","log":{"level":"info","path":"a"}}""", """{"log:level":"debug"}""").Unwrap().Log;

        Assert.That((log.Level, log.Path), Is.EqualTo(((Mode?)Mode.Debug, "a")));
    }

    // A `null` replaces the section, so the values before it are gone.
    [Test]
    public void Layers_SectionNullThenSet_StartsOver()
    {
        var output = Layered<Widget>(
            """{"size":1,"output":{"kind":"file","path":"p"}}""",
            """{"output":null}""",
            """{"output:kind":"console"}""").Unwrap().Output;

        Assert.That((output.Kind, output.Path), Is.EqualTo((OutputKind.Console, (string?)null)));
    }

    // The errors have the order of the sources, then the order of each document.
    [Test]
    public void Layers_ErrorsOfAllSources_InSourceOrder()
    {
        var errors = (OptionsErrors)OptionsReader.Read<Tool>(
            OptionsSource.Json("""{"output":"x","a":1,"size":"x"}""", "first"),
            OptionsSource.Json("""{"b":1,"mode":"verbose"}""", "second")).UnwrapErr();

        Assert.That(
            errors.Errors.Select(static error => (error.Origin, error.Path)),
            Is.EqualTo([("first", "a"), ("first", "size"), ("second", "b"), ("second", "mode")]));
    }

    [Test]
    public void Layers_Three_LastWins()
    {
        Assert.That(Layered<Tool>("""{"output":"a"}""", """{"output":"b"}""", """{"output":"c"}""").Unwrap().Output, Is.EqualTo("c"));
    }

    [Test]
    public void Layers_OneSource_EqualsThePlainRead()
    {
        foreach (var @case in OptionsCases.All)
        {
            var (_, plain) = TypedReader.Read(@case.Type, @case.Json);
            var layered = typeof(OptionsReader).GetMethods()
                .Single(static method => method.Name == nameof(OptionsReader.Read)
                    && method.IsGenericMethodDefinition
                    && method.GetParameters()[0].ParameterType == typeof(OptionsSource))
                .MakeGenericMethod(@case.Type)
                .Invoke(null, [OptionsSource.Json(@case.Json, "case.jsonc"), Array.Empty<OptionsSource>()])!;

            var error = (OptionsErrors?)layered.GetType().GetProperty("Error")!.GetValue(layered);

            Assert.That(error?.Message, Is.EqualTo(plain?.Message), @case.Name);
        }
    }

    // A `null` override throws for the list, as a `null` item does in the BCL.
    [Test]
    public void Layers_NullSources_Throw()
    {
        var file = OptionsSource.Json("{}", "a");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => OptionsReader.Read<Tool>(null!), Throws.ArgumentNullException.With.Property("ParamName").EqualTo("source"));
            Assert.That(
                () => OptionsReader.Read<Tool>(file, overrides: null!),
                Throws.ArgumentNullException.With.Property("ParamName").EqualTo("overrides"));
            Assert.That(() => OptionsReader.Read<Tool>(file, file, null!), Throws.ArgumentException.With.Property("ParamName").EqualTo("overrides"));
        }
    }

    private static Result<T> Layered<T>(params string[] documents)
    {
        return Layered<T>(OptionsReaderSettings.Default, documents);
    }

    private static Result<T> Layered<T>(OptionsReaderSettings settings, params string[] documents)
    {
        var sources = documents.Select(static (json, i) => OptionsSource.Json(json, $"source{i}")).ToArray();
        return OptionsReader.Read<T>(settings, sources[0], [.. sources.Skip(1)]);
    }
}
