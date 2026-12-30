using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using System.Text.RegularExpressions;

namespace AslHelp.Options.Contracts;

/// <summary>
///     Represents what a document can write for a .NET type, except for <see langword="null"/>, which depends on the
///     member, item or root.
/// </summary>
internal abstract class TypeContract
{
    private protected TypeContract(Type type)
    {
        Type = type;
    }

    public Type Type { get; }

    /// <summary>
    ///     Returns the contract narrowed to the nullable annotations of a member.
    /// </summary>
    public virtual TypeContract WithNullability(NullabilityInfo nullability)
    {
        return this;
    }

    /// <summary>
    ///     Returns the contract with the aliases of an option, or <see langword="null"/> when the type can't take them.
    /// </summary>
    public virtual TypeContract? WithOptionAliases(
        IReadOnlyList<ChoiceAliasAttribute> aliases,
        string optionLabel)
    {
        return null;
    }
}

/// <summary>
///     Represents a section, which is a JSON object whose keys are options.
/// </summary>
internal sealed class ObjectContract : TypeContract
{
    private readonly Dictionary<string, MemberContract> _membersByKey;

    public ObjectContract(
        Type type,
        JsonTypeInfo? typeInfo,
        StringComparer keyComparer) : base(type)
    {
        TypeInfo = typeInfo;
        _membersByKey = [with(keyComparer)];
    }

    /// <summary>
    ///     Gets the groups of members that a document has to set at least 1 of.
    /// </summary>
    public IReadOnlyList<IReadOnlyList<MemberContract>> AnyOfGroups { get; private set; } = [];

    public string? Description { get; private set; }

    public bool DropsUnknownKeys { get; private set; }

    /// <summary>
    ///     Gets a value indicating whether an unknown key isn't an error.
    /// </summary>
    public bool IsOpen => KeepsUnknownKeys || DropsUnknownKeys;

    /// <summary>
    ///     Gets a value indicating whether the type itself has validation, from an attribute or
    ///     <see cref="IValidatableObject"/>.
    /// </summary>
    public bool IsValidated { get; private set; }

    /// <summary>
    ///     Gets a value indicating whether an unknown key goes into the <c>[JsonExtensionData]</c> member.
    /// </summary>
    public bool KeepsUnknownKeys { get; private set; }

    public string KeyList { get; private set; } = "";

    public IReadOnlyList<MemberContract> Members { get; private set; } = [];

    /// <summary>
    ///     Gets the metadata of the type, or <see langword="null"/> for the root of several types.
    /// </summary>
    public JsonTypeInfo? TypeInfo { get; }

    public IReadOnlyList<ValidationAttribute> ValidationAttributes { get; private set; } = [];

    /// <summary>
    ///     Returns the root object of several types.
    /// </summary>
    public static ObjectContract Combine(
        IReadOnlyList<ObjectContract> parts,
        StringComparer keyComparer)
    {
        ObjectContract combined = new(typeof(object), typeInfo: null, keyComparer);
        combined.Complete(
            [.. parts.SelectMany(static part => part.Members)],
            [.. parts.SelectMany(static part => part.AnyOfGroups)],
            validationAttributes: [],
            description: null,
            keepsUnknownKeys: false,
            dropsUnknownKeys: parts.All(static part => part.DropsUnknownKeys));

        return combined;
    }

    /// <summary>
    ///     Returns the first member that a validation result points at, or <see langword="null"/>.
    /// </summary>
    public MemberContract? FindMember(ValidationResult result)
    {
        foreach (string? name in result.MemberNames)
        {
            if (Members.FirstOrDefault(member => member.MemberName == name) is { } member)
            {
                return member;
            }
        }

        return null;
    }

    public bool TryGetMember(
        string key,
        out MemberContract member)
    {
        return _membersByKey.TryGetValue(key, out member!);
    }

    public List<ValidationResult> Validate(
        object value,
        string displayName)
    {
        ValidationContext context = new(value) { DisplayName = displayName };
        List<ValidationResult> failures = [];

        foreach (var attribute in ValidationAttributes)
        {
            if (attribute.GetValidationResult(value, context) is { } result)
            {
                failures.Add(result);
            }
        }

        if (value is IValidatableObject validatable)
        {
            failures.AddRange(validatable.Validate(context).Where(static result => result is not null));
        }

        return failures;
    }

