using AslHelp.Options.Errors;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text;
using System.Text.Json.Serialization;

namespace AslHelp.Options.Tests;

[TestFixture]
public class OptionsReaderCheckTests
{
    // The check runs on the bound value, which the read returns when the check doesn't find a problem.
    [Test]
    public void Read_CheckPasses_ReturnsTheCheckedValue()
    {
        Checked? checkedValue = null;

        var value = OptionsReader.Read<Checked>(
            OptionsReaderSettings.Default,
            bound =>
            {
                checkedValue = bound;
                return [];
            },
            OptionsSource.Json("""{"size":2}""", "a.jsonc")).Unwrap();

        Assert.That((checkedValue, value.Size), Is.EqualTo((value, (int?)2)));
    }

    // An error of the check points at the value of its path in a file.
    [Test]
    public void Read_CheckFailsForAValueOfAFile_PlacesTheErrorAtTheValue()
    {
        var error = SingleError(Checked.Read(OptionsSource.Json("{\n  \"name\": \"a\",\n  \"size\": 3\n}", "a.jsonc")));

        Assert.That(
            (error.Kind, error.Path, error.Message, error.Origin, error.Line, error.Column),
            Is.EqualTo((OptionsErrorKind.InvalidValue, "size", "'size' must be even.", "a.jsonc", (int?)3, (int?)11)));
    }

    // A path into a list points at the value inside the item.
    [Test]
    public void Read_CheckFailsForAnItem_PlacesTheErrorAtTheItem()
    {
        var error = SingleError(Checked.Read(OptionsSource.Json("""{"size":2,"targets":[{"size":2},{"size":3}]}""", "a.jsonc")));

        Assert.That((error.Path, error.Line, error.Column), Is.EqualTo(("targets[1].size", (int?)1, (int?)41)));
    }

    // A value set through a colon key is placed at the value of that key.
    [Test]
    public void Read_CheckFailsForAColonKey_PlacesTheErrorAtItsValue()
    {
        var error = SingleError(Checked.Read(OptionsSource.Json("""{"size":2,"output:path":"/tmp"}""", "a.jsonc")));

        Assert.That((error.Path, error.Line, error.Column), Is.EqualTo(("output.path", (int?)1, (int?)25)));
    }

    // The source that sets the value last is the one the error points at.
    [Test]
    public void Read_ValueReplacedByALaterFile_PlacesTheErrorInTheLaterFile()
    {
        var error = SingleError(Checked.Read(
            OptionsSource.Json("""{"size":3}""", "a.jsonc"),
            OptionsSource.Json("{\n  \"size\": 5\n}", "b.jsonc")));

        Assert.That((error.Origin, error.Line, error.Column), Is.EqualTo(("b.jsonc", (int?)2, (int?)11)));
    }

    // A text source doesn't have positions, so the error only has the origin of the text source.
    [Test]
    public void Read_ValueOfATextSource_HasTheOriginOfTheText()
    {
        var error = SingleError(Checked.Read(
            OptionsSource.Json("""{"size":2}""", "a.jsonc"),
            OptionsSource.Text([new("size", "3")], "command line")));

        Assert.That((error.Origin, error.Line, error.Column), Is.EqualTo(("command line", (int?)null, (int?)null)));
    }

    // An object source doesn't have positions, so the error only has the origin of the object source.
    [Test]
    public void Read_ValueOfAnObjectSource_HasTheOriginOfTheObject()
    {
        var error = SingleError(Checked.Read(
            OptionsSource.Json("""{"size":2}""", "a.jsonc"),
            OptionsSource.Object(new Checked { Size = 3 }, "code")));

        Assert.That((error.Origin, error.Line, error.Column), Is.EqualTo(("code", (int?)null, (int?)null)));
    }

    // The bound list of a populated member starts with its own items, so the index of the check counts those too.
    [Test]
    public void Read_CheckFailsForAnItemOfAPopulatedList_PlacesTheErrorAtTheItemOfTheDocument()
    {
        var error = SingleError(Populated.Read("""{"targets":[{"size":2},{"size":3}]}"""));

        Assert.That((error.Path, error.Line, error.Column), Is.EqualTo(("targets[2].size", (int?)1, (int?)32)));
    }

