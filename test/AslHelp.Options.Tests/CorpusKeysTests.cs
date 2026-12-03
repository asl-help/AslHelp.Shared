using NUnit.Framework;

namespace AslHelp.Options.Tests;

[TestFixture]
public class CorpusKeysTests
{
    // A colon key into a dictionary keeps its entry key. The keys inside the entry follow the policy.
    [Test]
    public void Rename_ColonKeyIntoADictionary_KeepsTheEntryKey()
    {
        string renamed = Rename<Widget>("""{"named:aB":{"memorySize":1},"output:kind":"file"}""", OptionsProfiles.Snake);

        Assert.That(renamed, Is.EqualTo("""{"named:aB":{"memory_size":1},"output:kind":"file"}"""));
    }

    // Comments, a repeated key and a key that isn't an option stay. Each key of a member becomes the member in C#.
    [Test]
    public void Rename_TextWithCommentsAndARepeatedKey_KeepsBoth()
    {
        string renamed = Rename<Widget>("{ // c\n\"size\":1, /* d */ \"size\":2, \"zz\":3, \"versions\":[{\"memorySize\":4}] }", OptionsProfiles.Stj);

        Assert.That(renamed, Is.EqualTo("{ // c\n\"Size\":1, /* d */ \"Size\":2, \"zz\":3, \"Versions\":[{\"MemorySize\":4}] }"));
    }

    // Text that isn't JSON stays unchanged.
    [Test]
    public void Rename_BrokenText_ReturnsItUnchanged()
    {
        Assert.That(Rename<Widget>("""{"size":1,""", OptionsProfiles.Stj), Is.EqualTo("""{"size":1,"""));
    }

    private static string Rename<T>(string json, OptionsProfile profile)
    {
        return CorpusKeys.Rename(json, typeof(T), OptionsReaderSettings.Default, profile.Settings);
    }
}