    // Runs after the constructor, because the members of a recursive type need the contract while they are built.
    internal void Complete(
        IReadOnlyList<MemberContract> members,
        IReadOnlyList<IReadOnlyList<MemberContract>> anyOfGroups,
        IReadOnlyList<ValidationAttribute> validationAttributes,
        string? description,
        bool keepsUnknownKeys,
        bool dropsUnknownKeys)
    {
        Members = members;
        AnyOfGroups = anyOfGroups;
        ValidationAttributes = validationAttributes;
        IsValidated = validationAttributes.Count > 0 || typeof(IValidatableObject).IsAssignableFrom(Type);
        Description = description;
        KeepsUnknownKeys = keepsUnknownKeys;
        DropsUnknownKeys = dropsUnknownKeys;
        KeyList = string.Join(", ", members.Select(static member => member.Key));

        foreach (var member in members)
        {
            _membersByKey.Add(member.Key, member);
        }
    }
}

/// <summary>
///     Represents a list or a dictionary, which is created before its items, because they can reach it again.
/// </summary>
internal abstract class CollectionContract(
    Type type,
    Type itemType) : TypeContract(type)
{
    /// <summary>
    ///     Gets a value indicating whether the items reach this collection again, as in <c>class Node :
    ///     List&lt;Node&gt;</c>.
    /// </summary>
    public bool IsRecursive { get; internal set; }

    /// <summary>
    ///     Gets a value indicating whether the contract of the items is set.
    /// </summary>
    public abstract bool IsComplete { get; }

    /// <summary>
    ///     Gets the type of the items, without <see cref="Nullable{T}"/>.
    /// </summary>
    public Type ItemType { get; } = itemType;

    /// <summary>
    ///     Returns the annotations of the items, or <see langword="null"/> when the collection doesn't have any.
    /// </summary>
    private protected NullabilityInfo? FindItem(NullabilityInfo nullability)
    {
        if (nullability.ElementType is { } element)
        {
            return element;
        }

        // Leaves out a non-generic class, such as a class that derives from `List<string>`, because its items don't have annotations.
        if (!Type.IsGenericType)
        {
            return null;
        }

        // Looks in the definition, because the item type is only a type parameter there.
        var definition = Type.GetGenericTypeDefinition();

        foreach (var enumerable in definition.GetInterfaces().Prepend(definition))
        {
            if (!enumerable.IsGenericType || enumerable.GetGenericTypeDefinition() != typeof(IEnumerable<>))
            {
                continue;
            }

            var item = enumerable.GetGenericArguments()[0];

            // Takes the value of a `KeyValuePair`, because the items of a `DictionaryContract` are its values.
            if (this is DictionaryContract && item.IsGenericType && item.GetGenericTypeDefinition() == typeof(KeyValuePair<,>))
            {
                item = item.GetGenericArguments()[1];
            }

            if (!item.IsGenericParameter)
            {
                continue;
            }

            var argument = Type.GenericTypeArguments[item.GenericParameterPosition];

            if ((Nullable.GetUnderlyingType(argument) ?? argument) == ItemType)
            {
                return nullability.GenericTypeArguments[item.GenericParameterPosition];
            }
        }

        return null;
    }
}

/// <summary>
///     Represents a collection that is written as a JSON array.
/// </summary>
internal sealed class ListContract(
    Type type,
    Type itemType,
    bool itemIsNullable) : CollectionContract(type, itemType)
{
    // The copies from `WithNullability` that wait until the items are built.
    private List<(ListContract Copy, NullabilityInfo ItemNullability)>? _waitingCopies;

    public override bool IsComplete => Item is not null;

    public TypeContract Item { get; private set; } = null!;

    public bool ItemIsNullable { get; } = itemIsNullable;

    /// <summary>
    ///     Gets the recursive list that this copy narrows, or <see langword="null"/> for any other list.
    /// </summary>
    public ListContract? Original { get; private init; }

    public override TypeContract WithNullability(NullabilityInfo nullability)
    {
        if (FindItem(nullability) is not { } itemNullability)
        {
            return this;
        }

        bool itemIsNullable = ItemIsNullable && itemNullability.ReadState != NullabilityState.NotNull;

        // Returns a copy that can get its items later, because they may still be waiting for this list.
        if (IsRecursive)
        {
            ListContract copy = new(Type, ItemType, itemIsNullable) { IsRecursive = true, Original = this };

            if (IsComplete)
            {
                copy.Complete(Item.WithNullability(itemNullability));
            }
            else
            {
                (_waitingCopies ??= []).Add((copy, itemNullability));
            }

            return copy;
        }

        var item = Item.WithNullability(itemNullability);

        if (ReferenceEquals(item, Item) && itemIsNullable == ItemIsNullable)
        {
            return this;
        }

        ListContract list = new(Type, ItemType, itemIsNullable);
        list.Complete(item);

        return list;
    }

    public override TypeContract? WithOptionAliases(
        IReadOnlyList<ChoiceAliasAttribute> aliases,
        string optionLabel)
    {
        // Stops at a recursive list, because copying its items would never end.
        if (IsRecursive || Item.WithOptionAliases(aliases, optionLabel) is not { } item)
        {
            return null;
        }

        ListContract list = new(Type, ItemType, ItemIsNullable);
        list.Complete(item);

        return list;
    }

    internal void Complete(TypeContract item)
    {
        Item = item;

        foreach (var (copy, itemNullability) in _waitingCopies ?? [])
        {
            copy.Complete(item.WithNullability(itemNullability));
        }

        _waitingCopies = null;
    }
}

