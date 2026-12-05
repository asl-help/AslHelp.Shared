using Microsoft.CodeAnalysis;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;

namespace AslHelp.Options.Analyzers;

/// <summary>
///     The kind of contract that the reader builds for a type, as far as the declarations show it.
/// </summary>
internal enum ShapeKind
{
    /// <summary>
    ///     A type whose contract depends on more than its declarations, such as a type parameter.
    /// </summary>
    Unknown,

    /// <summary>
    ///     A whole number of 1 of the 8 integer types, <see cref="nint"/> or <see cref="nuint"/>.
    /// </summary>
    Integer,

    /// <summary>
    ///     A <see cref="float"/> or a <see cref="double"/>.
    /// </summary>
    Float,

    /// <summary>
    ///     A <see cref="decimal"/>.
    /// </summary>
    Decimal,

    /// <summary>
    ///     A <see cref="string"/>.
    /// </summary>
    String,

    /// <summary>
    ///     A <see cref="bool"/>.
    /// </summary>
    Bool,

    /// <summary>
    ///     An enum without a converter.
    /// </summary>
    Choice,

    /// <summary>
    ///     A type that System.Text.Json reads as a JSON array.
    /// </summary>
    List,

    /// <summary>
    ///     A type that System.Text.Json reads as a JSON object of keys and values.
    /// </summary>
    Dictionary,

    /// <summary>
    ///     A value of any JSON kind, such as an <see cref="object"/> or a <c>JsonNode</c>.
    /// </summary>
    Any,

    /// <summary>
    ///     A type that System.Text.Json reads as 1 value with a form of its own, such as a <see cref="Guid"/>.
    /// </summary>
    Leaf,

    /// <summary>
    ///     A type that a <c>[JsonConverter]</c> on the type or on the member reads as 1 value.
    /// </summary>
    ConvertedLeaf,

    /// <summary>
    ///     A section, or a type the reader doesn't read, such as an interface.
    /// </summary>
    Object,

    /// <summary>
    ///     A type that the reader doesn't read, such as a <c>DateOnly</c> or a multi-dimensional array.
    /// </summary>
    Unsupported,
}

/// <summary>
///     A list or dictionary that a type reaches through its items and values.
/// </summary>
/// <param name="Type">The list or dictionary.</param>
/// <param name="Kind"><see cref="ShapeKind.List"/> or <see cref="ShapeKind.Dictionary"/>.</param>
/// <param name="Key">The key type of a dictionary, or <see langword="null"/>.</param>
/// <param name="IsRecursive">Whether the collection reaches itself again through its items and values.</param>
internal readonly record struct ItemLevel(
    ITypeSymbol Type,
    ShapeKind Kind,
    ITypeSymbol? Key,
    bool IsRecursive);

/// <summary>
///     The lists and dictionaries that a type reaches through its items and values, and the type they end at.
/// </summary>
/// <param name="Levels">The type and its items and values while they're lists or dictionaries, each type once.</param>
/// <param name="End">
///     The first type that isn't a list or dictionary, or <see langword="null"/> when the items don't end at one.
/// </param>
/// <param name="EndKind">
///     The kind of <paramref name="End"/>, the kind of the collection that reaches itself, or
///     <see cref="ShapeKind.Unknown"/> when the declarations don't show the item type.
/// </param>
internal sealed record ItemPath(
    ImmutableArray<ItemLevel> Levels,
    ITypeSymbol? End,
    ShapeKind EndKind);

/// <summary>
///     Finds the kind of contract that <c>ContractBuilder.Build</c> of the reader creates for a type, from its symbol.
/// </summary>
internal static class TypeShape
{
    // Ends a path that nests deeper than any options type, such as one of class N<T> : List<N<N<T>>>, whose item types
    // never repeat.
    private const int MaxDepth = 64;

    // Writes a type as C# spells it without its namespace, such as List<int> or int?, as the messages of the reader do.
    private static readonly SymbolDisplayFormat _displayFormat = new(
        genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters,
        miscellaneousOptions: SymbolDisplayMiscellaneousOptions.UseSpecialTypes);

