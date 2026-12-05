using AslHelp.Options.Contracts;
using AslHelp.Options.Errors;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading;
using RangeAttribute = System.ComponentModel.DataAnnotations.RangeAttribute;

namespace AslHelp.Options.Tests;

[TestFixture]
public class OptionsContractTests
{
    // A getter-only section, list or dictionary is an option the document fills; a computed or fixed member isn't.
    [Test]
    public void Get_GetterOnlyMembers_OnlyFillableOnesAreOptions()
    {
        var root = (ObjectContract)RootContract.Get(typeof(Getters), OptionsReaderSettings.Default).Root;

        Assert.That(root.Members.Select(static member => member.Key), Is.EqualTo(["section", "numbers", "map", "preset"]));
    }

    // Presence is read from the document, so `required`, [JsonRequired] and a constructor parameter all count.
    [Test]
    public void Get_RequiredMembers_AreMarkedRequired()
    {
        var widget = (ObjectContract)RootContract.Get(typeof(Widget), OptionsReaderSettings.Default).Root;
        var record = (ObjectContract)RootContract.Get(typeof(Rec), OptionsReaderSettings.Default).Root;
        var relaxed = (ObjectContract)RootContract.Get(typeof(SetsRequired), OptionsReaderSettings.Default).Root;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(widget.Members.Where(static member => member.IsRequired).Select(static member => member.Key), Is.EqualTo(["size"]));
            Assert.That(record.Members.Where(static member => member.IsRequired).Select(static member => member.Key), Is.EqualTo(["a"]));
            Assert.That(relaxed.Members.Any(static member => member.IsRequired), Is.False);
        }
    }

    // The contract is built once per type and cached.
    [Test]
    public void Get_Twice_ReturnsTheSameContract()
    {
        var first = RootContract.Get(typeof(Widget), OptionsReaderSettings.Default);
        var second = RootContract.Get(typeof(Widget), OptionsReaderSettings.Default);

        Assert.That(second, Is.SameAs(first));
    }

    // Threads that build the same recursive contract at once each get a complete one.
    [Test]
    public void Get_FromManyThreads_BuildsOneUsableContract()
    {
        const int Count = 32;
        using Barrier barrier = new(Count);

        var contracts = new RootContract[Count];
        var threads = Enumerable.Range(0, Count).Select(index => new Thread(() =>
        {
            barrier.SignalAndWait();
            contracts[index] = RootContract.Get(typeof(ThreadTree), OptionsReaderSettings.Default);
        })).ToArray();

        foreach (var thread in threads)
        {
            thread.Start();
        }

        foreach (var thread in threads)
        {
            thread.Join();
        }

        var root = (ObjectContract)contracts[0].Root;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(contracts.Distinct().Count(), Is.EqualTo(1));
            Assert.That(root.TryGetMember("child", out var child) && child.Type == root, Is.True);
        }
    }

    // Threads that build the contracts of several fresh types at once, of one type and of several types in one read,
    // each get a contract that reads.
    [Test]
    public void Get_FromManyThreads_SeveralTypes_EachReads()
    {
        const int Count = 32;
        using Barrier barrier = new(Count);

        Type[] types = [typeof(ThreadFirst), typeof(ThreadSecond), typeof(ThreadThird), typeof(ThreadFourth)];
        var results = new bool[Count];
        var threads = Enumerable.Range(0, Count).Select(index => new Thread(() =>
        {
            var type = types[index % types.Length];
            barrier.SignalAndWait();

            bool single = TypedReader.Read(type, """{"value":1}""").Errors is null;
            bool parts = OptionsReader.Read(
                [typeof(ThreadFirst), typeof(ThreadOther)],
                OptionsSource.Json("""{"value":1,"other":2}""", "a.jsonc")).IsOk;

            results[index] = single && parts;
        })).ToArray();

        foreach (var thread in threads)
        {
            thread.Start();
        }

        foreach (var thread in threads)
        {
            thread.Join();
        }

        Assert.That(results, Is.All.True);
    }

    // A list or dictionary that contains itself resolves to itself, as a recursive section does.
    [Test]
    public void Get_RecursiveCollections_ResolveToThemselves()
    {
        var root = (ObjectContract)RootContract.Get(typeof(HoldsRecursiveCollections), OptionsReaderSettings.Default).Root;
        var list = (ListContract)root.Members[0].Type;
        var dictionary = (DictionaryContract)root.Members[1].Type;

        using (Assert.EnterMultipleScope())
        {
            Assert.That((list.Item, list.IsRecursive), Is.EqualTo((list, true)));
            Assert.That((dictionary.Value, dictionary.IsRecursive), Is.EqualTo((dictionary, true)));
        }
    }

    // A type nested in a generic type is generic, but its own name has no tick.
    [Test]
    public void Get_TypeNestedInAGenericType_Builds()
    {
        var root = (ObjectContract)RootContract.Get(typeof(GenericOuter<int>.Settings), OptionsReaderSettings.Default).Root;

        Assert.That(root.Members[0].Key, Is.EqualTo("a"));
    }

    // Messages spell a type the way C# does.
    [TestCase(typeof(int), "int")]
    [TestCase(typeof(int?), "int?")]
    [TestCase(typeof(byte[]), "byte[]")]
    [TestCase(typeof(int[,]), "int[,]")]
    [TestCase(typeof(nint), "nint")]
    [TestCase(typeof(Dictionary<string, List<long>>), "Dictionary<string, List<long>>")]
    [TestCase(typeof(GenericOuter<int>.Settings), "Settings")]
    [TestCase(typeof(GenericOuter<int>.Pair<string>), "Pair<string>")]
    public void TypeNames_SpellTheTypeAsCSharp(Type type, string name)
    {
        Assert.That(TypeNames.Display(type), Is.EqualTo(name));
    }

    // A double bound keeps the text the author wrote on every framework, a number is compared against it exactly,
    // and an infinite bound leaves its side open.
    [Test]
    public void Range_Bounds_AreComparedExactly()
    {
        var members = ((ObjectContract)RootContract.Get(typeof(ExactRanges), OptionsReaderSettings.Default).Root).Members;
        var money = (RangeRule)members[0].ItemRules[0];
        var atMost = (RangeRule)members[1].ItemRules[0];

        using (Assert.EnterMultipleScope())
        {
            Assert.That((money.Minimum.Text, money.Maximum.Text), Is.EqualTo(("0.1", "0.3")));
            Assert.That(
                (money.Admits("0.1"), money.Admits("3e-1"), money.Admits("0.30000000000000001"), money.Admits("0.09999999999999999999999999999")),
                Is.EqualTo((true, true, false, false)));
            Assert.That(
                (atMost.Minimum.IsInfinite, atMost.Admits("-1e300"), atMost.Admits("5"), atMost.Admits("5.0000000000000000001")),
                Is.EqualTo((true, true, true, false)));
        }
    }

    // An infinite minimum above every number admits nothing.
    [Test]
    public void Range_PositiveInfiniteMinimum_Throws()
    {
        AssertThrows<RangeAboveEverything>("RangeAboveEverything.Size: the minimum of [Range] is above its maximum.");
    }

    // A recursive collection has no innermost values, so [Range] fits none of it.
    [Test]
    public void Range_OnARecursiveList_Throws()
    {
        AssertThrows<RangeOnSelfList>("RangeOnSelfList.Items: [Range] doesn't fit an option of type SelfList.");
    }

    // Two names that only differ in letter case would read as one.
    [Test]
    public void Enum_NamesEqualIgnoringCase_Throws()
    {
        AssertThrows<HoldsClashingEnum>("ClashingEnum: the name 'http-server' clashes with 'http-server'");
    }

    // Two members whose kebab-case names are equal can't both be named.
    [Test]
    public void Enum_TwoMembersOneName_Throws()
    {
        AssertThrows<HoldsSameNameEnum>("SameNameEnum: the name 'abc' clashes with 'abc'");
    }

    // An alias that matches a name in any letter case would hide the name.
    [Test]
    public void Alias_EqualToANameIgnoringCase_Throws()
    {
        AssertThrows<HoldsAliasClash>("AliasClashEnum: the name 'First'");
    }

    // An empty alias could never be written.
    [Test]
    public void Alias_Empty_Throws()
    {
        AssertThrows<HoldsEmptyAlias>("EmptyAliasEnum.First: ");
    }

    // An option-level alias has to name a member of the option's enum.
    [Test]
    public void ForeignAlias_MemberOfAnotherEnum_Throws()
    {
        AssertThrows<ForeignOtherEnum>("ForeignOtherEnum.Day: the alias stands for 'Low', which isn't a value of DayOfWeek.");
    }

    // An option-level alias equal to a name of the enum would hide the name.
    [Test]
    public void ForeignAlias_EqualToAName_Throws()
    {
        AssertThrows<ForeignEqualToName>("ForeignEqualToName.Day: the name 'MONDAY' clashes with 'monday'");
    }

    // The same alias twice on 1 option is a clash too.
    [Test]
    public void ForeignAlias_Twice_Throws()
    {
        AssertThrows<ForeignTwice>("ForeignTwice.Day: the name 'mon' clashes with 'mon'");
    }

    // On an option, the alias has to name the member it stands for.
    [Test]
    public void ForeignAlias_OneArgumentFormOnAnOption_Throws()
    {
        AssertThrows<ForeignOneArgument>("ForeignOneArgument.Day: the alias 'mon' needs to name the enum member");
    }

    // An alias on an option whose type isn't an enum has nothing to name.
    [Test]
    public void ForeignAlias_OnANonEnumOption_Throws()
    {
        AssertThrows<ForeignOnString>("ForeignOnString.Text: [ChoiceAlias] needs an option of an enum type");
    }

    // A type with no way to read it from a document is refused when the contract is built.
    [Test]
    public void UnsupportedType_Throws()
    {
        AssertThrows<HoldsDocument>("HoldsDocument.Document: JsonDocument can't be read from an options document.");
    }

    // An interface that isn't a collection can't be created.
    [Test]
    public void InterfaceMember_Throws()
    {
        AssertThrows<HoldsInterface>("HoldsInterface.Shape: IShape is an interface or an abstract type");
    }

    // Polymorphism isn't supported until a consumer needs it.
    [Test]
    public void PolymorphicType_Throws()
    {
        AssertThrows<HoldsPolymorphic>("HoldsPolymorphic.Animal: Animal is polymorphic");
    }

    // A dictionary key has to be a string, an integer or a non-flags enum.
    [Test]
    public void DictionaryKeyType_Throws()
    {
        AssertThrows<HoldsGuidKeys>("HoldsGuidKeys.Map: a dictionary key has to be a string, an integer or a non-flags enum, not Guid.");
    }

    // A loose number handling would take numbers in strings, which the grammar doesn't.
    [Test]
    public void NumberHandling_Throws()
    {
        AssertThrows<LooseNumbers>("LooseNumbers.Size: only JsonNumberHandling.Strict is supported.");
    }

    // A member key can't hold a colon, because colon keys are split there.
    [Test]
    public void MemberKeyWithColon_Throws()
    {
        AssertThrows<ColonKey>("ColonKey.Value: the key 'a:b' can't have a ':' in it");
    }

    // A getter-only member that returns null has no object for the document to fill.
    [Test]
    public void GetterReturningNull_Throws()
    {
        AssertThrows<NullGetter>("NullGetter.Section: the getter returns null on a new instance");
    }

    // An invalid pattern is found when the contract is built, with .NET's reason.
    [Test]
    public void InvalidPattern_Throws()
    {
        AssertThrows<BadPattern>("BadPattern.Text: '[a' isn't a valid regular expression.");
    }

    // A rule on a member whose type it doesn't fit is refused, for each of the 5 rules with a type to fit.
    [TestCase(typeof(RangeOnString), "RangeOnString.Text: [Range] doesn't fit an option of type string.")]
    [TestCase(typeof(LengthOnInt), "LengthOnInt.Size: [StringLength] doesn't fit an option of type int.")]
    [TestCase(typeof(PatternOnInt), "PatternOnInt.Size: [RegularExpression] doesn't fit an option of type int.")]
    [TestCase(typeof(MinLengthOnInt), "MinLengthOnInt.Size: [MinLength] doesn't fit an option of type int.")]
    [TestCase(typeof(MaxLengthOnInt), "MaxLengthOnInt.Size: [MaxLength] doesn't fit an option of type int.")]
    public void Rule_OnAMemberItDoesNotFit_Throws(Type type, string message)
    {
        Assert.That(() => RootContract.Get(type, OptionsReaderSettings.Default), Throws.InvalidOperationException.With.Message.EqualTo(message));
    }

    // A minimum above the maximum admits no value.
    [Test]
    public void Range_MinAboveMax_Throws()
    {
        AssertThrows<RangeUpsideDown>("RangeUpsideDown.Size: the minimum of [Range] is above its maximum.");
    }

    // Bounds given as text have to be numbers.
    [Test]
    public void Range_NonNumericBounds_Throws()
    {
        AssertThrows<RangeOfText>("RangeOfText.Size: the bounds of [Range] have to be numbers.");
    }

    // Negative lengths admit nothing.
    [Test]
    public void StringLength_MinAboveMax_Throws()
    {
        AssertThrows<LengthUpsideDown>("LengthUpsideDown.Text: the lengths of [StringLength]");
    }

    // The sibling has to exist.
    [Test]
    public void RequiredWhen_UnknownSibling_Throws()
    {
        AssertThrows<WhenUnknown>("WhenUnknown.Path: [RequiredWhen] takes the C# name of an option, but the type doesn't have 'Knd'.");
    }

    // Each value has to have the sibling's type, so a typo can't make the rule never fire.
    [Test]
    public void RequiredWhen_WrongValueType_Throws()
    {
        AssertThrows<WhenWrongType>("WhenWrongType.Path: the value 'file' of [RequiredWhen] doesn't have the type of 'kind'.");
    }

    // A flags sibling has no single value to compare.
    [Test]
    public void RequiredWhen_FlagsDecider_Throws()
    {
        AssertThrows<WhenFlags>("WhenFlags.Path: the sibling 'sinks' that [RequiredWhen] names");
    }

    // Without values the rule could never fire.
    [Test]
    public void RequiredWhen_NoValues_Throws()
    {
        AssertThrows<WhenNoValues>("WhenNoValues.Path: [RequiredWhen] needs at least one value.");
    }

    // An option can't decide whether it's required itself.
    [Test]
    public void RequiredWhen_NamingItself_Throws()
    {
        AssertThrows<WhenSelf>("WhenSelf.Path: [RequiredWhen] can't name the option it's placed on.");
    }

    // Each name has to be the C# name of a member of the type.
    [Test]
    public void RequiredAnyOf_UnknownMember_Throws()
    {
        AssertThrows<AnyOfUnknown>("AnyOfUnknown: [RequiredAnyOf] takes the C# names of options, but the type doesn't have 'Hsh'.");
    }

    // 1 member would just be [Required].
    [Test]
    public void RequiredAnyOf_OneKey_Throws()
    {
        AssertThrows<AnyOfOne>("AnyOfOne: [RequiredAnyOf] needs at least 2 members.");
    }

    // A member listed twice is a mistake in the attribute. The message prints its key.
    [Test]
    public void RequiredAnyOf_Repeat_Throws()
    {
        AssertThrows<AnyOfRepeat>("AnyOfRepeat: [RequiredAnyOf] lists 'a' more than once.");
    }

    // The key of the sibling in the document isn't its C# name, so it doesn't point at the sibling.
    [Test]
    public void RequiredWhen_DocumentKey_Throws()
    {
        AssertThrows<WhenDocumentKey>("WhenDocumentKey.Path: [RequiredWhen] takes the C# name of an option, but the type doesn't have 'kind'.");
    }

    // The document keys hash and memorySize aren't the C# names of the members, so [RequiredAnyOf] doesn't find them.
    [Test]
    public void RequiredAnyOf_DocumentKey_Throws()
    {
        AssertThrows<AnyOfDocumentKeys>("AnyOfDocumentKeys: [RequiredAnyOf] takes the C# names of options, but the type doesn't have 'hash'.");
    }

    // A sibling with a key of its own is found as nameof writes it. The error of a document prints the key.
    [Test]
    public void RequiredWhen_SiblingWithJsonPropertyName_PrintsTheDocumentKey()
    {
        var error = ((OptionsErrors)OptionsReader.Read<WhenRenamed>("""{"mode":"file"}""", "a.jsonc").UnwrapErr()).Errors.Single();

        Assert.That(error.Message, Is.EqualTo("'path' is required when 'mode' is \"file\"."));
    }

    // The members are found as nameof writes them under any policy. The error prints the keys of the policy.
    [Test]
    public void RequiredAnyOf_UnderSnakeCase_PrintsTheKeysOfThePolicy()
    {
        var error = ((OptionsErrors)OptionsReader.Read<AnyOfSnake>("{}", "a.jsonc", OptionsProfiles.Snake.Settings).UnwrapErr()).Errors.Single();

        Assert.That(error.Message, Is.EqualTo("The document requires one of hash, memory_size."));
    }

    // A type System.Text.Json can't create is refused before any document sets it.
    [TestCase(typeof(HoldsPrivateConstructor), "PrivateConstructor: System.Text.Json can't read the type.")]
    [TestCase(typeof(ParameterWithoutProperty), "ParameterWithoutProperty: System.Text.Json can't read the type.")]
    [TestCase(typeof(TwoConstructors), "TwoConstructors: System.Text.Json can't read the type.")]
    [TestCase(typeof(ThrowsForTheDefaultArgument), "ThrowsForTheDefaultArgument: the constructor throws on a new instance.")]
    public void Type_SerializerCanNotCreate_Throws(Type type, string messageStart)
    {
        Assert.That(
            () => RootContract.Get(type, OptionsReaderSettings.Default),
            Throws.InvalidOperationException.With.Message.StartsWith(messageStart));
    }

    // A getter-only member whose object a document can't fill is refused before any document sets it.
    [TestCase(typeof(ArrayGetter), "ArrayGetter.Items: the getter returns an array or a read-only collection, which a document can't fill.")]
    [TestCase(typeof(ReadOnlyGetter), "ReadOnlyGetter.Items: the getter returns an array or a read-only collection, which a document can't fill.")]
    public void Type_GetterOnlyMemberThatCanNotBeFilled_Throws(Type type, string message)
    {
        Assert.That(() => RootContract.Get(type, OptionsReaderSettings.Default), Throws.InvalidOperationException.With.Message.EqualTo(message));
    }

    // An enum name the contract refuses gets its own message on every framework, before System.Text.Json sees it.
    [Test]
    public void Choice_EmptyName_ThrowsTheSameOnEveryFramework()
    {
        AssertThrows<HoldsEmptyName>("EmptyNamed.A: a name can't be empty or white space.");
    }

    // A pattern construct that .NET and JavaScript read differently is refused.
    [TestCase("a\\ab", "\\a")]
    [TestCase("\\e", "\\e")]
    [TestCase("[a-z-[aeiou]]+", "-[")]
    [TestCase("(?<a>x)(?<-a>y)", "(?<-a")]
    [TestCase("(?<a-b>x)", "(?<a-b")]
    [TestCase("(?<1>x)", "(?<1")]
    [TestCase("(?'n'x)", "(?'")]
    [TestCase("[]a]", "[]")]
    [TestCase("[^]", "[^]")]
    [TestCase("[\\S]", "[\\S")]
    [TestCase("[\\p{L}]", "\\p")]
    public void Pattern_DotNetOnlyConstruct_IsFound(string pattern, string construct)
    {
        Assert.That(JavaScriptPattern.FindDotNetOnly(pattern), Is.EqualTo(construct));
    }

    // Constructs both read the same way pass, also escaped and inside a class.
    [TestCase("(?<name>x)\\k<name>")]
    [TestCase("(?<=a)b(?<!c)")]
    [TestCase("(?:a)(?=b)(?!c)")]
    [TestCase("\\(?i\\)")]
    [TestCase("[(?i]")]
    [TestCase("\\\\p")]
    [TestCase("[\\]a]")]
    public void Pattern_ConstructBothReadTheSame_Passes(string pattern)
    {
        Assert.That(JavaScriptPattern.FindDotNetOnly(pattern), Is.Null);
    }

    // \s, \S, . and $ take the characters JavaScript gives them, which .NET with ECMAScript doesn't.
    [TestCase("\\s", "\u00A0", true)]
    [TestCase("\\s", "\u2028", true)]
    [TestCase("[\\sa]", "\uFEFF", true)]
    [TestCase("\\S", "\u00A0", false)]
    [TestCase("\\S", "x", true)]
    [TestCase(".", "\r", false)]
    [TestCase(".", "\u2028", false)]
    [TestCase(".", "x", true)]
    [TestCase("[.]", ".", true)]
    [TestCase("[.]", "x", false)]
    [TestCase("a$", "a\n", false)]
    [TestCase("a$", "a", true)]
    [TestCase("\\$", "$", true)]
    public void Pattern_RewrittenForDotNet_MatchesAsJavaScriptDoes(string pattern, string text, bool matches)
    {
        Regex regex = new($"^(?:{JavaScriptPattern.ToDotNet(pattern)})\\z", RegexOptions.ECMAScript | RegexOptions.CultureInvariant);

        Assert.That(regex.IsMatch(text), Is.EqualTo(matches));
    }

    // Code of the type that throws while the contract reads a new instance names the member it belongs to.
    [TestCase(typeof(ConstructorThrows), "ConstructorThrows: the constructor throws on a new instance. broken")]
    [TestCase(typeof(GetterThrows), "GetterThrows.Items: the getter throws on a new instance. broken")]
    [TestCase(typeof(DeciderGetterThrows), "DeciderGetterThrows.Kind: the getter throws on a new instance. broken")]
    public void Type_CodeThrowsOnANewInstance_Throws(Type type, string message)
    {
        Assert.That(() => RootContract.Get(type, OptionsReaderSettings.Default), Throws.InvalidOperationException.With.Message.EqualTo(message));
    }

    // A declaration that no document can meet, or that never applies, is a mistake in the declaration.
    [TestCase(
        typeof(WhenNoDefault),
        "WhenNoDefault.Path: [RequiredWhen] can't read the default of 'kind', because the type has no parameterless constructor.")]
    [TestCase(typeof(WhenNotAMember), "WhenNotAMember.Path: the value '99' of [RequiredWhen] isn't a member of OutputKind.")]
    [TestCase(typeof(WhenRepeated), "WhenRepeated.Path: [RequiredWhen] lists 'File' more than once.")]
    [TestCase(typeof(PatternEmpty), "PatternEmpty.Text: the pattern of [RegularExpression] can't be empty.")]
    [TestCase(typeof(PatternInlineOptions), "PatternInlineOptions.Text: the pattern '(?i)abc' uses '(?i', which JavaScript reads differently.")]
    [TestCase(typeof(PatternCategory), "PatternCategory.Text: the pattern '\\p{L}+' uses '\\p', which JavaScript reads differently.")]
    [TestCase(typeof(PatternBell), "PatternBell.Text: the pattern 'a\\a' uses '\\a', which JavaScript reads differently.")]
    [TestCase(typeof(CountsContradict), "CountsContradict.Text: the length rules can't all be met.")]
    [TestCase(typeof(LengthAndCountContradict), "LengthAndCountContradict.Text: the length rules can't all be met.")]
    [TestCase(
        typeof(HoldsTuple),
        "HoldsTuple.Pair: ValueTuple<int, string> is a tuple, which has no options. Declare a type with properties instead.")]
    public void Declaration_ThatCanNotApply_Throws(Type type, string message)
    {
        Assert.That(() => RootContract.Get(type, OptionsReaderSettings.Default), Throws.InvalidOperationException.With.Message.EqualTo(message));
    }

    // A null where the attribute takes a list counts as no values.
    [TestCase(typeof(WhenNullValues), "WhenNullValues.Path: [RequiredWhen] needs at least one value.")]
    [TestCase(typeof(WhenNullValue), "WhenNullValue.Path: the value 'null' of [RequiredWhen] doesn't have the type of 'kind'.")]
    [TestCase(typeof(AnyOfNull), "AnyOfNull: [RequiredAnyOf] needs at least 2 members.")]
    public void Attribute_WithNull_Throws(Type type, string message)
    {
        Assert.That(() => RootContract.Get(type, OptionsReaderSettings.Default), Throws.InvalidOperationException.With.Message.EqualTo(message));
    }

    // An invalid declaration throws from the first read and from an export, every time, since a failed build isn't cached.
    [Test]
    public void Throw_HappensOnFirstReadAndOnExport()
    {
        const string Message = "AnyOfRepeat: [RequiredAnyOf] lists 'a' more than once.";

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => OptionsReader.Read<AnyOfRepeat>("{}", "a.jsonc"), Throws.InvalidOperationException.With.Message.EqualTo(Message));
            Assert.That(() => OptionsSchemaExporter.Export<AnyOfRepeat>("x"), Throws.InvalidOperationException.With.Message.EqualTo(Message));
            Assert.That(() => OptionsReader.Read<AnyOfRepeat>("{}", "a.jsonc"), Throws.InvalidOperationException.With.Message.EqualTo(Message));
        }
    }

    private static void AssertThrows<T>(string messageStart)
    {
        Assert.That(
            () => RootContract.Get(typeof(T), OptionsReaderSettings.Default),
            Throws.InvalidOperationException.With.Message.StartsWith(messageStart));
    }
}