/// <summary>
///     Represents a dictionary, whose keys are never split at a colon.
/// </summary>
internal sealed class DictionaryContract(
    Type type,
    TypeContract key,
    Type valueType,
    bool valueIsNullable) : CollectionContract(type, valueType)
{
    // The copies from `WithNullability` that wait until the values are built.
    private List<(DictionaryContract Copy, NullabilityInfo ValueNullability)>? _waitingCopies;

    public override bool IsComplete => Value is not null;

    /// <summary>
    ///     Gets the contract of the keys, which is a <see cref="StringContract"/>, an <see cref="IntegerContract"/>, a
    ///     <see cref="ChoiceContract"/> or a <see cref="SerializerKeyContract"/>.
    /// </summary>
    public TypeContract Key { get; } = key;

    /// <summary>
    ///     Gets the recursive dictionary that this copy narrows, or <see langword="null"/> for any other dictionary.
    /// </summary>
    public DictionaryContract? Original { get; private init; }

    public TypeContract Value { get; private set; } = null!;

    public bool ValueIsNullable { get; } = valueIsNullable;

    public override TypeContract WithNullability(NullabilityInfo nullability)
    {
        if (FindItem(nullability) is not { } valueNullability)
        {
            return this;
        }

        bool valueIsNullable = ValueIsNullable && valueNullability.ReadState != NullabilityState.NotNull;

        // Returns a copy that can get its values later, because they may still be waiting for this dictionary.
        if (IsRecursive)
        {
            DictionaryContract copy = new(Type, Key, ItemType, valueIsNullable) { IsRecursive = true, Original = this };

            if (IsComplete)
            {
                copy.Complete(Value.WithNullability(valueNullability));
            }
            else
            {
                (_waitingCopies ??= []).Add((copy, valueNullability));
            }

            return copy;
        }

        var value = Value.WithNullability(valueNullability);

        if (ReferenceEquals(value, Value) && valueIsNullable == ValueIsNullable)
        {
            return this;
        }

        DictionaryContract dictionary = new(Type, Key, ItemType, valueIsNullable);
        dictionary.Complete(value);

        return dictionary;
    }

    public override TypeContract? WithOptionAliases(
        IReadOnlyList<ChoiceAliasAttribute> aliases,
        string optionLabel)
    {
        // Stops at a recursive dictionary, because copying its values would never end.
        if (IsRecursive)
        {
            return null;
        }

        var key = Key.WithOptionAliases(aliases, optionLabel);
        var value = Value.WithOptionAliases(aliases, optionLabel);

        if (key is null && value is null)
        {
            return null;
        }

        DictionaryContract dictionary = new(Type, key ?? Key, ItemType, ValueIsNullable);
        dictionary.Complete(value ?? Value);

        return dictionary;
    }

    internal void Complete(TypeContract value)
    {
        Value = value;

        foreach (var (copy, valueNullability) in _waitingCopies ?? [])
        {
            copy.Complete(value.WithNullability(valueNullability));
        }

        _waitingCopies = null;
    }
}

internal sealed class IntegerContract(
    Type type,
    long minimum,
    ulong maximum) : TypeContract(type)
{
    public static readonly Dictionary<Type, (long Minimum, ulong Maximum)> Ranges = new()
    {
        [typeof(sbyte)] = (sbyte.MinValue, (ulong)sbyte.MaxValue),
        [typeof(byte)] = (byte.MinValue, byte.MaxValue),
        [typeof(short)] = (short.MinValue, (ulong)short.MaxValue),
        [typeof(ushort)] = (ushort.MinValue, ushort.MaxValue),
        [typeof(int)] = (int.MinValue, int.MaxValue),
        [typeof(uint)] = (uint.MinValue, uint.MaxValue),
        [typeof(long)] = (long.MinValue, long.MaxValue),
        [typeof(ulong)] = (0, ulong.MaxValue),
        [typeof(nint)] = ((long Minimum, ulong Maximum))(IntPtr.Size == 4 ? (int.MinValue, int.MaxValue) : (long.MinValue, long.MaxValue)),
        [typeof(nuint)] = IntPtr.Size == 4 ? (0, uint.MaxValue) : (0, ulong.MaxValue),
    };

    public bool IsSigned => Minimum < 0;

    public ulong Maximum { get; } = maximum;

    public long Minimum { get; } = minimum;

    /// <summary>
    ///     Returns the range for a message, such as <c>between 0 and 255</c>.
    /// </summary>
    public string FormatBounds()
    {
        return SR.FormatBoundsBetween(Minimum.ToString(CultureInfo.InvariantCulture), Maximum.ToString(CultureInfo.InvariantCulture));
    }
}

