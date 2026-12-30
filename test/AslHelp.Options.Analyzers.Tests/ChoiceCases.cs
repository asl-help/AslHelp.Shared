using System.Collections.Generic;
using static AslHelp.Options.Analyzers.Tests.AnalyzerCase;
using D = AslHelp.Options.Analyzers.OptionsDescriptors;

namespace AslHelp.Options.Analyzers.Tests;

internal static class ChoiceCases
{
    private const string Enums = """

        public enum Color
        {
            Red,
            Green,
        }

        public enum Shade
        {
            Dark,
            Light,
        }

        [Flags]
        public enum Access
        {
            None = 0,
            Read = 1,
            Write = 2,
        }
        """;

    public static IEnumerable<AnalyzerCase> All { get; } =
    [
        Flagged("Analyze_AliasOnOption_ReportsAslopt006", """
            [JsonConverter(typeof(JsonStringEnumConverter))]
            public enum Tone
            {
                Low,
                High,
            }

            [Options]
            public sealed class A
            {
                [{|#0:ChoiceAlias(Color.Red, " ")|}]
                public Color Value { get; set; }
            }

            [Options]
            public sealed class B
            {
                [{|#1:ChoiceAlias("crimson")|}]
                public Color Value { get; set; }
            }

            [Options]
            public sealed class C
            {
                [{|#2:ChoiceAlias(Shade.Dark, "dim")|}]
                public Color Value { get; set; }
            }

            [Options]
            public sealed class D
            {
                [{|#3:ChoiceAlias(Color.Red, "r")|}]
                public int Value { get; set; }
            }

            [Options]
            public sealed class E
            {
                [{|#4:ChoiceAlias(Tone.Low, "l")|}]
                public Tone Value { get; set; }
            }
            """ + Enums,
            At(0, D.AliasEmpty),
            At(1, D.AliasNeedsMember, "crimson"),
            At(2, D.AliasOfAnotherType, "Dark", "Color"),
            At(3, D.AliasOnNonChoice),
            At(4, D.AliasOnNonChoice)),

        // An alias on an option applies to every enum that the option reaches, and can stand for any value of the enum.
        Clean("Analyze_AliasOnOptionThatReachesEnum_ReportsNothing", """
            [Options]
            public sealed class Aliases
            {
                [ChoiceAlias(Color.Red, "crimson")]
                public Color A { get; set; }

                [ChoiceAlias(Color.Red, "crimson")]
                public Color? B { get; set; }

                [ChoiceAlias(Color.Red, "crimson")]
                public List<Color> C { get; set; }

                [ChoiceAlias(Color.Red, "crimson")]
                public HashSet<Color> D { get; set; }

                [ChoiceAlias(Color.Red, "crimson")]
                public Dictionary<Color, int> E { get; set; }

                [ChoiceAlias(Color.Red, "crimson")]
                public Dictionary<string, Color> F { get; set; }

                [ChoiceAlias(Access.Read | Access.Write, "read-write")]
                public Access G { get; set; }
            }
            """ + Enums),

        Flagged("Analyze_AliasOnEnumMember_ReportsAslopt006", """
            public enum Mood
            {
                [{|#0:ChoiceAlias(" ")|}]
                Calm,
            }

            public enum Temper
            {
                [{|#1:ChoiceAlias(Color.Red, "red")|}]
                Angry,
            }

            [Options]
            public sealed class Feelings
            {
                public Mood Feeling { get; set; }
            }

            [Options]
            public sealed class Tempers
            {
                public Temper Temper { get; set; }
            }
            """ + Enums,
            At(0, D.AliasEmpty),
            At(1, D.AliasOfAnotherType, "Red", "Temper")),

        // `[ChoiceAlias(member, alias)]` on an enum member stands for the named member, for example to keep an old name.
        Clean("Analyze_AliasOnEnumMemberForAnotherMember_ReportsNothing", """
            public enum Status
            {
                Active,

                [ChoiceAlias(Status.Active, "old")]
                Retired,
            }

            [Options]
            public sealed class Statuses
            {
                public Status Status { get; set; }
            }
            """),

        Flagged("Analyze_EnumWithoutMembers_ReportsAslopt007", """
            public enum {|#0:Empty|}
            {
            }

            [Options]
            public sealed class Choices
            {
                public Empty Nothing { get; set; }
            }
            """,
            At(0, D.EnumWithoutMembers, "Empty")),

        Clean("Analyze_EnumWithoutMembersThatNoOptionReaches_ReportsNothing", """
            public enum Empty
            {
            }

            [Options]
            public sealed class Choices
            {
                public int Size { get; set; }
            }
            """),

        Flagged("Analyze_EnumNameEmptyOrClashing_ReportsAslopt007", """
            public enum Named
            {
                [{|#0:JsonStringEnumMemberName("")|}]
                Blank,

                Full,
            }

            public enum Twice
            {
                [JsonStringEnumMemberName("A")]
                First,

                [{|#1:JsonStringEnumMemberName("a")|}]
                Second,
            }

            public enum Switch
            {
                [JsonStringEnumMemberName("on")]
                Enabled,

                [{|#2:ChoiceAlias("ON")|}]
                Active,
            }

            [Options]
            public sealed class A
            {
                public Named Value { get; set; }
            }

            [Options]
            public sealed class B
            {
                public Twice Value { get; set; }
            }

            [Options]
            public sealed class C
            {
                public Switch Value { get; set; }
            }
            """,
            At(0, D.ChoiceNameEmpty, "Named.Blank"),
            At(1, D.ChoiceNameClash, "a", "A"),
            At(2, D.ChoiceNameClash, "ON", "on")),

        // Only ASCII letters match in any letter case, so `É` and `é` don't clash.
        Clean("Analyze_EnumNamesThatDifferOutsideAscii_ReportsNothing", """
            public enum Letters
            {
                [JsonStringEnumMemberName("É")]
                Upper,

                [JsonStringEnumMemberName("é")]
                Lower,
            }

            [Options]
            public sealed class Choices
            {
                public Letters Letter { get; set; }
            }
            """),

        // A name of several words depends on the `JsonNamingPolicy` of the settings, so the analyzer doesn't check it.
        Clean("Analyze_EnumNamesFromThePolicy_ReportsNothing", """
            public enum Build
            {
                Debug,
                DebugGame,

                [ChoiceAlias("debuggame")]
                Shipping,
            }

            [Options]
            public sealed class Choices
            {
                public Build Build { get; set; }
            }
            """),

        // A naming policy only changes the letter case of a 1-word member name, so a name or alias with the same letters always clashes.
        Flagged("Analyze_NameThatClashesWithAMemberName_ReportsAslopt007", """
            public enum Speed
            {
                Fast,

                [{|#0:ChoiceAlias("FAST")|}]
                Slow,
            }

            public enum Level
            {
                IO,

                [{|#1:JsonStringEnumMemberName("io")|}]
                Disk,
            }

            [Options]
            public sealed class A
            {
                public Speed Speed { get; set; }
            }

            [Options]
            public sealed class B
            {
                public Level Level { get; set; }
            }

            [Options]
            public sealed class C
            {
                [{|#2:ChoiceAlias(Color.Green, "Red")|}]
                public Color Color { get; set; }
            }
            """ + Enums,
            At(0, D.ChoiceNameClash, "FAST", "fast"),
            At(1, D.ChoiceNameClash, "io", "io"),
            At(2, D.ChoiceNameClash, "Red", "red")),

        // A converter reads the enum as 1 value, so the names of its members don't matter.
        Clean("Analyze_ConvertedEnum_SkipsEnumRules", """
            [JsonConverter(typeof(JsonStringEnumConverter))]
            public enum Wrapped
            {
                [JsonStringEnumMemberName("")]
                Blank,
            }

            [Options]
            public sealed class Choices
            {
                public Wrapped Wrapped { get; set; }
            }
            """),

        // `[ChoiceAlias(null, alias)]` on an enum member stands for that member.
        Clean("Analyze_AliasWithNullMemberOnEnumMember_ReportsNothing", """
            public enum Step
            {
                [ChoiceAlias(null, "first")]
                One,

                Two,
            }

            [Options]
            public sealed class Steps
            {
                public Step Step { get; set; }
            }
            """),

        // An alias on an option has to name a member, so `null` isn't allowed there.
        Flagged("Analyze_AliasWithNullMemberOnOption_ReportsAslopt006", """
            [Options]
            public sealed class A
            {
                [{|#0:ChoiceAlias(null, "crimson")|}]
                public Color Value { get; set; }
            }

            [Options]
            public sealed class B
            {
                [{|#1:ChoiceAlias(null)|}]
                public Color Value { get; set; }
            }
            """ + Enums,
            At(0, D.AliasNeedsMember, "crimson"),
            At(1, D.AliasNeedsMember, "")),

        // The values of the dictionary are the dictionary type itself, so an alias doesn't fit it, even with enum keys.
        Flagged("Analyze_AliasOnRecursiveDictionary_ReportsAslopt006", """
            [Options]
            public sealed class Forest
            {
                [{|#0:ChoiceAlias(Color.Red, "crimson")|}]
                public Tree Tree { get; set; }
            }

            public sealed class Tree : Dictionary<Color, Tree>;
            """ + Enums,
            At(0, D.AliasOnNonChoice)),

        // An alias on an option can stand for a member of an enum from another assembly.
        Clean("Analyze_AliasOnEnumFromMetadata_ReportsNothing", """
            [Options]
            public sealed class Days
            {
                [ChoiceAlias(DayOfWeek.Monday, "mon")]
                public DayOfWeek Day { get; set; }
            }
            """),

        Flagged("Analyze_AliasOnOptionThatClashesWithAName_ReportsAslopt007", """
            public enum Mode
            {
                [JsonStringEnumMemberName("alpha")]
                A,

                B,
            }

            [Options]
            public sealed class Modes
            {
                [{|#0:ChoiceAlias(Mode.B, "Alpha")|}]
                public Mode Mode { get; set; }
            }
            """,
            At(0, D.ChoiceNameClash, "Alpha", "alpha")),

        // An enum with source is only reported once, at the enum, while the reader throws for every marked type that reaches it.
        Flagged("Analyze_EnumReachedBySeveralOptions_ReportsOnceAtTheEnum", """
            public enum Twice
            {
                [JsonStringEnumMemberName("A")]
                First,

                [{|#0:JsonStringEnumMemberName("a")|}]
                Second,
            }

            [Options]
            public sealed class Choices
            {
                public Twice A { get; set; }

                public Twice B { get; set; }

                public List<Twice> C { get; set; }
            }

            [Options]
            public sealed class Others
            {
                public Twice? D { get; set; }
            }
            """,
            At(0, D.ChoiceNameClash, "a", "A")) with { Refusals = [D.ChoiceNameClash, D.ChoiceNameClash] },

        // An array binds to the member parameter as 1 value, which isn't a value of the enum.
        Flagged("Analyze_AliasWithArrayMember_ReportsAslopt006", """
            public enum Mood
            {
                [{|#0:ChoiceAlias(new[] { Mood.Calm }, "still")|}]
                Calm,
            }

            [Options]
            public sealed class A
            {
                [{|#1:ChoiceAlias(new[] { Color.Red }, "crimson")|}]
                public Color Value { get; set; }
            }

            [Options]
            public sealed class B
            {
                [{|#2:ChoiceAlias(new Color[0], "crimson")|}]
                public Color Value { get; set; }
            }

            [Options]
            public sealed class C
            {
                [{|#3:ChoiceAlias(new object[] { Color.Red }, "crimson")|}]
                public Color Value { get; set; }
            }

            [Options]
            public sealed class E
            {
                [{|#4:ChoiceAlias((Color[])null, "crimson")|}]
                public Color Value { get; set; }
            }

            [Options]
            public sealed class Moods
            {
                public Mood Mood { get; set; }
            }
            """ + Enums,
            At(0, D.AliasOfAnotherType, "Mood[]", "Mood"),
            At(1, D.AliasOfAnotherType, "Color[]", "Color"),
            At(2, D.AliasOfAnotherType, "Color[]", "Color"),
            At(3, D.AliasOfAnotherType, "object[]", "Color"),
            At(4, D.AliasNeedsMember, "crimson")),

        // `[ChoiceAlias]` allows multiple, so an overriding property also inherits the aliases of its base.
        Flagged("Analyze_AliasesOfAnOverriddenProperty_ClashWithTheOverridingOnes", """
            public enum Mode
            {
                A,
                B,
            }

            [Options]
            public sealed class Derived : Base
            {
                [ChoiceAlias(Mode.B, "x")]
                public override Mode Mode { get; set; }
            }

            public abstract class Base
            {
                [{|#0:ChoiceAlias(Mode.A, "x")|}]
                public virtual Mode Mode { get; set; }
            }
            """,
            At(0, D.ChoiceNameClash, "x", "x")),
    ];
}
