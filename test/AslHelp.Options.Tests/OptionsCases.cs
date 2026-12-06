using AslHelp.Options.Errors;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using static AslHelp.Options.Errors.OptionsErrorKind;

namespace AslHelp.Options.Tests;

/// <summary>
///     The corpus of documents that the reader tests and the schema round trip both enumerate.
/// </summary>
public static class OptionsCases
{
    public static IEnumerable<OptionsCase> All
    => Scalars.Concat(Members).Concat(Collections).Concat(Nulls).Concat(Choices).Concat(ColonKeys).Concat(Rules);

    /// <summary>
    ///     Gets every case with a declared expectation.
    /// </summary>
    public static IEnumerable<OptionsCase> Declared => All.Concat(Profiled);

    /// <summary>
    ///     Gets the cases written for 1 profile, in the keys of that profile.
    /// </summary>
    public static IEnumerable<OptionsCase> Profiled
    => [
        Ok<Widget>("AnyCase_KeyInUpperCase_Binds", """{"SIZE":1}""", static w => w.Size == 1).In(OptionsProfiles.AnyCase),
        Ok<Widget>(
            "AnyCase_SectionInAnotherCase_Binds",
            """{"Size":1,"Output":{"KIND":"file","Path":"p"}}""",
            static w => w.Output is { Kind: OutputKind.File, Path: "p" }).In(OptionsProfiles.AnyCase),
        Ok<Widget>(
            "AnyCase_ColonKeyInAnotherCase_Binds",
            """{"size":1,"OUTPUT:Kind":"file","output:PATH":"p"}""",
            static w => w.Output is { Kind: OutputKind.File, Path: "p" }).In(OptionsProfiles.AnyCase),
        Ok<Widget>("AnyCase_SameKeyIn2Cases_TakesTheLast", """{"size":1,"SIZE":2}""", static w => w.Size == 2).In(OptionsProfiles.AnyCase),
        Fail<Widget>("AnyCase_ValueError_HasThePathOfTheMember", """{"SIZE":"x"}""", (InvalidNumber, "size")).In(OptionsProfiles.AnyCase),
        Ok<Lists>(
            "AnyCase_DictionaryKeys_StayExact",
            """{"counts":{"a":1,"A":2}}""",
            static l => l.Counts.Count == 2).In(OptionsProfiles.AnyCase),
        Fail<Widget>("AnyCase_SchemaKey_StaysExact", """{"$SCHEMA":"x","size":1}""", (UnknownKey, "$SCHEMA")).In(OptionsProfiles.AnyCase),
        Fail<Widget>(
            "AnyCase_RequiredWhenDeciderInAnotherCase_RequiresTheMember",
            """{"size":1,"output":{"KIND":"file"}}""",
            (MissingRequired, "output.path")).In(OptionsProfiles.AnyCase),
        Ok<Widget>(
            "AnyCase_RequiredWhenBothInAnotherCase_Binds",
            """{"size":1,"output":{"KIND":"file","PATH":"p"}}""",
            static w => w.Output.Path == "p").In(OptionsProfiles.AnyCase),
        Fail<Widget>("AnyCase_UnknownKey_IsRefused", """{"size":1,"SISE":1}""", (UnknownKey, "SISE")).In(OptionsProfiles.AnyCase),
        Ok<Open>(
            "AnyCase_ExtensionDataKeys_KeepTheirCase",
            """{"zz":1,"Zz":2}""",
            static o => o.Rest.ContainsKey("zz") && o.Rest.ContainsKey("Zz")).In(OptionsProfiles.AnyCase),
        Ok<Widget>(
            "AnyCase_RequiredAnyOfInAnotherCase_Binds",
            """{"size":1,"versions":[{"VERSION":"1","MEMORYSIZE":2}]}""",
            static w => w.Versions[0].MemorySize == 2).In(OptionsProfiles.AnyCase),
        Fail<Widget>(
            "AnyCase_SectionBothWaysIn2Cases_IsAConflict",
            """{"size":1,"OUTPUT":{},"output:kind":"file"}""",
            (ColonKeyConflict, "output")).In(OptionsProfiles.AnyCase),
        Ok<Shapes>("AnyCase_RenamedKeyInAnotherCase_Binds", """{"RENAMED-KEY":1}""", static s => s.Renamed == 1).In(OptionsProfiles.AnyCase),
        Fail<Widget>("AnyCase_KeyWithATrailingLineFeed_IsUnknown", """{"size":1,"size\n":1}""", 10, (UnknownKey, "[\"size\\n\"]"))
            .In(OptionsProfiles.AnyCase),
        Ok<Widget>("Stj_UnknownRootKey_IsDropped", """{"Size":1,"zz":1}""", static w => w.Size == 1).In(OptionsProfiles.Stj),
        Ok<Widget>("Stj_UnknownKeyInASection_IsDropped", """{"Size":1,"Output":{"zz":1}}""", static w => w.Size == 1).In(OptionsProfiles.Stj),
        Ok<Widget>(
            "Stj_UnknownKeyInAListItemAndADictionaryValue_IsDropped",
            """{"Size":1,"Versions":[{"Version":"1","MemorySize":1,"zz":1}],"Named":{"a":{"Version":"1","Hash":null,"MemorySize":1,"zz":2}}}""",
            static w => w.Versions[0].MemorySize == 1 && w.Named["a"].MemorySize == 1).In(OptionsProfiles.Stj),
        Ok<Widget>("Stj_UnknownColonKey_IsDropped", """{"Size":1,"zz:a":1}""", static w => w.Size == 1).In(OptionsProfiles.Stj),
        Fail<Widget>("Stj_ColonKeyIntoALeaf_StaysInvalid", """{"Size":1,"Size:zz":1}""", (InvalidColonKey, "[\"Size:zz\"]")).In(OptionsProfiles.Stj),
        Fail<Widget>("Stj_SchemaKeyNotAString_IsATypeMismatch", """{"$schema":1,"Size":1}""", (TypeMismatch, "$schema")).In(OptionsProfiles.Stj),
        Fail<Widget>("Stj_Comment_IsSyntax", """{"Size":1 /* c */}""", (Syntax, "")).In(OptionsProfiles.Stj),
        Fail<Widget>("Stj_TrailingComma_IsSyntax", """{"Size":1,}""", (Syntax, "")).In(OptionsProfiles.Stj),
        Fail<Widget>("Stj_CamelCaseKey_IsDropped", """{"size":1}""", (MissingRequired, "Size")).In(OptionsProfiles.Stj),
        Fail<Guarded>("Stj_TypeMarkedDisallow_RefusesAnUnknownKey", """{"A":1,"Closed":{"B":1,"zz":1}}""", (UnknownKey, "Closed.zz"))
            .In(OptionsProfiles.Stj),
        Ok<Widget>("Stj_RepeatedKey_TakesTheLast", """{"Size":1,"Size":2}""", static w => w.Size == 2).In(OptionsProfiles.Stj),
        Ok<Rec>("Stj_ConstructorParameterMissing_TakesItsDefault", """{"B":"x"}""", static r => r is { A: 0, B: "x" }).In(OptionsProfiles.Stj),
        Ok<Scalars>("Stj_NullForAStringMember_Binds", """{"Name":null}""", static s => s.Name is null).In(OptionsProfiles.Stj),
        Ok<Rec>("Stj_NullForAStringParameter_Binds", """{"A":1,"B":null}""", static r => r.B is null).In(OptionsProfiles.Stj),
        Ok<Nulls>("Stj_NullItemOfAStringList_Binds", """{"Names":[null],"Array":[null]}""", static n => n.Names![0] is null && n.Array[0] is null)
            .In(OptionsProfiles.Stj),
        Fail<Scalars>("Stj_NullForAnIntMember_StaysRefused", """{"I32":null}""", (NullNotAllowed, "I32")).In(OptionsProfiles.Stj),
        Fail<Scalars>("Strict_Comment_IsSyntax", "// c\n{\"I32\":1}", (Syntax, "")).In(OptionsProfiles.Strict),
        Fail<Scalars>("Strict_UnknownKey_IsRefused", """{"I32":1,"zz":1}""", (UnknownKey, "zz")).In(OptionsProfiles.Strict),
        Fail<Scalars>("Strict_CamelCaseKey_IsUnknown", """{"i32":1}""", (UnknownKey, "i32")).In(OptionsProfiles.Strict),
        Fail<Scalars>("Strict_RepeatedKey_IsADuplicate", """{"I32":1,"I32":2}""", 1, (DuplicateKey, "I32")).In(OptionsProfiles.Strict),
        Fail<Widget>(
            "Strict_RepeatedKeyNested_IsADuplicate",
            """{"Size":1,"Output":{"Kind":"file","Path":"p","Path":"q"}}""",
            1,
            (DuplicateKey, "Output.Path")).In(OptionsProfiles.Strict),
        Fail<Lists>("Strict_RepeatedDictionaryKey_IsADuplicate", """{"Counts":{"a":1,"a":2}}""", 1, (DuplicateKey, "Counts.a"))
            .In(OptionsProfiles.Strict),
        Fail<Widget>("Strict_RepeatedKeyInUntypedValue_IsADuplicate", """{"Size":1,"Any":{"a":1,"a":2}}""", 1, (DuplicateKey, "Any.a"))
            .In(OptionsProfiles.Strict),
        Fail<Scalars>("Strict_RepeatedSchemaKey_IsADuplicate", """{"$schema":"a","$schema":"b","I32":1}""", 1, (DuplicateKey, "$schema"))
            .In(OptionsProfiles.Strict),
        Ok<Scalars>(
            "Snake_Keys_BindTheMembers",
            """{"i32_nullable":1,"native_unsigned":"0x1"}""",
            static s => s.I32Nullable == 1 && s.NativeUnsigned == 1).In(OptionsProfiles.Snake),
        Ok<Widget>(
            "Snake_KeyInAListItem_Binds",
            """{"size":1,"versions":[{"version":"1","memory_size":1}]}""",
            static w => w.Versions[0].MemorySize == 1).In(OptionsProfiles.Snake),
        Fail<Scalars>("Snake_CamelCaseKey_IsUnknown", """{"i32Nullable":1}""", (UnknownKey, "i32Nullable")).In(OptionsProfiles.Snake),
        Fail<Widget>("Snake_RequiredAnyOfNotSet_IsMissingRequired", """{"size":1,"versions":[{"version":"1"}]}""", (MissingRequired, "versions[0]"))
            .In(OptionsProfiles.Snake),
    ];