#pragma warning disable CA1812 // The contract reads these types without creating them.

file sealed class ThreadTree
{
    public string? Name { get; set; }

    public ThreadTree? Child { get; set; }
}

file sealed class ThreadFirst
{
    public int Value { get; set; }
}

file sealed class ThreadSecond
{
    public int Value { get; set; }
}

file sealed class ThreadThird
{
    public int Value { get; set; }
}

file sealed class ThreadFourth
{
    public int Value { get; set; }
}

file sealed class ThreadOther
{
    public int Other { get; set; }
}

file sealed class GenericOuter<T>
{
    public T? Value { get; set; }

    internal sealed class Settings
    {
        public int A { get; set; }
    }

    internal sealed class Pair<TOther>
    {
        public TOther? Other { get; set; }
    }
}

file sealed class ExactRanges
{
    [Range(0.1, 0.3)]
    public decimal? Money { get; set; }

    [Range(double.NegativeInfinity, 5)]
    public double? AtMost { get; set; }
}

file sealed class RangeAboveEverything
{
    [Range(double.PositiveInfinity, double.PositiveInfinity)]
    public double? Size { get; set; }
}

file sealed class SelfList : List<SelfList>;

file sealed class NodeDictionary : Dictionary<string, NodeDictionary>;

file sealed class HoldsRecursiveCollections
{
    public SelfList? Items { get; set; }

    public NodeDictionary? Nodes { get; set; }
}

