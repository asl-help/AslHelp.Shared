using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization.Metadata;

namespace AslHelp.Options.Contracts;

/// <summary>
///     Represents the contract of what a read binds, which is 1 type or several types that share the root object. Each
///     settings instance builds it once and caches it.
/// </summary>
/// <remarks>
///     Contracts are immutable once built. 2 threads may build the contract of the same types at the same time. Either
///     result ends up in the cache and both are equal.
/// </remarks>
internal sealed class RootContract
{
    private RootContract(
        Type type,
        TypeContract root,
        bool isNullable,
        JsonTypeInfo? typeInfo,
        IReadOnlyList<RootContract> parts)
    {
        Type = type;
        Root = root;
        IsNullable = isNullable;
        TypeInfo = typeInfo;
        Parts = parts;
    }

    /// <summary>
    ///     Whether the document may be <see langword="null"/>, which a <see cref="Nullable{T}"/> root type allows, and a
    ///     reference type when <see cref="OptionsReaderSettings.AllowNullDocument"/> is on.
    /// </summary>
    public bool IsNullable { get; }

    /// <summary>
    ///     The contract of each type of a read of several types, in the order given, or none for a read of one type.
    /// </summary>
    public IReadOnlyList<RootContract> Parts { get; }

    public TypeContract Root { get; }

    public Type Type { get; }

    /// <summary>
    ///     The metadata that binds the checked document, or <see langword="null"/> for several types, which each part
    ///     binds.
    /// </summary>
    public JsonTypeInfo? TypeInfo { get; }

    /// <summary>
    ///     Returns the contract of the type under the settings, building it on first use.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    ///     The type or a type it reaches has an invalid declaration.
    /// </exception>
    public static RootContract Get(
        Type type,
        OptionsReaderSettings settings)
    {
        // Reads the cache before GetOrAdd, because the polyfill of the GetOrAdd overload with an argument for the factory
        // allocates a closure on every call on netstandard2.0 and .NET Framework.
        return settings.Contracts.TryGetValue(type, out var contract)
            ? contract
            : settings.Contracts.GetOrAdd(type, Create(type, settings));
    }

    /// <summary>
    ///     Returns the contract of several types that share the root object under the settings, building it on first
    ///     use.
    /// </summary>
    /// <exception cref="ArgumentException">
    ///     <paramref name="types"/> is empty or has a <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="types"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     A type has an invalid declaration, isn't an object, has a <c>[JsonExtensionData]</c> member, is listed twice,
    ///     or has a root key another type has too.
    /// </exception>
    public static RootContract Get(
        IReadOnlyList<Type> types,
        OptionsReaderSettings settings)
    {
        ArgumentNullException.ThrowIfNull(types);

        if (types.Count == 0)
        {
            throw new ArgumentException(SR.TypesEmpty, nameof(types));
        }

        if (types.Contains(null!))
        {
            throw new ArgumentException(SR.TypeNull, nameof(types));
        }

        TypeList key = new([.. types]);

        return settings.PartContracts.TryGetValue(key, out var contract)
            ? contract
            : settings.PartContracts.GetOrAdd(key, CreateParts(key.Types, settings));
    }

    /// <summary>
    ///     Returns the contract of the part an instance of the type binds to, or <see langword="null"/> when the read
    ///     doesn't bind that type.
    /// </summary>
    public RootContract? FindPart(Type type)
    {
        // Compares with the type inside Nullable<T>, because a boxed nullable struct is an instance of that type.
        return Parts.Count == 0
            ? (type == (Nullable.GetUnderlyingType(Type) ?? Type) ? this : null)
            : Parts.FirstOrDefault(part => part.Type == type);
    }

    private static RootContract Create(
        Type type,
        OptionsReaderSettings settings)
    {
        var underlying = Nullable.GetUnderlyingType(type);
        var root = new ContractBuilder(settings).Build(underlying ?? type);
        bool isNullable = underlying is not null || (!type.IsValueType && settings.AllowNullDocument);

        return new(type, root, isNullable, settings.BindOptions.GetTypeInfo(type), []);
    }

    private static RootContract CreateParts(
        IReadOnlyList<Type> types,
        OptionsReaderSettings settings)
    {
        List<RootContract> parts = [];
        Dictionary<string, Type> owners = [with(settings.KeyComparer)];

        foreach (var type in types)
        {
            string label = TypeNames.Display(type);

            if (parts.Exists(part => part.Type == type))
            {
                throw new InvalidOperationException(SR.FormatContractPartRepeated(label));
            }

            var part = Get(type, settings);

            if (part.Root is not ObjectContract section || Nullable.GetUnderlyingType(type) is not null)
            {
                throw new InvalidOperationException(SR.FormatContractPartNotAnObject(label));
            }

            // Refuses extension data because it would take the root keys of the other types.
            if (section.KeepsUnknownKeys)
            {
                throw new InvalidOperationException(SR.FormatContractPartExtensionData(label));
            }

            foreach (var member in section.Members)
            {
                if (owners.TryGetValue(member.Key, out var owner))
                {
                    throw new InvalidOperationException(SR.FormatContractPartSharedKey(member.Label, member.Key, TypeNames.Display(owner)));
                }

                owners.Add(member.Key, type);
            }

            parts.Add(part);
        }

        var combined = ObjectContract.Combine([.. parts.Select(static part => (ObjectContract)part.Root)], settings.KeyComparer);
        return new(typeof(object), combined, isNullable: false, typeInfo: null, parts);
    }
}

/// <summary>
///     The types of a read of several types, which are equal to another list with the same types in the same order.
/// </summary>
/// <remarks>
///     The types are compared as objects, not by name, so two loads of one assembly, which have types with equal names,
///     get a contract each.
/// </remarks>
internal readonly struct TypeList(Type[] types) : IEquatable<TypeList>
{
    public IReadOnlyList<Type> Types { get; } = types;

    public bool Equals(TypeList other)
    {
        if (Types.Count != other.Types.Count)
        {
            return false;
        }

        for (int i = 0; i < Types.Count; i++)
        {
            if (!ReferenceEquals(Types[i], other.Types[i]))
            {
                return false;
            }
        }

        return true;
    }

    public override bool Equals(object? obj)
    {
        return obj is TypeList other && Equals(other);
    }

    public override int GetHashCode()
    {
        HashCode hash = new();

        foreach (var type in Types)
        {
            hash.Add(RuntimeHelpers.GetHashCode(type));
        }

        return hash.ToHashCode();
    }
}