    /// <summary>
    ///     Returns the cases a profile runs. These are the cases of the default profile with renamed keys, plus the
    ///     cases written for the profile.
    /// </summary>
    public static IEnumerable<OptionsCase> For(OptionsProfile profile)
    {
        var renamed = profile == OptionsProfiles.Default
            ? All
            : All.Select(@case => @case with { Json = CorpusKeys.Rename(@case.Json, @case.Type, OptionsReaderSettings.Default, profile.Settings) });

        return renamed.Concat(Profiled.Where(@case => @case.Profiles.Contains(profile)));
    }

    public static IEnumerable<OptionsCase> Scalars
    => [
        Ok<Scalars>("Int_Number", """{"i32":64}""", static s => s.I32 == 64),
        Ok<Scalars>("Int_WholeFraction", """{"i32":1.0}""", static s => s.I32 == 1),
        Ok<Scalars>("Int_Exponent", """{"i32":1e2}""", static s => s.I32 == 100),
        Ok<Scalars>("Int_ScaledFraction", """{"i32":100.00e-2}""", static s => s.I32 == 1),
        Ok<Scalars>("Int_NegativeZero", """{"i32":-0}""", static s => s.I32 == 0),
        Fail<Scalars>("Int_Fraction", """{"i32":1.5}""", (InvalidNumber, "i32")),
        Fail<Scalars>("Int_TinyFraction", """{"i32":1e-400}""", 8, (InvalidNumber, "i32")),
        Fail<Scalars>("Int_HugeExponent", """{"i32":1e400}""", (OutOfRange, "i32")),
        Ok<Scalars>("Int_Hex", """{"i32":"0x40"}""", static s => s.I32 == 64),
        Ok<Scalars>("Int_HexEitherDigitCase", """{"i32":"0xfF"}""", static s => s.I32 == 255),
        Ok<Scalars>("Int_NegativeHex", """{"i32":"-0x10"}""", static s => s.I32 == -16),
        Ok<Scalars>("Int_HexUpperPrefix", """{"i32":"0X40"}""", static s => s.I32 == 64),
        Fail<Scalars>("Int_HexNoDigits", """{"i32":"0x"}""", (InvalidNumber, "i32")),
        Fail<Scalars>("Int_HexBadDigit", """{"i32":"0x1G"}""", (InvalidNumber, "i32")),
        Fail<Scalars>("Int_HexPadded", """{"i32":" 0x1"}""", (InvalidNumber, "i32")),
        Fail<Scalars>("Int_HexEmpty", """{"i32":""}""", (InvalidNumber, "i32")),
        Fail<Scalars>("Int_HexDecimal", """{"i32":"64"}""", (InvalidNumber, "i32")),
        Fail<Scalars>("Int_HexPastSigned", """{"i32":"0xFFFFFFFF"}""", 3, (OutOfRange, "i32")),
        Fail<Scalars>("Int_Hex17Digits", """{"u64":"0x10000000000000000"}""", 3, (OutOfRange, "u64")),
        .. Widths(),
        Fail<Scalars>("Unsigned_NegativeHex", """{"u32":"-0x1"}""", (InvalidNumber, "u32")),
        Fail<Scalars>("Unsigned_NegativeZeroHex", """{"u8":"-0x0"}""", (InvalidNumber, "u8")),
        Fail<Scalars>("Unsigned_NegativeNumber", """{"u16":-1}""", (OutOfRange, "u16")),
        Ok<Scalars>("NInt_PastProcessWidth", """{"native":4294967296}""", static s => s.Native == 4294967296L),
        Ok<Scalars>("NUInt_Hex", """{"nativeUnsigned":"0xFF"}""", static s => s.NativeUnsigned == 255),
        Fail<Scalars>("Int_Null", """{"i32":null}""", (NullNotAllowed, "i32")),
        Ok<Scalars>("IntNullable_Null", """{"i32Nullable":null}""", static s => s.I32Nullable is null),
        Ok<Scalars>("Double_Number", """{"ratio":1.5}""", static s => s.Ratio == 1.5),
        Ok<Scalars>("Double_Exponent", """{"ratio":1e308}""", static s => s.Ratio == 1e308),
        Ok<Scalars>("Double_NegativeExponent", """{"ratio":-2.5E-3}""", static s => s.Ratio == -2.5e-3),
        Fail<Scalars>("Double_Hex", """{"ratio":"0x1"}""", (TypeMismatch, "ratio")),
        Fail<Scalars>("Double_Bool", """{"ratio":true}""", (TypeMismatch, "ratio")),
        Ok<Scalars>("DoubleNullable_Null", """{"ratioNullable":null}""", static s => s.RatioNullable is null),
        Ok<Scalars>("Double_Max","""{"ratio":1.7976931348623157E+308}""", static s => s.Ratio == double.MaxValue),
        Fail<Scalars>("Double_Infinite", """{"ratio":1e400}""", (OutOfRange, "ratio")),
        Ok<Scalars>("Double_ExponentAtTheEdgeOfTheRange", """{"ratio":1e-2147483647}""", static s => s.Ratio == 0),
        Fail<Scalars>("Double_ExponentPastTheRange", """{"ratio":1e-2147483648}""", 13, (InvalidNumber, "ratio")),
        Fail<Scalars>("Double_String", """{"ratio":"1.5"}""", (TypeMismatch, "ratio")),
        Fail<Scalars>("Double_NaNString", """{"ratio":"NaN"}""", (TypeMismatch, "ratio")),
        Fail<Scalars>("Float_PastMax", """{"single":1e40}""", (OutOfRange, "single")),
        Ok<Scalars>("Float_Max", """{"single":3.4028234663852886E+38}""", static s => s.Single == float.MaxValue),
        Ok<Scalars>("Float_MaxAsDotNetWritesIt", """{"single":3.4028235E+38}""", static s => s.Single == float.MaxValue),
        Ok<Scalars>("Float_MaxAsDotNetFrameworkWritesIt", """{"single":-3.40282347E+38}""", static s => s.Single == float.MinValue),
        Fail<Scalars>("Float_ReadsAsTheMidpointToInfinity", """{"single":3.4028235677973366E+38}""", (OutOfRange, "single")),
        Fail<Scalars>("Float_RoundsToInfinity", """{"single":340282356779733661637539395458142568448}""", (OutOfRange, "single")),
        Fail<Scalars>("Double_PastMaxRoundingDown", """{"ratio":1.7976931348623158E+308}""", (OutOfRange, "ratio")),
        Fail<Scalars>("Decimal_PastMaxRoundingDown", """{"money":79228162514264337593543950335.4}""", (OutOfRange, "money")),
        Ok<Scalars>("Decimal_Max", """{"money":-79228162514264337593543950335}""", static s => s.Money == decimal.MinValue),
        Fail<Scalars>("Decimal_PastMax", """{"money":1e30}""", (OutOfRange, "money")),
        Fail<Scalars>("Decimal_ExponentPastTheRange", """{"money":0e99999999999999999999}""", 13, (InvalidNumber, "money")),
        Ok<Scalars>("Decimal_Precise", """{"money":0.1234567890123456789012345678}""", static s => s.Money == 0.1234567890123456789012345678m),
        Ok<Scalars>("Bool_True", """{"enabled":true}""", static s => s.Enabled),
        Fail<Scalars>("Bool_String", """{"enabled":"true"}""", (TypeMismatch, "enabled")),
        Fail<Scalars>("Bool_Number", """{"enabled":1}""", (TypeMismatch, "enabled")),
        Fail<Scalars>("Bool_Null", """{"enabled":null}""", (NullNotAllowed, "enabled")),
        Ok<Scalars>("BoolNullable_Null", """{"enabledNullable":null}""", static s => s.EnabledNullable is null),
        Fail<Scalars>("Decimal_String", """{"money":"1"}""", (TypeMismatch, "money")),
        Fail<Scalars>("Float_Array", """{"single":[]}""", (TypeMismatch, "single")),
        Ok<Scalars>("String_Text", """{"name":"x"}""", static s => s.Name == "x"),
        Fail<Scalars>("String_Number", """{"name":1}""", (TypeMismatch, "name")),
        Fail<Scalars>("String_Null", """{"name":null}""", (NullNotAllowed, "name")),
        Ok<Scalars>("StringNullable_Null", """{"nameNullable":null}""", static s => s.NameNullable is null),
        Ok<Scalars>("String_Empty", """{"name":""}""", static s => s.Name.Length == 0),
        Fail<Scalars>("String_Bool", """{"name":true}""", (TypeMismatch, "name")),
        Fail<Scalars>("String_Object", """{"name":{}}""", (TypeMismatch, "name")),
        Ok<Scalars>("String_Surrogates","""{"name":"\ud83d\ude00"}""", static s => s.Name == "\U0001F600"),
        Ok<Leaves>("Leaf_DateTime_Good", """{"when":"2026-11-29T10:00:00"}""", static l => l.When.Year == 2026),
        Fail<Leaves>("Leaf_DateTime_Bad", """{"when":"yesterday"}""", (InvalidValue, "when")),
        Ok<Leaves>("Leaf_DateTime_DateOnly", """{"when":"2026-11-29"}""", static l => l.When == new DateTime(2026, 11, 29)),
        Ok<Leaves>("Leaf_DateTime_Offset", """{"when":"2026-11-29T10:00+01:00"}""", static l => l.When.Year == 2026),
        Fail<Leaves>("Leaf_DateTime_Space", """{"when":"2026-11-29 10:00"}""", (InvalidValue, "when")),
        Fail<Leaves>("Leaf_DateTime_Hour24", """{"when":"2026-11-29T24:00:00"}""", (InvalidValue, "when")),
        Fail<Leaves>("Leaf_DateTime_PastItsDays", """{"when":"2026-02-30"}""", 6, (InvalidValue, "when")),
        Ok<Leaves>("Leaf_Guid_Good", """{"id":"6f9619ff-8b86-d011-b42d-00cf4fc964ff"}""", static l => l.Id != Guid.Empty),
        Fail<Leaves>("Leaf_Guid_Bad", """{"id":"nope"}""", (InvalidValue, "id")),
        Ok<Leaves>("Leaf_Uri_Good", """{"link":"https://example.org"}""", static l => l.Link!.Host == "example.org"),
        Ok<Leaves>("Leaf_TimeSpan_Good", """{"span":"01:02:03"}""", static l => l.Span == new TimeSpan(1, 2, 3)),
        Fail<Leaves>("Leaf_TimeSpan_Bad", """{"span":"later"}""", (InvalidValue, "span")),
        Ok<Leaves>("Leaf_Version_Good", """{"version":"1.2.3"}""", static l => l.Version == new Version(1, 2, 3)),
        Fail<Leaves>("Leaf_Version_Bad", """{"version":"one"}""", (InvalidValue, "version")),
        Ok<Leaves>("Leaf_Bytes_Good", """{"bytes":"AQI="}""", static l => l.Bytes!.SequenceEqual(new byte[] { 1, 2 })),
        Fail<Leaves>("Leaf_Bytes_Bad", """{"bytes":"%%"}""", (InvalidValue, "bytes")),
        Ok<Leaves>("Leaf_Char_Good", """{"letter":"a"}""", static l => l.Letter == 'a'),
        Fail<Leaves>("Leaf_Char_Bad", """{"letter":"ab"}""", (InvalidValue, "letter")),
        Fail<Leaves>("Leaf_Number_Bad", """{"id":5}""", (InvalidValue, "id")),
        Fail<Leaves>("Leaf_TimeSpan_ShortParts", """{"span":"1:2:3"}""", (InvalidValue, "span")),
        Fail<Leaves>("Leaf_TimeSpan_DaysOnly", """{"span":"5"}""", (InvalidValue, "span")),
        Fail<Leaves>("Leaf_TimeSpan_PastItsHours", """{"span":"25:00:00"}""", 6, (InvalidValue, "span")),
        Fail<Leaves>("Leaf_Version_Sign", """{"version":"1.+2"}""", (InvalidValue, "version")),
        Fail<Leaves>("Leaf_Version_Space", """{"version":"1. 2"}""", (InvalidValue, "version")),
        Fail<Leaves>("Leaf_Bytes_Space", """{"bytes":" "}""", (InvalidValue, "bytes")),
        Fail<Leaves>("Leaf_Bytes_NoPadding", """{"bytes":"AQI"}""", (InvalidValue, "bytes")),
        Fail<Leaves>("Leaf_Bytes_UnusedBitsSet", """{"bytes":"QR=="}""", (InvalidValue, "bytes")),
        Fail<Leaves>("Leaf_Bytes_UnusedBitsSetBeforeOnePad", """{"bytes":"AQJ="}""", (InvalidValue, "bytes")),
        Ok<Leaves>("Leaf_Uri_Relative", """{"link":"C:\\Games"}""", static l => l.Link is not null),
        Fail<Leaves>("Leaf_Char_TwoUnits", """{"letter":"\ud83d\ude00"}""", (InvalidValue, "letter")),
        Fail<Leaves>("Leaf_Char_Empty", """{"letter":""}""", (InvalidValue, "letter")),
        Fail<Leaves>("Leaf_Guid_Braces", """{"id":"{6f9619ff-8b86-d011-b42d-00cf4fc964ff}"}""", (InvalidValue, "id")),
        Ok<Leaves>("Converter_Good", """{"converted":"fine"}""", static l => l.Converted == "fine"),
        Fail<Leaves>("Converter_OwnMessage", """{"converted":"bad"}""", 6, (InvalidValue, "converted")),
        Fail<Leaves>("Converter_DefaultException", """{"converted":5}""", 6, (InvalidValue, "converted")),
    ];

