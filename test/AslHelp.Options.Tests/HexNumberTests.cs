using NUnit.Framework;
using System.Text.Json;

namespace AslHelp.Options.Tests;

[TestFixture]
public class HexNumberTests
{
    // A whole number or a hex string reads within the range of long, the hex string with a lowercase prefix and digits in either case.
    [TestCase("0x4D0", 0x4D0L)]
    [TestCase("0x4d0", 0x4D0L)]
    [TestCase("-0x10", -16L)]
    [TestCase("0x7FFFFFFFFFFFFFFF", long.MaxValue)]
    [TestCase("-0x8000000000000000", long.MinValue)]
    [TestCase("16", 16L)]
    [TestCase("1.6e1", 16L)]
    [TestCase("-9223372036854775808", long.MinValue)]
    public void TryParse_Text_ReadsTheValue(string text, long expected)
    {
        bool parsed = HexNumber.TryParse(text, out long value);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(parsed, Is.True);
            Assert.That(value, Is.EqualTo(expected));
        }
    }

    // Text that is neither a whole number nor a hex string, or is past the range of long, doesn't read, and null doesn't either.
    [TestCase(null)]
    [TestCase("4D0")]
    [TestCase("0X4D0")]
    [TestCase("0x4G0")]
    [TestCase("0x8000000000000000")]
    [TestCase("-0x8000000000000001")]
    [TestCase("1.5")]
    [TestCase("+16")]
    [TestCase("9223372036854775808")]
    public void TryParse_NotANumberInRange_ReturnsFalse(string? text)
    {
        bool parsed = HexNumber.TryParse(text, out long value);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(parsed, Is.False);
            Assert.That(value, Is.Zero);
        }
    }

    // An element reads as a whole JSON number in any form, or as a hex string.
    [TestCase("16", 16L)]
    [TestCase("1.6e1", 16L)]
    [TestCase("16.0", 16L)]
    [TestCase("-9223372036854775808", long.MinValue)]
    [TestCase("\"0x10\"", 16L)]
    public void TryParse_Element_ReadsTheValue(string json, long expected)
    {
        using var document = JsonDocument.Parse(json);

        bool parsed = HexNumber.TryParse(document.RootElement, out long value);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(parsed, Is.True);
            Assert.That(value, Is.EqualTo(expected));
        }
    }

    // A fraction, a number past long, a decimal string, a string that can't be decoded and every other kind of element don't read.
    [TestCase("1.5")]
    [TestCase("9223372036854775808")]
    [TestCase("\"16\"")]
    [TestCase("\"\\ud800\"")]
    [TestCase("true")]
    [TestCase("null")]
    [TestCase("[]")]
    [TestCase("{}")]
    public void TryParse_ElementThatIsNoWholeNumber_ReturnsFalse(string json)
    {
        using var document = JsonDocument.Parse(json);

        Assert.That(HexNumber.TryParse(document.RootElement, out _), Is.False);
    }
}
