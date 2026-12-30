using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization.Metadata;

namespace AslHelp.Options.Contracts;

/// <summary>
///     Represents the contract for an options type, or for several types that share the root object.
/// </summary>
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

    public bool IsNullable { get; }

    /// <summary>
    ///     Gets the contract for each type in a read of several types, or an empty list for a read of 1 type.
    /// </summary>
    public IReadOnlyList<RootContract> Parts { get; }

    public TypeContract Root { get; }

    public Type Type { get; }

    /// <summary>
    ///     Gets the metadata that binds the document, or <see langword="null"/> for several types.
    /// </summary>
    public JsonTypeInfo? TypeInfo { get; }

    public static RootContract Get(
        Type type,
        OptionsReaderSettings settings)
    {
        // Avoids the `GetOrAdd` overload with a factory argument, because its polyfill allocates a closure on every call.
        return settings.Contracts.TryGetValue(type, out var contract)
            ? contract
            : settings.Contracts.GetOrAdd(type, Create(type, settings));
    }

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
    ///     Returns the part that binds the type, or <see langword="null"/> when the read doesn't bind it.
    /// </summary>
    public RootContract? FindPart(Type type)
    {
        // Compares with the type inside `Nullable<T>`, because a boxed nullable struct is an instance of that type.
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

            // Throws for extension data, because it would take the root keys of the other types.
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
///     Represents a list of types that equals another list with the same types in the same order.
/// </summary>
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