    /// <summary>
    ///     Returns the name of a type as the messages write it.
    /// </summary>
    public static string Display(ITypeSymbol type)
    {
        return type.ToDisplayString(_displayFormat);
    }

    /// <summary>
    ///     Writes the value of an attribute argument as the messages of the reader write it, such as the member name of
    ///     an enum value.
    /// </summary>
    public static string DisplayValue(TypedConstant value)
    {
        if (value.IsNull)
        {
            return "null";
        }

        // An array that doesn't convert to object[] is passed as 1 value, which the reader writes as its type.
        if (value.Kind == TypedConstantKind.Array)
        {
            return Display(value.Type!);
        }

        if (value.Type is INamedTypeSymbol { TypeKind: TypeKind.Enum } enumType)
        {
            foreach (var member in enumType.GetMembers())
            {
                if (member is IFieldSymbol { IsConst: true } field && Equals(field.ConstantValue, value.Value))
                {
                    return field.Name;
                }
            }
        }

        return Convert.ToString(value.Value, CultureInfo.InvariantCulture) ?? "";
    }

    /// <summary>
    ///     Returns the lists and dictionaries that a type reaches through the items of each list and the values of each
    ///     dictionary, as the reader builds their contracts.
    /// </summary>
    /// <remarks>
    ///     The end kind is the kind of the innermost type, whose values <c>[Range]</c>, <c>[StringLength]</c> and
    ///     <c>[RegularExpression]</c> check, as <c>MemberRules.Innermost</c> of the reader finds it. A collection that
    ///     reaches itself doesn't have such values, so the end kind is the kind of that collection, which a rule doesn't fit.
    /// </remarks>
    public static ItemPath FollowItems(
        ITypeSymbol type,
        KnownSymbols symbols)
    {
        var levels = ImmutableArray.CreateBuilder<ItemLevel>();

        while (levels.Count < MaxDepth)
        {
            var kind = KindOf(type, symbols);

            if (kind is not (ShapeKind.List or ShapeKind.Dictionary))
            {
                return new(levels.ToImmutable(), type, kind);
            }

            for (int i = 0; i < levels.Count; i++)
            {
                if (SymbolEqualityComparer.Default.Equals(levels[i].Type, type))
                {
                    // Marks the repeated collection and the collections after it, which each reach themselves again.
                    for (int j = i; j < levels.Count; j++)
                    {
                        levels[j] = levels[j] with { IsRecursive = true };
                    }

                    return new(levels.ToImmutable(), null, kind);
                }
            }

            bool hasElements = TryGetElements(type, kind, symbols, out var key, out var element);
            levels.Add(new(type, kind, key, IsRecursive: false));

            if (!hasElements)
            {
                break;
            }

            type = Unwrap(element);
        }

        return new(levels.ToImmutable(), null, ShapeKind.Unknown);
    }