    public static IEnumerable<OptionsCase> Members
    => [
        Fail<Widget>("Empty_MissingRequired", "{}", (MissingRequired, "size")),
        Ok<Widget>("Required_ValueType_Present", """{"size":0}""", static w => w.Size == 0),
        Fail<Rec>("CtorParameter_Missing", """{"b":"x"}""", (MissingRequired, "a")),
        Ok<Rec>("CtorParameter_DefaultUsed", """{"a":1}""", static r => r.B == "d"),
        Ok<SetsRequired>("SetsRequiredMembers_Missing", "{}", static s => s.Size == 0),
        Fail<Widget>("Null_IntoNonNullable_Int", """{"size":null}""", (NullNotAllowed, "size")),
        Fail<Widget>("Null_IntoNonNullable_Section", """{"size":1,"output":null}""", (NullNotAllowed, "output")),
        Fail<Widget>("Null_IntoNonNullable_List", """{"size":1,"versions":null}""", (NullNotAllowed, "versions")),
        Fail<Widget>("Null_IntoNonNullable_Dictionary", """{"size":1,"named":null}""", (NullNotAllowed, "named")),
        Fail<Choices>("Null_IntoNonNullable_Enum", """{"level":null}""", (NullNotAllowed, "level")),
        Ok<Widget>("Null_IntoNullable_Enum", """{"size":1,"level":null}""", static w => w.Level is null),
        Fail<Widget>("Unknown_Root", """{"sise":1,"size":1}""", (UnknownKey, "sise")),
        Fail<Widget>("Unknown_Nested", """{"size":1,"output":{"knd":"file"}}""", (UnknownKey, "output.knd")),
        Fail<Widget>(
            "Unknown_InListItem",
            """{"size":1,"versions":[{"version":"1","hash":null,"hsh":1}]}""",
            (UnknownKey, "versions[0].hsh"),
            (MissingRequired, "versions[0]")),
        Fail<Widget>("Unknown_InDictionaryValue", """{"size":1,"named":{"a":{"version":"1","memorySize":1,"hsh":1}}}""", (UnknownKey, "named.a.hsh")),
        Fail<Widget>("Unknown_WrongCase", """{"Size":1}""", (UnknownKey, "Size"), (MissingRequired, "size")),
        Fail<Getters>("Unknown_ComputedMember", """{"count":1}""", (UnknownKey, "count")),
        Fail<Getters>("Unknown_GetterOnlyArray", """{"fixed":[1]}""", (UnknownKey, "fixed")),
        Fail<Getters>("Unknown_ReplacedGetterOnly", """{"replaced":{"a":1}}""", (UnknownKey, "replaced")),
        Ok<Widget>("RepeatedKey_Root_TakesTheLast", """{"size":1,"size":2}""", static w => w.Size == 2),
        Ok<Widget>("RepeatedKey_EscapedSpelling_TakesTheLast", """{"size":1,"\u0073ize":2}""", static w => w.Size == 2),
        Ok<Widget>(
            "RepeatedKey_Nested_TakesTheLast",
            """{"size":1,"output":{"kind":"file","path":"p","path":"q"}}""",
            static w => w.Output.Path == "q"),
        Ok<Widget>(
            "RepeatedKey_InUntypedValue_KeepsBoth",
            """{"size":1,"any":{"a":1,"a":2}}""",
            static w => w.Any!.Value.EnumerateObject().Select(static pair => pair.Value.GetInt32()).SequenceEqual([1, 2])),
        Fail<Widget>("RepeatedKey_FirstInvalid_IsChecked", """{"size":"x","size":1}""", (InvalidNumber, "size")),
        Fail<Widget>("RepeatedKey_LastInvalid_IsChecked", """{"size":1,"size":"x"}""", 11, (InvalidNumber, "size")),
        Fail<Widget>("RepeatedKey_BothInvalid_ReportsBothInOrder", """{"size":"x","size":true}""", (InvalidNumber, "size"), (TypeMismatch, "size")),
        Ok<Widget>(
            "RepeatedSection_TakesTheLastWhole",
            """{"size":1,"output":{"kind":"file","path":"p"},"output":{"kind":"console"}}""",
            static w => w.Output is { Kind: OutputKind.Console, Path: null }),
        Fail<Widget>(
            "RepeatedSection_FirstMissesARequiredMember_IsMissingRequired",
            """{"size":1,"output":{"kind":"file"},"output":{"kind":"console"}}""",
            (MissingRequired, "output.path")),
        Fail<Widget>(
            "RepeatedSection_NullThenSet_IsNullNotAllowed",
            """{"size":1,"output":null,"output":{"kind":"console"}}""",
            (NullNotAllowed, "output")),
        Fail<Widget>(
            "RepeatedDecider_LastRequiresTheMember",
            """{"size":1,"output":{"kind":"console","kind":"file"}}""",
            11,
            (MissingRequired, "output.path")),
        Ok<Getters>("GetterOnlyList_Twice_AddsBoth", """{"numbers":[2],"numbers":[3]}""", static g => g.Numbers.SequenceEqual([1, 2, 3])),
        Ok<Getters>("GetterOnlySection_Twice_FillsFromTheLast", """{"section":{"a":7},"section":{"a":8}}""", static g => g.Section.A == 8),
        Fail<Getters>("GetterOnlyList_TwiceFirstBad_IsAnInvalidNumber", """{"numbers":["x"],"numbers":[3]}""", (InvalidNumber, "numbers[0]")),
        Fail<Getters>(
            "GetterOnlySection_BadThenNull_ChecksBoth",
            """{"section":{"a":"x"},"section":null}""",
            (InvalidNumber, "section.a"),
            (NullNotAllowed, "section")),
        Fail<Widget>("Unknown_RepeatedKey_IsUnknownTwice", """{"size":1,"zz":1,"zz":2}""", (UnknownKey, "zz"), (UnknownKey, "zz")),
        Ok<Widget>("SchemaKey_Twice_Passes", """{"$schema":"a","$schema":"b","size":1}""", static w => w.Size == 1),
        Fail<Widget>("SchemaKey_Twice_FirstNotAString_IsATypeMismatch", """{"$schema":1,"$schema":"x","size":1}""", (TypeMismatch, "$schema")),
        Ok<Getters>("GetterOnlySection_Fills", """{"section":{"a":7}}""", static g => g.Section.A == 7),
        Ok<Getters>("GetterOnlyList_AddsAfterItsItems", """{"numbers":[2]}""", static g => g.Numbers.SequenceEqual([1, 2])),
        Ok<Getters>("GetterOnlyDictionary_Fills", """{"map":{"a":1}}""", static g => g.Map["a"] == 1),
        Ok<FilledGetters>("GetterOnlyDictionary_ReplacesAnEntryItStartsWith", """{"map":{"a":5}}""", static g => g.Map["a"] == 5 && g.Map["b"] == 2),
        Fail<Getters>("GetterOnlySection_Null", """{"section":null}""", (NullNotAllowed, "section")),
        Ok<Getters>("SettableList_ReplacesItsDefault", """{"preset":[9]}""", static g => g.Preset.SequenceEqual([9])),
        Ok<Point>("Struct_Root", """{"x":1,"y":2}""", static p => p.X == 1 && p.Y == 2),
        Ok<Rec>("Record_Root", """{"a":1,"b":"x"}""", static r => r is { A: 1, B: "x" }),
        Ok<Open>("Open_UnknownKeyIsKept", """{"a":1,"zz":2}""", static o => o.Rest["zz"].GetInt32() == 2),
        Ok<Skipping>("Skipping_UnknownKeyIsDropped", """{"a":1,"zz":2}""", static s => s.A == 1),
        Ok<Skipping>("Skipping_RepeatedUnknownKey_IsDropped", """{"zz":1,"zz":2,"a":1}""", static s => s.A == 1),
        Ok<Skipping>("Skipping_RepeatedKeyInADroppedValue_IsDropped", """{"zz":{"a":1,"a":2},"a":1}""", static s => s.A == 1),
        Fail<Widget>("Order_KeyErrorAfterAValueError", "{\"size\":\"x\",\n\"zz\":1}", (InvalidNumber, "size"), (UnknownKey, "zz")),
        Fail<Widget>(
            "Order_InAListItem",
            """{"size":1,"versions":[{"version":1,"zz":1}]}""",
            (TypeMismatch, "versions[0].version"),
            (UnknownKey, "versions[0].zz"),
            (MissingRequired, "versions[0]")),
        Ok<Untyped>(
            "Untyped_Values",
            """{"value":{"a":[1]},"element":"x","node":[true]}""",
            static u => u.Value is JsonElement && u.Element.GetString() == "x"),
        Ok<Untyped>("Untyped_Null", """{"value":null,"node":null}""", static u => u.Value is null),
        Fail<Untyped>("Untyped_NullIntoAnElement", """{"element":null}""", (NullNotAllowed, "element")),
        Fail<Nodes>("Untyped_NullItem", """{"items":[null]}""", (NullNotAllowed, "items[0]")),
        Fail<Nodes>("Converter_Null", """{"mode":null}""", (NullNotAllowed, "mode")),
        Ok<Nodes>(
            "Node_Object_TakesAnObject",
            """{"obj":{"a":1},"arr":[1],"val":"x"}""",
            static n => n.Obj!.Count == 1 && n.Arr!.Count == 1 && n.Val!.GetValue<string>() == "x"),
        Fail<Nodes>("Node_Object_Number", """{"obj":5}""", (TypeMismatch, "obj")),
        Fail<Nodes>("Node_Array_Object", """{"arr":{}}""", (TypeMismatch, "arr")),
        Fail<Nodes>("Node_Value_Array", """{"val":[]}""", (TypeMismatch, "val")),
        Ok<Tree>("RecursiveType_ThreeLevels", """{"child":{"child":{"name":"c"}}}""", static t => t.Child!.Child!.Name == "c"),
        Fail<Tree>("RecursiveType_ErrorDeepInside", """{"child":{"kids":[{},{"child":{"name":1}}]}}""", (TypeMismatch, "child.kids[1].child.name")),
        Ok<Widget>("Schema_Key_AtRoot", """{"$schema":"x","size":1}""", static w => w.Size == 1),
        Fail<Widget>("Schema_Key_NotAString", """{"$schema":1,"size":1}""", (TypeMismatch, "$schema")),
        Fail<Widget>("Schema_Key_Nested", """{"size":1,"output":{"$schema":"x"}}""", (UnknownKey, "output.$schema")),
        Fail<Widget>("Root_Null", "null", (NullNotAllowed, "")),
        Fail<Widget>("Root_Array", "[]", (TypeMismatch, "")),
        Fail<Widget>("Root_Scalar", "5", (TypeMismatch, "")),
        Ok<List<int>>("RootList_Type", "[1]", static l => l.SequenceEqual([1])),
        Ok<Point?>("RootNullableStruct_Null", "null", static p => p is null),
        Ok<Demands>("Required_Nullable_Null", """{"name":null,"count":1}""", static d => d.Name is null),
        Fail<Demands>("JsonRequired_Missing", """{"name":"a"}""", (MissingRequired, "count")),
        Fail<Demands>("Required_BothMissing_InDeclarationOrder", "{}", (MissingRequired, "name"), (MissingRequired, "count")),
        Fail<Rec>("CtorParameter_Null", """{"a":null}""", (NullNotAllowed, "a")),
        Ok<Shapes>("Renamed_Key", """{"renamed-key":1}""", static s => s.Renamed == 1),
        Fail<Shapes>("Renamed_OldKey", """{"renamed":1}""", (UnknownKey, "renamed")),
        Ok<Shapes>("Included_Field", """{"field":2}""", static s => s.Field == 2),
        Ok<Shapes>("PrivateSetter_Included", """{"hidden":3}""", static s => s.Hidden == 3),
        Ok<Shapes>("InitOnly", """{"init":4}""", static s => s.Init == 4),
        Ok<Shapes>("Struct_Member", """{"point":{"x":1,"y":2}}""", static s => s.Point is { X: 1, Y: 2 }),
        Fail<Shapes>("Struct_Member_Null", """{"point":null}""", (NullNotAllowed, "point")),
        Fail<Shapes>("Unknown_IgnoredMember", """{"ignored":1}""", (UnknownKey, "ignored")),
        Fail<Shapes>("Unknown_GetterOnlyScalar", """{"fixed":1}""", (UnknownKey, "fixed")),
        Fail<Shapes>("NestedTypeWithoutAnyMark_IsChecked", """{"plain":{"b":1}}""", (UnknownKey, "plain.b")),
        Fail<Shapes>("NestedTypeWithoutAnyMark_ValueChecked", """{"plain":{"a":"x"}}""", (InvalidNumber, "plain.a")),
        Fail<Widget>("Unknown_TwoInOneObject_BothReported", """{"size":1,"a":1,"b":2}""", (UnknownKey, "a"), (UnknownKey, "b")),
        Fail<Widget>("Section_NotAnObject", """{"size":1,"output":[]}""", (TypeMismatch, "output")),
        Ok<Open>("Open_RepeatedUnknownKey_KeepsTheLast", """{"zz":1,"zz":2}""", static o => o.Rest.Count == 1 && o.Rest["zz"].GetInt32() == 2),
        Fail<Untyped>(
            "Depth_SixtyFive",
            """{"value":""" + new string('[', 64) + new string(']', 64) + "}",
            2,
            (TooDeep, "value" + string.Concat(Enumerable.Repeat("[0]", 63)))),
    ];