    // A populated list adds the items of each occurrence of its key, so the index counts the items of earlier ones.
    [Test]
    public void Read_CheckFailsForAnItemOfAnEarlierOccurrence_PlacesTheErrorInThatOccurrence()
    {
        var error = SingleError(Populated.Read("""{"targets":[{"size":3}],"targets":[{"size":2}]}"""));

        Assert.That((error.Path, error.Line, error.Column), Is.EqualTo(("targets[1].size", (int?)1, (int?)21)));
    }

    // The read keeps the errors in the order the check returns them.
    [Test]
    public void Read_CheckReturnsSeveralErrors_KeepsTheirOrder()
    {
        var errors = ErrorsOf(OptionsReader.Read<Checked>(
            OptionsReaderSettings.Default,
            static _ => [OptionsError.Create("targets[0].size", "'targets[0].size' is odd."), OptionsError.Create("size", "'size' is odd.")],
            OptionsSource.Json("""{"size":3,"targets":[{"size":3}]}""", "a.jsonc")));

        Assert.That(
            errors.Select(static error => (error.Path, error.Column)),
            Is.EqualTo([("targets[0].size", 30), ("size", 9)]));
    }

    // The column of a UTF-8 source counts UTF-16 units, so a 2 byte character before the value counts once.
    [Test]
    public void Read_CheckFailsAfterANonAsciiCharacterOfBytes_CountsTheColumnInUtf16Units()
    {
        byte[] utf8 = Encoding.UTF8.GetBytes("{\"name\":\"\u00e9\",\"size\":3}");

        var error = SingleError(Checked.Read(OptionsSource.Json(utf8, "a.jsonc")));

        Assert.That((error.Origin, error.Line, error.Column), Is.EqualTo(("a.jsonc", (int?)1, (int?)20)));
    }

    // A path into a dictionary points at the value of its entry.
    [Test]
    public void Read_CheckFailsForADictionaryEntry_PlacesTheErrorAtTheEntry()
    {
        var error = SingleError(OptionsReader.Read<Checked>(
            OptionsReaderSettings.Default,
            static _ => [OptionsError.Create("limits.speed", "'limits.speed' is too fast.")],
            OptionsSource.Json("""{"size":2,"limits":{"speed":3}}""", "a.jsonc")));

        Assert.That((error.Line, error.Column), Is.EqualTo(((int?)1, (int?)29)));
    }

    // A section made of colon keys points at its first colon key, as an error about the section in the document does.
    [Test]
    public void Read_CheckFailsForASectionOfColonKeys_PlacesTheErrorAtTheKey()
    {
        var error = SingleError(OptionsReader.Read<Checked>(
            OptionsReaderSettings.Default,
            static _ => [OptionsError.Create("output", "'output' isn't complete.")],
            OptionsSource.Json("""{"size":2,"output:path":"/x"}""", "a.jsonc")));

        Assert.That((error.Line, error.Column), Is.EqualTo(((int?)1, (int?)11)));
    }

    // The error of a key that 1 source sets twice points at the last value, because the bind takes that value.
    [Test]
    public void Read_ValueSetTwiceInASource_PlacesTheErrorAtTheLastValue()
    {
        var error = SingleError(Checked.Read(OptionsSource.Json("""{"size":3,"size":5}""", "a.jsonc")));

        Assert.That((error.Line, error.Column), Is.EqualTo(((int?)1, (int?)18)));
    }

    // A replaced value doesn't reach the bound value, so an item that only it has points at the list that replaces it.
    [Test]
    public void Read_PathOnlyInAReplacedValue_PlacesTheErrorAtTheLaterList()
    {
        var error = SingleError(OptionsReader.Read<Checked>(
            OptionsReaderSettings.Default,
            static _ => [OptionsError.Create("targets[1].size", "'targets[1].size' is missing.")],
            OptionsSource.Json("""{"size":2,"targets":[{"size":2},{"size":2}],"targets":[{"size":2}]}""", "a.jsonc")));

        Assert.That((error.Line, error.Column), Is.EqualTo(((int?)1, (int?)55)));
    }

