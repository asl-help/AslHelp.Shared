using AslHelp.Options.Errors;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace AslHelp.Options.Tests;

public partial class OptionsReaderTests
{
    // A later source overrides a value of an earlier one.
    [Test]
    public void Layers_OverrideScalar_Wins()
    {
        Assert.That(Layered<Tool>("""{"output":"D:/players"}""", """{"output":"//nas/share"}""").Unwrap().Output, Is.EqualTo("//nas/share"));
    }

    // A source with a syntax error doesn't hide the problems of the others. What the broken source may set can't be
    // called missing, so no member is.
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

    // A blank string or a null of [Required] in the base passes, because a value that a later source replaces isn't checked.
    [TestCase("""{"title":" "}""")]
    [TestCase("""{"title":null}""")]
    public void Layers_RequiredStringReplaced_Passes(string baseJson)
    {
        Assert.That(Layered<Ruled>(baseJson, """{"title":"x"}""").Unwrap().Title, Is.EqualTo("x"));
    }

    // A section merges member by member.
    [Test]
    public void Layers_Section_MergesByMember()
    {
        var log = Layered<Tool>("""{"output":"x","log":{"level":"info","path":"a"}}""", """{"log":{"level":"debug"}}""").Unwrap().Log;

        Assert.That((log.Level, log.Path), Is.EqualTo(((Mode?)Mode.Debug, "a")));
    }

    // A list is 1 value, which a later source replaces whole.
    [Test]
    public void Layers_List_IsReplaced()
    {
        Assert.That(Layered<Tool>("""{"output":"x","profiles":["a","b"]}""", """{"profiles":["c"]}""").Unwrap().Profiles, Is.EqualTo(["c"]));
    }

    // A dictionary merges entry by entry, and the members of 1 entry merge too.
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

    // A key an override leaves out keeps the value of the base.
    [Test]
    public void Layers_Absent_KeepsTheBase()
    {
        var tool = Layered<Tool>("""{"output":"x","size":5}""", "{}").Unwrap();

        Assert.That((tool.Output, tool.Size), Is.EqualTo(("x", (int?)5)));
    }

    // Null is a value, so it replaces the base value.
    [Test]
    public void Layers_Null_ReplacesANullableValue()
    {
        Assert.That(Layered<Tool>("""{"output":"x","size":5}""", """{"size":null}""").Unwrap().Size, Is.Null);
    }

    // Null for a member that can't be null names the source it's in.
    [Test]
    public void Layers_Null_IntoNonNullable_NamesTheOverride()
    {
        var error = ((OptionsErrors)OptionsReader.Read<Tool>(
            OptionsSource.Json("""{"output":"x"}""", "settings.jsonc"),
            OptionsSource.Json("""{"output":null}""", "command line")).UnwrapErr()).Errors.Single();

        Assert.That((error.Kind, error.Path, error.Origin), Is.EqualTo((OptionsErrorKind.NullNotAllowed, "output", "command line")));
    }

    // A required member that only an override sets is set.
    [Test]
    public void Layers_RequiredOnlyInOverride_Passes()
    {
        Assert.That(Layered<Tool>("{}", """{"output":"x"}""").Unwrap().Output, Is.EqualTo("x"));
    }

    // A required member that no source sets names every source, without a position.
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

    // [RequiredWhen] reads the decider from the merged result.
    [Test]
    public void Layers_RequiredWhen_ReadsTheMergedSibling()
    {
        var errors = (OptionsErrors)Layered<Widget>("""{"size":1,"output":{"kind":"console"}}""", """{"output":{"kind":"file"}}""").UnwrapErr();

        Assert.That(errors.Errors.Select(static error => (error.Kind, error.Path)), Is.EqualTo([(OptionsErrorKind.MissingRequired, "output.path")]));
    }

    // [RequiredAnyOf] is satisfied by a member of another source.
    [Test]
    public void Layers_AnyOf_SatisfiedAcrossSources()
    {
        var named = Layered<Tool>("""{"output":"x","named":{"a":{"version":"1"}}}""", """{"named":{"a":{"memorySize":2}}}""").Unwrap().Named;

        Assert.That(named["a"].MemorySize, Is.EqualTo(2));
    }

    // A broken value that an override replaces isn't checked, so the read takes the value of the override.
    [Test]
    public void Layers_BadValueInBase_ReplacedByOverride_IsNotChecked()
    {
        var tool = OptionsReader.Read<Tool>(
            OptionsSource.Json("{\"output\":\"x\",\n\"size\":\"big\"}", "settings.jsonc"),
            OptionsSource.Json("""{"size":5}""", "command line")).Unwrap();

        Assert.That(tool.Size, Is.EqualTo(5));
    }

    // Neither occurrence of a key twice in the base is checked when an override sets the key.
    [Test]
    public void Layers_RepeatedKeyInBase_ReplacedByOverride_NoneIsChecked()
    {
        Assert.That(Layered<Tool>("""{"output":"x","size":"x","size":"y"}""", """{"size":5}""").Unwrap().Size, Is.EqualTo(5));
    }

    // Every occurrence of a key twice in the source that wins is checked, with the origin of that source.
    [Test]
    public void Layers_RepeatedKeyInOverride_EveryOccurrenceIsChecked()
    {
        var error = ((OptionsErrors)Layered<Tool>("""{"output":"x","size":1}""", """{"size":"x","size":5}""").UnwrapErr()).Errors.Single();

        Assert.That((error.Kind, error.Path, error.Origin), Is.EqualTo((OptionsErrorKind.InvalidNumber, "size", "source1")));
    }

