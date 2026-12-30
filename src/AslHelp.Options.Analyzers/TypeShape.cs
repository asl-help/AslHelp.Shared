using Microsoft.CodeAnalysis;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;

namespace AslHelp.Options.Analyzers;

/// <summary>
///     Specifies the kind of contract that the reader builds for a type.
/// </summary>
internal enum ShapeKind
{
    /// <summary>
    ///     A type whose contract depends on more than its declarations, such as a type parameter.
    /// </summary>
    Unknown,

    Integer,

    Float,

    Decimal,

    String,

    Bool,

    /// <summary>
    ///     An enum without a converter.
    /// </summary>
    Choice,

    List,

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
///     Represents a list or dictionary that a type reaches through its items and values.
/// </summary>
internal readonly record struct ItemLevel(
    ITypeSymbol Type,
    ShapeKind Kind,
    ITypeSymbol? Key,
    bool IsRecursive);

/// <summary>
///     Represents the lists and dictionaries that a type reaches through its items and values, and the type they end at.
/// </summary>
internal sealed record ItemPath(
    ImmutableArray<ItemLevel> Levels,
    ITypeSymbol? End,
    ShapeKind EndKind);

/// <summary>
///     Finds the kind of contract that <c>ContractBuilder</c> of the reader builds for a type.
/// </summary>
internal static class TypeShape
{
    // Ends a path whose item types never repeat, such as the path of `class N<T> : List<N<N<T>>>`.
    private const int MaxDepth = 64;

    // Writes a type without its namespace, such as `List<int>` or `int?`, as the messages of the reader do.
    private static readonly SymbolDisplayFormat _displayFormat = new(
        genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters,
        miscellaneousOptions: SymbolDisplayMiscellaneousOptions.UseSpecialTypes);

    public static string Display(ITypeSymbol type)
    {
        return type.ToDisplayString(_displayFormat);
    }

    public static string DisplayValue(TypedConstant value)
    {
        if (value.IsNull)
        {
            return "null";
        }

        // Writes the type of an array, because the message of the reader shows the type too and not the items.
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
                    // Marks the repeated collection and the collections after it, because each of them reaches itself again.
                    for (int j = i; j < levels.Count; j++)
                    {
                        levels[j] = levels[j] with { IsRecursive = true };
                    }

                    // Ends with the kind of the collection, because a recursive collection doesn't have innermost values.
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

    public static bool IsConverted(
        ITypeSymbol type,
        KnownSymbols symbols)
    {
        // Looks at the base classes too, because the reader finds an inherited `JsonConverterAttribute`.
        for (var current = type; current is not null; current = current.BaseType)
        {
            if (symbols.HasConverter(current))
            {
                return true;
            }
        }

        return false;
    }

    public static ShapeKind KindOf(
        ITypeSymbol type,
        KnownSymbols symbols)
    {
        // Ignores the constraints of a type parameter, because only a read shows its type argument.
        if (type is ITypeParameterSymbol)
        {
            return ShapeKind.Unknown;
        }

        // Checks for a converter first, because the reader reads any type with a converter as 1 value.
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

        // Leaves out a `Memory<byte>`, because System.Text.Json reads it as base64 text, which the reader doesn't have a leaf form for.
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

        // Takes an `IAsyncEnumerable<T>` too, because System.Text.Json treats it as a list.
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
    ///     Finds the key and item types, or returns <see langword="false"/> when the declarations don't show 1 item type.
    /// </summary>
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

    // Has to match `ContractBuilder._leafForms`, except for `char` and `DateTime`, which `KindOf` finds by their special type.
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

    // Lists the types that System.Text.Json reads with its own converter and `ContractBuilder` doesn't have a leaf form for.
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
