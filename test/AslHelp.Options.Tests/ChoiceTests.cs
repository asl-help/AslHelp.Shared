using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AslHelp.Options.Tests;

[TestFixture]
public class ChoiceTests
{
    // The names come in member order, followed by the aliases.
    [Test]
    public void GetNames_EnumWithAliases_ListsNamesThenAliases()
    {
        Assert.That(Choice.GetNames<Kind>(), Is.EqualTo(["first", "second-kind", "a"]));
    }

    // The list is the cached one, so a caller can't change it.
    [Test]
    public void GetNames_Result_IsReadOnly()
    {
        Assert.That(((ICollection<string>)Choice.GetNames<Kind>()).IsReadOnly, Is.True);
    }

    // Two capitals at the start stay together, the way JsonNamingPolicy.KebabCaseLower writes them.
    [Test]
    public void GetNames_TwoCapitals_StayTogether()
    {
        Assert.That(Choice.GetNames<Server>(), Is.EqualTo(["http-server", "f-field"]));
    }

    // A JsonStringEnumMemberName takes the place of the kebab-case name.
    [Test]
    public void GetNames_MemberNameAttribute_ReplacesTheName()
    {
        Assert.That(Choice.GetNames<Renamed>(), Is.EqualTo(["one.two", "plain"]));
    }

    // A name reads in any ASCII letter case.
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

    // An alias reads like a name, in any letter case.
    [TestCase("a")]
    [TestCase("A")]
    public void TryParse_Alias_ReturnsTheMember(string text)
    {
        Assert.That(Choice.TryParse(text, out Kind kind) && kind == Kind.First, Is.True);
    }

    // The C# name reads too, in any ASCII letter case, because the default settings take member names.
    [TestCase("SecondKind")]
    [TestCase("secondkind")]
    public void TryParse_CSharpName_ReturnsTheMember(string text)
    {
        Assert.That(Choice.TryParse(text, out Kind kind) && kind == Kind.SecondKind, Is.True);
    }

    // Only ASCII letters fold, so a non-ASCII letter has to match exactly on every OS and framework.
    [TestCase("über", true)]
    [TestCase("ÜBER", false)]
    public void TryParse_NonAsciiLetter_MatchesExactlyOnly(string text, bool expected)
    {
        Assert.That(Choice.TryParse(text, out Umlaut _), Is.EqualTo(expected));
    }

    // The folding ignores the culture, so a Turkish dotted I doesn't get in the way.
    [Test]
    [SetCulture("tr-TR")]
    public void TryParse_TurkishCulture_FoldsAsciiI()
    {
        Assert.That(Choice.TryParse("FIRST", out Kind kind) && kind == Kind.First, Is.True);
    }

    // A null text names no member, so it returns false like any other unknown text.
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

    // 2 names that only differ in letter case would read as 1, so the enum is refused.
    [Test]
    public void GetNames_NamesEqualIgnoringCase_Throws()
    {
        Assert.That(
            Choice.GetNames<Clashing>,
            Throws.InvalidOperationException.With.Message.EqualTo("Clashing: the name 'http-server' clashes with 'http-server', because names match in any letter case."));
    }

    // An alias that matches a name in another letter case is refused too.
    [Test]
    public void TryParse_AliasEqualToANameIgnoringCase_Throws()
    {
        Assert.That(
            () => Choice.TryParse("x", out AliasClash _),
            Throws.InvalidOperationException.With.Message.EqualTo("AliasClash: the name 'Info' clashes with 'info', because names match in any letter case."));
    }

    // An empty alias could never be written in a document.
    [Test]
    public void GetNames_EmptyAlias_Throws()
    {
        Assert.That(Choice.GetNames<EmptyAlias>, Throws.InvalidOperationException.With.Message.StartsWith("EmptyAlias.First: "));
    }

    // An empty name could never be written in a document either, on any framework.
    [Test]
    public void GetNames_EmptyName_Throws()
    {
        Assert.That(
            Choice.GetNames<EmptyName>,
            Throws.InvalidOperationException.With.Message.EqualTo("EmptyName.First: a name can't be empty or white space."));
    }

    // The form that points at a member also works on a member of the same enum.
    [Test]
    public void GetNames_AliasForAnotherMemberOnTheEnum_ListsTheAlias()
    {
        Assert.That(Choice.GetNames<MemberAlias>(), Is.EqualTo(["first", "second", "f"]));
    }

    // An enum without members has nothing a document could write.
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