    public static IEnumerable<OptionsCase> Collections
    => [
        Ok<Lists>("List_Items", """{"names":["a","b"]}""", static l => l.Names.SequenceEqual(["a", "b"])),
        Fail<Lists>("List_NotAnArray", """{"names":{}}""", (TypeMismatch, "names")),
        Fail<Lists>("List_ItemWrongType", """{"names":["a",1]}""", (TypeMismatch, "names[1]")),
        Fail<Lists>("List_NullItem_Reference", """{"names":["a",null]}""", (NullNotAllowed, "names[1]")),
        Ok<Lists>("List_NullItem_NullableValue", """{"maybe":[1,null]}""", static l => l.Maybe[1] is null),
        Fail<Lists>("NestedLists_ItemError", """{"grid":[[1],["x"]]}""", (InvalidNumber, "grid[1][0]")),
        Ok<Lists>("Array_Member", """{"array":[1,2]}""", static l => l.Array.SequenceEqual([1, 2])),
        Ok<Lists>("Set_RepeatedItem_TakenOnce", """{"set":[1,1]}""", static l => l.Set.Count == 1),
        Fail<Lists>("Set_ItemError_UsesTheDocumentIndex", """{"set":[1,1,"x"]}""", (InvalidNumber, "set[2]")),
        Ok<Lists>("Dictionary_NullValue", """{"counts":{"a":null}}""", static l => l.Counts["a"] is null),
        Ok<Lists>("InterfaceList_Settable", """{"interface":[1]}""", static l => l.Interface.SequenceEqual([1])),
        Fail<Keys>("Dictionary_KeyWithDot", """{"settings":{"a.b":1}}""", (TypeMismatch, "settings[\"a.b\"]")),
        Fail<Keys>("Dictionary_KeyWithColon", """{"settings":{"C:\\Games":1}}""", (TypeMismatch, "settings[\"C:\\\\Games\"]")),
        Fail<Keys>("Dictionary_KeyOfDigits", """{"settings":{"80":1}}""", (TypeMismatch, "settings[\"80\"]")),
        Ok<Keys>("Key_Int_Decimal", """{"ports":{"80":"http"}}""", static k => k.Ports[80] == "http"),
        Ok<Keys>("Key_Int_Hex", """{"ports":{"0x10":"x"}}""", static k => k.Ports[16] == "x"),
        Fail<Keys>("Key_Int_Bad", """{"ports":{"http":"x"}}""", (InvalidNumber, "ports.http")),
        Fail<Keys>("Key_Int_PastRange", """{"ports":{"4294967296":"x"}}""", 4, (OutOfRange, "ports[\"4294967296\"]")),
        Ok<Keys>("Key_Int_2Spellings_TakesTheLast", """{"ports":{"1":"a","0x1":"b"}}""", static k => k.Ports.Count == 1 && k.Ports[1] == "b"),
        Ok<Keys>("Key_ULong_Max", """{"big":{"18446744073709551615":"x"}}""", static k => k.Big[ulong.MaxValue] == "x"),
        Ok<Keys>("Key_Enum_Name", """{"levels":{"debug-game":1}}""", static k => k.Levels[Mode.DebugGame] == 1),
        Ok<Keys>("Key_Enum_Alias", """{"levels":{"info":1}}""", static k => k.Levels[Mode.Information] == 1),
        Ok<Keys>("Key_Enum_OtherCase", """{"levels":{"INFO":1}}""", static k => k.Levels[Mode.Information] == 1),
        Fail<Keys>("Key_Enum_Unknown", """{"levels":{"verbose":1}}""", 14, (UnknownChoice, "levels.verbose")),
        Ok<Keys>(
            "Key_Enum_NameAndAlias_TakesTheLast",
            """{"levels":{"information":1,"info":2}}""",
            static k => k.Levels.Count == 1 && k.Levels[Mode.Information] == 2),
        Ok<Keys>("Key_Int_SignAndZeros", """{"ports":{"+1":"a","007":"b"}}""", static k => k.Ports[1] == "a" && k.Ports[7] == "b"),
        Ok<Keys>("Key_Enum_Number", """{"levels":{"3":1}}""", static k => k.Levels[Mode.DebugGame] == 1),
        Ok<Keys>("Key_Flags_NamesJoinedByCommas", """{"targets":{"console, pipe":1}}""", static k => k.Targets[Sinks.Console | Sinks.Pipe] == 1),
        Ok<Keys>("Key_Double", """{"ratios":{"1.5":"a"}}""", static k => k.Ratios[1.5] == "a"),
        Ok<Keys>("Key_Double_2Spellings_TakesTheLast", """{"ratios":{"1":"a","1.0":"b"}}""", static k => k.Ratios.Count == 1 && k.Ratios[1] == "b"),
        Fail<Keys>("Key_Double_Bad", """{"ratios":{"x":"a"}}""", 12, (InvalidValue, "ratios.x")),
        Ok<Keys>(
            "Key_Guid",
            """{"ids":{"0f8fad5b-d9cb-469f-a165-70867728950e":"a"}}""",
            static k => k.Ids[Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e")] == "a"),
        Fail<Keys>("Key_Guid_Bad", """{"ids":{"x":"a"}}""", (InvalidValue, "ids.x")),
        Fail<Keys>("DictionaryOfLists_ItemError", """{"map":{"a":[1,2,"x"]}}""", (InvalidNumber, "map.a[2]")),
        Ok<Lists>("List_Empty", """{"names":[]}""", static l => l.Names.Count == 0),
        Fail<Lists>("List_String", """{"names":"a"}""", (TypeMismatch, "names")),
        Ok<Lists>("Dictionary_Entries", """{"counts":{"a":1,"b":2}}""", static l => l.Counts["a"] == 1 && l.Counts["b"] == 2),
        Fail<Lists>("Dictionary_NotAnObject", """{"counts":[]}""", (TypeMismatch, "counts")),
        Ok<Lists>("Dictionary_RepeatedKey_TakesTheLast", """{"counts":{"a":1,"a":2}}""", static l => l.Counts.Count == 1 && l.Counts["a"] == 2),
        Fail<Lists>("Dictionary_RepeatedKey_FirstInvalid_IsChecked", """{"counts":{"a":"x","a":2}}""", (InvalidNumber, "counts.a")),
        Ok<Lists>("RepeatedList_TakesTheLast", """{"names":["a"],"names":["b","c"]}""", static l => l.Names.SequenceEqual(["b", "c"])),
        Ok<Lists>(
            "RepeatedDictionaryMember_TakesTheLastWhole",
            """{"counts":{"a":1},"counts":{"b":2}}""",
            static l => l.Counts.Count == 1 && l.Counts["b"] == 2),
        Fail<Keys>("Dictionary_KeyWithBracket", """{"settings":{"a[0]":1}}""", (TypeMismatch, "settings[\"a[0]\"]")),
        Fail<Keys>("Dictionary_KeyWithQuote", """{"settings":{"a\"b":1}}""", (TypeMismatch, "settings[\"a\\\"b\"]")),
        Fail<Keys>("Key_Int_Fraction", """{"ports":{"1.5":"x"}}""", (InvalidNumber, "ports[\"1.5\"]")),
        Ok<Keys>("Key_Int_UpperHexPrefix", """{"ports":{"0X10":"x"}}""", static k => k.Ports[16] == "x"),
        Ok<Keys>("Key_Int_NegativeHex", """{"ports":{"-0x10":"x"}}""", static k => k.Ports[-16] == "x"),
        Fail<Keys>("Key_ULong_Negative", """{"big":{"-0x1":"x"}}""", (InvalidNumber, "big.-0x1")),
        Ok<Keys>("Key_ULong_UpperHexPrefix", """{"big":{"0X10":"x"}}""", static k => k.Big[16] == "x"),
        Fail<Keys>("Key_ULong_NegativeUpperHexPrefix", """{"big":{"-0X1":"x"}}""", (InvalidNumber, "big.-0X1")),
        Fail<Lists>("NestedLists_InnerNotAList", """{"grid":[[1],2]}""", (TypeMismatch, "grid[1]")),
    ];

    public static IEnumerable<OptionsCase> Nulls
    => [
        Ok<Nulls>("Null_ItemOfANullableStringList", """{"maybeNames":["a",null]}""", static n => n.MaybeNames[1] is null),
        Ok<Nulls>("Null_ItemOfANullableStringArray", """{"maybeArray":[null]}""", static n => n.MaybeArray[0] is null),
        Fail<Nulls>("Null_ItemOfAStringArray", """{"array":[null]}""", (NullNotAllowed, "array[0]")),
        Ok<Nulls>("Null_ValueOfANullableStringDictionary", """{"maybeLabels":{"a":null}}""", static n => n.MaybeLabels["a"] is null),
        Fail<Nulls>("Null_ValueOfAStringDictionary", """{"labels":{"a":null}}""", (NullNotAllowed, "labels.a")),
        Ok<Nulls>("Null_InnerItemOfNestedLists", """{"maybeGrid":[["a",null]]}""", static n => n.MaybeGrid[0][1] is null),
        Fail<Nulls>("Null_OuterItemOfNestedLists", """{"maybeGrid":[null]}""", (NullNotAllowed, "maybeGrid[0]")),
        Ok<Nulls>("Null_ItemOfAListInADictionary", """{"maybeGroups":{"a":[null]}}""", static n => n.MaybeGroups["a"][0] is null),
        Fail<Nulls>("Null_ListInADictionary", """{"maybeGroups":{"a":null}}""", (NullNotAllowed, "maybeGroups.a")),
        Ok<Nulls>("Null_ItemOfADerivedList_WithoutAnAnnotation", """{"loose":[null]}""", static n => n.Loose[0] is null),
        Ok<Nulls>("Null_NullableListMember", """{"names":null}""", static n => n.Names is null),
        Fail<Nulls>("Null_ItemOfANullableListMember", """{"names":[null]}""", (NullNotAllowed, "names[0]")),
        Fail<Nulls>(
            "Null_SameListTypeInTwoMembers_EachKeepsItsAnnotation",
            """{"maybeNames":[null],"names":[null]}""",
            (NullNotAllowed, "names[0]")),
        Ok<NullsRecord>("Null_ItemOfANullableListParameter", """{"names":[null]}""", static r => r.Names[0] is null),
        Ok<List<string>>("Null_ItemOfARootList_WithoutAnAnnotation", "[null]", static l => l[0] is null),
    ];

    public static IEnumerable<OptionsCase> Choices
    => [
        Ok<Choices>("Choice_Name", """{"level":"trace"}""", static c => c.Level == Mode.Trace),
        Ok<Choices>("Choice_KebabName", """{"level":"debug-game"}""", static c => c.Level == Mode.DebugGame),
        Ok<Choices>("Choice_Alias", """{"level":"info"}""", static c => c.Level == Mode.Information),
        Ok<Choices>("Choice_UpperCase", """{"level":"INFORMATION"}""", static c => c.Level == Mode.Information),
        Ok<Choices>("Choice_MixedCase", """{"level":"Debug-Game"}""", static c => c.Level == Mode.DebugGame),
        Ok<Choices>("Choice_AliasOtherCase", """{"level":"Info"}""", static c => c.Level == Mode.Information),
        Ok<Choices>("Choice_PascalName", """{"level":"DebugGame"}""", static c => c.Level == Mode.DebugGame),
        Ok<Choices>("Choice_NonAsciiLetter_Exact", """{"umlaut":"über"}""", static c => c.Umlaut == Umlaut.Uber),
        Fail<Choices>("Choice_NonAsciiLetter_OtherCase", """{"umlaut":"ÜBER"}""", 14, (UnknownChoice, "umlaut")),
        Fail<Choices>("Choice_Unknown", """{"level":"verbose"}""", 14, (UnknownChoice, "level")),
        Ok<Choices>("Choice_Number", """{"level":3}""", static c => c.Level == Mode.DebugGame),
        Ok<Choices>("Choice_NumericString", """{"level":"3"}""", static c => c.Level == Mode.DebugGame),
        Ok<Choices>("ChoiceNullable_Null", """{"levelNullable":null}""", static c => c.LevelNullable is null),
        Ok<Choices>("Choice_MemberNameAttribute", """{"server":"plain.one"}""", static c => c.Server == Server.Plain),
        Ok<Choices>("Choice_TwoCapitals", """{"server":"http-server"}""", static c => c.Server == Server.HTTPServer),
        Ok<Choices>("Choice_ByteBacked", """{"tiny":"high"}""", static c => c.Tiny == Tiny.High),
        Ok<Choices>("Flags_Array", """{"sinks":["console","pipe"]}""", static c => c.Sinks == (Sinks.Console | Sinks.Pipe)),
        Ok<Choices>("Flags_Empty", """{"sinks":[]}""", static c => c.Sinks == Sinks.None),
        Ok<Choices>("Flags_Repeated", """{"sinks":["file","file"]}""", static c => c.Sinks == Sinks.File),
        Ok<Choices>("Flags_NamedCombination", """{"sinks":["both"]}""", static c => c.Sinks == Sinks.Both),
        Ok<Choices>("Flags_ItemOtherCase", """{"sinks":["FILE"]}""", static c => c.Sinks == Sinks.File),
        Ok<Choices>("Flags_SingleString", """{"sinks":"file"}""", static c => c.Sinks == Sinks.File),
        Ok<Choices>("Flags_CommaString", """{"sinks":"file, pipe"}""", static c => c.Sinks == (Sinks.File | Sinks.Pipe)),
        Fail<Choices>("Flags_CommaString_UnknownName", """{"sinks":"file, disk"}""", 14, (UnknownChoice, "sinks")),
        Fail<Choices>("Flags_UnknownItem", """{"sinks":["file","disk"]}""", 14, (UnknownChoice, "sinks[1]")),
        Fail<Choices>("Flags_NullItem", """{"sinks":[null]}""", (TypeMismatch, "sinks[0]")),
        Ok<Choices>("Choice_WithOwnConverter", """{"owned":"SecondOwned"}""", static c => c.Owned == Owned.SecondOwned),
        Ok<Foreign>("ForeignAlias_Binds", """{"day":"mon"}""", static f => f.Day == DayOfWeek.Monday),
        Ok<Foreign>("ForeignAlias_NameStillBinds", """{"day":"tuesday"}""", static f => f.Day == DayOfWeek.Tuesday),
        Fail<Foreign>("ForeignAlias_NotOnTheUnmarkedOption", """{"plain":"mon"}""", 14, (UnknownChoice, "plain")),
        Ok<Foreign>("ForeignAlias_OnNullable", """{"maybe":"mon"}""", static f => f.Maybe == DayOfWeek.Monday),
        Ok<Foreign>(
            "ForeignAlias_OnListItems",
            """{"days":["mon","friday"]}""",
            static f => f.Days.SequenceEqual([DayOfWeek.Monday, DayOfWeek.Friday])),
        Ok<Foreign>("ForeignAlias_OnDictionaryKey", """{"byDay":{"mon":1}}""", static f => f.ByDay[DayOfWeek.Monday] == 1),
        Ok<ForeignRecord>("ForeignAlias_OnARecordParameter", """{"day":"mon"}""", static f => f.Day == DayOfWeek.Monday),
        Ok<Foreign>("ForeignAlias_AddsToTheEnumsOwn", """{"mixed":"dbg"}""", static f => f.Mixed == Mode.Debug),
        Ok<Foreign>("ForeignAlias_EnumsOwnStillBinds", """{"mixed":"info"}""", static f => f.Mixed == Mode.Information),
        Fail<Foreign>("ForeignAlias_UnknownOnListItem", """{"days":["mon","tue"]}""", 14, (UnknownChoice, "days[1]")),
        Fail<Foreign>("ForeignAlias_UnknownDictionaryKey", """{"byDay":{"tue":1}}""", 14, (UnknownChoice, "byDay.tue")),
        Fail<Choices>("Choice_Empty", """{"level":""}""", 14, (UnknownChoice, "level")),
        Ok<Choices>("Choice_Padded", """{"level":" trace"}""", static c => c.Level == Mode.Trace),
        Ok<Choices>("Choice_PaddedWithATab", """{"level":"\ttrace"}""", static c => c.Level == Mode.Trace),
        Fail<Choices>("Choice_Array", """{"level":["trace"]}""", (TypeMismatch, "level")),
        Ok<Choices>("Flags_Number", """{"sinks":3}""", static c => c.Sinks == Sinks.Both),
        Fail<Choices>("Flags_Boolean", """{"sinks":true}""", (TypeMismatch, "sinks")),
        Ok<Choices>("Flags_NumberItem", """{"sinks":[1]}""", static c => c.Sinks == Sinks.Console),
        Fail<Choices>("Choice_NumberPastTheUnderlyingType", """{"tiny":256}""", (OutOfRange, "tiny")),
        Ok<Choices>("Choice_ByteBacked_OtherCase", """{"tiny":"LOW"}""", static c => c.Tiny == Tiny.Low),
        Fail<Choices>("Choice_WithOwnConverter_Bad", """{"owned":"third"}""", 6, (InvalidValue, "owned")),
    ];

    public static IEnumerable<OptionsCase> ColonKeys
    => [
        Ok<Widget>(
            "Colon_OneLevel",
            """{"size":1,"output:kind":"file","output:path":"p"}""",
            static w => w.Output is { Kind: OutputKind.File, Path: "p" }),
        Ok<Tree>("Colon_TwoLevels", """{"child:name":"a"}""", static t => t.Child!.Name == "a"),
        Ok<Widget>("Colon_InAListItem", """{"size":1,"versions":[{"version":"1","memorySize":2}]}""", static w => w.Versions[0].MemorySize == 2),
        Ok<Keys>("Colon_IntoDictionary_RestIsTheKey", """{"settings:C:\\Games":"x"}""", static k => k.Settings["C:\\Games"] == "x"),
        Ok<Keys>("Colon_DictionaryKeyStaysWhole", """{"settings":{"a:b":"x"}}""", static k => k.Settings["a:b"] == "x"),
        Fail<Widget>("Colon_SectionBothWays_SpelledFirst", """{"size":1,"output":{},"output:kind":"file"}""", (ColonKeyConflict, "output")),
        Fail<Widget>("Colon_SectionBothWays_ColonFirst", """{"size":1,"output:kind":"file","output":{}}""", (ColonKeyConflict, "output")),
        Fail<Widget>("Colon_SectionNullAndColon", """{"size":1,"output":null,"output:kind":"file"}""", (ColonKeyConflict, "output")),
        Ok<Widget>("Colon_LeafTwice_TakesTheLast", """{"size":1,"output:path":"p","output:path":"q"}""", static w => w.Output.Path == "q"),
        Fail<Widget>("Colon_ThroughScalar", """{"size:x":1,"size":1}""", (InvalidColonKey, "[\"size:x\"]")),
        Fail<Widget>("Colon_ThroughList", """{"size":1,"versions:0":1}""", (InvalidColonKey, "[\"versions:0\"]")),
        Fail<Widget>("Colon_ThroughUntyped", """{"size":1,"any:a":1}""", (InvalidColonKey, "[\"any:a\"]")),
        Fail<Widget>("Colon_EmptyName_Start", """{"size":1,":a":1}""", (InvalidColonKey, "[\":a\"]")),
        Fail<Widget>("Colon_EmptyName_End", """{"size":1,"output:":1}""", (InvalidColonKey, "[\"output:\"]")),
        Fail<Widget>("Colon_EmptyName_Middle", """{"size":1,"output::kind":1}""", (InvalidColonKey, "[\"output::kind\"]")),
        Fail<Widget>("Colon_UnknownFirstName", """{"size":1,"outptu:kind":"file"}""", (UnknownKey, "outptu")),
        Fail<Widget>("Colon_UnknownLastName", """{"size":1,"output:knd":"file"}""", (UnknownKey, "output.knd")),
        Fail<Widget>("Colon_WrongCase", """{"size":1,"Output:kind":"file"}""", (UnknownKey, "Output")),
        Ok<Open>("Colon_InOpenObject_UnknownStaysWhole", """{"zz:yy":1}""", static o => o.Rest.ContainsKey("zz:yy")),
        Ok<Open>(
            "Colon_InOpenObject_UnknownWithEmptyNameStaysWhole",
            """{"zz::a":1,":":2}""",
            static o => o.Rest.ContainsKey("zz::a") && o.Rest.ContainsKey(":")),
        Fail<Open>("Colon_InOpenObject_UnknownInAClosedSection", """{"inner:zz":1}""", (UnknownKey, "inner.zz")),
        Fail<Open>("Colon_InOpenObject_EmptyNameAfterAMember", """{"inner::a":1}""", (InvalidColonKey, "[\"inner::a\"]")),
        Fail<Open>("Colon_InOpenObject_IntoAScalar", """{"a:x":1}""", (InvalidColonKey, "[\"a:x\"]")),
        Fail<Widget>("Colon_UnknownFirstNameWithEmptyName", """{"size":1,"zz::a":1}""", (UnknownKey, "zz")),
        Ok<Keys>(
            "Colon_IntoDictionary_RestWithEmptyNames",
            """{"settings:a::b":"x","settings:::1":"y","settings:a:":"z"}""",
            static k => k.Settings["a::b"] == "x" && k.Settings["::1"] == "y" && k.Settings["a:"] == "z"),
        Fail<Keys>("Colon_IntoDictionary_EmptyRest", """{"settings:":"x"}""", (InvalidColonKey, "[\"settings:\"]")),
        Fail<Widget>("Colon_SectionMissingItsRequired", """{"size":1,"output:kind":"file"}""", (MissingRequired, "output.path")),
        Ok<Tree>("RecursiveType_ColonOnce", """{"child:name":"a","name":"r"}""", static t => t.Child!.Name == "a"),
        Fail<Tree>("RecursiveType_ColonReenters", """{"child:child:name":"a"}""", (InvalidColonKey, "[\"child:child:name\"]")),
        Fail<Widget>("Colon_ValueError_PathIsExpanded", """{"size":1,"output:kind":"disk"}""", 14, (UnknownChoice, "output.kind")),
        Ok<Tree>("Colon_InsideASection", """{"child":{"child:name":"a"}}""", static t => t.Child!.Child!.Name == "a"),
        Ok<Nest>("Colon_InADictionaryValue", """{"map":{"a":{"output:kind":"file","output:path":"p"}}}""", static n => n.Map["a"].Output.Path == "p"),
        Ok<Nest>(
            "Colon_InAListItemSection",
            """{"items":[{"output:kind":"file","output:path":"p"}]}""",
            static n => n.Items[0].Output.Kind == OutputKind.File),
        Ok<Nest>("Colon_TwoLevelsOfSections", """{"holder:output:kind":"file","holder:output:path":"p"}""", static n => n.Holder.Output.Path == "p"),
        Fail<Nest>("Colon_TwoLevels_ConflictInside", """{"holder:output:kind":"file","holder:output":{}}""", (ColonKeyConflict, "holder.output")),
        Fail<Leaves>("Colon_ThroughConverterMember", """{"converted:x":1}""", (InvalidColonKey, "[\"converted:x\"]")),
        Fail<Leaves>("Colon_ThroughLeaf", """{"when:x":1}""", (InvalidColonKey, "[\"when:x\"]")),
        Ok<Open>("Colon_InOpenObject_KnownExpands", """{"inner:a":1}""", static o => o.Inner.A == 1 && o.Rest.Count == 0),
        Ok<NeedsSection>("Colon_RequiredSectionSet", """{"output:kind":"console"}""", static n => n.Output.Kind == OutputKind.Console),
        Fail<NeedsSection>("Colon_RequiredSectionMissing", "{}", (MissingRequired, "output")),
        Fail<Nest>("Colon_SectionOfAnyOfMissingItsRequired", """{"holder:entry:memorySize":1}""", (MissingRequired, "holder.entry.version")),
        Fail<Nest>("Colon_AnyOfThroughColons", """{"holder:entry:version":"1"}""", (MissingRequired, "holder.entry")),
        Ok<Nest>(
            "Colon_AnyOfThroughColons_Set",
            """{"holder:entry:version":"1","holder:entry:memorySize":2}""",
            static n => n.Holder.Entry!.MemorySize == 2),
        Ok<Keys>("Colon_IntoDictionary_KeyTwice_TakesTheLast", """{"settings:a":"x","settings:a":"y"}""", static k => k.Settings["a"] == "y"),
        Fail<Keys>("Colon_IntoDictionary_IntKeyChecked", """{"ports:http":"x"}""", (InvalidNumber, "ports.http")),
        Fail<Tree>(
            "Colon_SeventySegments",
            "{\"" + string.Join(":", Enumerable.Repeat("child", 70)) + "\":1}",
            (InvalidColonKey, "[\"" + string.Join(":", Enumerable.Repeat("child", 70)) + "\"]")),
    ];

    public static IEnumerable<OptionsCase> Rules
    => [
        Ok<Ruled>("Pattern_Match", """{"title":"t","hash":"0af"}""", static r => r.Hash == "0af"),
        Fail<Ruled>("Pattern_Mismatch", """{"title":"t","hash":"xyz"}""", (PatternMismatch, "hash")),
        Fail<Ruled>("Pattern_TrailingLineBreak", """{"title":"t","hash":"0af\n"}""", 7, (PatternMismatch, "hash")),
        Fail<Ruled>("Pattern_OnListItems", """{"title":"t","hashes":["0a","x"]}""", (PatternMismatch, "hashes[1]")),
        Ok<Ruled>("Pattern_Null", """{"title":"t","hash":null}""", static r => r.Hash is null),
        Ok<Ruled>("Range_Inside", """{"title":"t","size":5}""", static r => r.Size == 5),
        Ok<Ruled>("Range_AtBounds", """{"title":"t","size":10}""", static r => r.Size == 10),
        Fail<Ruled>("Range_Below", """{"title":"t","size":0}""", (OutOfRange, "size")),
        Fail<Ruled>("Range_Hex", """{"title":"t","size":"0x0"}""", 3, (OutOfRange, "size")),
        Fail<Ruled>("Range_OnDouble", """{"title":"t","ratio":2.6}""", (OutOfRange, "ratio")),
        Ok<Ruled>("StringLength_Inside", """{"title":"t","name":"ab"}""", static r => r.Name == "ab"),
        Fail<Ruled>("StringLength_TooLong", """{"title":"t","name":"abcde"}""", (InvalidLength, "name")),
        Fail<Ruled>("StringLength_TooShort", """{"title":"t","name":""}""", (InvalidLength, "name")),
        Ok<Ruled>("StringLength_CountsCodePoints", """{"title":"t","name":"😀😀😀😀"}""", static r => r.Name!.Length == 8),
        Fail<Ruled>("MinLength_List", """{"title":"t","items":[]}""", (InvalidLength, "items")),
        Fail<Ruled>("MaxLength_List", """{"title":"t","items":[1,2,3,4]}""", (InvalidLength, "items")),
        Fail<Ruled>("Required_Missing", "{}", (MissingRequired, "title")),
        Fail<Ruled>("Required_Null", """{"title":null}""", (MissingRequired, "title")),
        Fail<Ruled>("Required_EmptyString", """{"title":""}""", (MissingRequired, "title")),
        Fail<Ruled>("Required_SpacesOnly", """{"title":" \t"}""", (MissingRequired, "title")),
        Fail<Ruled>("RepeatedKey_RequiredNullThenText_IsMissingRequired", """{"title":null,"title":"x"}""", (MissingRequired, "title")),
        Ok<Ruled>("Required_NonBreakingSpace", """{"title":"\u00a0"}""", static r => r.Title == "\u00a0"),
        Fail<Widget>("RequiredWhen_Fires", """{"size":1,"output":{"kind":"file"}}""", (MissingRequired, "output.path")),
        Ok<Widget>("RequiredWhen_OtherValue", """{"size":1,"output":{"kind":"console"}}""", static w => w.Output.Path is null),
        Fail<Widget>("RequiredWhen_DeciderOtherCase_Fires", """{"size":1,"output":{"kind":"FILE"}}""", 14, (MissingRequired, "output.path")),
        Ok<Widget>("RequiredWhen_DeciderMissing_DefaultDoesNot", """{"size":1,"output":{}}""", static w => w.Output.Kind == OutputKind.Console),
        Fail<Widget>("RequiredWhen_TargetNull", """{"size":1,"output":{"kind":"file","path":null}}""", (MissingRequired, "output.path")),
        Ok<Widget>("AnyOf_OneSet", """{"size":1,"versions":[{"version":"1","memorySize":4}]}""", static w => w.Versions.Count == 1),
        Fail<Widget>("AnyOf_NoneSet", """{"size":1,"versions":[{"version":"1"}]}""", (MissingRequired, "versions[0]")),
        Fail<Widget>(
            "AnyOf_OnlyNulls",
            """{"size":1,"versions":[{"version":"1","hash":null,"memorySize":null}]}""",
            (MissingRequired, "versions[0]")),
        Fail<Widget>("AnyOf_InDictionaryValue", """{"size":1,"named":{"a":{"version":"1"}}}""", (MissingRequired, "named.a")),
        Ok<Ruled>("Custom_Valid", """{"title":"t","even":2}""", static r => r.Even == 2),
        Fail<Ruled>("Custom_Invalid", """{"title":"t","even":3}""", 6, (InvalidValue, "even")),
        Fail<Ruled>("Custom_NotRunOnABadValue", """{"title":"t","even":"x"}""", (InvalidNumber, "even")),
        Ok<Ruled>("Custom_NotRunOnNull", """{"title":"t","even":null}""", static r => r.Even is null),
        Ok<Refused>("Custom_EveryShape_NotRunWhenAbsent", "{}", static r => r.Map is null),
        Fail<Refused>("Custom_OnADictionary", """{"map":{"a":1}}""", 6, (InvalidValue, "map")),
        Fail<Refused>("Custom_OnASection", """{"inner":{"a":1}}""", 6, (InvalidValue, "inner")),
        Fail<Refused>("Custom_OnASectionThroughColonKeys", """{"inner:a":1}""", 6, (InvalidValue, "inner")),
        Fail<Refused>("Custom_OnAStruct", """{"point":{"x":1}}""", 6, (InvalidValue, "point")),
        Fail<Refused>("Custom_OnAList", """{"list":[1]}""", 6, (InvalidValue, "list")),
        Fail<Refused>("Custom_NotRunOnABadSection", """{"inner":{"a":"x"}}""", (InvalidNumber, "inner.a")),
        Ok<Bounded>("Pattern_MustCoverTheValue", """{"alternation":"ab"}""", static b => b.Alternation == "ab"),
        Ok<Bounded>("Pattern_AsciiDigits", """{"digits":"042"}""", static b => b.Digits == "042"),
        Fail<Bounded>("Pattern_NonAsciiDigit", """{"digits":"١٢"}""", (PatternMismatch, "digits")),
        Fail<Bounded>("Pattern_CustomErrorMessage", """{"lower":"ABC"}""", (PatternMismatch, "lower")),
        Fail<Bounded>("Pattern_Timeout_IsItsOwnKind", """{"slow":"xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx"}""", 7, (PatternTimeout, "slow")),
        Fail<Ruled>("Range_Above", """{"title":"t","size":11}""", (OutOfRange, "size")),
        Fail<Bounded>("Range_OnULongMax", """{"wide":18446744073709551615}""", (OutOfRange, "wide")),
        Ok<Bounded>("Range_OnULong_Inside", """{"wide":"0xA"}""", static b => b.Wide == 10),
        Fail<Bounded>("Range_OnNInt", """{"nativeSize":0}""", (OutOfRange, "nativeSize")),
        Ok<Bounded>("Range_OnDecimal_Inside", """{"money":1.5}""", static b => b.Money == 1.5m),
        Fail<Bounded>("Range_OnDecimal_Above", """{"money":1.51}""", (OutOfRange, "money")),
        Fail<Bounded>("Range_OnDecimal_PastItsPrecisionBelowTheBound", """{"money":0.49999999999999999999999999999}""", (OutOfRange, "money")),
        Ok<Bounds>("Range_DoubleBoundsOnDecimal_TakeTheirOwnText", """{"money":0.1}""", static b => b.Money == 0.1m),
        Ok<Bounds>("Range_DoubleBoundsOnDecimal_AtTheMaximum", """{"money":0.3}""", static b => b.Money == 0.3m),
        Fail<Bounds>("Range_DoubleBoundsOnDecimal_JustAbove", """{"money":0.30000000000000001}""", (OutOfRange, "money")),
        Fail<Bounds>("Range_Double_JustBelowRoundingUp", """{"ratio":1.4999999999999999}""", (OutOfRange, "ratio")),
        Ok<Bounds>("Range_InfiniteMinimum_IsOpen", """{"atMost":-1e300}""", static b => b.AtMost == -1e300),
        Fail<Bounds>("Range_InfiniteMinimum_KeepsTheMaximum", """{"atMost":6}""", (OutOfRange, "atMost")),
        Ok<Bounds>("Range_UpToDoubleMax", """{"notNegative":1.7976931348623157E+308}""", static b => b.NotNegative == double.MaxValue),
        Fail<Bounds>("Range_UpToDoubleMax_Negative", """{"notNegative":-1}""", (OutOfRange, "notNegative")),
        Ok<Bounds>("Default_DoubleMax", """{"largest":1}""", static b => b.Largest == 1),
        Fail<Bounded>("Range_OnListItems", """{"sizes":[1,11,0]}""", (OutOfRange, "sizes[1]"), (OutOfRange, "sizes[2]")),
        Fail<Bounded>("MinLength_String", """{"code":"a"}""", (InvalidLength, "code")),
        Fail<Bounded>("MaxLength_String", """{"code":"abcd"}""", (InvalidLength, "code")),
        Ok<Bounded>("MinLength_String_Inside", """{"code":"abc"}""", static b => b.Code == "abc"),
        Fail<Bounded>("MinLength_Dictionary", """{"tags":{}}""", (InvalidLength, "tags")),
        Fail<Bounded>("MinLength_Set", """{"ids":[]}""", (InvalidLength, "ids")),
        Ok<Bounded>("MinLength_Dictionary_ThroughColonKeys", """{"tags:a":1}""", static b => b.Tags!["a"] == 1),
        Ok<Lenient>("Required_AllowEmptyStrings", """{"note":""}""", static l => l.Note!.Length == 0),
        Fail<Lenient>("Required_AllowEmptyStrings_Missing", "{}", (MissingRequired, "note")),
        Fail<Deciders>("RequiredWhen_Alias", """{"mode":"info"}""", (MissingRequired, "a")),
        Ok<Deciders>("RequiredWhen_Alias_Set", """{"mode":"info","a":"x"}""", static d => d.A == "x"),
        Fail<Deciders>("RequiredWhen_BoolDecider", """{"flag":true}""", (MissingRequired, "b")),
        Ok<Deciders>("RequiredWhen_BoolDecider_False", """{"flag":false}""", static d => !d.Flag),
        Fail<Deciders>("RequiredWhen_StringDecider", """{"kind":"x"}""", (MissingRequired, "c")),
        Ok<Deciders>("RequiredWhen_StringDecider_OtherCase", """{"kind":"X"}""", static d => d.Kind == "X"),
        Ok<Deciders>("RequiredWhen_DeciderNull", """{"kind":null}""", static d => d.Kind is null),
        Fail<DefaultDecider>("RequiredWhen_DeciderMissing_DefaultFires", "{}", (MissingRequired, "path")),
        Ok<DefaultDecider>("RequiredWhen_DeciderSet_OtherValue", """{"kind":"console"}""", static d => d.Path is null),
        Fail<Nest>("RequiredWhen_InListItem", """{"items":[{},{"output":{"kind":"file"}}]}""", (MissingRequired, "items[1].output.path")),
        Ok<Either>("AnyOf_ValueTypeMembers", """{"a":0}""", static e => e.A == 0),
        Fail<Either>("AnyOf_ValueTypeMembers_NoneSet", "{}", (MissingRequired, "")),
        Fail<RangedRecord>("ParameterAttribute_OnARecord", """{"size":0}""", (OutOfRange, "size")),
        Fail<DerivedRuled>("InheritedAttribute_OnAnOverride", """{"size":0}""", (OutOfRange, "size")),
    ];

    private static IEnumerable<OptionsCase> Widths()
    {
        (string Key, string Min, string Max, string BelowMin, string AboveMax)[] widths =
        [
            ("i8", "-128", "127", "-129", "128"),
            ("u8", "0", "255", "-1", "256"),
            ("i16", "-32768", "32767", "-32769", "32768"),
            ("u16", "0", "65535", "-1", "65536"),
            ("i32", "-2147483648", "2147483647", "-2147483649", "2147483648"),
            ("u32", "0", "4294967295", "-1", "4294967296"),
            ("i64", "-9223372036854775808", "9223372036854775807", "-9223372036854775809", "9223372036854775808"),
            ("u64", "0", "18446744073709551615", "-1", "18446744073709551616"),
        ];

        foreach (var (key, min, max, belowMin, aboveMax) in widths)
        {
            yield return Ok<Scalars>($"Width_{key}_Min", $$"""{"{{key}}":{{min}}}""", _ => true);
            yield return Ok<Scalars>($"Width_{key}_Max", $$"""{"{{key}}":{{max}}}""", _ => true);
            yield return Fail<Scalars>($"Width_{key}_BelowMin", $$"""{"{{key}}":{{belowMin}}}""", (OutOfRange, key));
            yield return Fail<Scalars>($"Width_{key}_AboveMax", $$"""{"{{key}}":{{aboveMax}}}""", (OutOfRange, key));
            yield return Fail<Scalars>($"Int_Wrong_String_{key}", $$"""{"{{key}}":"x"}""", (InvalidNumber, key));
            yield return Fail<Scalars>($"Int_Wrong_Bool_{key}", $$"""{"{{key}}":false}""", (TypeMismatch, key));
            yield return Fail<Scalars>($"Int_Wrong_Array_{key}", $$"""{"{{key}}":[]}""", (TypeMismatch, key));
            yield return Fail<Scalars>($"Int_Wrong_Object_{key}", $$$"""{"{{{key}}}":{}}""", (TypeMismatch, key));
        }
    }

    private static OptionsCase Ok<T>(string name, string json, Func<T, bool> check)
    {
        return new(name, typeof(T), json, new ExpectOk(value => check((T)value!)));
    }

    private static OptionsCase Fail<T>(string name, string json, params (OptionsErrorKind Kind, string Path)[] errors)
    {
        return new(name, typeof(T), json, new ExpectFail(errors));
    }

    private static OptionsCase Fail<T>(string name, string json, int schemaAccepts, params (OptionsErrorKind Kind, string Path)[] errors)
    {
        return new(name, typeof(T), json, new ExpectFail(errors, schemaAccepts));
    }
}
