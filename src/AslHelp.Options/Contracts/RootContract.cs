using AslHelp.Options.Reading;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization.Metadata;

namespace AslHelp.Options.Contracts;

/// <summary>
///     The contract of what a read binds: one type, or several types that share the root object. Built once and cached.
/// </summary>
/// <remarks>
///     Contracts are immutable once built. Two threads may build the contract of the same types at the same time; one
///     of them wins, and both results are equal.
/// </remarks>
internal sealed class RootContract
{
    private static readonly ConcurrentDictionary<Type, RootContract> _contracts = new();
    private static readonly ConcurrentDictionary<TypeList, RootContract> _partContracts = new();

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
    ///     Whether the document may be <see langword="null"/>, which only a <see cref="Nullable{T}"/> root type allows.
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
    ///     Returns the contract of the type, building it on first use.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    ///     The type or a type it reaches has an invalid declaration.
    /// </exception>
    public static RootContract Get(Type type)
    {
        return _contracts.GetOrAdd(type, static type => Create(type));
    }

    /// <summary>
    ///     Returns the contract of several types that share the root object, building it on first use.
    /// </summary>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="types"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    ///     <paramref name="types"/> is empty or has a <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     A type has an invalid declaration, isn't an object, keeps or drops unknown keys, is listed twice, or has a
    ///     root key another type has too.
    /// </exception>
    public static RootContract Get(IReadOnlyList<Type> types)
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

        return _partContracts.GetOrAdd(new TypeList([.. types]), static key => CreateParts(key.Types));
    }

    /// <summary>
    ///     Returns the contract of the part an instance of the type binds to, or <see langword="null"/> when the read
    ///     doesn't bind that type.
    /// </summary>
    public RootContract? FindPart(Type type)
    {
        return Parts.Count == 0
            ? (type == Type ? this : null)
            : Parts.FirstOrDefault(part => part.Type == type);
    }

    private static RootContract Create(Type type)
    {
        var underlying = Nullable.GetUnderlyingType(type);
        var root = new ContractBuilder().Build(underlying ?? type);

        return new(type, root, isNullable: underlying is not null, SerializerSettings.Options.GetTypeInfo(type), []);
    }

    private static RootContract CreateParts(IReadOnlyList<Type> types)
    {
        List<RootContract> parts = [];
        Dictionary<string, Type> owners = [with(StringComparer.Ordinal)];

        foreach (var type in types)
        {
            string label = TypeNames.Display(type);

            if (parts.Exists(part => part.Type == type))
            {
                throw new InvalidOperationException(SR.FormatContractPartRepeated(label));
            }

            var part = Get(type);

            if (part.Root is not ObjectContract section || part.IsNullable)
            {
                throw new InvalidOperationException(SR.FormatContractPartNotAnObject(label));
            }

            if (section.IsOpen)
            {
                throw new InvalidOperationException(SR.FormatContractPartOpen(label));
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

        var combined = ObjectContract.Combine([.. parts.Select(static part => (ObjectContract)part.Root)]);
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