    // A list with a bad item isn't checked when an override replaces the list.
    [Test]
    public void Layers_ReplacedList_IsNotChecked()
    {
        Assert.That(Layered<Tool>("""{"output":"x","profiles":["a",1]}""", """{"profiles":["b"]}""").Unwrap().Profiles, Is.EqualTo(["b"]));
    }

    // A dictionary entry with a bad value isn't checked when an override sets that entry, while the other entries merge.
    [Test]
    public void Layers_ReplacedDictionaryEntry_IsNotChecked()
    {
        var counts = Layered<Lists>("""{"counts":{"a":"x","b":1}}""", """{"counts":{"a":2}}""").Unwrap().Counts;

        Assert.That((counts["a"], counts["b"]), Is.EqualTo(((int?)2, (int?)1)));
    }

    // A section merges, so a bad member of the base that the override doesn't set stays an error.
    [Test]
    public void Layers_MergedSection_UnreplacedMemberIsStillChecked()
    {
        var result = Layered<Tool>("""{"output":"x","log":{"level":"verbose","path":1}}""", """{"log":{"level":"debug"}}""");

        Assert.That(
            ((OptionsErrors)result.UnwrapErr()).Errors.Select(static error => (error.Kind, error.Path, error.Origin)),
            Is.EqualTo([(OptionsErrorKind.TypeMismatch, "log.path", "source0")]));
    }

    // A section with a bad member isn't checked when an override sets the member to null.
    [Test]
    public void Layers_SectionBeforeANull_IsNotChecked()
    {
        Assert.That(Layered<Tree>("""{"child":{"name":1}}""", """{"child":null}""").Unwrap().Child, Is.Null);
    }

    // A section that an override writes twice checks its 1st occurrence without the rules about presence.
    [Test]
    public void Layers_RepeatedSectionInOverride_ReplacedOccurrenceSkipsPresenceRules()
    {
        var output = Layered<Widget>("""{"size":1,"output":{"path":"p"}}""", """{"output":{"kind":"file"},"output":{"kind":"file"}}""")
            .Unwrap().Output;

        Assert.That((output.Kind, output.Path), Is.EqualTo((OutputKind.File, "p")));
    }

    // Key errors of a base stay when an override sets the key, because the reader only skips the check of the value.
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

    // A value of a source without text names its source and has no position.
    [Test]
    public void Layers_BadValueInOverride_NamesTheOverride()
    {
        var error = ((OptionsErrors)OptionsReader.Read<Tool>(
            OptionsSource.Json("""{"output":"x"}""", "settings.jsonc"),
            OptionsSource.Text([new("size", "0")], "command line")).UnwrapErr()).Errors.Single();

        Assert.That((error.Kind, error.Origin, error.Line), Is.EqualTo((OptionsErrorKind.OutOfRange, "command line", (int?)null)));
    }

    // Unknown keys are reported per source.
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

    // The same key in 2 sources takes the value of the override, also when the settings refuse repeated keys.
    [Test]
    public void Layers_SameKeyIn2Sources_IsNotADuplicate()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Layered<Tool>("""{"output":"a"}""", """{"output":"b"}""").Unwrap().Output, Is.EqualTo("b"));
            Assert.That(Layered<Tool>(OptionsProfiles.Strict.Settings, """{"Output":"a"}""", """{"Output":"b"}""").Unwrap().Output, Is.EqualTo("b"));
        }
    }

    // A key twice in 1 source takes the last value.
    [Test]
    public void Layers_KeyTwiceIn1Source_TakesTheLast()
    {
        Assert.That(Layered<Tool>("""{"output":"a"}""", """{"output":"b","output":"c"}""").Unwrap().Output, Is.EqualTo("c"));
    }

    // A key twice in 1 source is a duplicate with the origin of that source when the settings refuse repeated keys.
    [Test]
    public void Layers_KeyTwiceIn1Source_Refused_IsADuplicate()
    {
        var result = Layered<Tool>(OptionsProfiles.Strict.Settings, """{"Output":"a"}""", """{"Output":"b","Output":"c"}""");
        var error = ((OptionsErrors)result.UnwrapErr()).Errors.Single();

        Assert.That((error.Kind, error.Path, error.Origin), Is.EqualTo((OptionsErrorKind.DuplicateKey, "Output", "source1")));
    }

    // A section spelled out in 1 source and set through colon keys in another merges.
    [Test]
    public void Layers_SpelledInBase_ColonInOverride_IsNoConflict()
    {
        var log = Layered<Tool>("""{"output":"x","log":{"level":"info","path":"a"}}""", """{"log:level":"debug"}""").Unwrap().Log;

        Assert.That((log.Level, log.Path), Is.EqualTo(((Mode?)Mode.Debug, "a")));
    }

    // A section set to null in an override and set again in a later one starts over from the later one.
    [Test]
    public void Layers_SectionNullThenSet_StartsOver()
    {
        var output = Layered<Widget>(
            """{"size":1,"output":{"kind":"file","path":"p"}}""",
            """{"output":null}""",
            """{"output:kind":"console"}""").Unwrap().Output;

        Assert.That((output.Kind, output.Path), Is.EqualTo((OutputKind.Console, (string?)null)));
    }

    // The errors come in source order, each source in document order.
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

    // With 3 sources, the last one wins.
    [Test]
    public void Layers_Three_LastWins()
    {
        Assert.That(Layered<Tool>("""{"output":"a"}""", """{"output":"b"}""", """{"output":"c"}""").Unwrap().Output, Is.EqualTo("c"));
    }

    // 1 source reads exactly like the plain read, for every document of the corpus.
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

    // A null base or list of overrides throws for that argument, and a null override throws for the list, as a null
    // item does in the BCL.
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
