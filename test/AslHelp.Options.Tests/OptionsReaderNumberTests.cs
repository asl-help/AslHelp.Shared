using AslHelp.Options.Errors;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace AslHelp.Options.Tests;

[TestFixture]
public class OptionsReaderNumberTests
{
    // `IsDouble` and `IsDecimal` state if System.Text.Json reads the number on .NET Framework. On .NET it reads every number.
    // The range of a `double` counts the digits as 1 whole number, so `1.5e-2147483646` counts as `15e-2147483647`.
    private static readonly (string Text, bool IsDouble, bool IsDecimal)[] _numbers =
    [
        ("1e-2147483647", true, true),
        ("15e-2147483647", true, true),
        ("1.5e-2147483646", true, true),
        ("0e2147483647", true, true),
        ("0.0000000000e2147483650", true, true),
        ("1e-400", true, true),
        ("0e2147483648", false, false),
        ("0e99999999999999999999", false, false),
        ("1e-2147483648", false, true),
        ("1.5e-2147483647", false, true),
        ("0.10e-2147483646", false, true),
        ("1e-4294967295", false, true),
        ("0.1e-4294967295", false, true),
        ("1e-4294967296", false, false),
        ("0e-4294967296", false, false),
        ("1e-99999999999999999999", false, false),
    ];

    public static IEnumerable<TestCaseData> Numbers => _numbers.SelectMany(static number => Cases(number.Text, number.IsDouble, number.IsDecimal));

    [TestCaseSource(nameof(Numbers))]
    public void Deserialize_LargeExponent_MatchesTheTable(Type type, string text, bool isReadOnNetFramework)
    {
        bool isNetFramework = RuntimeInformation.FrameworkDescription.StartsWith(".NET Framework", StringComparison.Ordinal);

        Assert.That(Deserialize(type, text) is not null, Is.EqualTo(isReadOnNetFramework || !isNetFramework));
    }

    // A number that System.Text.Json on .NET Framework can't read fails on every framework.
    [TestCaseSource(nameof(Numbers))]
    public void Read_LargeExponent_ReadsWhatEveryFrameworkReads(Type type, string text, bool isReadOnNetFramework)
    {
        var (value, errors) = Read(type, text);

        if (isReadOnNetFramework)
        {
            Assert.That((value, errors?.Message), Is.EqualTo((Deserialize(type, text), (string?)null)));
        }
        else
        {
            Assert.That(
                errors?.Errors.Select(static error => (error.Kind, error.Path, error.Message)),
                Is.EqualTo([(OptionsErrorKind.InvalidNumber, "value", $"'value' has the number {text}, whose exponent is out of range.")]));
        }
    }

    private static TestCaseData[] Cases(
        string text,
        bool isDouble,
        bool isDecimal)
    {
        return
        [
            new TestCaseData(typeof(double), text, isDouble).SetArgDisplayNames(nameof(Double), text),
            new TestCaseData(typeof(float), text, isDouble).SetArgDisplayNames(nameof(Single), text),
            new TestCaseData(typeof(decimal), text, isDecimal).SetArgDisplayNames(nameof(Decimal), text),
        ];
    }

    private static (object? Value, OptionsErrors? Errors) Read(
        Type type,
        string text)
    {
        var holderType = typeof(Holder<>).MakeGenericType(type);
        var (holder, errors) = TypedReader.Read(holderType, "{\"value\":" + text + "}");

        return (holder is null ? null : holderType.GetProperty("Value")!.GetValue(holder), errors);
    }

    private static object? Deserialize(
        Type type,
        string text)
    {
        try
        {
            return JsonSerializer.Deserialize(text, type);
        }
        catch (Exception exception) when (exception is JsonException or IndexOutOfRangeException)
        {
            return null;
        }
    }
}

file sealed class Holder<T>
{
    public T Value { get; set; } = default!;
}
