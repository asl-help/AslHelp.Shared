using AslHelp.Options.Reading.Numbers;
using NUnit.Framework;
using System;

namespace AslHelp.Options.Tests;

[TestFixture]
public class WholeNumberTests
{
    // A JSON number with a whole value is a whole number in any of its forms, as in JSON Schema.
    [TestCase("0", false, 0UL)]
    [TestCase("-0", false, 0UL)]
    [TestCase("-0.0", false, 0UL)]
    [TestCase("0.0", false, 0UL)]
    [TestCase("64", false, 64UL)]
    [TestCase("-16", true, 16UL)]
    [TestCase("1.0", false, 1UL)]
    [TestCase("1e2", false, 100UL)]
    [TestCase("1E+2", false, 100UL)]
    [TestCase("100e-2", false, 1UL)]
    [TestCase("100.00e-2", false, 1UL)]
    [TestCase("10.0e-1", false, 1UL)]
    [TestCase("1e19", false, 10000000000000000000UL)]
    [TestCase("18446744073709551615", false, ulong.MaxValue)]
    [TestCase("0e2147483647", false, 0UL)]
    [TestCase("0.0000000000e2147483650", false, 0UL)]
    [TestCase("0e99999999999999999999", false, 0UL)]
    public void TryReadNumber_WholeValue_ReadsSignAndMagnitude(string text, bool isNegative, ulong magnitude)
    {
        var status = WholeNumber.TryReadNumber(text.AsSpan(), out var number);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(status, Is.EqualTo(WholeNumberStatus.Ok));
            Assert.That(number, Is.EqualTo(new WholeNumber(isNegative, magnitude)));
        }
    }

    // A fraction stays a fraction however small it is, because no floating-point type rounds it away.
    [TestCase("1.5")]
    [TestCase("1e-400")]
    [TestCase("0.1")]
    [TestCase("1e-2147483648")]
    [TestCase("-1e-99999999999999999999")]
    [TestCase("12345678901234567890.5")]
    public void TryReadNumber_Fraction_IsNotWhole(string text)
    {
        Assert.That(WholeNumber.TryReadNumber(text.AsSpan(), out _), Is.EqualTo(WholeNumberStatus.NotWhole));
    }

    // A whole value past the range of ulong is out of range, also when only its exponent makes it large.
    [TestCase("18446744073709551616")]
    [TestCase("1e20")]
    [TestCase("1e400")]
    [TestCase("1e2147483647")]
    [TestCase("1e99999999999999999999")]
    public void TryReadNumber_PastULong_IsOutOfRange(string text)
    {
        Assert.That(WholeNumber.TryReadNumber(text.AsSpan(), out _), Is.EqualTo(WholeNumberStatus.OutOfRange));
    }

    // A fraction of 150000 digits with an exponent of the same size is still read exactly.
    [Test]
    public void TryReadNumber_LongFractionWithALargeExponent_IsReadExactly()
    {
        string text = "0." + new string('0', 149_999) + "1e150000";

        var status = WholeNumber.TryReadNumber(text.AsSpan(), out var number);

        Assert.That((status, number), Is.EqualTo((WholeNumberStatus.Ok, new WholeNumber(IsNegative: false, 1))));
    }

    // 400 digits are read without rounding: as out of range when whole, as a fraction when they have one.
    [Test]
    public void TryReadNumber_FourHundredDigits_IsReadExactly()
    {
        string digits = new('9', 400);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(WholeNumber.TryReadNumber(digits.AsSpan(), out _), Is.EqualTo(WholeNumberStatus.OutOfRange));
            Assert.That(WholeNumber.TryReadNumber(("0." + digits).AsSpan(), out _), Is.EqualTo(WholeNumberStatus.NotWhole));
        }
    }

    // Only the JSON number grammar reads, so a text source can't sneak in another spelling.
    [TestCase("")]
    [TestCase("-")]
    [TestCase("+1")]
    [TestCase("01")]
    [TestCase("1.")]
    [TestCase(".5")]
    [TestCase("1e")]
    [TestCase("1e+")]
    [TestCase("1,5")]
    [TestCase(" 1")]
    [TestCase("NaN")]
    [TestCase("0x10")]
    public void TryReadNumber_OutsideTheGrammar_IsInvalid(string text)
    {
        Assert.That(WholeNumber.TryReadNumber(text.AsSpan(), out _), Is.EqualTo(WholeNumberStatus.Invalid));
    }

    // The prefix and the digits take either case, while leading zeros don't count as significant digits.
    [TestCase("0x40", false, 64UL)]
    [TestCase("0X40", false, 64UL)]
    [TestCase("-0X10", true, 16UL)]
    [TestCase("0xfF", false, 255UL)]
    [TestCase("-0x10", true, 16UL)]
    [TestCase("-0x0", true, 0UL)]
    [TestCase("0xFFFFFFFFFFFFFFFF", false, ulong.MaxValue)]
    [TestCase("0x0000000000000000001", false, 1UL)]
    public void TryReadHex_HexText_ReadsSignAndMagnitude(string text, bool isNegative, ulong magnitude)
    {
        var status = WholeNumber.TryReadHex(text.AsSpan(), out var number);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(status, Is.EqualTo(WholeNumberStatus.Ok));
            Assert.That(number, Is.EqualTo(new WholeNumber(isNegative, magnitude)));
        }
    }

    // 17 significant hex digits don't fit in 64 bits, so the value is out of range instead of wrapping.
    [Test]
    public void TryReadHex_SeventeenDigits_IsOutOfRange()
    {
        Assert.That(WholeNumber.TryReadHex("0x10000000000000000".AsSpan(), out _), Is.EqualTo(WholeNumberStatus.OutOfRange));
    }

    // Anything but -?0x followed by hex digits is invalid, also padding.
    [TestCase("0x")]
    [TestCase("-0x")]
    [TestCase("0x1G")]
    [TestCase(" 0x1")]
    [TestCase("0x1 ")]
    [TestCase("+0x1")]
    [TestCase("")]
    [TestCase("64")]
    public void TryReadHex_NotHexText_IsInvalid(string text)
    {
        Assert.That(WholeNumber.TryReadHex(text.AsSpan(), out _), Is.EqualTo(WholeNumberStatus.Invalid));
    }

    // The bounds are inclusive on both ends, and a negative value needs a negative minimum, -0x0 included.
    [TestCase(false, 127UL, -128L, 127UL, true)]
    [TestCase(false, 128UL, -128L, 127UL, false)]
    [TestCase(true, 128UL, -128L, 127UL, true)]
    [TestCase(true, 129UL, -128L, 127UL, false)]
    [TestCase(true, 9223372036854775808UL, long.MinValue, 0UL, true)]
    [TestCase(true, 9223372036854775809UL, long.MinValue, 0UL, false)]
    [TestCase(true, 1UL, 0L, ulong.MaxValue, false)]
    [TestCase(true, 0UL, 0L, ulong.MaxValue, true)]
    public void IsBetween_Bounds_AreInclusive(bool isNegative, ulong magnitude, long minimum, ulong maximum, bool expected)
    {
        Assert.That(new WholeNumber(isNegative, magnitude).IsBetween(minimum, maximum), Is.EqualTo(expected));
    }
}