file sealed class RangeOnSelfList
{
    [Range(1, 2)]
    public SelfList? Items { get; set; }
}

file enum ClashingEnum
{
    HTTPServer,

    HttpServer,
}

file sealed class HoldsClashingEnum
{
    public ClashingEnum Value { get; set; }
}

file enum SameNameEnum
{
    ABC,

    Abc,
}

file sealed class HoldsSameNameEnum
{
    public SameNameEnum Value { get; set; }
}

file enum AliasClashEnum
{
    [ChoiceAlias("First")]
    Second,

    First,
}

file sealed class HoldsAliasClash
{
    public AliasClashEnum Value { get; set; }
}

file enum EmptyAliasEnum
{
    [ChoiceAlias("")]
    First,
}

file sealed class HoldsEmptyAlias
{
    public EmptyAliasEnum Value { get; set; }
}

file sealed class ForeignOtherEnum
{
    [ChoiceAlias(Tiny.Low, "low")]
    public DayOfWeek Day { get; set; }
}

file sealed class ForeignEqualToName
{
    [ChoiceAlias(DayOfWeek.Monday, "MONDAY")]
    public DayOfWeek Day { get; set; }
}

file sealed class ForeignTwice
{
    [ChoiceAlias(DayOfWeek.Monday, "mon")]
    [ChoiceAlias(DayOfWeek.Tuesday, "mon")]
    public DayOfWeek Day { get; set; }
}