    // A value that a later key replaces doesn't stop the read from placing the keys after it.
    [Test]
    public void Read_PathAfterAReplacedValue_PlacesTheErrorAtItsValue()
    {
        var error = SingleError(Checked.Read(OptionsSource.Json("""{"output":{"path":"/a"},"output":{"path":"/b"},"size":3}""", "a.jsonc")));

        Assert.That((error.Path, error.Line, error.Column), Is.EqualTo(("size", (int?)1, (int?)55)));
    }

    // A dropped unknown key doesn't stop the read from placing the keys after it.
    [Test]
    public void Read_PathAfterADroppedKey_PlacesTheErrorAtItsValue()
    {
        var error = SingleError(OptionsReader.Read<Skipping>(
            OptionsReaderSettings.Default,
            static value => value.Size % 2 != 0 ? [OptionsError.Create("size", "'size' must be even.")] : [],
            OptionsSource.Json("""{"extra":{"a":[1,{"b":2}]},"size":3}""", "a.jsonc")));

        Assert.That((error.Path, error.Line, error.Column), Is.EqualTo(("size", (int?)1, (int?)35)));
    }

    // A replaced value inside a bound section doesn't stop the read from placing the keys after the section.
    [Test]
    public void Read_PathAfterAReplacedValueInAValidatedSection_PlacesTheErrorAtItsValue()
    {
        var error = SingleError(OptionsReader.Read<WithValidated>(
            OptionsReaderSettings.Default,
            static value => value.Size % 2 != 0 ? [OptionsError.Create("size", "'size' must be even.")] : [],
            OptionsSource.Json("""{"inner":{"name":"a","name":"b"},"size":3}""", "a.jsonc")));

        Assert.That((error.Path, error.Line, error.Column), Is.EqualTo(("size", (int?)1, (int?)41)));
    }

    // A path that the only source doesn't set points at the nearest object around it, as a missing option does.
    [Test]
    public void Read_PathNotInTheOnlySource_PlacesTheErrorAtTheObjectAroundIt()
    {
        var error = SingleError(OptionsReader.Read<Checked>(
            OptionsReaderSettings.Default,
            static _ => [OptionsError.Create("output.path", "'output.path' is required here.")],
            OptionsSource.Json("""{"size":2,"output":{}}""", "a.jsonc")));

        Assert.That((error.Origin, error.Line, error.Column), Is.EqualTo(("a.jsonc", (int?)1, (int?)20)));
    }

    // A path that several sources don't set belongs to every source, as a missing option does.
    [Test]
    public void Read_PathNotInAnySource_HasEveryOrigin()
    {
        var errors = ErrorsOf(OptionsReader.Read<Checked>(
            OptionsReaderSettings.Default,
            static _ => [OptionsError.Create("name", "'name' is required here.")],
            OptionsSource.Json("""{"size":2}""", "a.jsonc"),
            OptionsSource.Text([new("size", "4")], "command line")));

        Assert.That(
            errors.Select(static error => (error.Path, error.Origin, error.Line, error.Column)),
            Is.EqualTo([("name", "a.jsonc, command line", (int?)null, (int?)null)]));
    }

    // An error that the check placed itself keeps its origin and position.
    [Test]
    public void Read_ErrorWithAnOrigin_KeepsItsPlace()
    {
        var placed = OptionsError.Create(OptionsErrorKind.InvalidValue, "size", "'size' clashes.", "other.jsonc", 7, 1);

        var errors = ErrorsOf(OptionsReader.Read<Checked>(
            OptionsReaderSettings.Default,
            _ => [placed],
            OptionsSource.Json("""{"size":2}""", "a.jsonc")));

        Assert.That(errors, Is.EqualTo([placed]));
    }

