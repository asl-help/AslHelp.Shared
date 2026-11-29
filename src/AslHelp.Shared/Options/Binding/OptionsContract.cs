using AslHelp.Options;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Reflection;
using System.Text.Json.Serialization.Metadata;

namespace AslHelp.Options.Binding;

/// <summary>
///     Provides the members the serializer binds on an options type, each under its document key.
/// </summary>
/// <remarks>
///     The members come from the serializer's own metadata, so a field opted in with <c>[JsonInclude]</c>, a member
///     left out with <c>[JsonIgnore]</c>, a renamed key and an inherited member are enumerated exactly as they bind.
/// </remarks>
public static class OptionsContract
{
    // The longest chain of nested lists and dictionaries the contract follows to the innermost item type.
    private const int MaxItemDepth = 64;

    private static readonly ConcurrentDictionary<Type, TypeContract> _contracts = new();

    /// <summary>
    ///     Returns the members the serializer binds on an options type.
    /// </summary>
    /// <param name="type">The options type.</param>
    /// <returns>
    ///     The members, in the order the serializer binds them.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="type"/> is <see langword="null"/>.
    /// </exception>
    /// <remarks>
    ///     A <c>[JsonIgnore]</c> member stays in the serializer's metadata with neither accessor, so its key reads as
    ///     known and its value goes nowhere. This method leaves that member out, and the <c>[JsonExtensionData]</c>
    ///     member too, because it holds the keys no member takes rather than an option of its own.
    /// </remarks>
    public static IReadOnlyList<OptionMember> GetMembers(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);

        return GetContract(type).Members;
    }

    /// <summary>
    ///     Finds the member an options type binds under a document key.
    /// </summary>
    /// <param name="type">The options type.</param>
    /// <param name="key">The key to find.</param>
    /// <param name="member">
    ///     When this method returns, the member the type binds under <paramref name="key"/>, if there is one;
    ///     otherwise, <see langword="null"/>.
    /// </param>
    /// <returns>
    ///     <see langword="true"/> if the type binds a member under <paramref name="key"/>; otherwise,
    ///     <see langword="false"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="type"/> or <paramref name="key"/> is <see langword="null"/>.
    /// </exception>
    public static bool TryGetMember(Type type, string key, [NotNullWhen(true)] out OptionMember? member)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(key);

        return GetContract(type).MembersByKey.TryGetValue(key, out member);
    }

    // Returns what the binder, the validator and the schema exporter read about a type, built once per type. A
    // nullable struct reads as its underlying type.
    internal static TypeContract GetContract(Type type)
    {
        return _contracts.GetOrAdd(GetUnderlyingType(type), static type => CreateContract(type));
    }

    internal static Type GetUnderlyingType(Type type)
    {
        return Nullable.GetUnderlyingType(type) ?? type;
    }

    internal static bool IsOptions(Type type)
    {
        return GetUnderlyingType(type).IsDefined(typeof(OptionsAttribute), inherit: false);
    }

    private static TypeContract CreateContract(Type type)
    {
        var info = OptionsBinder.Options.GetTypeInfo(type);
        OptionMember[] members = [.. info.Properties.Where(IsBound).Select(CreateMember)];
        var itemType = GetItemType(info);

        return new()
        {
            AnyOf = type.GetCustomAttribute<RequiredAnyOfAttribute>(),
            HoldsOptions = itemType is not null && IsOptions(GetInnermostItemType(itemType)),
            IsChoice = ChoiceConverterFactory.Binds(type),
            IsOpen = info.Properties.Any(static property => property.IsExtensionData),
            IsOptions = IsOptions(type),
            IsWholeNumber = HexNumberConverter.Binds(type),
            ItemType = itemType,
            KeyList = string.Join(", ", members.Select(static member => member.Key)),
            Kind = info.Kind,
            Members = members,
            MembersByKey = members.ToDictionary(static member => member.Key, StringComparer.Ordinal),
            Type = type,
        };
    }

    // Leaves out a `[JsonIgnore]` member, which has neither accessor, and the extension data member.
    private static bool IsBound(JsonPropertyInfo property)
    {
        return !property.IsExtensionData && (property.Get is not null || property.Set is not null);
    }

    private static OptionMember CreateMember(JsonPropertyInfo property)
    {
        return new(
            property,
            IsDeclaredRequired(property),
            GetAttributes<RequiredWhenAttribute>(property).FirstOrDefault(),
            GetAttributes<OptionValidationAttribute>(property));
    }

    // Returns the item type of a list or a dictionary, as the serializer reads it, so a string isn't a list of chars.
    private static Type? GetItemType(JsonTypeInfo info)
    {
        return info.Kind is JsonTypeInfoKind.Enumerable or JsonTypeInfoKind.Dictionary ? info.ElementType : null;
    }

    // Follows nested lists and dictionaries, such as `List<List<T>>`, down to `T`. Reads the serializer's metadata
    // instead of other contracts, because the cache can't build one contract while it builds another.
    private static Type GetInnermostItemType(Type itemType)
    {
        for (int depth = 0; depth < MaxItemDepth && GetItemType(OptionsBinder.Options.GetTypeInfo(itemType)) is { } inner; depth++)
        {
            itemType = inner;
        }

        return itemType;
    }

    // Reads the C# `required` keyword rather than the serializer's own flag, which a `[SetsRequiredMembers]` constructor
    // clears so a sparse document binds. Compares the attribute by name, since each assembly has its own polyfilled
    // copy of it.
    private static bool IsDeclaredRequired(JsonPropertyInfo member)
    {
        const string RequiredAttribute = "System.Runtime.CompilerServices.RequiredMemberAttribute";

        foreach (var attribute in (member.AttributeProvider?.GetCustomAttributes(inherit: false) ?? []).Cast<Attribute>())
        {
            if (attribute.GetType().FullName == RequiredAttribute)
            {
                return true;
            }
        }

        return false;
    }

    private static T[] GetAttributes<T>(JsonPropertyInfo property)
        where T : Attribute
    {
        return property.AttributeProvider?.GetCustomAttributes(typeof(T), inherit: false).OfType<T>().ToArray() ?? [];
    }
}

/// <summary>
///     Represents what the binder, the validator and the schema exporter read about one type.
/// </summary>
internal sealed class TypeContract
{
    public required RequiredAnyOfAttribute? AnyOf { get; init; }

    // Holds whether the innermost items of a list or a dictionary, through any nested lists and dictionaries, are of a
    // type marked `[Options]`.
    public required bool HoldsOptions { get; init; }

    // Holds whether the type is an enum the binder reads through the spellings of `Choice`.
    public required bool IsChoice { get; init; }

    // Holds whether the type takes any key, because it has an extension data member.
    public required bool IsOpen { get; init; }

    // Holds whether the type is marked `[Options]`.
    public required bool IsOptions { get; init; }

    // Holds whether the type is an `int` the binder reads as a JSON number or a `"0x"` hex string.
    public required bool IsWholeNumber { get; init; }

    // Holds the item type of a list or a dictionary, or null for any other type.
    public required Type? ItemType { get; init; }

    // Holds the keys of the members, joined for an error that lists them.
    public required string KeyList { get; init; }

    public required JsonTypeInfoKind Kind { get; init; }

    public required OptionMember[] Members { get; init; }

    public required Dictionary<string, OptionMember> MembersByKey { get; init; }

    // Holds the type the contract describes, with a nullable struct read as its underlying type.
    public required Type Type { get; init; }
}
