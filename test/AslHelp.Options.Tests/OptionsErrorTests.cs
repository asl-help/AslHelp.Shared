using AslHelp.Options.Errors;
using NUnit.Framework;
using System;
using System.Collections.Generic;

namespace AslHelp.Options.Tests;

[TestFixture]
public class OptionsErrorTests
{
    // An error from a path and a message is an invalid value that a read places later.
    [Test]
    public void Create_PathAndMessage_IsAnInvalidValueWithoutOrigin()
    {
        var error = OptionsError.Create("size", "'size' must be even.");

        Assert.That(
            (error.Kind, error.Path, error.Message, error.Origin, error.Line, error.Column),
            Is.EqualTo((OptionsErrorKind.InvalidValue, "size", "'size' must be even.", "", (int?)null, (int?)null)));
    }

    // An error from every part keeps each of them.
    [Test]
    public void Create_EveryPart_KeepsEachPart()
    {
        var error = OptionsError.Create(OptionsErrorKind.OutOfRange, "size", "'size' is too big.", "a.jsonc", 3, 11);

        Assert.That(
            (error.Kind, error.Path, error.Message, error.Origin, error.Line, error.Column),
            Is.EqualTo((OptionsErrorKind.OutOfRange, "size", "'size' is too big.", "a.jsonc", (int?)3, (int?)11)));
    }

    // The message of the errors has 1 line per error, with the origin and the position when the error has them.
    [Test]
    public void ErrorsCreate_Errors_JoinsALinePerError()
    {
        var errors = OptionsErrors.Create(
        [
            OptionsError.Create(OptionsErrorKind.InvalidValue, "size", "'size' must be even.", "a.jsonc", 3, 11),
            OptionsError.Create(OptionsErrorKind.InvalidValue, "name", "'name' is taken.", "command line", null, null),
            OptionsError.Create("level", "'level' is too low."),
        ]);

        Assert.That(
            errors.Message,
            Is.EqualTo("a.jsonc(3,11): 'size' must be even.\ncommand line: 'name' is taken.\n'level' is too low."));
    }

    // An empty list throws because a failed read has at least 1 problem.
    [Test]
    public void ErrorsCreate_EmptyList_Throws()
    {
        Assert.That(() => OptionsErrors.Create([]), Throws.TypeOf<ArgumentException>());
    }

    // The errors are copied, so a later change to the caller's list doesn't change them.
    [Test]
    public void ErrorsCreate_ListChangedLater_KeepsTheErrors()
    {
        List<OptionsError> list = [OptionsError.Create("size", "'size' must be even.")];
        var errors = OptionsErrors.Create(list);

        list.Add(OptionsError.Create("name", "'name' is taken."));

        Assert.That(errors.Errors, Has.Count.EqualTo(1));
    }
}
