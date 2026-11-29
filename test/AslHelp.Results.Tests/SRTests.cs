using NUnit.Framework;
using System.Collections;
using System.Globalization;
using System.Linq;

namespace AslHelp.Results.Tests;

[TestFixture]
public class SRTests
{
    // Pins the full name because ILRepack renames a second SR with the same name and its lookup then fails.
    [Test]
    public void ResourceName_IsUniqueToThisAssembly()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(typeof(SR).FullName, Is.EqualTo("AslHelp.Results.SR"));
            Assert.That(typeof(SR).Assembly.GetManifestResourceNames(), Does.Contain("AslHelp.Results.SR.resources"));
        }
    }

    [Test]
    public void EveryEntry_HasText()
    {
        var set = SR.ResourceManager.GetResourceSet(CultureInfo.InvariantCulture, createIfNotExists: true, tryParents: true);

        Assert.That(set, Is.Not.Null);

        var entries = set!.Cast<DictionaryEntry>().ToArray();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(entries, Is.Not.Empty);
            Assert.That(entries.Select(static entry => entry.Value as string), Has.None.Null.And.None.Empty);
        }
    }

    [Test]
    public void FailedUnwrap_ThrowsTheResourceText()
    {
        Assert.That(
            () => Result.Ok().UnwrapErr(),
            Throws.InvalidOperationException.With.Message.EqualTo("The result is a success and has no error."));
    }
}
