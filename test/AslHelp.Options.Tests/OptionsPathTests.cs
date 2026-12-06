using AslHelp.Options.Json;
using AslHelp.Options.Reading;
using NUnit.Framework;

namespace AslHelp.Options.Tests;

[TestFixture]
public class OptionsPathTests
{
    // The document itself has the empty path.
    [Test]
    public void Document_IsEmpty()
    {
        Assert.That(OptionsPath.Document.ToString(), Is.Empty);
    }

    // A plain key follows a dot, except at the start.
    [Test]
    public void PlainKeys_AreJoinedByDots()
    {
        Assert.That(OptionsPath.Document.Append("output").Append("kind").ToString(), Is.EqualTo("output.kind"));
    }

    // An index is a number in brackets, with no dot before it.
    [Test]
    public void Index_IsInBrackets()
    {
        Assert.That(OptionsPath.Document.Append("versions").Append(0).Append("hash").ToString(), Is.EqualTo("versions[0].hash"));
    }

    // Nested lists give 1 bracket per level.
    [Test]
    public void NestedIndexes_FollowEachOther()
    {
        Assert.That(OptionsPath.Document.Append("grid").Append(1).Append(0).ToString(), Is.EqualTo("grid[1][0]"));
    }

    // A key that isn't plain is a JSON string in brackets, with JSON escapes.
    [TestCase("a.b", "map[\"a.b\"]")]
    [TestCase("a[0]", "map[\"a[0]\"]")]
    [TestCase("C:\\Games", "map[\"C:\\\\Games\"]")]
    [TestCase("say \"hi\"", "map[\"say \\\"hi\\\"\"]")]
    [TestCase("a b", "map[\"a b\"]")]
    [TestCase("line\nbreak", "map[\"line\\nbreak\"]")]
    [TestCase("tab\there", "map[\"tab\\there\"]")]
    [TestCase("\u0001", "map[\"\\u0001\"]")]
    [TestCase("", "map[\"\"]")]
    public void QuotedKey_IsAJsonString(string key, string path)
    {
        Assert.That(OptionsPath.Document.Append("map").Append(key).ToString(), Is.EqualTo(path));
    }

    // A key made only of digits is always quoted, so it can't be read as an index.
    [Test]
    public void KeyOfDigits_IsQuoted()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(OptionsPath.Document.Append("ports").Append("80").ToString(), Is.EqualTo("ports[\"80\"]"));
            Assert.That(OptionsPath.Document.Append("ports").Append(80).ToString(), Is.EqualTo("ports[80]"));
        }
    }

    // A key with digits and other characters stays plain.
    [Test]
    public void KeyWithDigitsAndLetters_IsPlain()
    {
        Assert.That(OptionsPath.Document.Append("ports").Append("0x1").ToString(), Is.EqualTo("ports.0x1"));
    }

    // A first key that isn't plain opens with its bracket.
    [Test]
    public void QuotedFirstKey_OpensWithTheBracket()
    {
        Assert.That(OptionsPath.Document.Append("size:x").ToString(), Is.EqualTo("[\"size:x\"]"));
    }

    // A key with a non-ASCII letter stays plain.
    [Test]
    public void NonAsciiKey_IsPlain()
    {
        Assert.That(OptionsPath.Document.Append("größe").ToString(), Is.EqualTo("größe"));
    }

    // The path of STJ's exceptions comes in the grammar of the options layer.
    [TestCase("$", "")]
    [TestCase("$.size", "size")]
    [TestCase("$.output.kind", "output.kind")]
    [TestCase("$.versions[0].hash", "versions[0].hash")]
    [TestCase("$.grid[1][0]", "grid[1][0]")]
    [TestCase("$['a.b']", "[\"a.b\"]")]
    [TestCase("$.map['a.b'][2]", "map[\"a.b\"][2]")]
    [TestCase("$.ports['80']", "ports[\"80\"]")]
    public void Translate_StjPath_IsTheOwnGrammar(string stjPath, string path)
    {
        Assert.That(StjErrors.TranslatePath(stjPath).ToString(), Is.EqualTo(path));
    }

    // .NET escapes a quote inside a quoted key while .NET Framework doesn't, and both translate the same.
    [TestCase("$['a\\'b.c']")]
    [TestCase("$['a'b.c']")]
    public void Translate_StjPath_QuoteInAKey_IsReadOnBothFrameworks(string stjPath)
    {
        Assert.That(StjErrors.TranslatePath(stjPath).ToString(), Is.EqualTo("[\"a'b.c\"]"));
    }

    // A path that doesn't parse becomes the document.
    [TestCase(null)]
    [TestCase("")]
    [TestCase("size")]
    [TestCase("$x")]
    [TestCase("$[x]")]
    [TestCase("$['open")]
    public void Translate_StjPath_Unreadable_IsTheDocument(string? stjPath)
    {
        Assert.That(StjErrors.TranslatePath(stjPath), Is.SameAs(OptionsPath.Document));
    }
}
