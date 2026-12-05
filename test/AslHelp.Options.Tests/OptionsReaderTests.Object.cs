using AslHelp.Options.Errors;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using RangeAttribute = System.ComponentModel.DataAnnotations.RangeAttribute;

namespace AslHelp.Options.Tests;

public partial class OptionsReaderTests
{
    private const string FlagsBase = """{"output":"D:/players","size":64,"log":{"level":"info","path":"a.log"},"profiles":["base"],"mode":"trace","note":"from the file"}""";

    // An instance that nests past the depth of the settings is an error of its source, at the first section too deep.
    [Test]
    public void Object_ValuePastTheMaxDepthOfTheSettings_ReturnsTooDeep()
    {
        OptionsReaderSettings settings = new(new JsonSerializerOptions(OptionsReaderSettings.Default.Json) { MaxDepth = 2 });
        Tree tree = new() { Child = new() { Child = new() { Name = "c" } } };

        var errors = ((OptionsErrors)OptionsReader.Read<Tree>(settings, OptionsSource.Object(tree, "code")).UnwrapErr()).Errors;

        Assert.That(errors.Select(static error => (error.Kind, error.Path)), Is.EqualTo([(OptionsErrorKind.TooDeep, "child.child")]));
    }

    // A member the instance sets overrides the file.
    [Test]
    public void Object_SetMembers_Override()
    {
        var flags = FromObject(new Flags { Output = "//nas/share", Size = 128 });

        Assert.That((flags.Output, flags.Size), Is.EqualTo(("//nas/share", (int?)128)));
    }

    // A null member isn't set, so the file's value stays.
    [Test]
    public void Object_NullMember_KeepsTheBase()
    {
        Assert.That(FromObject(new Flags()).Size, Is.EqualTo(64));
    }

    // An empty list is set, so it replaces the list of the file.
    [Test]
    public void Object_EmptyList_ReplacesTheBase()
    {
        Assert.That(FromObject(new Flags { Profiles = [] }).Profiles, Is.Empty);
    }

    // A list with an initializer is set on every instance, so it replaces the list of the file, also when it's empty.
    [Test]
    public void Object_InitializedEmptyList_ReplacesTheBase()
    {
        var lists = OptionsReader.Read<Lists>(
            OptionsSource.Json("""{"names":["a"],"set":[1]}""", "a.jsonc"),
            OptionsSource.Object(new Lists(), "command line")).Unwrap();

        Assert.That((lists.Names, lists.Set), Is.EqualTo((new List<string>(), new HashSet<int>())));
    }

    // An empty dictionary is set and merges entry by entry, which keeps every entry of the file.
    [Test]
    public void Object_EmptyDictionary_KeepsTheEntriesOfTheBase()
    {
        var wide = OptionsReader.Read<Wide>(
            OptionsSource.Json("""{"map":{"a":1}}""", "a.jsonc"),
            OptionsSource.Object(new Wide { Map = [] }, "command line")).Unwrap();

        Assert.That(wide.Map, Is.EqualTo(new Dictionary<string, int> { ["a"] = 1 }));
    }

    // A section recurses with the same rule, so it only overrides the members it sets.
    [Test]
    public void Object_Section_Recurses()
    {
        var log = FromObject(new Flags { Log = new() { Level = Mode.Debug } }).Log!;

        Assert.That((log.Level, log.Path), Is.EqualTo(((Mode?)Mode.Debug, "a.log")));
    }

    // An enum is written by its name, so it reads back as the same member.
    [Test]
    public void Object_Choice_WrittenByName()
    {
        Assert.That(FromObject(new Flags { Mode = Mode.DebugGame }).Mode, Is.EqualTo(Mode.DebugGame));
    }

    // A member marked [JsonIgnore] is no option, and a base class without properties adds no keys.
    [Test]
    public void Object_IgnoredMemberAndBaseClass_AddNoKeys()
    {
        var flags = FromObject(new Flags { Config = "other.jsonc", Output = "x" });

        Assert.That(flags.Output, Is.EqualTo("x"));
    }