    /// <summary>
    ///     Returns whether a <c>[JsonConverter]</c> on the type or on a base class reads it as 1 value.
    /// </summary>
    /// <remarks>
    ///     A base class counts, because <c>JsonConverterAttribute</c> is inherited and the reader finds it with
    ///     <c>Type.GetCustomAttribute</c>.
    /// </remarks>
    public static bool IsConverted(
        ITypeSymbol type,
        KnownSymbols symbols)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            if (symbols.HasConverter(current))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     Returns the kind of contract of a type that isn't <see cref="Nullable{T}"/>, in the order the reader
    ///     tries them.
    /// </summary>
    public static ShapeKind KindOf(
        ITypeSymbol type,
        KnownSymbols symbols)
    {
        // Only a read shows the type argument of a type parameter, so its constraints don't count.
        if (type is ITypeParameterSymbol)
        {
            return ShapeKind.Unknown;
        }

        if (IsConverted(type, symbols))
        {
            return ShapeKind.ConvertedLeaf;
        }

        switch (type.SpecialType)
        {
            case SpecialType.System_SByte or SpecialType.System_Byte or SpecialType.System_Int16 or SpecialType.System_UInt16
                or SpecialType.System_Int32 or SpecialType.System_UInt32 or SpecialType.System_Int64 or SpecialType.System_UInt64
                or SpecialType.System_IntPtr or SpecialType.System_UIntPtr:
            {
                return ShapeKind.Integer;
            }
            case SpecialType.System_Single or SpecialType.System_Double:
            {
                return ShapeKind.Float;
            }
            case SpecialType.System_Decimal:
            {
                return ShapeKind.Decimal;
            }
            case SpecialType.System_Boolean:
            {
                return ShapeKind.Bool;
            }
            case SpecialType.System_String:
            {
                return ShapeKind.String;
            }
            case SpecialType.System_Object:
            {
                return ShapeKind.Any;
            }
            case SpecialType.System_Char or SpecialType.System_DateTime:
            {
                return ShapeKind.Leaf;
            }
            case SpecialType.System_Nullable_T:
            {
                return ShapeKind.Unknown;
            }
        }

        if (type.TypeKind == TypeKind.Enum)
        {
            return ShapeKind.Choice;
        }

        if (KnownSymbols.IsType(type, symbols.JsonElement) || KnownSymbols.IsOrDerives(type, symbols.JsonNode))
        {
            return ShapeKind.Any;
        }

        if (IsLeafForm(type, symbols))
        {
            return ShapeKind.Leaf;
        }

        if (IsUnsupported(type, symbols))
        {
            return ShapeKind.Unsupported;
        }

        // System.Text.Json reads a Memory<byte> as base64 text, which the reader doesn't have a leaf form for.
        if (MemoryItem(type, symbols) is { } memoryItem)
        {
            return memoryItem.SpecialType == SpecialType.System_Byte ? ShapeKind.Unsupported : ShapeKind.List;
        }

        if (type is IArrayTypeSymbol array)
        {
            return array.IsSZArray ? ShapeKind.List : ShapeKind.Unsupported;
        }

        if (IsDictionary(type, symbols))
        {
            return ShapeKind.Dictionary;
        }

        // System.Text.Json reads an IAsyncEnumerable<T> as a list too.
        foreach (var candidate in SelfAndInterfaces(type))
        {
            if (candidate.SpecialType == SpecialType.System_Collections_IEnumerable || IsAsyncEnumerable(candidate, symbols))
            {
                return ShapeKind.List;
            }
        }

        return type.TypeKind is TypeKind.Class or TypeKind.Struct or TypeKind.Interface ? ShapeKind.Object : ShapeKind.Unknown;
    }

    /// <summary>
    ///     Returns the item type of a list, or the key and value types of a dictionary.
    /// </summary>
    /// <returns>
    ///     <see langword="true"/> when the type arguments show the types, or <see langword="false"/> for a non-generic
    ///     collection or a type that enumerates items of more than 1 type.
    /// </returns>
    public static bool TryGetElements(
        ITypeSymbol type,
        ShapeKind kind,
        KnownSymbols symbols,
        out ITypeSymbol? key,
        out ITypeSymbol element)
    {
        key = null;
        element = type;

        if (type is IArrayTypeSymbol array)
        {
            element = array.ElementType;
            return true;
        }

        if (MemoryItem(type, symbols) is { } memoryItem)
        {
            element = memoryItem;
            return true;
        }

        if (kind == ShapeKind.Dictionary)
        {
            if ((FindDictionary(type, symbols.GenericDictionary) ?? FindDictionary(type, symbols.ReadOnlyDictionary)) is not { } dictionary)
            {
                return false;
            }

            key = dictionary.TypeArguments[0];
            element = dictionary.TypeArguments[1];
            return true;
        }

        ITypeSymbol? item = null;

        foreach (var candidate in SelfAndInterfaces(type))
        {
            bool isEnumerable = candidate.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T;

            if (!isEnumerable && !IsAsyncEnumerable(candidate, symbols))
            {
                continue;
            }

            if (item is not null && !SymbolEqualityComparer.Default.Equals(item, candidate.TypeArguments[0]))
            {
                return false;
            }

            item = candidate.TypeArguments[0];
        }

        element = item ?? type;
        return item is not null;
    }

