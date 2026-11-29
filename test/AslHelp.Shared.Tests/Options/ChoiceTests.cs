using AslHelp.Logging;
using AslHelp.Options;
using AslHelp.Options.Binding;
using NUnit.Framework;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AslHelp.Tests.Options;

[TestFixture]
public class ChoiceTests
{
    [Test]
    public void GetNames_AnEnumWithAnAlias_ListsTheKebabCaseNamesThenTheAlias()
    {
        Assert.That(Choice.GetNames<Kind>(), Is.EqualTo(["first", "second-kind", "a"]));
    }

    [TestCase("second-kind")]
    [TestCase("Second-Kind")]
    public void TryParse_ANameInAnyCase_FindsItsMember(string text)
    {
        bool parsed = Choice.TryParse(text, out Kind kind);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(parsed, Is.True);
            Assert.That(kind, Is.EqualTo(Kind.SecondKind));
        }
    }

    [Test]
    public void TryParse_AnAlias_FindsItsMember()
    {
        Assert.That(Choice.TryParse("a", out Kind kind) && kind == Kind.First, Is.True);
    }

    [Test]
    public void TryParse_TheMemberNameWithoutKebabCase_IsNoSpelling()
    {
        Assert.That(Choice.TryParse("secondkind", out Kind _), Is.False);
    }

    // A log level reads from the same name a formatted line shows.
    [Test]
    public void TryParse_ALogLevelAlias_ReturnsTheLevel()
    {
        Assert.That(Choice.TryParse("info", out LogLevel level) && level == LogLevel.Information, Is.True);
    }

    [Test]
    public void Deserialize_ASpelling_BindsTheMember()
    {
        Assert.That(JsonSerializer.Deserialize<Kind>("\"second-kind\"", OptionsBinder.Options), Is.EqualTo(Kind.SecondKind));
    }

    [Test]
    public void Deserialize_AnUnknownSpelling_ThrowsWithTheSpellings()
    {
        Assert.That(
            () => JsonSerializer.Deserialize<Kind>("\"third\"", OptionsBinder.Options),
            Throws.TypeOf<JsonException>().With.Message.EqualTo("'third' isn't one of \"first\", \"second-kind\", \"a\"."));
    }

    // A number would bind whatever member has that value, which a document never means.
    [Test]
    public void Deserialize_ANumber_Throws()
    {
        Assert.That(() => JsonSerializer.Deserialize<Kind>("1", OptionsBinder.Options), Throws.TypeOf<JsonException>());
    }

    [Test]
    public void Deserialize_NullIntoANullableChoice_BindsNull()
    {
        Assert.That(JsonSerializer.Deserialize<Kind?>("null", OptionsBinder.Options), Is.Null);
    }

    // An enum that declares a converter of its own binds through it, so a spelling of that converter reads.
    [Test]
    public void Deserialize_AnEnumWithAConverterOfItsOwn_BindsThroughIt()
    {
        Assert.That(JsonSerializer.Deserialize<Owned>("\"SecondOwned\"", OptionsBinder.Options), Is.EqualTo(Owned.SecondOwned));
    }

    [Test]
    public void Serialize_AMember_WritesItsKebabCaseName()
    {
        Assert.That(JsonSerializer.Serialize(Kind.SecondKind, OptionsBinder.Options), Is.EqualTo("\"second-kind\""));
    }

    // No spelling reads a value back that no member has, so writing one fails.
    [Test]
    public void Serialize_AValueNoMemberHas_Throws()
    {
        Assert.That(
            () => JsonSerializer.Serialize((Kind)5, OptionsBinder.Options),
            Throws.TypeOf<JsonException>().With.Message.EqualTo("'5' isn't one of \"first\", \"second-kind\", \"a\"."));
    }

    // Two capitals at the start stay together, the way `JsonNamingPolicy.KebabCaseLower` writes them.
    [Test]
    public void GetNames_AMemberOpeningWithTwoCapitals_KeepsThemTogether()
    {
        Assert.That(Choice.GetNames<Field>(), Is.EqualTo(["f-field"]));
    }

    private enum Kind
    {
        [ChoiceAlias("a")]
        First,

        SecondKind,
    }

    private enum Field
    {
        FField,
    }

    [JsonConverter(typeof(JsonStringEnumConverter))]
    private enum Owned
    {
        FirstOwned,

        SecondOwned,
    }
}
