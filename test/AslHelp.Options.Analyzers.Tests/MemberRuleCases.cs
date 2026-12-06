using System.Collections.Generic;
using static AslHelp.Options.Analyzers.Tests.AnalyzerCase;
using D = AslHelp.Options.Analyzers.OptionsDescriptors;

namespace AslHelp.Options.Analyzers.Tests;

/// <summary>
///     The cases for the validation attributes and the key of an option: <c>ASLOPT001</c> to <c>ASLOPT005</c>.
/// </summary>
internal static class MemberRuleCases
{
    public static IEnumerable<AnalyzerCase> All { get; } =
    [
        Flagged("Analyze_RangeOnString_ReportsAslopt001", """
            [Options]
            public sealed class Ruled
            {
                [{|#0:Range(1, 2)|}]
                public string Name { get; set; }
            }
            """,
            At(0, D.RuleDoesNotFit, "Range", "string")),

        Flagged("Analyze_StringLengthOnInt_ReportsAslopt001", """
            [Options]
            public sealed class Ruled
            {
                [{|#0:StringLength(5)|}]
                public int Size { get; set; }
            }
            """,
            At(0, D.RuleDoesNotFit, "StringLength", "int")),

        Flagged("Analyze_MinLengthOnInt_ReportsAslopt001", """
            [Options]
            public sealed class Ruled
            {
                [{|#0:MinLength(1)|}]
                public int Size { get; set; }
            }
            """,
            At(0, D.RuleDoesNotFit, "MinLength", "int")),

        Flagged("Analyze_MaxLengthOnBool_ReportsAslopt001", """
            [Options]
            public sealed class Ruled
            {
                [{|#0:MaxLength(1)|}]
                public bool Enabled { get; set; }
            }
            """,
            At(0, D.RuleDoesNotFit, "MaxLength", "bool")),

        Flagged("Analyze_RegularExpressionOnListOfInt_ReportsAslopt001", """
            [Options]
            public sealed class Ruled
            {
                [{|#0:RegularExpression("[0-9]+")|}]
                public List<int> Numbers { get; set; }
            }
            """,
            At(0, D.RuleDoesNotFit, "RegularExpression", "List<int>")),

        // A byte array reads as base64 text, so it's 1 value and not a list of numbers.
        Flagged("Analyze_RuleOnByteArray_ReportsAslopt001", """
            [Options]
            public sealed class Ruled
            {
                [{|#0:Range(1, 2)|}]
                public byte[] Data { get; set; }
            }

            [Options]
            public sealed class Counted
            {
                [{|#1:MinLength(1)|}]
                public byte[] Data { get; set; }
            }
            """,
            At(0, D.RuleDoesNotFit, "Range", "byte[]"),
            At(1, D.RuleDoesNotFit, "MinLength", "byte[]")),

        Clean("Analyze_RuleOnFittingType_ReportsNothing", """
            [Options]
            public sealed class Ruled
            {
                [Range(1, 10)]
                public int? Size { get; set; }

                [Range(0.5, 1.5)]
                public List<double> Ratios { get; set; }

                [Range(typeof(decimal), "0", "9.5")]
                public Dictionary<string, decimal> Prices { get; set; }

                [StringLength(8)]
                public List<string> Names { get; set; }

                [MinLength(1)]
                public string Name { get; set; }

                [MinLength(1)]
                [MaxLength(4)]
                public List<int> Numbers { get; set; }

                [MaxLength(2)]
                public Dictionary<string, int> Map { get; set; }
            }
            """),

        Clean("Analyze_RuleOnRecordParameter_ReportsNothing", """
            [Options]
            public sealed record Counted([Range(1, 10)] int Count);
            """),

        Flagged("Analyze_RuleOnRecordParameterThatDoesNotFit_ReportsAslopt001", """
            [Options]
            public sealed record Named([{|#0:Range(1, 10)|}] string Name);
            """,
            At(0, D.RuleDoesNotFit, "Range", "string")),

        Flagged("Analyze_RuleOnConvertedType_ReportsAslopt001WithConverterMessage", """
            public sealed class SizeConverter : JsonConverter<int>
            {
                public override int Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => 0;

                public override void Write(Utf8JsonWriter writer, int value, JsonSerializerOptions options) { }
            }

            [JsonConverter(typeof(PointConverter))]
            public struct Point
            {
                public int X { get; set; }
            }

            public sealed class PointConverter : JsonConverter<Point>
            {
                public override Point Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => default;

                public override void Write(Utf8JsonWriter writer, Point value, JsonSerializerOptions options) { }
            }

            [Options]
            public sealed class Ruled
            {
                [JsonConverter(typeof(SizeConverter))]
                [{|#0:Range(1, 2)|}]
                public int Size { get; set; }
            }

            [Options]
            public sealed class Placed
            {
                [{|#1:Range(1, 2)|}]
                public Point Where { get; set; }
            }
            """,
            At(0, D.RuleOnConvertedType, "Range", "int"),
            At(1, D.RuleOnConvertedType, "Range", "Point")),

        // A collection that reaches itself doesn't have innermost values, so a rule doesn't fit it.
        Flagged("Analyze_RuleOnRecursiveCollection_ReportsAslopt001", """
            public sealed class Tree : List<Tree>;

            [Options]
            public sealed class Ruled
            {
                [{|#0:Range(1, 2)|}]
                public Tree Root { get; set; }
            }
            """,
            At(0, D.RuleDoesNotFit, "Range", "Tree")),

        Flagged("Analyze_InvalidLengths_ReportsAslopt002", """
            [Options]
            public sealed class A
            {
                [{|#0:MinLength(-1)|}]
                public string Name { get; set; }
            }

            [Options]
            public sealed class B
            {
                [{|#1:MaxLength(-2)|}]
                public string Name { get; set; }
            }

            [Options]
            public sealed class C
            {
                [{|#2:StringLength(-1)|}]
                public string Name { get; set; }
            }

            [Options]
            public sealed class D
            {
                [{|#3:StringLength(2, MinimumLength = 3)|}]
                public string Name { get; set; }
            }
            """,
            At(0, D.LengthsInvalid, "MinLength"),
            At(1, D.LengthsInvalid, "MaxLength"),
            At(2, D.LengthsInvalid, "StringLength"),
            At(3, D.LengthsInvalid, "StringLength")),

        // MaxLength without an argument and MaxLength(-1) both mean the largest length allowed.
        Clean("Analyze_MaxLengthWithoutALimit_ReportsNothing", """
            [Options]
            public sealed class Lengths
            {
                [MaxLength]
                public string A { get; set; }

                [MaxLength(-1)]
                public string B { get; set; }
            }
            """),

        Flagged("Analyze_ContradictingLengths_ReportsAslopt002", """
            [Options]
            public sealed class A
            {
                [MinLength(5)]
                [MaxLength(3)]
                public string {|#0:Name|} { get; set; }
            }

            [Options]
            public sealed class B
            {
                [MinLength(5)]
                [StringLength(3)]
                public string {|#1:Name|} { get; set; }
            }
            """,
            At(0, D.LengthsContradict),
            At(1, D.LengthsContradict)),

        // [StringLength] on a list counts the length of each item, and [MinLength] the number of items.
        Clean("Analyze_LengthsOfItemsAndCount_ReportsNothing", """
            [Options]
            public sealed class Lengths
            {
                [MinLength(5)]
                [StringLength(3)]
                public List<string> Names { get; set; }
            }
            """),

        Flagged("Analyze_RangeBoundsNotNumbers_ReportsAslopt003", """
            [Options]
            public sealed class A
            {
                [{|#0:Range(typeof(decimal), "a", "b")|}]
                public decimal Value { get; set; }
            }

            [Options]
            public sealed class B
            {
                [{|#1:Range(double.NaN, 1.0)|}]
                public double Value { get; set; }
            }
            """,
            At(0, D.RangeBoundsInvalid),
            At(1, D.RangeBoundsInvalid)),

        Clean("Analyze_RangeBoundsAsText_ReportsNothing", """
            [Options]
            public sealed class Bounds
            {
                [Range(typeof(decimal), "1.5", "2e3")]
                public decimal A { get; set; }

                [Range(3, 3)]
                public int B { get; set; }

                [Range(double.NegativeInfinity, double.PositiveInfinity)]
                public double C { get; set; }
            }
            """),

        Flagged("Analyze_RangeMinimumAboveMaximum_ReportsAslopt003", """
            [Options]
            public sealed class A
            {
                [{|#0:Range(5, 1)|}]
                public int Value { get; set; }
            }

            [Options]
            public sealed class B
            {
                [{|#1:Range(2.5, 1.0)|}]
                public double Value { get; set; }
            }

            [Options]
            public sealed class C
            {
                [{|#2:Range(typeof(int), "10", "9")|}]
                public int Value { get; set; }
            }

            [Options]
            public sealed class D
            {
                [{|#3:Range(double.PositiveInfinity, double.PositiveInfinity)|}]
                public double Value { get; set; }
            }

            [Options]
            public sealed class E
            {
                [{|#4:Range(double.NegativeInfinity, double.NegativeInfinity)|}]
                public double Value { get; set; }
            }
            """,
            At(0, D.RangeMinimumAboveMaximum),
            At(1, D.RangeMinimumAboveMaximum),
            At(2, D.RangeMinimumAboveMaximum),
            At(3, D.RangeMinimumAboveMaximum),
            At(4, D.RangeMinimumAboveMaximum)),

        Flagged("Analyze_PatternEmptyDialectOrInvalid_ReportsAslopt004", """
            [Options]
            public sealed class A
            {
                [{|#0:RegularExpression("")|}]
                public string Value { get; set; }
            }

            [Options]
            public sealed class B
            {
                [{|#1:RegularExpression(@"\p{L}+")|}]
                public string Value { get; set; }
            }

            [Options]
            public sealed class C
            {
                [{|#2:RegularExpression("(")|}]
                public string Value { get; set; }
            }
            """,
            At(0, D.PatternEmpty),
            At(1, D.PatternDialect, @"\p{L}+", @"\p"),
            At(2, D.PatternInvalid, "(")),

        Clean("Analyze_ValidPattern_ReportsNothing", """
            [Options]
            public sealed class Patterns
            {
                [RegularExpression("[0-9a-fA-F]{64}")]
                public string Hash { get; set; }
            }
            """),

        Flagged("Analyze_KeyEmptyOrWithColon_ReportsAslopt005", """
            [Options]
            public sealed class A
            {
                [{|#0:JsonPropertyName("")|}]
                public int Value { get; set; }
            }

            [Options]
            public sealed class B
            {
                [{|#1:JsonPropertyName("a:b")|}]
                public int Value { get; set; }
            }
            """,
            At(0, D.KeyEmpty),
            At(1, D.KeyWithColon, "a:b")),

        Clean("Analyze_KeyWithDash_ReportsNothing", """
            [Options]
            public sealed class Keys
            {
                [JsonPropertyName("a-b")]
                public int A { get; set; }
            }
            """),

        // The reader compares the bounds as exact decimal text, also below the precision of decimal and above its range.
        Flagged("Analyze_RangeBoundsBeyondDecimal_ComparesThemExactly", """
            [Options]
            public sealed class A
            {
                [{|#0:Range(2e-30, 1e-30)|}]
                public double Value { get; set; }
            }

            [Options]
            public sealed class B
            {
                [{|#1:Range(typeof(decimal), "79228162514264337593543950336", "79228162514264337593543950335")|}]
                public decimal Value { get; set; }
            }
            """,
            At(0, D.RangeMinimumAboveMaximum),
            At(1, D.RangeMinimumAboveMaximum)),

        // A bound is read in the invariant culture, so a comma isn't a decimal point.
        Flagged("Analyze_RangeBoundWithACommaForThePoint_ReportsAslopt003", """
            [Options]
            public sealed class Bounds
            {
                [{|#0:Range(typeof(double), "1,5", "2")|}]
                public double A { get; set; }
            }
            """,
            At(0, D.RangeBoundsInvalid)),

        Clean("Analyze_RangeBoundsAtTheEdges_ReportsNothing", """
            [Options]
            public sealed class Bounds
            {
                [Range(int.MinValue, int.MaxValue)]
                public long A { get; set; }

                [Range(typeof(double), "-1e400", "1e400")]
                public double B { get; set; }

                [Range(typeof(decimal), "1.5", "1.50")]
                public decimal C { get; set; }

                [Range(1e-30, 2e-30)]
                public double D { get; set; }
            }
            """),

        Flagged("Analyze_PatternCutOff_ReportsAslopt004", """
            [Options]
            public sealed class A
            {
                [{|#0:RegularExpression("[a-z")|}]
                public string Value { get; set; }
            }

            [Options]
            public sealed class B
            {
                [{|#1:RegularExpression(@"a\")|}]
                public string Value { get; set; }
            }
            """,
            At(0, D.PatternInvalid, "[a-z"),
            At(1, D.PatternInvalid, @"a\")),

        // StringLength reads its minimum from its MinimumLength argument.
        Clean("Analyze_StringLengthWithANamedMinimum_ReportsNothing", """
            [Options]
            public sealed class Lengths
            {
                [StringLength(5, MinimumLength = 5)]
                [MinLength(2)]
                public string Name { get; set; }
            }
            """),

        // The reader finds a validation attribute of a derived class too. Only the fit is checked, because the bounds come
        // from the constructor of the derived class.
        Flagged("Analyze_DerivedValidationAttribute_ReportsAslopt001", """
            public sealed class PortAttribute : RangeAttribute
            {
                public PortAttribute() : base(1, 65535)
                {
                }
            }

            [Options]
            public sealed class Ruled
            {
                [{|#0:Port|}]
                public string Host { get; set; }
            }
            """,
            At(0, D.RuleDoesNotFit, "Range", "string")),

        Clean("Analyze_DerivedValidationAttributeOnFittingType_ReportsNothing", """
            public sealed class PortAttribute : RangeAttribute
            {
                public PortAttribute() : base(1, 65535)
                {
                }
            }

            [Options]
            public sealed class Ruled
            {
                [Port]
                public int Port { get; set; }
            }
            """),

        // A list of a converted type isn't converted itself, so the analyzer reports the rule without the converter message.
        Flagged("Analyze_RuleOnListOfConvertedType_ReportsAslopt001", """
            [JsonConverter(typeof(MoneyConverter))]
            public struct Money
            {
                public decimal Amount { get; set; }
            }

            public sealed class MoneyConverter : JsonConverter<Money>
            {
                public override Money Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => default;

                public override void Write(Utf8JsonWriter writer, Money value, JsonSerializerOptions options) { }
            }

            [Options]
            public sealed class Prices
            {
                [{|#0:Range(1, 2)|}]
                public List<Money> Values { get; set; }
            }
            """,
            At(0, D.RuleDoesNotFit, "Range", "List<Money>")),
    ];
}
