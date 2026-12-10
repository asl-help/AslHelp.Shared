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
///     What a document can write for 1 .NET type, built once from the System.Text.Json metadata of the type.
/// </summary>
/// <remarks>
///     A contract describes the type without <see langword="null"/>. Whether a value can be <see langword="null"/>
///     depends on the member, item or root that the value belongs to.
/// </remarks>
internal abstract class TypeContract
{
    private protected TypeContract(Type type)
    {
        Type = type;
    }

    public Type Type { get; }

    /// <summary>
    ///     Returns the contract with the items that the nullable annotations of a member allow to be
    ///     <see langword="null"/>, or this contract when the annotations don't change it.
    /// </summary>
    /// <param name="nullability">The annotations of the type, read from the member that reaches it.</param>
    public virtual TypeContract WithNullability(NullabilityInfo nullability)
    {
        return this;
    }

    /// <summary>
    ///     Returns the contract with the aliases that an option adds to the enum in its type, or <see langword="null"/>
    ///     when its type doesn't contain an enum.
    /// </summary>
    public virtual TypeContract? WithOptionAliases(
        IReadOnlyList<ChoiceAliasAttribute> aliases,
        string optionLabel)
    {
        return null;
    }
}

/// <summary>
///     A section: a JSON object whose keys are the options of a .NET type.
/// </summary>
internal sealed class ObjectContract : TypeContract
{
    private readonly Dictionary<string, MemberContract> _membersByKey;

    /// <param name="type">The type of the section.</param>
    /// <param name="typeInfo">The metadata of the type, or <see langword="null"/> for the root of several types.</param>
    /// <param name="keyComparer">The comparer that matches a key of the document with the key of a member.</param>
    public ObjectContract(
        Type type,
        JsonTypeInfo? typeInfo,
        StringComparer keyComparer) : base(type)
    {
        TypeInfo = typeInfo;
        _membersByKey = [with(keyComparer)];
    }

    /// <summary>
    ///     The groups of members that a document has to set at least 1 of, with 1 group for each
    ///     <see cref="RequiredAnyOfAttribute"/> of the type, or of each type for the root of several types.
    /// </summary>
    public IReadOnlyList<IReadOnlyList<MemberContract>> AnyOfGroups { get; private set; } = [];

    /// <summary>
    ///     The text of the <see cref="System.ComponentModel.DescriptionAttribute"/> on the type, or
    ///     <see langword="null"/> when the type doesn't have one.
    /// </summary>
    public string? Description { get; private set; }

    /// <summary>
    ///     Whether an unknown key is dropped, because the type has <c>[JsonUnmappedMemberHandling(Skip)]</c> or the
    ///     options skip unmapped members and the type doesn't have the attribute.
    /// </summary>
    public bool DropsUnknownKeys { get; private set; }

    /// <summary>
    ///     Whether an unknown key isn't an error, because it goes into the extension data or is dropped.
    /// </summary>
    public bool IsOpen => KeepsUnknownKeys || DropsUnknownKeys;

    /// <summary>
    ///     Whether a bound value of the type needs validation, from attributes on the class or from
    ///     <see cref="IValidatableObject.Validate"/>.
    /// </summary>
    public bool IsValidated { get; private set; }

    /// <summary>
    ///     Whether an unknown key goes into the <c>[JsonExtensionData]</c> member.
    /// </summary>
    public bool KeepsUnknownKeys { get; private set; }

    /// <summary>
    ///     The keys of the members joined by commas, in declaration order, for the message of an unknown key.
    /// </summary>
    public string KeyList { get; private set; } = "";

    /// <summary>
    ///     The members in declaration order.
    /// </summary>
    public IReadOnlyList<MemberContract> Members { get; private set; } = [];

    /// <summary>
    ///     The metadata of the type, or <see langword="null"/> for the root of several types.
    /// </summary>
    public JsonTypeInfo? TypeInfo { get; }

    /// <summary>
    ///     The validation attributes on the class, which run on a bound value of the type.
    /// </summary>
    public IReadOnlyList<ValidationAttribute> ValidationAttributes { get; private set; } = [];

