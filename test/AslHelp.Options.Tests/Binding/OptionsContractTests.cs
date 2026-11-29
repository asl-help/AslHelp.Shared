using AslHelp.Options.Binding;
using NUnit.Framework;
using System.Collections.Generic;
using System.Linq;

namespace AslHelp.Tests.Options.Binding;

[TestFixture]
public class OptionsContractTests
{
    // The keys are the ones the serializer produces: renamed and camel-cased, with the opted-in field included and the
    // ignored member and the plain field left out.
    [Test]
    public void GetMembers_AnOptionsType_ListsWhatTheSerializerBindsUnderItsDocumentKeys()
    {
        var keys = OptionsContract.GetMembers(typeof(FixtureMembers)).Select(static member => member.Key);

        Assert.That(keys, Is.EquivalentTo((string[])["label", "includedField", "parts", "leaf", "leaves", "named", "title"]));
    }

    [Test]
    public void GetMembers_ASectionALeafAndAListOfOptions_AreToldApart()
    {
        var widget = OptionsContract.GetMembers(typeof(FixtureWidget)).ToDictionary(static member => member.Key);
        var catalog = OptionsContract.GetMembers(typeof(FixtureCatalog)).ToDictionary(static member => member.Key);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(OptionsContract.GetContract(widget["parts"].Type).IsOptions, Is.True);
            Assert.That(OptionsContract.GetContract(widget["size"].Type).IsOptions, Is.False);
            Assert.That(widget["size"].IsRequired, Is.True);
            Assert.That(widget["kind"].IsRequired, Is.False);
            Assert.That(OptionsContract.GetContract(catalog["entries"].Type).HoldsOptions, Is.True);
            Assert.That(OptionsContract.GetContract(catalog["named"].Type).HoldsOptions, Is.True);
            Assert.That(OptionsContract.GetContract(catalog["tags"].Type).HoldsOptions, Is.False);
            Assert.That(OptionsContract.GetContract(catalog["tags"].Type).ItemType, Is.EqualTo(typeof(string)));
        }
    }

    // The innermost item type decides, so a list of lists of sections nests each section.
    [Test]
    public void GetContract_NestedListsOfOptions_HoldOptions()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(OptionsContract.GetContract(typeof(List<List<FixtureEntry>>)).HoldsOptions, Is.True);
            Assert.That(OptionsContract.GetContract(typeof(Dictionary<string, List<FixtureEntry>>)).HoldsOptions, Is.True);
            Assert.That(OptionsContract.GetContract(typeof(List<List<string>>)).HoldsOptions, Is.False);
        }
    }

    // The extension data member holds the keys no member takes, so it's no option of its own.
    [Test]
    public void GetMembers_ATypeWithExtensionData_LeavesTheExtensionDataMemberOut()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(OptionsContract.GetMembers(typeof(FixtureOpen)).Select(static member => member.Key), Is.EqualTo(["retained"]));
            Assert.That(OptionsContract.TryGetMember(typeof(FixtureOpen), "additionalProperties", out _), Is.False);
        }
    }

    [Test]
    public void TryGetMember_ARenamedKey_FindsTheMember()
    {
        Assert.That(OptionsContract.TryGetMember(typeof(FixtureParts), "full_width", out var member) && member.Key == "full_width", Is.True);
    }

    [Test]
    public void TryGetMember_AKeyTheTypeDoesNotBind_ReturnsFalse()
    {
        Assert.That(OptionsContract.TryGetMember(typeof(FixtureWidget), "Size", out _), Is.False);
    }
}
