using NUnit.Framework;
using System.Text.Json;

namespace AslHelp.Options.Tests;

[TestFixture]
public class HexNumberTests
{
    // A whole number or a hex string reads within the range of long, the hex string with its prefix and digits in either case.
    [TestCase("0x4D0", 0x4D0L)]
    [TestCase("0X4D0", 0x4D0L)]
    [TestCase("-0X10", -16L)]
    [TestCase("0x4d0", 0x4D0L)]
    [TestCase("-0x10", -16L)]
    [TestCase("0x7FFFFFFFFFFFFFFF", long.MaxValue)]
    [TestCase("-0x8000000000000000", long.MinValue)]
    [TestCase("16", 16L)]
    [TestCase("1.6e1", 16L)]
    [TestCase("0e99999999999999999999", 0L)]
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
    [TestCase("0e99999999999999999999", 0L)]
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

        Assert.That(HexNumber.TryParse(document.RootElement, out long _), Is.False);
    }

    // A whole number or a hex string reads within the range of ulong, and -0 reads as 0 as for an unsigned option.
    [TestCase("0xFFFFFFFFFFFFFFFF", ulong.MaxValue)]
    [TestCase("0X10", 16UL)]
    [TestCase("18446744073709551615", ulong.MaxValue)]
    [TestCase("1.6e1", 16UL)]
    [TestCase("-0", 0UL)]
    public void TryParse_TextAsULong_ReadsTheValue(string text, ulong expected)
    {
        bool parsed = HexNumber.TryParse(text, out ulong value);

        Assert.That((parsed, value), Is.EqualTo((true, expected)));
    }

    // A hex string with a minus sign, also -0x0, or a value past the range doesn't read as a ulong.
    [TestCase(null)]
    [TestCase("-0x0")]
    [TestCase("-0x1")]
    [TestCase("-1")]
    [TestCase("0x10000000000000000")]
    [TestCase("18446744073709551616")]
    public void TryParse_TextAsULongWithASignOrPastTheRange_ReturnsFalse(string? text)
    {
        bool parsed = HexNumber.TryParse(text, out ulong value);

        Assert.That((parsed, value), Is.EqualTo((false, 0UL)));
    }

    // An element reads as a ulong when it's a whole JSON number or a hex string without a minus sign within the range.
    [TestCase("18446744073709551615", true, ulong.MaxValue)]
    [TestCase("\"0xFFFFFFFFFFFFFFFF\"", true, ulong.MaxValue)]
    [TestCase("\"-0x0\"", false, 0UL)]
    [TestCase("-1", false, 0UL)]
    public void TryParse_ElementAsULong_ReadsWithinTheRange(string json, bool expected, ulong expectedValue)
    {
        using var document = JsonDocument.Parse(json);

        bool parsed = HexNumber.TryParse(document.RootElement, out ulong value);

        Assert.That((parsed, value), Is.EqualTo((expected, expectedValue)));
    }
}
