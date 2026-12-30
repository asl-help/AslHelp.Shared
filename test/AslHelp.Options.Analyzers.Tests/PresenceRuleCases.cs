using System.Collections.Generic;
using static AslHelp.Options.Analyzers.Tests.AnalyzerCase;
using D = AslHelp.Options.Analyzers.OptionsDescriptors;

namespace AslHelp.Options.Analyzers.Tests;

internal static class PresenceRuleCases
{
    private const string Enums = """

        public enum Mode
        {
            Console,
            File,
        }

        [Flags]
        public enum Sinks
        {
            None = 0,
            A = 1,
            B = 2,
        }
        """;

    public static IEnumerable<AnalyzerCase> All { get; } =
    [
        Flagged("Analyze_RequiredWhenInvalid_ReportsAslopt008", """
            [Options]
            public sealed class Self
            {
                [{|#0:RequiredWhen(nameof(Value), true)|}]
                public string Value { get; set; }
            }

            [Options]
            public sealed class Rules
            {
                [{|#1:RequiredWhen("Missing", true)|}]
                public string Value { get; set; }
            }

            [Options]
            public sealed class B
            {
                public int Count { get; set; }

                [{|#2:RequiredWhen(nameof(Count), 1)|}]
                public string Value { get; set; }
            }

            [Options]
            public sealed class C
            {
                public Sinks Sinks { get; set; }

                [{|#3:RequiredWhen(nameof(Sinks), Sinks.A)|}]
                public string Value { get; set; }
            }

            [Options]
            public sealed class D
            {
                public Mode Kind { get; set; }

                [{|#4:RequiredWhen(nameof(Kind))|}]
                public string Value { get; set; }
            }

            [Options]
            public sealed class E
            {
                public Mode Kind { get; set; }

                [{|#5:RequiredWhen(nameof(Kind), "file")|}]
                public string Value { get; set; }
            }

            [Options]
            public sealed class F
            {
                public Mode Kind { get; set; }

                [{|#6:RequiredWhen(nameof(Kind), new object[] { null })|}]
                public string Value { get; set; }
            }

            [Options]
            public sealed class G
            {
                public Mode Kind { get; set; }

                [{|#7:RequiredWhen(nameof(Kind), (Mode)7)|}]
                public string Value { get; set; }
            }
            """ + Enums,
            At(0, D.RequiredWhenSelf),
            At(1, D.RequiredWhenUnknownMember, "Missing"),
            At(2, D.RequiredWhenSiblingType, "Count"),
            At(3, D.RequiredWhenSiblingType, "Sinks"),
            At(4, D.RequiredWhenNoValues),
            At(5, D.RequiredWhenValueType, "file", "Kind"),
            At(6, D.RequiredWhenValueType, "null", "Kind"),
            At(7, D.RequiredWhenValueNotMember, "7", "Mode")),

        // An array that doesn't convert to `object[]` passes as 1 value, which doesn't have the type of the sibling.
        Flagged("Analyze_RequiredWhenWithArrayValue_ReportsAslopt008", """
            [Options]
            public sealed class A
            {
                public Mode Kind { get; set; }

                [{|#0:RequiredWhen(nameof(Kind), new[] { Mode.File, Mode.Console })|}]
                public string Value { get; set; }
            }

            [Options]
            public sealed class B
            {
                public Mode Kind { get; set; }

                [{|#1:RequiredWhen(nameof(Kind), new Mode[0])|}]
                public string Value { get; set; }
            }

            [Options]
            public sealed class C
            {
                public bool On { get; set; }

                [{|#2:RequiredWhen(nameof(On), new[] { true })|}]
                public string Value { get; set; }
            }

            [Options]
            public sealed class D
            {
                public Mode Kind { get; set; }

                [{|#3:RequiredWhen(nameof(Kind), new object[] { new[] { Mode.File } })|}]
                public string Value { get; set; }
            }

            [Options]
            public sealed class E
            {
                public Mode Kind { get; set; }

                [{|#4:RequiredWhen(nameof(Kind), (Mode[])null)|}]
                public string Value { get; set; }
            }
            """ + Enums,
            At(0, D.RequiredWhenValueType, "Mode[]", "Kind"),
            At(1, D.RequiredWhenValueType, "Mode[]", "Kind"),
            At(2, D.RequiredWhenValueType, "bool[]", "On"),
            At(3, D.RequiredWhenValueType, "Mode[]", "Kind"),
            At(4, D.RequiredWhenValueType, "null", "Kind")),

        // A value that only has an alias on the sibling counts as a member too.
        Clean("Analyze_RequiredWhenValid_ReportsNothing", """
            [Options]
            public sealed class Rules
            {
                [ChoiceAlias((Mode)5, "five")]
                public Mode Kind { get; set; }

                public bool Enabled { get; set; }

                public string Name { get; set; }

                public bool? Maybe { get; set; }

                [JsonPropertyName("other-key")]
                public Mode Other { get; set; }

                [RequiredWhen(nameof(Kind), Mode.File, Mode.File)]
                public string Path { get; set; }

                [RequiredWhen(nameof(Kind), (Mode)5)]
                public string A { get; set; }

                [RequiredWhen(nameof(Enabled), true)]
                public string B { get; set; }

                [RequiredWhen(nameof(Name), "x")]
                public string C { get; set; }

                [RequiredWhen(nameof(Maybe), false)]
                public string D { get; set; }

                [RequiredWhen(nameof(Other), Mode.Console)]
                public string E { get; set; }
            }
            """ + Enums),

        Clean("Analyze_RequiredWhenOnRecordParameter_ReportsNothing", """
            [Options]
            public sealed record Pair(Mode Kind, [RequiredWhen(nameof(Kind), Mode.File)] string Path);
            """ + Enums),

        Flagged("Analyze_RequiredAnyOfUnknownMember_ReportsAslopt009", """
            [Options]
            [{|#0:RequiredAnyOf("Missing", nameof(Size))|}]
            public sealed class Target
            {
                public int? Size { get; set; }
            }

            [Options]
            [{|#1:RequiredAnyOf("hash")|}]
            public sealed class Keyed
            {
                public string Hash { get; set; }
            }
            """,
            At(0, D.RequiredAnyOfUnknownMember, "Missing"),
            At(1, D.RequiredAnyOfUnknownMember, "hash")),

        // An inherited member counts. `[RequiredAnyOf]` can name a single member.
        Clean("Analyze_RequiredAnyOfValid_ReportsNothing", """
            public class Base
            {
                public string Hash { get; set; }
            }

            [Options]
            [RequiredAnyOf(nameof(Hash), nameof(Size))]
            [RequiredAnyOf(nameof(Size))]
            public sealed class Target : Base
            {
                public int? Size { get; set; }
            }
            """),

        // The reader ignores `[RequiredAnyOf]` without members, so only the analyzer reports it.
        Flagged("Analyze_RequiredAnyOfWithoutMembers_ReportsAslopt009", """
            [Options]
            [{|#0:RequiredAnyOf|}]
            [{|#1:RequiredAnyOf(null)|}]
            public sealed class Target
            {
                public int? Size { get; set; }
            }
            """,
            At(0, D.RequiredAnyOfWithoutMembers),
            At(1, D.RequiredAnyOfWithoutMembers)) with { Refusals = [] },

        Clean("Analyze_RequiredWhenWithNullableEnumSibling_ReportsNothing", """
            [Options]
            public sealed class Rules
            {
                public Mode? Kind { get; set; }

                [RequiredWhen(nameof(Kind), new object[] { Mode.File })]
                public string Path { get; set; }
            }
            """ + Enums),

        // A single `null` passes a `null` array, which the attribute reads as no values.
        Flagged("Analyze_RequiredWhenWithNullValues_ReportsAslopt008", """
            [Options]
            public sealed class Rules
            {
                public string Name { get; set; }

                [{|#0:RequiredWhen(nameof(Name), null)|}]
                public string Path { get; set; }
            }
            """,
            At(0, D.RequiredWhenNoValues)),

        // The reader also reads `[RequiredAnyOf]` on a base type.
        Flagged("Analyze_RequiredAnyOfOnBaseType_ReportsAslopt009", """
            [{|#0:RequiredAnyOf("Missing")|}]
            public class Base
            {
                public string Hash { get; set; }
            }

            [Options]
            public sealed class Target : Base;
            """,
            At(0, D.RequiredAnyOfUnknownMember, "Missing")),

        // A type without a parameterless constructor doesn't have an instance to read the default of a sibling from.
        Flagged("Analyze_RequiredWhenWithoutADefault_ReportsAslopt008", """
            [Options]
            public sealed class Rules
            {
                public Rules(string path)
                {
                    Path = path;
                }

                public bool On { get; set; }

                [{|#0:RequiredWhen(nameof(On), true)|}]
                public string Path { get; }
            }
            """,
            At(0, D.RequiredWhenDefaultUnknown, "On")),

        // A sibling that is required or a constructor parameter with a default doesn't need an instance for its default.
        Clean("Analyze_RequiredWhenWithAKnownDefault_ReportsNothing", """
            [Options]
            public sealed record Bound([RequiredWhen(nameof(Bound.On), true)] string Path, bool On = false);

            [Options]
            public sealed class Required
            {
                public Required(string path)
                {
                    Path = path;
                }

                public required bool On { get; set; }

                [RequiredWhen(nameof(On), true)]
                public string Path { get; }
            }

            [Options]
            public sealed class Marked
            {
                public Marked(string path)
                {
                    Path = path;
                }

                [JsonRequired]
                public bool On { get; set; }

                [RequiredWhen(nameof(On), true)]
                public string Path { get; }
            }
            """),
    ];
}