file sealed class ForeignOneArgument
{
    [ChoiceAlias("mon")]
    public DayOfWeek Day { get; set; }
}

file sealed class ForeignOnString
{
    [ChoiceAlias(DayOfWeek.Monday, "mon")]
    public string? Text { get; set; }
}

file sealed class HoldsDocument
{
    public JsonDocument? Document { get; set; }
}

file interface IShape
{
    int Sides { get; }
}

file sealed class HoldsInterface
{
    public IShape? Shape { get; set; }
}

[JsonDerivedType(typeof(Cat), "cat")]
file class Animal
{
    public string? Name { get; set; }
}

file sealed class Cat : Animal;

file sealed class HoldsPolymorphic
{
    public Animal? Animal { get; set; }
}

file sealed class HoldsGuidKeys
{
    public Dictionary<Guid, int> Map { get; set; } = [];
}

file sealed class LooseNumbers
{
    [JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)]
    public int Size { get; set; }
}

file sealed class ColonKey
{
    [JsonPropertyName("a:b")]
    public int Value { get; set; }
}

file sealed class NullGetter
{
    public Section Section { get; } = null!;
}

file sealed class BadPattern
{
    [RegularExpression("[a")]
    public string? Text { get; set; }
}

file sealed class RangeOnString
{
    [Range(1, 2)]
    public string? Text { get; set; }
}

