using AslHelp.Options;
using AslHelp.Options.Binding;
using NUnit.Framework;
using System.Text.Json;

namespace AslHelp.Tests.Options;

[TestFixture]
public class HexNumberTests
{
    [Test]
    public void Parse_AHexString_ReadsIt()
    {
        Assert.That(HexNumber.Parse("0x4D0", "The size"), Is.EqualTo(0x4D0));
    }

    [Test]
    public void Parse_EitherCase_ReadsTheSame()
    {
        Assert.That(HexNumber.Parse("0xab", "The size"), Is.EqualTo(HexNumber.Parse("0xAB", "The size")));
    }

    [Test]
    public void Parse_NoPrefix_ThrowsWithTheLabelAndTheText()
    {
        Assert.That(
            () => HexNumber.Parse("58", "The size"),
            Throws.TypeOf<JsonException>().With.Message.EqualTo("The size '58' isn't a hex number with a 0x prefix."));
    }

    [TestCase("0x")]
    [TestCase("0x5G")]
    [TestCase("-")]
    [TestCase("+0x5")]
    public void Parse_TextThatIsNoHexNumber_Throws(string text)
    {
        Assert.That(() => HexNumber.Parse(text, "The size"), Throws.TypeOf<JsonException>().With.Message.Contains("isn't a hex number"));
    }

    // A value past 0x7FFFFFFF would wrap to a negative number, so it fails with the value.
    [TestCase("0x80000000")]
    [TestCase("-0x80000001")]
    [TestCase("0x10000000000000000")]
    public void Parse_AValueOutsideTheRangeOfInt_ThrowsWithTheValue(string text)
    {
        Assert.That(
            () => HexNumber.Parse(text, "The size"),
            Throws.TypeOf<JsonException>().With.Message.EqualTo($"The size '{text}' doesn't fit in a 32-bit integer."));
    }

    // A negative number reads in both spellings, so the hex text takes the range a JSON number takes.
    [TestCase("-0x10", "-16")]
    [TestCase("-0x80000000", "-2147483648")]
    [TestCase("0x7FFFFFFF", "2147483647")]
    public void Parse_ANumberOrItsHexSpelling_ReadsTheSame(string hex, string number)
    {
        using var hexDocument = JsonDocument.Parse($"\"{hex}\"");
        using var numberDocument = JsonDocument.Parse(number);

        Assert.That(HexNumber.Parse(hexDocument.RootElement, "The size"), Is.EqualTo(HexNumber.Parse(numberDocument.RootElement, "The size")));
    }

    [Test]
    public void Parse_ANumberOutsideTheRangeOfInt_ThrowsWithTheValue()
    {
        using var document = JsonDocument.Parse("2147483648");

        Assert.That(
            () => HexNumber.Parse(document.RootElement, "The size"),
            Throws.TypeOf<JsonException>().With.Message.EqualTo("The size '2147483648' doesn't fit in a 32-bit integer."));
    }

    // A fraction fits the range, so the error says what's wrong with it instead.
    [Test]
    public void Parse_AFraction_ThrowsSayingItIsNoWholeNumber()
    {
        using var document = JsonDocument.Parse("1.5");

        Assert.That(
            () => HexNumber.Parse(document.RootElement, "The size"),
            Throws.TypeOf<JsonException>().With.Message.EqualTo("The size '1.5' isn't a whole number."));
    }

    [Test]
    public void Parse_NeitherANumberNorAString_ThrowsWithTheLabel()
    {
        using var document = JsonDocument.Parse("true");

        Assert.That(
            () => HexNumber.Parse(document.RootElement, "The size"),
            Throws.TypeOf<JsonException>().With.Message.EqualTo("The size isn't a number or a 0x hex string."));
    }

    [TestCase("\"-0x10\"", -16)]
    [TestCase("32", 32)]
    public void Deserialize_AnInt_ReadsEitherSpelling(string json, int expected)
    {
        Assert.That(JsonSerializer.Deserialize<int>(json, OptionsBinder.Options), Is.EqualTo(expected));
    }

    [TestCase("\"0x80000000\"", "'0x80000000' doesn't fit in a 32-bit integer.")]
    [TestCase("2147483648", "'2147483648' doesn't fit in a 32-bit integer.")]
    [TestCase("\"58\"", "'58' isn't a whole number or a 0x hex string.")]
    [TestCase("1.5", "'1.5' isn't a whole number or a 0x hex string.")]
    [TestCase("true", "The value isn't a whole number or a 0x hex string.")]
    public void Deserialize_AnIntThatDoesNotBind_ThrowsWithTheText(string json, string message)
    {
        Assert.That(
            () => JsonSerializer.Deserialize<int>(json, OptionsBinder.Options),
            Throws.TypeOf<JsonException>().With.Message.EqualTo(message));
    }

    [TestCase(-16)]
    [TestCase(int.MinValue)]
    [TestCase(0x4D0)]
    public void Serialize_AnInt_ReadsBackAsTheSameValue(int value)
    {
        string json = JsonSerializer.Serialize(value, OptionsBinder.Options);

        Assert.That(JsonSerializer.Deserialize<int>(json, OptionsBinder.Options), Is.EqualTo(value));
    }
}
