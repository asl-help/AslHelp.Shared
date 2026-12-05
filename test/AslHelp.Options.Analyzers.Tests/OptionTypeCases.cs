using System.Collections.Generic;
using static AslHelp.Options.Analyzers.Tests.AnalyzerCase;
using D = AslHelp.Options.Analyzers.OptionsDescriptors;

namespace AslHelp.Options.Analyzers.Tests;

/// <summary>
///     The cases for the types of the options and the marked type itself: <c>ASLOPT010</c>.
/// </summary>
internal static class OptionTypeCases
{
    public static IEnumerable<AnalyzerCase> All { get; } =
    [
        Flagged("Analyze_UnsupportedOptionType_ReportsAslopt010", """
            public interface IShape
            {
            }

            public abstract class ShapeBase
            {
            }

            [JsonPolymorphic]
            [JsonDerivedType(typeof(Cat))]
            public class Animal
            {
            }

            public sealed class Cat : Animal
            {
            }

            [JsonDerivedType(typeof(Dog))]
            public class Pet
            {
            }

            public sealed class Dog : Pet
            {
            }

            [Options]
            public sealed class A
            {
                public (int, int) {|#0:Value|} { get; set; }
            }

            [Options]
            public sealed class B
            {
                public Tuple<int, int> {|#1:Value|} { get; set; }
            }

            [Options]
            public sealed class C
            {
                public IShape {|#2:Value|} { get; set; }
            }

            [Options]
            public sealed class D
            {
                public ShapeBase {|#3:Value|} { get; set; }
            }

            [Options]
            public sealed class E
            {
                public Animal {|#4:Value|} { get; set; }
            }

            [Options]
            public sealed class F
            {
                public Pet {|#5:Value|} { get; set; }
            }

            [Options]
            public sealed class G
            {
                public List<IShape> {|#6:Value|} { get; set; }
            }

            [Options]
            public sealed class H
            {
                public Dictionary<string, (int, int)> {|#7:Value|} { get; set; }
            }
            """,
            At(0, D.TupleType, "(int, int)"),
            At(1, D.TupleType, "Tuple<int, int>"),
            At(2, D.AbstractType, "IShape"),
            At(3, D.AbstractType, "ShapeBase"),
            At(4, D.PolymorphicType, "Animal"),
            At(5, D.PolymorphicType, "Pet"),
            At(6, D.AbstractType, "IShape"),
            At(7, D.TupleType, "(int, int)")),

        // A converter reads a type as 1 value, and System.Text.Json creates a collection for a collection interface.
        Clean("Analyze_TypeUnderConverterOrCollectionInterface_ReportsNothing", """
            [JsonConverter(typeof(ConvertedConverter))]
            public abstract class Converted
            {
            }

            public sealed class ConvertedConverter : JsonConverter<Converted>
            {
                public override Converted Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => null;

                public override void Write(Utf8JsonWriter writer, Converted value, JsonSerializerOptions options) { }
            }

            public interface IThing
            {
            }

            public sealed class ThingConverter : JsonConverter<IThing>
            {
                public override IThing Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => null;

                public override void Write(Utf8JsonWriter writer, IThing value, JsonSerializerOptions options) { }
            }

            [Options]
            public sealed class Fine
            {
                public Converted A { get; set; }

                [JsonConverter(typeof(ThingConverter))]
                public IThing B { get; set; }

                public IList<int> C { get; set; }

                public IReadOnlyDictionary<string, int> D { get; set; }

                public object E { get; set; }

                public JsonNode F { get; set; }

                public JsonElement G { get; set; }
            }
            """),

        Flagged("Analyze_LooseNumberHandlingOnMember_ReportsAslopt010", """
            [Options]
            public sealed class Loose
            {
                [{|#0:JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)|}]
                public int Size { get; set; }
            }
            """,
            At(0, D.NumberHandling)),

        Flagged("Analyze_LooseNumberHandlingOnMarkedType_ReportsAslopt010", """
            [Options]
            [JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)]
            public sealed class {|#0:Loose|}
            {
                public int Size { get; set; }
            }
            """,
            At(0, D.NumberHandling)),

        Clean("Analyze_StrictNumberHandling_ReportsNothing", """
            [Options]
            public sealed class Strict
            {
                [JsonNumberHandling(JsonNumberHandling.Strict)]
                public int Size { get; set; }
            }
            """),

        Flagged("Analyze_DictionaryKeyType_ReportsAslopt010", """
            [Options]
            public sealed class A
            {
                public Dictionary<object, int> {|#0:Value|} { get; set; }
            }

            [Options]
            public sealed class B
            {
                public Dictionary<int[], int> {|#1:Value|} { get; set; }
            }

            [Options]
            public sealed class C
            {
                public Dictionary<int?, int> {|#2:Value|} { get; set; }
            }
            """,
            At(0, D.DictionaryKeyType, "object"),
            At(1, D.DictionaryKeyType, "int[]"),
            At(2, D.DictionaryKeyType, "int?")),

        Clean("Analyze_DictionaryKeyTypesTheReaderReads_ReportsNothing", """
            public enum Color
            {
                Red,
                Green,
            }

            [Options]
            public sealed class Keys
            {
                public Dictionary<string, int> A { get; set; }

                public Dictionary<int, int> B { get; set; }

                public Dictionary<Guid, int> C { get; set; }

                public Dictionary<Color, int> D { get; set; }

                public Dictionary<double, int> E { get; set; }
            }
            """),

        // The type rules run on the marked type itself too.
        Flagged("Analyze_MarkedAbstractType_ReportsAslopt010AtTheType", """
            [Options]
            public abstract class {|#0:Base|}
            {
                public int Size { get; set; }
            }
            """,
            At(0, D.AbstractType, "Base")),

        Flagged("Analyze_MarkedPolymorphicType_ReportsAslopt010AtTheType", """
            [Options]
            [JsonPolymorphic]
            [JsonDerivedType(typeof(Leaf))]
            public class {|#0:Poly|}
            {
                public int Size { get; set; }
            }

            public sealed class Leaf : Poly;
            """,
            At(0, D.PolymorphicType, "Poly")),

        // The reader finds a [JsonConverter] of a base type too, so it reads the derived type as 1 value.
        Clean("Analyze_TypeWithConverterOnItsBase_ReportsNothing", """
            [JsonConverter(typeof(ShapeConverter))]
            public abstract class ShapeBase
            {
            }

            public abstract class Shape : ShapeBase
            {
            }

            public sealed class ShapeConverter : JsonConverter<ShapeBase>
            {
                public override ShapeBase Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => null;

                public override void Write(Utf8JsonWriter writer, ShapeBase value, JsonSerializerOptions options) { }
            }

            [Options]
            public sealed class Holder
            {
                public Shape Shape { get; set; }
            }
            """),

        // An attribute that derives from JsonConverterAttribute is a converter too.
        Clean("Analyze_DerivedConverterAttribute_ReportsNothing", """
            public interface IThing
            {
            }

            public sealed class ThingConverter : JsonConverter<IThing>
            {
                public override IThing Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => null;

                public override void Write(Utf8JsonWriter writer, IThing value, JsonSerializerOptions options) { }
            }

            public sealed class ThingConverterAttribute : JsonConverterAttribute
            {
                public ThingConverterAttribute() : base(typeof(ThingConverter))
                {
                }
            }

            [Options]
            public sealed class Fine
            {
                [ThingConverter]
                public IThing Thing { get; set; }
            }
            """),

        // A converter on the member doesn't change the number handling, which the reader checks first.
        Flagged("Analyze_LooseNumberHandlingUnderMemberConverter_ReportsAslopt010", """
            public sealed class SizeConverter : JsonConverter<int>
            {
                public override int Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => 0;

                public override void Write(Utf8JsonWriter writer, int value, JsonSerializerOptions options) { }
            }

            [Options]
            public sealed class Loose
            {
                [JsonConverter(typeof(SizeConverter))]
                [{|#0:JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)|}]
                public int Size { get; set; }
            }
            """,
            At(0, D.NumberHandling)),

        // System.Text.Json reads IAsyncEnumerable<T> as a list.
        Clean("Analyze_AsyncEnumerable_ReportsNothing", """
            [Options]
            public sealed class Stream
            {
                public IAsyncEnumerable<int> Values { get; set; }
            }
            """),

        Flagged("Analyze_TypeReachedThroughNestedCollections_ReportsAslopt010", """
            public sealed class Bag : Dictionary<object, int>
            {
            }

            [Options]
            public sealed class Nested
            {
                public (int, int)[][] {|#0:Pairs|} { get; set; }
            }

            [Options]
            public sealed class Bagged
            {
                public Bag {|#1:Bag|} { get; set; }
            }
            """,
            At(0, D.TupleType, "(int, int)"),
            At(1, D.DictionaryKeyType, "object")),

        // A recursive collection ends the check without a report.
        Clean("Analyze_RecursiveCollections_ReportsNothing", """
            public sealed class Tree : Dictionary<string, Tree>
            {
            }

            public sealed class Chain : List<Chain>
            {
            }

            [Options]
            public sealed class Recursive
            {
                public Tree Tree { get; set; }

                public Chain Chain { get; set; }

                public System.Collections.Immutable.ImmutableArray<int> Values { get; set; }
            }
            """),

        // System.Text.Json reads these types as 1 value that the reader doesn't have a form for. It doesn't read a
        // multi-dimensional array at all.
        Flagged("Analyze_TypeTheReaderDoesNotRead_ReportsAslopt010", """
            [Options]
            public sealed class A
            {
                public DateOnly {|#0:Value|} { get; set; }
            }

            [Options]
            public sealed class B
            {
                public TimeOnly? {|#1:Value|} { get; set; }
            }

            [Options]
            public sealed class C
            {
                public List<Int128> {|#2:Value|} { get; set; }
            }

            [Options]
            public sealed class D
            {
                public Dictionary<string, Half> {|#3:Value|} { get; set; }
            }

            [Options]
            public sealed class E
            {
                public JsonDocument {|#4:Value|} { get; set; }
            }

            [Options]
            public sealed class F
            {
                public int[,] {|#5:Value|} { get; set; }
            }
            """,
            At(0, D.UnsupportedType, "DateOnly"),
            At(1, D.UnsupportedType, "TimeOnly"),
            At(2, D.UnsupportedType, "Int128"),
            At(3, D.UnsupportedType, "Half"),
            At(4, D.UnsupportedType, "JsonDocument"),
            At(5, D.UnsupportedType, "int[,]")),

        // System.Text.Json reads Memory<T> and ReadOnlyMemory<T> as a list, and a Memory<byte> as base64 text.
        Clean("Analyze_MemoryOfItems_ReadsAsAList", """
            [Options]
            public sealed class Buffers
            {
                [MinLength(1)]
                public Memory<int> A { get; set; }

                [Range(1, 2)]
                public ReadOnlyMemory<int> B { get; set; }

                [StringLength(5)]
                public Memory<string> C { get; set; }
            }
            """),

        Flagged("Analyze_MemoryTheReaderDoesNotRead_ReportsAslopt010", """
            [Options]
            public sealed class A
            {
                public Memory<byte> {|#0:Value|} { get; set; }
            }

            [Options]
            public sealed class B
            {
                public ReadOnlyMemory<byte>? {|#1:Value|} { get; set; }
            }

            [Options]
            public sealed class C
            {
                public Memory<DateOnly> {|#2:Value|} { get; set; }
            }
            """,
            At(0, D.UnsupportedType, "Memory<byte>"),
            At(1, D.UnsupportedType, "ReadOnlyMemory<byte>"),
            At(2, D.UnsupportedType, "DateOnly")),

        // A converter on the member reads a type that the reader doesn't read otherwise.
        Clean("Analyze_TypeTheReaderDoesNotReadUnderConverter_ReportsNothing", """
            public sealed class DayConverter : JsonConverter<DateOnly>
            {
                public override DateOnly Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => default;

                public override void Write(Utf8JsonWriter writer, DateOnly value, JsonSerializerOptions options) { }
            }

            [Options]
            public sealed class Days
            {
                [JsonConverter(typeof(DayConverter))]
                public DateOnly Day { get; set; }
            }
            """),

        Flagged("Analyze_PopulateOnAnArray_ReportsAslopt010", """
            [Options]
            public sealed class Items
            {
                [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
                public int[] {|#0:Values|} { get; } = [];
            }
            """,
            At(0, D.PopulatedArray)),

        // A list can take the items of a document.
        Clean("Analyze_PopulateOnAList_ReportsNothing", """
            [Options]
            public sealed class Items
            {
                [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
                public List<int> Values { get; } = [];
            }
            """),
    ];
}