    // A required member left null in the instance is filled by the file.
    [Test]
    public void Object_RequiredNullInInstance_FilledByTheFile()
    {
        Assert.That(FromObject(new Flags()).Output, Is.EqualTo("D:/players"));
    }

    // A required member that neither source sets fails.
    [Test]
    public void Object_RequiredNowhere_Fails()
    {
        var errors = (OptionsErrors)OptionsReader.Read<Flags>(
            OptionsSource.Json("{}", "settings.jsonc"),
            OptionsSource.Object(new Flags(), "command line")).UnwrapErr();

        Assert.That(errors.Message, Is.EqualTo("settings.jsonc, command line: 'output' is required."));
    }

    // A value of the instance that breaks a rule names the instance's source.
    [Test]
    public void Object_BadValue_NamesItsOrigin()
    {
        var result = OptionsReader.Read<Flags>(
            OptionsSource.Json(FlagsBase, "settings.jsonc"),
            OptionsSource.Object(new Flags { Size = 0 }, "command line"));
        var error = ((OptionsErrors)result.UnwrapErr()).Errors.Single();

        Assert.That(
            (error.Kind, error.Path, error.Origin, error.Line),
            Is.EqualTo((OptionsErrorKind.OutOfRange, "size", "command line", (int?)null)));
    }

    // The set value of a member that can't be null can't be told from its default, so its type is refused.
    [Test]
    public void Object_NonNullableValueMember_Throws()
    {
        Assert.That(
            () => OptionsReader.Read<Tool>(
                OptionsSource.Json("""{"output":"x"}""", "a"),
                OptionsSource.Object(new Tool { Output = "y" }, "command line")),
            Throws.InvalidOperationException.With.Message.EqualTo("Tool.Sinks: declare it nullable to read it from an object, because its default can't be told from a set value."));
    }

    // An instance of another type than the read binds is refused.
    [Test]
    public void Object_WrongType_Throws()
    {
        Assert.That(() => OptionsReader.Read<Flags>(OptionsSource.Object(new Log(), "command line")), Throws.ArgumentException);
    }

    // A member with an initializer is set on every instance, so it always wins.
    [Test]
    public void Object_Initializer_AlwaysWins()
    {
        Assert.That(FromObject(new Flags()).Note, Is.EqualTo("from the initializer"));
    }