file sealed class LengthOnInt
{
    [StringLength(2)]
    public int Size { get; set; }
}

file sealed class PatternOnInt
{
    [RegularExpression("1")]
    public int Size { get; set; }
}

file sealed class MinLengthOnInt
{
    [MinLength(1)]
    public int Size { get; set; }
}

file sealed class MaxLengthOnInt
{
    [MaxLength(1)]
    public int Size { get; set; }
}

file sealed class RangeUpsideDown
{
    [Range(5, 1)]
    public int Size { get; set; }
}

file sealed class RangeOfText
{
    [Range(typeof(int), "one", "two")]
    public int Size { get; set; }
}

file sealed class LengthUpsideDown
{
    [StringLength(1, MinimumLength = 2)]
    public string? Text { get; set; }
}

file sealed class WhenUnknown
{
    public OutputKind Kind { get; set; }

    [RequiredWhen("Knd", OutputKind.File)]
    public string? Path { get; set; }
}

file sealed class WhenWrongType
{
    public OutputKind Kind { get; set; }

    [RequiredWhen(nameof(Kind), "file")]
    public string? Path { get; set; }
}

file sealed class WhenFlags
{
    public Sinks Sinks { get; set; }

    [RequiredWhen(nameof(Sinks), Sinks.File)]
    public string? Path { get; set; }
}