    // An error with a line but without an origin keeps its own position.
    [Test]
    public void Read_ErrorWithALine_KeepsItsPlace()
    {
        var placed = OptionsError.Create(OptionsErrorKind.InvalidValue, "size", "'size' clashes.", "", 7, 1);

        var errors = ErrorsOf(OptionsReader.Read<Checked>(
            OptionsReaderSettings.Default,
            _ => [placed],
            OptionsSource.Json("{\n  \"size\": 2\n}", "a.jsonc")));

        Assert.That(errors, Is.EqualTo([placed]));
    }

    // The check only runs on a bound value, so a document with errors returns those without calling it.
    [Test]
    public void Read_DocumentWithErrors_SkipsTheCheck()
    {
        bool called = false;

        var errors = ErrorsOf(OptionsReader.Read<Checked>(
            OptionsReaderSettings.Default,
            _ =>
            {
                called = true;
                return [];
            },
            OptionsSource.Json("""{"size":"big"}""", "a.jsonc")));

        Assert.That((called, errors.Single().Kind), Is.EqualTo((false, OptionsErrorKind.InvalidNumber)));
    }

    private static OptionsError SingleError<T>(Result<T> result)
    {
        return ErrorsOf(result).Single();
    }

    private static IReadOnlyList<OptionsError> ErrorsOf<T>(Result<T> result)
    {
        return ((OptionsErrors)result.UnwrapErr()).Errors;
    }
}

file sealed class Checked
{
    public Dictionary<string, int>? Limits { get; set; }

    public string? Name { get; set; }

    public CheckedOutput? Output { get; set; }

    public int? Size { get; set; }

    public List<CheckedTarget>? Targets { get; set; }

    public static Result<Checked> Read(
        OptionsSource source,
        params OptionsSource[] overrides)
    {
        return OptionsReader.Read<Checked>(OptionsReaderSettings.Default, Check, source, overrides);
    }

    // Every size has to be even, and the path of the output can't be under /tmp.
    private static IEnumerable<OptionsError> Check(Checked value)
    {
        if (value.Size % 2 != 0)
        {
            yield return OptionsError.Create("size", "'size' must be even.");
        }

        if (value.Output?.Path?.StartsWith("/tmp", StringComparison.Ordinal) == true)
        {
            yield return OptionsError.Create("output.path", "'output.path' can't be under /tmp.");
        }

        for (int i = 0; i < value.Targets?.Count; i++)
        {
            if (value.Targets[i].Size % 2 != 0)
            {
                yield return OptionsError.Create($"targets[{i}].size", $"'targets[{i}].size' must be even.");
            }
        }
    }
}

file sealed class CheckedOutput
{
    public string? Path { get; set; }
}

file sealed class CheckedTarget
{
    public int Size { get; set; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Skip)]
file sealed class Skipping
{
    public int? Size { get; set; }
}

file sealed class WithValidated
{
    public ValidatedInner? Inner { get; set; }

    public int? Size { get; set; }
}

file sealed class ValidatedInner : IValidatableObject
{
    [AnyText]
    public string? Name { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        return [];
    }
}

// Takes every value, because the tests only need a member that the read binds for its attributes.
file sealed class AnyTextAttribute : ValidationAttribute
{
    public override bool IsValid(object? value)
    {
        return true;
    }
}

file sealed class Populated
{
    [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
    public List<CheckedTarget> Targets { get; } = [new() { Size = 2 }];

    public static Result<Populated> Read(string json)
    {
        return OptionsReader.Read<Populated>(OptionsReaderSettings.Default, Check, OptionsSource.Json(json, "a.jsonc"));
    }

    // Every size of a target has to be even.
    private static IEnumerable<OptionsError> Check(Populated value)
    {
        for (int i = 0; i < value.Targets.Count; i++)
        {
            if (value.Targets[i].Size % 2 != 0)
            {
                yield return OptionsError.Create($"targets[{i}].size", $"'targets[{i}].size' must be even.");
            }
        }
    }
}