    /// <summary>
    ///     Returns the type argument of a <see cref="Nullable{T}"/>, or the type itself.
    /// </summary>
    public static ITypeSymbol Unwrap(ITypeSymbol type)
    {
        return type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable
            ? nullable.TypeArguments[0]
            : type;
    }

    private static INamedTypeSymbol? FindDictionary(
        ITypeSymbol type,
        INamedTypeSymbol? definition)
    {
        if (definition is null)
        {
            return null;
        }

        foreach (var candidate in SelfAndInterfaces(type))
        {
            if (SymbolEqualityComparer.Default.Equals(candidate.OriginalDefinition, definition))
            {
                return candidate;
            }
        }

        return null;
    }

    private static bool IsAsyncEnumerable(
        INamedTypeSymbol type,
        KnownSymbols symbols)
    {
        return symbols.AsyncEnumerable is not null && SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, symbols.AsyncEnumerable);
    }

    private static bool IsDictionary(
        ITypeSymbol type,
        KnownSymbols symbols)
    {
        if (FindDictionary(type, symbols.GenericDictionary) is not null || FindDictionary(type, symbols.ReadOnlyDictionary) is not null)
        {
            return true;
        }

        foreach (var candidate in SelfAndInterfaces(type))
        {
            if (KnownSymbols.IsType(candidate, symbols.Dictionary))
            {
                return true;
            }
        }

        return false;
    }

    // The types that the leaf forms of ContractBuilder list, apart from char and DateTime, which have a special type.
    private static bool IsLeafForm(
        ITypeSymbol type,
        KnownSymbols symbols)
    {
        return type is IArrayTypeSymbol { IsSZArray: true, ElementType.SpecialType: SpecialType.System_Byte }
            || KnownSymbols.IsType(type, symbols.DateTimeOffset)
            || KnownSymbols.IsType(type, symbols.Guid)
            || KnownSymbols.IsType(type, symbols.TimeSpan)
            || KnownSymbols.IsType(type, symbols.Uri)
            || KnownSymbols.IsType(type, symbols.Version);
    }

    // Returns whether System.Text.Json reads the type with a converter of its own that ContractBuilder doesn't have a
    // leaf form for. ContractBuilder.CreateComposite throws for such a type.
    private static bool IsUnsupported(
        ITypeSymbol type,
        KnownSymbols symbols)
    {
        return KnownSymbols.IsType(type, symbols.DateOnly)
            || KnownSymbols.IsType(type, symbols.Half)
            || KnownSymbols.IsType(type, symbols.Int128)
            || KnownSymbols.IsType(type, symbols.JsonDocument)
            || KnownSymbols.IsType(type, symbols.TimeOnly)
            || KnownSymbols.IsType(type, symbols.UInt128);
    }

    // Returns the item type of a Memory<T> or ReadOnlyMemory<T>, which System.Text.Json reads as a list.
    private static ITypeSymbol? MemoryItem(
        ITypeSymbol type,
        KnownSymbols symbols)
    {
        if (type is not INamedTypeSymbol { IsGenericType: true } named)
        {
            return null;
        }

        var definition = named.OriginalDefinition;

        bool isMemory = KnownSymbols.IsType(definition, symbols.Memory) || KnownSymbols.IsType(definition, symbols.ReadOnlyMemory);
        return isMemory ? named.TypeArguments[0] : null;
    }

    private static IEnumerable<INamedTypeSymbol> SelfAndInterfaces(ITypeSymbol type)
    {
        if (type is INamedTypeSymbol { TypeKind: TypeKind.Interface } self)
        {
            yield return self;
        }

        foreach (var implemented in type.AllInterfaces)
        {
            yield return implemented;
        }
    }
}