file sealed class WhenNoValues
{
    public OutputKind Kind { get; set; }

    [RequiredWhen(nameof(Kind))]
    public string? Path { get; set; }
}

file sealed class WhenSelf
{
    [RequiredWhen(nameof(Path), "x")]
    public string? Path { get; set; }
}

file sealed class PrivateConstructor
{
    private PrivateConstructor()
    {
    }

    public int A { get; set; }
}

file sealed class HoldsPrivateConstructor
{
    public PrivateConstructor? Value { get; set; }
}

file sealed class ParameterWithoutProperty(int x)
{
    public int Y { get; set; } = x;
}

file sealed class TwoConstructors
{
    public TwoConstructors(int a)
    {
        A = a;
    }

    public TwoConstructors(string b)
    {
        B = b;
    }

    public int A { get; set; }

    public string? B { get; set; }
}

file sealed class ThrowsForTheDefaultArgument
{
    public ThrowsForTheDefaultArgument(string name = null!)
    {
        Name = name ?? throw new ArgumentNullException(nameof(name));
    }

    public string Name { get; }
}

file sealed class ArrayGetter
{
    public IList<int> Items { get; } = new int[2];
}

file sealed class ReadOnlyGetter
{
    public IList<int> Items { get; } = new ReadOnlyCollection<int>([1]);
}