    /// <summary>
    ///     Returns the root object of several types, with the members and <see cref="AnyOfGroups"/> of each. It only
    ///     drops an unknown key when every type drops it.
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
    ///     Returns the first member that a result of <see cref="Validate"/> points at by its C# name, or
    ///     <see langword="null"/> when the result doesn't point at a member of the type.
    /// </summary>
    /// <param name="result">The result of <see cref="Validate"/>.</param>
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

    /// <summary>
    ///     Runs the validation attributes on the class, then <see cref="IValidatableObject.Validate"/>, on a bound
    ///     value of the type and returns the results that fail.
    /// </summary>
    /// <param name="value">The bound value.</param>
    /// <param name="displayName">The subject of the messages, such as <c>'output'</c>.</param>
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

    // Fills the contract after its members were built, which may have needed this contract for a recursive type.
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
///     A list or a dictionary, which is built before its items, so an item type can reach the collection again.
/// </summary>
/// <param name="type">The collection type.</param>
/// <param name="itemType">The type of the items, without <see cref="Nullable{T}"/>.</param>
internal abstract class CollectionContract(
    Type type,
    Type itemType) : TypeContract(type)
{
    /// <summary>
    ///     Whether the items reach this collection again, as in <c>class Node : List&lt;Node&gt;</c>.
    /// </summary>
    public bool IsRecursive { get; internal set; }

    /// <summary>
    ///     Whether the contract of the items is set.
    /// </summary>
    public abstract bool IsComplete { get; }

    /// <summary>
    ///     The type of the items, without <see cref="Nullable{T}"/>, which is set before the contract of the items is built.
    /// </summary>
    public Type ItemType { get; } = itemType;

    /// <summary>
    ///     Returns the annotations of the items, or <see langword="null"/> when the collection doesn't have any.
    /// </summary>
    /// <param name="nullability">The annotations of the collection.</param>
    /// <remarks>
    ///     The items of an array have the annotations of its element. The items of a generic collection have those of
    ///     the type argument that its definition enumerates, such as <c>T</c> in <c>List&lt;T&gt;</c> and
    ///     <c>TValue</c> in <c>Dictionary&lt;TKey, TValue&gt;</c>. Any other collection, such as a class that derives
    ///     from <c>List&lt;string&gt;</c>, doesn't have annotations for its items.
    /// </remarks>
    private protected NullabilityInfo? FindItem(NullabilityInfo nullability)
    {
        if (nullability.ElementType is { } element)
        {
            return element;
        }

        if (!Type.IsGenericType)
        {
            return null;
        }

        // Looks for the item type in the IEnumerable<T> of the definition, because only there it's still a type
        // parameter whose annotation the type arguments of the member contain.
        var definition = Type.GetGenericTypeDefinition();

        foreach (var enumerable in definition.GetInterfaces().Prepend(definition))
        {
            if (!enumerable.IsGenericType || enumerable.GetGenericTypeDefinition() != typeof(IEnumerable<>))
            {
                continue;
            }

            var item = enumerable.GetGenericArguments()[0];

            // Takes the value of KeyValuePair<TKey, TValue> as the item of a dictionary, because the contract checks the values.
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
///     A JSON array: an array, a list, a set or another collection that System.Text.Json fills item by item.
/// </summary>
/// <param name="type">The list type.</param>
/// <param name="itemType">The type of the items, without <see cref="Nullable{T}"/>.</param>
/// <param name="itemIsNullable">Whether an item may be <see langword="null"/>.</param>
internal sealed class ListContract(
    Type type,
    Type itemType,
    bool itemIsNullable) : CollectionContract(type, itemType)
{
    // The copies that WithNullability returned before the items were built, each with the annotations of its items.
    private List<(ListContract Copy, NullabilityInfo ItemNullability)>? _waitingCopies;

    public override bool IsComplete => Item is not null;

    public TypeContract Item { get; private set; } = null!;

    /// <summary>
    ///     Whether an item may be <see langword="null"/>: a <see cref="Nullable{T}"/> item, or a reference item that the
    ///     annotations of the member allow to be <see langword="null"/>.
    /// </summary>
    public bool ItemIsNullable { get; } = itemIsNullable;

    /// <summary>
    ///     The recursive list that this copy narrows, or <see langword="null"/> for a list that isn't such a copy.
    /// </summary>
    public ListContract? Original { get; private init; }

    public override TypeContract WithNullability(NullabilityInfo nullability)
    {
        if (FindItem(nullability) is not { } itemNullability)
        {
            return this;
        }

        bool itemIsNullable = ItemIsNullable && itemNullability.ReadState != NullabilityState.NotNull;

        // Narrows the items of a copy of a recursive list once they are built, because the items may still be waiting
        // for this list.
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
        // The items of a recursive list are lists again, so no enum is ever reached.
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
///     A JSON object whose keys are the keys of a dictionary, never split at a colon.
/// </summary>
/// <param name="type">The dictionary type.</param>
/// <param name="key">
///     The contract of the key, which is a <see cref="StringContract"/>, an <see cref="IntegerContract"/>, a
///     <see cref="ChoiceContract"/> or a <see cref="SerializerKeyContract"/>.
/// </param>
/// <param name="valueType">The type of the values, without <see cref="Nullable{T}"/>.</param>
/// <param name="valueIsNullable">Whether a value may be <see langword="null"/>.</param>
internal sealed class DictionaryContract(
    Type type,
    TypeContract key,
    Type valueType,
    bool valueIsNullable) : CollectionContract(type, valueType)
{
    // The copies that WithNullability returned before the values were built, each with the annotations of its values.
    private List<(DictionaryContract Copy, NullabilityInfo ValueNullability)>? _waitingCopies;

    public override bool IsComplete => Value is not null;

    public TypeContract Key { get; } = key;

    /// <summary>
    ///     The recursive dictionary that this copy narrows, or <see langword="null"/> for a dictionary that isn't such a
    ///     copy.
    /// </summary>
    public DictionaryContract? Original { get; private init; }

    public TypeContract Value { get; private set; } = null!;

    /// <summary>
    ///     Whether a value may be <see langword="null"/>: a <see cref="Nullable{T}"/> value, or a reference value that
    ///     the annotations of the member allow to be <see langword="null"/>.
    /// </summary>
    public bool ValueIsNullable { get; } = valueIsNullable;

    public override TypeContract WithNullability(NullabilityInfo nullability)
    {
        if (FindItem(nullability) is not { } valueNullability)
        {
            return this;
        }

        bool valueIsNullable = ValueIsNullable && valueNullability.ReadState != NullabilityState.NotNull;

        // Narrows the values of a copy of a recursive dictionary once they are built, because the values may still be
        // waiting for this dictionary.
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
        // The values of a recursive dictionary reach it again, so its aliases can't be copied into a new contract.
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

/// <summary>
///     An integer type, from <see cref="sbyte"/> to <see cref="ulong"/>, <see cref="nint"/> and <see cref="nuint"/>.
/// </summary>
internal sealed class IntegerContract(
    Type type,
    long minimum,
    ulong maximum) : TypeContract(type)
{
    /// <summary>
    ///     The smallest and largest value of each integer type, including the underlying type of an enum.
    /// </summary>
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
    ///     Returns the range of the integer type for a message, such as <c>between 0 and 255</c>.
    /// </summary>
    public string FormatBounds()
    {
        return SR.FormatBoundsBetween(Minimum.ToString(CultureInfo.InvariantCulture), Maximum.ToString(CultureInfo.InvariantCulture));
    }
}

/// <summary>
///     A <see cref="double"/> or a <see cref="float"/>.
/// </summary>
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
///     An enum without a converter of its own, read by its names and aliases.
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
///     An untyped value: <see cref="object"/>, <see cref="JsonElement"/> or a <see cref="System.Text.Json.Nodes.JsonNode"/>.
/// </summary>
/// <param name="type">The type of the value.</param>
/// <param name="kind">
///     The kinds of JSON value the type takes. <see cref="System.Text.Json.Nodes.JsonObject"/>,
///     <see cref="System.Text.Json.Nodes.JsonArray"/> and <see cref="System.Text.Json.Nodes.JsonValue"/> each take
///     fewer kinds than <see cref="System.Text.Json.Nodes.JsonNode"/>.
/// </param>
internal sealed class AnyContract(
    Type type,
    AnyKind kind) : TypeContract(type)
{
    public AnyKind Kind { get; } = kind;
}

/// <summary>
///     The kinds of JSON value an <see cref="AnyContract"/> takes.
/// </summary>
internal enum AnyKind
{
    /// <summary>
    ///     Every kind.
    /// </summary>
    Any,

    /// <summary>
    ///     Only an object.
    /// </summary>
    Object,

    /// <summary>
    ///     Only an array.
    /// </summary>
    Array,

    /// <summary>
    ///     A string, a number, <see langword="true"/> or <see langword="false"/>.
    /// </summary>
    Value,
}

/// <summary>
///     A value that System.Text.Json reads itself, through a built-in converter or a converter that the author declares.
/// </summary>
/// <param name="type">The type of the value.</param>
/// <param name="valueTypeInfo">The metadata that reads the value, with the converter of the author, if any.</param>
/// <param name="form">What the value has to look like, or <see langword="null"/> for a converter of the author.</param>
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
///     A dictionary key of a type that System.Text.Json reads itself, such as a <see cref="double"/> or a <see cref="Guid"/>.
/// </summary>
/// <param name="type">The type of the key.</param>
/// <param name="dictionaryTypeInfo">
///     The metadata of a <see cref="Dictionary{TKey, TValue}"/> with keys of the type and <see cref="int"/> values, which
///     reads a key as System.Text.Json does.
/// </param>
/// <param name="writeTypeInfo">
///     The metadata of the same dictionary under options without a
///     <see cref="JsonSerializerOptions.DictionaryKeyPolicy"/>, which writes a key that reads back as the same key.
/// </param>
/// <param name="form">What the key has to look like, or <see langword="null"/> when only System.Text.Json checks it.</param>
internal sealed class SerializerKeyContract(
    Type type,
    JsonTypeInfo dictionaryTypeInfo,
    JsonTypeInfo writeTypeInfo,
    LeafForm? form) : TypeContract(type)
{
    public LeafForm? Form { get; } = form;

    /// <summary>
    ///     Reads a key as System.Text.Json reads it into a dictionary, after matching it against the pattern of the form.
    /// </summary>
    /// <returns>
    ///     The key, or <see langword="null"/> when the text doesn't read as a key of the type.
    /// </returns>
    public object? Read(string text)
    {
        if (Form is { Regex: { } regex } && !regex.IsMatch(text))
        {
            return null;
        }

        // Reads the key through a dictionary of 1 entry, because JsonConverter<T>.ReadAsPropertyName needs the key type
        // at compile time. Reflection can't call it either, because it takes a Utf8JsonReader by reference.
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
    ///     Returns the text System.Text.Json writes for a key.
    /// </summary>
    /// <returns>
    ///     The text, or <see langword="null"/> when System.Text.Json can't write the key, such as
    ///     <see cref="double.PositiveInfinity"/>.
    /// </returns>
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
///     What the string of a type that System.Text.Json reads itself has to look like, in the reader and in the schema.
/// </summary>
/// <param name="Expected">What the value has to be in a message, such as <c>a date and time</c>.</param>
/// <param name="Pattern">
///     The pattern the whole string has to match, read the same way by .NET and by JavaScript, or
///     <see langword="null"/> when <paramref name="Format"/> describes the string.
/// </param>
/// <param name="Format">The JSON Schema <c>format</c>, or <see langword="null"/>.</param>
/// <param name="ContentEncoding">The JSON Schema <c>contentEncoding</c>, or <see langword="null"/>.</param>
/// <remarks>
///     The pattern is checked before System.Text.Json reads the value. That way a string that System.Text.Json reads
///     differently on .NET and on .NET Framework, such as Base64 text with spaces, fails in both the reader and the
///     schema.
/// </remarks>
internal sealed record LeafForm(
    string Expected,
    string? Pattern,
    string? Format,
    string? ContentEncoding = null)
{
    public Regex? Regex { get; } = Pattern is null ? null : new($"^(?:{Pattern})\\z", RegexOptions.ECMAScript | RegexOptions.CultureInvariant);
}
