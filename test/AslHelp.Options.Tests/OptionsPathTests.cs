using AslHelp.Options.Json;
using AslHelp.Options.Reading;
using NUnit.Framework;

namespace AslHelp.Options.Tests;

[TestFixture]
public class OptionsPathTests
{
    [Test]
    public void Document_IsEmpty()
    {
        Assert.That(OptionsPath.Document.ToString(), Is.Empty);
    }

    [Test]
    public void PlainKeys_AreJoinedByDots()
    {
        Assert.That(OptionsPath.Document.Append("output").Append("kind").ToString(), Is.EqualTo("output.kind"));
    }

    [Test]
    public void Index_IsInBrackets()
    {
        Assert.That(OptionsPath.Document.Append("versions").Append(0).Append("hash").ToString(), Is.EqualTo("versions[0].hash"));
    }

    [Test]
    public void NestedIndexes_FollowEachOther()
    {
        Assert.That(OptionsPath.Document.Append("grid").Append(1).Append(0).ToString(), Is.EqualTo("grid[1][0]"));
    }

    // A key that isn't plain is a JSON string in brackets.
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

    // A key of digits is quoted, because it would look like an index otherwise.
    [Test]
    public void KeyOfDigits_IsQuoted()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(OptionsPath.Document.Append("ports").Append("80").ToString(), Is.EqualTo("ports[\"80\"]"));
            Assert.That(OptionsPath.Document.Append("ports").Append(80).ToString(), Is.EqualTo("ports[80]"));
        }
    }

    [Test]
    public void KeyWithDigitsAndLetters_IsPlain()
    {
        Assert.That(OptionsPath.Document.Append("ports").Append("0x1").ToString(), Is.EqualTo("ports.0x1"));
    }

    [Test]
    public void QuotedFirstKey_OpensWithTheBracket()
    {
        Assert.That(OptionsPath.Document.Append("size:x").ToString(), Is.EqualTo("[\"size:x\"]"));
    }

    [Test]
    public void NonAsciiKey_IsPlain()
    {
        Assert.That(OptionsPath.Document.Append("größe").ToString(), Is.EqualTo("größe"));
    }

    // A path from System.Text.Json turns into the syntax of `OptionsPath`.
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

    // .NET escapes a quote inside a quoted key, but .NET Framework doesn't.
    [TestCase("$['a\\'b.c']")]
    [TestCase("$['a'b.c']")]
    public void Translate_StjPath_QuoteInAKey_IsReadOnBothFrameworks(string stjPath)
    {
        Assert.That(StjErrors.TranslatePath(stjPath).ToString(), Is.EqualTo("[\"a'b.c\"]"));
    }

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
