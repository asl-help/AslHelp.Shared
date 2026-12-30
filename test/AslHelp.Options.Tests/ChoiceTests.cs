using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AslHelp.Options.Tests;

[TestFixture]
public class ChoiceTests
{
    [Test]
    public void GetNames_EnumWithAliases_ListsNamesThenAliases()
    {
        Assert.That(Choice.GetNames<Kind>(), Is.EqualTo(["first", "second-kind", "a"]));
    }

    // Every call returns the same cached list, so the list has to be read-only.
    [Test]
    public void GetNames_Result_IsReadOnly()
    {
        Assert.That(((ICollection<string>)Choice.GetNames<Kind>()).IsReadOnly, Is.True);
    }

    // 2 capitals at the start stay together, as in `JsonNamingPolicy.KebabCaseLower`.
    [Test]
    public void GetNames_TwoCapitals_StayTogether()
    {
        Assert.That(Choice.GetNames<Server>(), Is.EqualTo(["http-server", "f-field"]));
    }

    [Test]
    public void GetNames_MemberNameAttribute_ReplacesTheName()
    {
        Assert.That(Choice.GetNames<Renamed>(), Is.EqualTo(["one.two", "plain"]));
    }

    [TestCase("second-kind")]
    [TestCase("Second-Kind")]
    [TestCase("SECOND-KIND")]
    public void TryParse_NameInAnyCase_ReturnsTheMember(string text)
    {
        bool parsed = Choice.TryParse(text, out Kind kind);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(parsed, Is.True);
            Assert.That(kind, Is.EqualTo(Kind.SecondKind));
        }
    }

    [TestCase("a")]
    [TestCase("A")]
    public void TryParse_Alias_ReturnsTheMember(string text)
    {
        Assert.That(Choice.TryParse(text, out Kind kind) && kind == Kind.First, Is.True);
    }

    // The C# name reads too, because the default settings allow member names.
    [TestCase("SecondKind")]
    [TestCase("secondkind")]
    public void TryParse_CSharpName_ReturnsTheMember(string text)
    {
        Assert.That(Choice.TryParse(text, out Kind kind) && kind == Kind.SecondKind, Is.True);
    }

    // Only ASCII letters match in any letter case, so a letter outside ASCII only matches itself.
    [TestCase("über", true)]
    [TestCase("ÜBER", false)]
    public void TryParse_NonAsciiLetter_MatchesExactlyOnly(string text, bool expected)
    {
        Assert.That(Choice.TryParse(text, out Umlaut _), Is.EqualTo(expected));
    }

    // The comparison ignores the culture, so `I` still matches `i` under the Turkish culture.
    [Test]
    [SetCulture("tr-TR")]
    public void TryParse_TurkishCulture_FoldsAsciiI()
    {
        Assert.That(Choice.TryParse("FIRST", out Kind kind) && kind == Kind.First, Is.True);
    }

    [Test]
    public void TryParse_Null_ReturnsFalse()
    {
        bool parsed = Choice.TryParse(null, out Kind kind);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(parsed, Is.False);
            Assert.That(kind, Is.Default);
        }
    }

    // 2 names that only differ in letter case would read as the same name.
    [Test]
    public void GetNames_NamesEqualIgnoringCase_Throws()
    {
        Assert.That(
            Choice.GetNames<Clashing>,
            Throws.InvalidOperationException.With.Message.EqualTo("Clashing: the name 'http-server' clashes with 'http-server', because names match in any letter case."));
    }

    [Test]
    public void TryParse_AliasEqualToANameIgnoringCase_Throws()
    {
        Assert.That(
            () => Choice.TryParse("x", out AliasClash _),
            Throws.InvalidOperationException.With.Message.EqualTo("AliasClash: the name 'Info' clashes with 'info', because names match in any letter case."));
    }

    [Test]
    public void GetNames_EmptyAlias_Throws()
    {
        Assert.That(Choice.GetNames<EmptyAlias>, Throws.InvalidOperationException.With.Message.StartsWith("EmptyAlias.First: "));
    }

    [Test]
    public void GetNames_EmptyName_Throws()
    {
        Assert.That(
            Choice.GetNames<EmptyName>,
            Throws.InvalidOperationException.With.Message.EqualTo("EmptyName.First: a name can't be empty or white space."));
    }

    // `[ChoiceAlias(member, alias)]` also works on a member of the same enum.
    [Test]
    public void GetNames_AliasForAnotherMemberOnTheEnum_ListsTheAlias()
    {
        Assert.That(Choice.GetNames<MemberAlias>(), Is.EqualTo(["first", "second", "f"]));
    }

    [Test]
    public void GetNames_EnumWithoutMembers_Throws()
    {
        Assert.That(Choice.GetNames<Empty>, Throws.InvalidOperationException.With.Message.StartsWith("Empty: "));
    }

    private enum Kind
    {
        [ChoiceAlias("a")]
        First,

        SecondKind,
    }

    private enum Server
    {
        HTTPServer,

        FField,
    }

    private enum Renamed
    {
        [JsonStringEnumMemberName("one.two")]
        OneTwo,

        Plain,
    }

    private enum Umlaut
    {
        [JsonStringEnumMemberName("\u00FCber")]
        Uber,
    }

    private enum Clashing
    {
        HTTPServer,

        HttpServer,
    }

    private enum AliasClash
    {
        [ChoiceAlias("Info")]
        Information,

        Info,
    }

    private enum EmptyAlias
    {
        [ChoiceAlias(" ")]
        First,
    }

    private enum EmptyName
    {
        [JsonStringEnumMemberName("")]
        First,
    }

    private enum MemberAlias
    {
        [ChoiceAlias(Second, "f")]
        First,

        Second,
    }

    private enum Empty
    {
    }

    [JsonConverter(typeof(JsonStringEnumConverter))]
    private enum Owned
    {
        FirstOwned,

        SecondOwned,
    }
}