    // A number without a JSON form is an error of the instance's source, not an exception.
    [TestCase(double.NaN, "NaN")]
    [TestCase(double.PositiveInfinity, "Infinity")]
    [TestCase(double.NegativeInfinity, "-Infinity")]
    public void Object_NumberWithoutJsonForm_IsOutOfRange(double ratio, string text)
    {
        var errors = ReadWide(new Wide { Ratio = ratio, Single = (float)ratio }).Errors;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(errors.Select(static error => (error.Kind, error.Path, error.Origin)), Is.EqualTo(
            [
                (OptionsErrorKind.OutOfRange, "ratio", "command line"),
                (OptionsErrorKind.OutOfRange, "single", "command line"),
            ]));
            Assert.That(errors[0].Message, Does.EndWith($", not {text}."));
        }
    }

    // An untyped value without a JSON form is an error too.
    [Test]
    public void Object_UntypedValueWithoutJsonForm_IsInvalidValue()
    {
        Assert.That(
            ReadWide(new Wide { Any = double.NaN }).Errors.Select(static error => (error.Kind, error.Path)),
            Is.EqualTo([(OptionsErrorKind.InvalidValue, "any")]));
    }

    // A set with no items is set, so it replaces the set of the file.
    [Test]
    public void Object_EmptySet_ReplacesTheBase()
    {
        var wide = OptionsReader.Read<Wide>(
            OptionsSource.Json("""{"tags":["a"]}""", "a.jsonc"),
            OptionsSource.Object(new Wide { Tags = [] }, "command line")).Unwrap();

        Assert.That(wide.Tags, Is.Empty);
    }

    // A struct collection at its default doesn't have items to enumerate, so it isn't set and the value of the file stays.
    [Test]
    public void Object_DefaultStructCollection_KeepsTheBase()
    {
        var wide = OptionsReader.Read<Wide>(
            OptionsSource.Json("""{"numbers":[1]}""", "a.jsonc"),
            OptionsSource.Object(new Wide { Numbers = default(ImmutableArray<int>) }, "command line")).Unwrap();

        Assert.That(wide.Numbers?.Length, Is.EqualTo(1));
    }

    // An empty struct collection is set, so it replaces the list of the file.
    [Test]
    public void Object_EmptyStructCollection_ReplacesTheBase()
    {
        var wide = OptionsReader.Read<Wide>(
            OptionsSource.Json("""{"numbers":[1]}""", "a.jsonc"),
            OptionsSource.Object(new Wide { Numbers = ImmutableArray<int>.Empty }, "command line")).Unwrap();

        Assert.That(wide.Numbers?.Length, Is.Zero);
    }

    // Flag bits without a name are written as a number, which is an error when the settings don't take numbers.
    [Test]
    public void Object_FlagsWithUnnamedBitsWithoutNumbers_IsAnError()
    {
        var error = ((OptionsErrors)OptionsReader.Read<Wide>(
            new OptionsReaderSettings { AllowChoiceNumbers = false },
            OptionsSource.Json("{}", "a.jsonc"),
            OptionsSource.Object(new Wide { Sinks = (Sinks)8 | Sinks.File }, "command line")).UnwrapErr()).Errors.Single();

        Assert.That((error.Kind, error.Path), Is.EqualTo((OptionsErrorKind.TypeMismatch, "sinks[1]")));
    }

    // A string with half a surrogate pair is the same error as in a document.
    [Test]
    public void Object_UnpairedSurrogate_IsSyntax()
    {
        var errors = ReadWide(new Wide { Name = "a\ud800", Map = new() { ["\udc00"] = 1 } }).Errors;

        Assert.That(
            errors.Select(static error => (error.Kind, error.Path)),
            Is.EqualTo([(OptionsErrorKind.Syntax, "name"), (OptionsErrorKind.Syntax, "map")]));
    }

    // A getter-only list that starts with items on a new instance can't have them told apart from set items.
    [Test]
    public void Object_GetterOnlyList_Throws()
    {
        Assert.That(
            () => OptionsReader.Read<GetterList>(OptionsSource.Object(new GetterList(), "command line")),
            Throws.InvalidOperationException.With.Message.EqualTo("GetterList.Items: give it a setter to read it from an object, because the items it starts with can't be told from set items."));
    }

    // A getter-only list that is empty on a new instance takes the items of the instance.
    [Test]
    public void Object_EmptyGetterOnlyList_TakesTheItems()
    {
        var instance = new GetterEmptyList();
        instance.Items.AddRange([1, 2]);

        Assert.That(OptionsReader.Read<GetterEmptyList>(OptionsSource.Object(instance, "command line")).Unwrap().Items, Is.EqualTo([1, 2]));
    }

    // The largest double has a JSON form, also on .NET Framework, where a shorter text of it is past the range.
    [Test]
    public void Object_LargestNumbers_Read()
    {
        var wide = OptionsReader.Read<Wide>(
            OptionsSource.Object(new Wide { Ratio = double.MaxValue, Single = float.MinValue }, "command line")).Unwrap();

        Assert.That((wide.Ratio, wide.Single), Is.EqualTo(((double?)double.MaxValue, (float?)float.MinValue)));
    }

    // Half of a surrogate pair in an untyped value, an element, a node or a character is the same error as in a string.
    [Test]
    public void Object_UnpairedSurrogateInAnUntypedValue_IsSyntax()
    {
        using var document = JsonDocument.Parse("\"\\ud800\"");

        var errors = ReadWide(new Wide
        {
            Any = "a\ud800",
            Element = document.RootElement,
            Node = new() { ["a"] = "\udc00" },
            Letter = '\ud800',
        }).Errors;

        Assert.That(
            errors.Select(static error => (error.Kind, error.Path)),
            Is.EqualTo(
            [
                (OptionsErrorKind.Syntax, "any"),
                (OptionsErrorKind.Syntax, "element"),
                (OptionsErrorKind.Syntax, "node"),
                (OptionsErrorKind.Syntax, "letter"),
            ]));
    }

    // A value that nests too deep or contains itself is too deep, and a value System.Text.Json can't write is invalid.
    [Test]
    public void Object_ValueTooDeepOrWithoutJsonForm_IsAnError()
    {
        object deep = 1;

        for (int i = 0; i < 100; i++)
        {
            deep = new object[] { deep };
        }

        List<object> cycle = [];
        cycle.Add(cycle);

        WideList self = [];
        self.Add(self);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                ReadWide(new Wide { Any = deep }).Errors.Select(static error => (error.Kind, error.Path)),
                Is.EqualTo([(OptionsErrorKind.TooDeep, "any")]));
            Assert.That(
                ReadWide(new Wide { Any = cycle }).Errors.Select(static error => (error.Kind, error.Path)),
                Is.EqualTo([(OptionsErrorKind.TooDeep, "any")]));
            Assert.That(ReadWide(new Wide { Self = self }).Errors.Select(static error => error.Kind), Is.EqualTo([OptionsErrorKind.TooDeep]));
            Assert.That(
                ReadWide(new Wide { Any = typeof(int) }).Errors.Select(static error => (error.Kind, error.Path)),
                Is.EqualTo([(OptionsErrorKind.InvalidValue, "any")]));
            Assert.That(
                ReadWide(new Wide { Any = static () => { } }).Errors.Select(static error => (error.Kind, error.Path)),
                Is.EqualTo([(OptionsErrorKind.InvalidValue, "any")]));
        }
    }

    private static OptionsErrors ReadWide(Wide instance)
    {
        return (OptionsErrors)OptionsReader.Read<Wide>(
            OptionsSource.Json("{}", "a.jsonc"),
            OptionsSource.Object(instance, "command line")).UnwrapErr();
    }

    private static Flags FromObject(Flags instance)
    {
        return OptionsReader.Read<Flags>(OptionsSource.Json(FlagsBase, "settings.jsonc"), OptionsSource.Object(instance, "command line")).Unwrap();
    }
}