file enum EmptyNamed
{
    [JsonStringEnumMemberName("")]
    A,
}

file sealed class HoldsEmptyName
{
    public EmptyNamed Kind { get; set; }
}

file sealed class ConstructorThrows
{
    public ConstructorThrows()
    {
        throw new FormatException("broken");
    }

    public int A { get; set; }
}

file sealed class GetterThrows
{
    private readonly string _reason = "broken";

    public List<int> Items => throw new FormatException(_reason);
}

file sealed class DeciderGetterThrows
{
    private string _reason = "broken";

    public OutputKind Kind
    {
        get => throw new FormatException(_reason);
        set => _reason = value.ToString();
    }

    [RequiredWhen(nameof(Kind), OutputKind.File)]
    public string? Path { get; set; }
}

file sealed class WhenNullValues
{
    public OutputKind Kind { get; set; }

    [RequiredWhen(nameof(Kind), null!)]
    public string? Path { get; set; }
}

file sealed class WhenNullValue
{
    public OutputKind Kind { get; set; }

    [RequiredWhen(nameof(Kind), OutputKind.File, null!)]
    public string? Path { get; set; }
}

file sealed record WhenNoDefault(int A)
{
    public OutputKind Kind { get; init; } = OutputKind.File;

    [RequiredWhen(nameof(Kind), OutputKind.File)]
    public string? Path { get; init; }
}

