using NUnit.Framework;

namespace AslHelp.Options.Tests;

[TestFixture]
public class CorpusKeysTests
{
    // The entry key stays, while the keys inside the entry follow the policy.
    [Test]
    public void Rename_ColonKeyIntoADictionary_KeepsTheEntryKey()
    {
        string renamed = Rename<Widget>("""{"named:aB":{"memorySize":1},"output:kind":"file"}""", OptionsProfiles.Snake);

        Assert.That(renamed, Is.EqualTo("""{"named:aB":{"memory_size":1},"output:kind":"file"}"""));
    }

    // Only the keys of members change, so comments, repeated keys and unknown keys stay.
    [Test]
    public void Rename_TextWithCommentsAndARepeatedKey_KeepsBoth()
    {
        string renamed = Rename<Widget>("{ // c\n\"size\":1, /* d */ \"size\":2, \"zz\":3, \"versions\":[{\"memorySize\":4}] }", OptionsProfiles.Stj);

        Assert.That(renamed, Is.EqualTo("{ // c\n\"Size\":1, /* d */ \"Size\":2, \"zz\":3, \"Versions\":[{\"MemorySize\":4}] }"));
    }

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
