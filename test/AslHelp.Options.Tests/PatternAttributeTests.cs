using AslHelp.Options;
using NUnit.Framework;
using System;
using System.Text.Json;

namespace AslHelp.Tests.Options;

// The schema writes the pattern for an editor that matches it as ECMAScript, so the validator matches it the same way.
[TestFixture]
public class PatternAttributeTests
{
    [TestCase("^[0-9a-f]{4}$", "00ff")]
    [TestCase("^[$]+$", "$$")]
    [TestCase(@"^a\$$", "a$")]
    [TestCase(@"^\d+$", "42")]
    public void Validate_AMatchingValue_Passes(string pattern, string value)
    {
        Assert.That(() => new PatternAttribute(pattern).Validate(value, "The fixture", "hash"), Throws.Nothing);
    }

    // .NET would match `$` before a final line break, which an editor reading the schema doesn't.
    [Test]
    public void Validate_AValueWithAFinalLineBreak_DoesNotMatchTheEndAnchor()
    {
        Assert.That(
            () => new PatternAttribute("^[0-9a-f]{4}$").Validate("00ff\n", "The fixture", "hash"),
            Throws.TypeOf<JsonException>().With.Message.EqualTo(
                "The fixture declares the 'hash' value '00ff\n', which doesn't match the pattern '^[0-9a-f]{4}$'."));
    }

    // ECMAScript reads `\d` as the ASCII digits, so an Arabic-Indic digit fails as it does in the schema.
    [Test]
    public void Validate_ADigitOutsideAscii_DoesNotMatchDigit()
    {
        Assert.That(() => new PatternAttribute(@"^\d$").Validate("١", "The fixture", "count"), Throws.TypeOf<JsonException>());
    }

    // A match that runs too long fails like a value that doesn't match, so a pattern can't hang the validator.
    [Test]
    public void Validate_AMatchThatRunsTooLong_FailsLikeAMismatch()
    {
        PatternAttribute attribute = new("^(a+)+$");

        Assert.That(
            () => attribute.Validate(new string('a', 40) + "b", "The fixture", "name"),
            Throws.TypeOf<JsonException>().With.Message.Contains("doesn't match the pattern"));
    }

    [Test]
    public void Construct_AMalformedPattern_ThrowsSayingThePattern()
    {
        Assert.That(
            () => new PatternAttribute("[0-9"),
            Throws.InstanceOf<ArgumentException>().With.Message.StartsWith("'[0-9' isn't a valid regular expression."));
    }
}