internal sealed class FloatContract(
    Type type,
    bool isSingle) : TypeContract(type)
{
    public bool IsSingle { get; } = isSingle;
}

internal sealed class DecimalContract() : TypeContract(typeof(decimal));

internal sealed class BoolContract() : TypeContract(typeof(bool));

internal sealed class StringContract() : TypeContract(typeof(string));

/// <summary>
///     Represents an enum without a converter.
/// </summary>
internal sealed class ChoiceContract(
    Type type,
    ChoiceNames names) : TypeContract(type)
{
    public ChoiceNames Names { get; } = names;

    public override TypeContract? WithOptionAliases(
        IReadOnlyList<ChoiceAliasAttribute> aliases,
        string optionLabel)
    {
        return new ChoiceContract(Type, Names.WithOptionAliases(aliases, optionLabel));
    }
}

/// <summary>
///     Represents an untyped value, such as an <see cref="object"/> or a <see cref="JsonElement"/>.
/// </summary>
internal sealed class AnyContract(
    Type type,
    AnyKind kind) : TypeContract(type)
{
    public AnyKind Kind { get; } = kind;
}

/// <summary>
///     Specifies the JSON values that an <see cref="AnyContract"/> takes.
/// </summary>
internal enum AnyKind
{
    Any,

    Object,

    Array,

    /// <summary>
    ///     A string, a number, <see langword="true"/> or <see langword="false"/>.
    /// </summary>
    Value,
}

/// <summary>
///     Represents a value that System.Text.Json reads, through a built-in converter or a converter of the author.
/// </summary>
internal sealed class LeafContract(
    Type type,
    JsonTypeInfo valueTypeInfo,
    LeafForm? form) : TypeContract(type)
{
    public LeafForm? Form { get; } = form;

    public bool HasAuthorConverter => Form is null;

    public JsonTypeInfo ValueTypeInfo { get; } = valueTypeInfo;
}

/// <summary>
///     Represents a dictionary key that System.Text.Json reads, such as a <see cref="double"/> or a <see cref="Guid"/>.
/// </summary>
internal sealed class SerializerKeyContract(
    Type type,
    JsonTypeInfo dictionaryTypeInfo,
    JsonTypeInfo writeTypeInfo,
    LeafForm? form) : TypeContract(type)
{
    public LeafForm? Form { get; } = form;

    /// <summary>
    ///     Reads a key, or returns <see langword="null"/> when the text isn't a key of the type.
    /// </summary>
    public object? Read(string text)
    {
        if (Form is { Regex: { } regex } && !regex.IsMatch(text))
        {
            return null;
        }

        // Reads the key through a dictionary, because reflection can't call `ReadAsPropertyName`, which takes a `Utf8JsonReader` by reference.
        try
        {
            var dictionary = (IDictionary)JsonSerializer.Deserialize("{" + JsonSerializer.Serialize(text) + ":0}", dictionaryTypeInfo)!;
            var entry = dictionary.GetEnumerator();
            entry.MoveNext();

            return entry.Key;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    ///     Returns the text of a key, or <see langword="null"/> when System.Text.Json can't write it, such as
    ///     <see cref="double.PositiveInfinity"/>.
    /// </summary>
    public string? Write(object key)
    {
        var dictionary = (IDictionary)Activator.CreateInstance(writeTypeInfo.Type)!;
        dictionary.Add(key, 0);

        try
        {
            using var document = JsonDocument.Parse(JsonSerializer.SerializeToUtf8Bytes(dictionary, writeTypeInfo));
            return document.RootElement.EnumerateObject().Single().Name;
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or InvalidOperationException)
        {
            return null;
        }
    }
}

/// <summary>
///     Represents the form of a string that System.Text.Json reads into a type such as <see cref="Guid"/>.
/// </summary>
internal sealed record LeafForm(
    string Expected,
    string? Pattern,
    string? Format,
    string? ContentEncoding = null)
{
    // Checked before System.Text.Json reads the value, because .NET and .NET Framework read some strings differently.
    public Regex? Regex { get; } = Pattern is null ? null : new($"^(?:{Pattern})\\z", RegexOptions.ECMAScript | RegexOptions.CultureInvariant);
}