#pragma warning disable CA1812 // The reader creates these types.

// Stands for the settings base class of a command-line library, which has no properties.
internal abstract class CommandSettingsStandIn
{
    public virtual bool Validate()
    {
        return true;
    }
}

internal sealed class Flags : CommandSettingsStandIn
{
    [JsonIgnore]
    public string? Config { get; set; }

    [JsonRequired]
    public string? Output { get; set; }

    [Range(1, 4096)]
    public int? Size { get; set; }

    public FlagsLog? Log { get; set; }

    public List<string>? Profiles { get; set; }

    public Mode? Mode { get; set; }

    public string? Note { get; set; } = "from the initializer";
}

internal sealed class FlagsLog
{
    public Mode? Level { get; set; }

    public string? Path { get; set; }
}

internal sealed class Wide
{
    public double? Ratio { get; set; }

    public float? Single { get; set; }

    public object? Any { get; set; }

    public ImmutableArray<int>? Numbers { get; set; }

    public HashSet<string>? Tags { get; set; }

    public Sinks? Sinks { get; set; }

    public string? Name { get; set; }

    public Dictionary<string, int>? Map { get; set; }

    public JsonElement? Element { get; set; }

    public JsonObject? Node { get; set; }

    public char? Letter { get; set; }

    public WideList? Self { get; set; }
}

internal sealed class WideList : List<WideList>;

internal sealed class GetterList
{
    public List<int> Items { get; } = [1];
}

internal sealed class GetterEmptyList
{
    public List<int> Items { get; } = [];
}
