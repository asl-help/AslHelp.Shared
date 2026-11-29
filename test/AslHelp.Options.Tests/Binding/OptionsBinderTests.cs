using AslHelp.Options.Binding;
using NUnit.Framework;
using System.Text.Json;

namespace AslHelp.Tests.Options.Binding;

[TestFixture]
public class OptionsBinderTests
{
    [Test]
    public void Deserialize_ADocumentWithAnEnvelopeKey_BindsTheRest()
    {
        var gadget = OptionsBinder.Deserialize<FixtureGadget>(Parse("""{ "$schema": "x", "color": "Green" }"""), "$schema");

        Assert.That(gadget!.Color, Is.EqualTo(FixtureColor.Green));
    }

    [Test]
    public void Deserialize_ANullDocument_ReturnsNull()
    {
        Assert.That(OptionsBinder.Deserialize<FixtureGadget>(Parse("null")), Is.Null);
    }

    // The converter doesn't get the path of a value, so the binder checks every choice with its path first.
    [TestCase("""{ "color": "blue" }""", "color")]
    [TestCase("""{ "colors": ["red", "blue"] }""", "colors[1]")]
    public void Deserialize_AnUnknownChoice_ThrowsWithItsPathAndTheSpellings(string json, string path)
    {
        Assert.That(
            () => OptionsBinder.Deserialize<FixtureGadget>(Parse(json)),
            Throws.TypeOf<JsonException>().With.Message.EqualTo($"The '{path}' option has the unknown value 'blue'. Use one of \"red\", \"green\"."));
    }

    // The converter doesn't get the path of a value either, so the binder checks every whole number with its path first.
    [TestCase("""{ "size": "58" }""", "The 'size' option has the value '58', which isn't a whole number or a 0x hex string.")]
    [TestCase("""{ "size": 1.5 }""", "The 'size' option has the value '1.5', which isn't a whole number or a 0x hex string.")]
    [TestCase("""{ "size": 2147483648 }""", "The 'size' option has the value '2147483648', which doesn't fit in a 32-bit integer.")]
    [TestCase("""{ "size": "0x80000000" }""", "The 'size' option has the value '0x80000000', which doesn't fit in a 32-bit integer.")]
    [TestCase("""{ "size": true }""", "The 'size' option isn't a whole number or a 0x hex string.")]
    [TestCase("""{ "parts": { "full_width": "wide" } }""", "The 'parts.full_width' option has the value 'wide', which isn't a whole number or a 0x hex string.")]
    public void Deserialize_AWholeNumberThatDoesNotRead_ThrowsWithItsPath(string json, string message)
    {
        Assert.That(
            () => OptionsBinder.Deserialize<FixtureWidget>(Parse(json)),
            Throws.TypeOf<JsonException>().With.Message.EqualTo(message));
    }

    [Test]
    public void Deserialize_AWholeNumberInAList_ThrowsWithItsPath()
    {
        Assert.That(
            () => OptionsBinder.Deserialize<FixtureGadget>(Parse("""{ "sizes": [1, "0x10", "x"] }""")),
            Throws.TypeOf<JsonException>().With.Message.StartsWith("The 'sizes[2]' option"));
    }

    [TestCase("""{ "sizes": ["-0x10", 32] }""", new[] { -16, 32 })]
    [TestCase("""{ "sizes": [] }""", new int[0])]
    public void Deserialize_WholeNumbersInBothSpellings_Bind(string json, int[] expected)
    {
        Assert.That(OptionsBinder.Deserialize<FixtureGadget>(Parse(json))!.Sizes, Is.EqualTo(expected));
    }

    [Test]
    public void Deserialize_ANullWholeNumber_BindsNull()
    {
        Assert.That(OptionsBinder.Deserialize<FixtureWidget>(Parse("""{ "size": null }"""))!.Size, Is.Null);
    }

    [Test]
    public void Options_TheSharedGrammar_IsFrozenBeforeItIsShared()
    {
        Assert.That(OptionsBinder.Options.IsReadOnly, Is.True);
    }

    [Test]
    public void Options_ADocument_ReadsCommentsAndTrailingCommas()
    {
        var document = JsonSerializer.Deserialize<JsonElement>("// jsonc\n{ \"value\": 3, }", OptionsBinder.Options);

        Assert.That(document.GetProperty("value").GetInt32(), Is.EqualTo(3));
    }

    private static JsonElement Parse(string json)
    {
        using var document = JsonDocument.Parse(json);

        return document.RootElement.Clone();
    }
}