file sealed class WhenNotAMember
{
    public OutputKind Kind { get; set; }

    [RequiredWhen(nameof(Kind), (OutputKind)99)]
    public string? Path { get; set; }
}

file sealed class WhenRepeated
{
    public OutputKind Kind { get; set; }

    [RequiredWhen(nameof(Kind), OutputKind.File, OutputKind.File)]
    public string? Path { get; set; }
}

file sealed class PatternEmpty
{
    [RegularExpression("")]
    public string? Text { get; set; }
}

file sealed class PatternInlineOptions
{
    [RegularExpression("(?i)abc")]
    public string? Text { get; set; }
}

file sealed class PatternCategory
{
    [RegularExpression("\\p{L}+")]
    public string? Text { get; set; }
}

file sealed class PatternBell
{
    [RegularExpression("a\\a")]
    public string? Text { get; set; }
}

file sealed class CountsContradict
{
    [MinLength(3)]
    [MaxLength(1)]
    public string? Text { get; set; }
}

file sealed class LengthAndCountContradict
{
    [StringLength(2)]
    [MinLength(3)]
    public string? Text { get; set; }
}

file sealed class HoldsTuple
{
    public (int A, string B) Pair { get; set; }
}

[RequiredAnyOf(null!)]
file sealed class AnyOfNull
{
    public string? A { get; set; }
}

[RequiredAnyOf(nameof(Hash), "Hsh")]
file sealed class AnyOfUnknown
{
    public string? Hash { get; set; }
}

[RequiredAnyOf(nameof(Hash))]
file sealed class AnyOfOne
{
    public string? Hash { get; set; }
}

[RequiredAnyOf(nameof(A), nameof(A))]
file sealed class AnyOfRepeat
{
    public string? A { get; set; }
}

file sealed class WhenDocumentKey
{
    public OutputKind Kind { get; set; }

    [RequiredWhen("kind", OutputKind.File)]
    public string? Path { get; set; }
}

[RequiredAnyOf("hash", "memorySize")]
file sealed class AnyOfDocumentKeys
{
    public string? Hash { get; set; }

    public int? MemorySize { get; set; }
}

file sealed class WhenRenamed
{
    [JsonPropertyName("mode")]
    public OutputKind Kind { get; set; }

    [RequiredWhen(nameof(Kind), OutputKind.File)]
    public string? Path { get; set; }
}

[RequiredAnyOf(nameof(Hash), nameof(MemorySize))]
file sealed class AnyOfSnake
{
    public string? Hash { get; set; }

    public int? MemorySize { get; set; }
}
