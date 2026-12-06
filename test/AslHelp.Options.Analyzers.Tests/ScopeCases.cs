using System.Collections.Generic;
using static AslHelp.Options.Analyzers.Tests.AnalyzerCase;
using D = AslHelp.Options.Analyzers.OptionsDescriptors;

namespace AslHelp.Options.Analyzers.Tests;

/// <summary>
///     The cases for the types and members that the analyzer checks.
/// </summary>
internal static class ScopeCases
{
    public static IEnumerable<AnalyzerCase> All { get; } =
    [
        // Only a marked type is checked, however wrong an unmarked type is.
        Clean("Analyze_UnmarkedTypeWithInvalidDeclarations_ReportsNothing", """
            public sealed class Unmarked
            {
                [Range(1, 2)]
                public string Name { get; set; }

                [RequiredWhen("Missing", true)]
                public int Size { get; set; }

                public (int, int) Pair { get; set; }
            }
            """),

        // A type shaped like the one of the readme is valid.
        Clean("Analyze_MarkedValidType_ReportsNothing", """
            [Options]
            public sealed class Settings
            {
                public LogLevel? Level { get; set; }

                public required int Size { get; set; }

                public Output Output { get; set; } = new();

                public List<Target> Targets { get; set; } = [];

                [ChoiceAlias(LogLevel.Warning, "warn")]
                public LogLevel Fallback { get; set; }

                [Range(0.5, 2.0)]
                public double Ratio { get; set; }

                public Dictionary<string, int> Limits { get; set; } = [];
            }

            public enum LogLevel
            {
                Debug,

                [ChoiceAlias("info")]
                Information,

                Warning,
            }

            public enum OutputKind
            {
                Console,
                File,
            }

            [Options]
            public sealed class Output
            {
                public OutputKind Kind { get; set; }

                [RequiredWhen(nameof(Kind), OutputKind.File)]
                public string Path { get; set; }
            }

            [Options]
            [RequiredAnyOf(nameof(Hash), nameof(Size))]
            public sealed class Target
            {
                [RegularExpression("[0-9a-fA-F]{64}")]
                public string Hash { get; set; }

                [Range(1, int.MaxValue)]
                public int? Size { get; set; }
            }
            """),

        // A section is only checked when it's marked too.
        Clean("Analyze_MarkedTypeWithUnmarkedSection_DoesNotEnterTheSection", """
            [Options]
            public sealed class Holder
            {
                public Section Section { get; set; } = new();
            }

            public sealed class Section
            {
                [Range(1, 2)]
                public string Name { get; set; }
            }
            """) with { Refusals = [D.RuleDoesNotFit] },

        // The reader throws for the holder too, because it reaches the section.
        Flagged("Analyze_MarkedTypeWithMarkedSection_EntersTheSection", """
            [Options]
            public sealed class Holder
            {
                public Section Section { get; set; } = new();
            }

            [Options]
            public sealed class Section
            {
                [{|#0:Range(1, 2)|}]
                public string Name { get; set; }
            }
            """,
            At(0, D.RuleDoesNotFit, "Range", "string")) with { Refusals = [D.RuleDoesNotFit, D.RuleDoesNotFit] },

        // Members that System.Text.Json doesn't read, or that the document can't set, aren't options.
        Clean("Analyze_NonOptionMembers_AreSkipped", """
            [Options]
            public sealed class Skips
            {
                [JsonIgnore]
                [Range(1, 2)]
                public string Ignored { get; set; }

                [Range(1, 2)]
                public string Computed => "";

                [Range(1, 2)]
                public string Field = "";

                [Range(1, 2)]
                public static string Shared { get; set; }

                public int Size { get; set; }
            }
            """),

        // A type declared in 2 parts is 1 symbol. Each diagnostic comes once.
        Flagged("Analyze_PartialType_ReportsOnce", """
            [Options]
            public sealed partial class Split
            {
                [{|#0:Range(1, 2)|}]
                public string Name { get; set; }
            }

            public sealed partial class Split
            {
                public int Size { get; set; }
            }
            """,
            At(0, D.RuleDoesNotFit, "Range", "string")),

        // An inherited member without a source location is reported at the marked type.
        Flagged("Analyze_InheritedMemberFromMetadata_ReportsAtTheMarkedType", """
            [Options]
            public sealed class {|#0:Request|} : System.Net.Http.HttpRequestMessage;
            """,
            At(0, D.AbstractType, "HttpContent")),

        // Generated code isn't analyzed.
        Clean("Analyze_GeneratedCode_ReportsNothing", """
            // <auto-generated/>

            [Options]
            public sealed class Generated
            {
                [Range(1, 2)]
                public string Name { get; set; }
            }
            """) with { Refusals = [D.RuleDoesNotFit] },

        // System.Text.Json passes values to the constructor with [JsonConstructor], also when a parameterless one comes first.
        Flagged("Analyze_JsonConstructorAfterParameterlessConstructor_ReadsItsParameters", """
            [Options]
            public sealed class Bound
            {
                public Bound()
                {
                }

                [JsonConstructor]
                public Bound(string name)
                {
                    Name = name;
                }

                [{|#0:Range(1, 2)|}]
                public string Name { get; }
            }
            """,
            At(0, D.RuleDoesNotFit, "Range", "string")),

        // Populate on the type doesn't make a getter-only string an option, because a document can't fill a string.
        Clean("Analyze_PopulateOnTheType_SkipsGetterOnlyString", """
            [Options]
            [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
            public sealed class Populated
            {
                [Range(1, 2)]
                public string Name { get; } = "";

                public int Size { get; set; }
            }
            """),

        // A condition for writing doesn't take a member out of the read.
        Flagged("Analyze_IgnoreWithACondition_KeepsTheMember", """
            [Options]
            public sealed class A
            {
                [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
                [{|#0:Range(1, 2)|}]
                public string Name { get; set; }
            }

            [Options]
            public sealed class B
            {
                [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
                [{|#1:Range(1, 2)|}]
                public string Name { get; set; }
            }
            """,
            At(0, D.RuleDoesNotFit, "Range", "string"),
            At(1, D.RuleDoesNotFit, "Range", "string")),

        // A read skips a member with JsonIgnoreCondition.WhenReading.
        Clean("Analyze_IgnoreWhenReading_SkipsTheMember", """
            [Options]
            public sealed class Conditions
            {
                [JsonIgnore(Condition = JsonIgnoreCondition.WhenReading)]
                [Range(1, 2)]
                public string Name { get; set; }
            }
            """),

        Flagged("Analyze_IncludedPrivateProperty_IsAnOption", """
            [Options]
            public sealed class Included
            {
                [JsonInclude]
                [{|#0:Range(1, 2)|}]
                private string Name { get; set; }
            }
            """,
            At(0, D.RuleDoesNotFit, "Range", "string")),

        // A member that hides a base member with new takes its place.
        Clean("Analyze_MemberHiddenByNew_TakesTheDerivedMember", """
            [Options]
            public sealed class Derived : Base
            {
                public new int Name { get; set; }
            }

            public class Base
            {
                [Range(1, 2)]
                public string Name { get; set; }
            }
            """),

        // An overriding member reads the attributes of the member it overrides.
        Flagged("Analyze_OverridingMember_ReadsTheAttributesOfTheBase", """
            [Options]
            public sealed class Derived : Base
            {
                public override string Name { get; set; }
            }

            public abstract class Base
            {
                [{|#0:Range(1, 2)|}]
                public virtual string Name { get; set; }
            }
            """,
            At(0, D.RuleDoesNotFit, "Range", "string")),

        // System.Text.Json starts a struct without [JsonConstructor] from its default value, so its getter-only member isn't an option.
        Clean("Analyze_StructWithOneConstructor_SkipsGetterOnlyMembers", """
            [Options]
            public readonly struct Point
            {
                public Point(string name)
                {
                    Name = name;
                }

                [Range(1, 2)]
                public string Name { get; }

                public int Size { get; init; }
            }
            """),

        // A marked base type reports its own members, so an inherited member is reported once. The reader throws for both types.
        Flagged("Analyze_MarkedTypeWithMarkedBase_ReportsInTheBase", """
            [Options]
            public sealed class Derived : Base;

            [Options]
            public class Base
            {
                [{|#0:Range(1, 2)|}]
                public string Name { get; set; }
            }
            """,
            At(0, D.RuleDoesNotFit, "Range", "string")) with { Refusals = [D.RuleDoesNotFit, D.RuleDoesNotFit] },

        // Only the OptionsAttribute of AslHelp.Options marks a type.
        Clean("Analyze_OptionsAttributeOfAnotherNamespace_ReportsNothing", """
            namespace Other
            {
                [AttributeUsage(AttributeTargets.Class)]
                public sealed class OptionsAttribute : Attribute;

                [Other.Options]
                public sealed class Fake
                {
                    [Range(1, 2)]
                    public string Name { get; set; }
                }
            }
            """),

        // The reader fills the list, dictionary or section that a getter-only member returns, when it creates the type empty.
        Flagged("Analyze_GetterOnlyCollection_IsAnOption", """
            [Options]
            public sealed class A
            {
                [{|#0:Range(1, 2)|}]
                public List<string> Tags { get; } = [];
            }

            [Options]
            public sealed class B
            {
                [{|#1:ChoiceAlias(Color.Red, "r")|}]
                public List<int> Values { get; } = [];
            }

            [Options]
            public sealed class C
            {
                public Dictionary<object, int> {|#2:Map|} { get; } = [];
            }

            [Options]
            public sealed class D
            {
                [{|#3:MinLength(1)|}]
                public Section Section { get; private set; } = new();
            }

            [Options]
            public sealed class E
            {
                [{|#4:StringLength(1)|}]
                public IList<int> Values { get; } = [];
            }

            public sealed class Section
            {
                public int Size { get; set; }
            }

            public enum Color
            {
                Red,
            }
            """,
            At(0, D.RuleDoesNotFit, "Range", "List<string>"),
            At(1, D.AliasOnNonChoice),
            At(2, D.DictionaryKeyType, "object"),
            At(3, D.RuleDoesNotFit, "MinLength", "Section"),
            At(4, D.RuleDoesNotFit, "StringLength", "IList<int>")),

        // A getter-only member isn't an option in a type created through a constructor with parameters, with Replace on
        // the member, or for a type that System.Text.Json can't create.
        Clean("Analyze_GetterOnlyCollectionThatTheReaderDoesNotFill_IsSkipped", """
            [Options]
            public sealed class Bound
            {
                public Bound(int size)
                {
                    Size = size;
                }

                public int Size { get; }

                [Range(1, 2)]
                public List<string> Tags { get; } = [];
            }

            [Options]
            public sealed class Replaced
            {
                [JsonObjectCreationHandling(JsonObjectCreationHandling.Replace)]
                [Range(1, 2)]
                public List<string> Tags { get; } = [];
            }

            [Options]
            public sealed class Unfillable
            {
                [Range(1, 2)]
                public ITags Tags { get; } = new TagList();

                [Range(1, 2)]
                public string[] Names { get; } = [];
            }

            public interface ITags : IList<string>;

            public sealed class TagList : List<string>, ITags;
            """),

        // A member that System.Text.Json doesn't list doesn't hide a base member of the same name.
        Flagged("Analyze_PrivateMemberHidingABaseMember_KeepsTheBaseMember", """
            [Options]
            public sealed class Derived : Base
            {
                private new int Name { get; set; }
            }

            public class Base
            {
                [{|#0:Range(1, 2)|}]
                public string Name { get; set; }
            }
            """,
            At(0, D.RuleDoesNotFit, "Range", "string")),
    ];
}
