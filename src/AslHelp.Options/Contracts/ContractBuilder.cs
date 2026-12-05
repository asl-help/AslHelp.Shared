using AslHelp.Options.Reading;
using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using System.Text.RegularExpressions;

namespace AslHelp.Options.Contracts;

/// <summary>
///     Builds the contracts of every type a root type reaches, from the System.Text.Json metadata of the types.
/// </summary>
/// <remarks>
///     One builder builds one whole graph with its own dictionary, so a recursive type resolves inside the build and no
///     other thread gets a contract before it's complete. Every invalid declaration throws an
///     <see cref="InvalidOperationException"/> that names the type and the member.
/// </remarks>
internal sealed class ContractBuilder(OptionsReaderSettings settings)
{
    // The ISO 8601 profile of System.Text.Json: a date, then optionally a time with or without seconds and fractions,
    // then optionally an offset of hours with or without minutes. The hour stops at 23, because .NET reads 24:00 as
    // the next day and .NET Framework refuses it.
    private const string DateTimePattern = @"\d{4}-\d{2}-\d{2}(?:T(?:[01]\d|2[0-3]):\d{2}(?::\d{2}(?:\.\d+)?)?(?:Z|[+-]\d{2}(?::\d{2})?)?)?";

    /// <summary>
    ///     The smallest and the largest value of each integer type, also the underlying type of an enum.
    /// </summary>
    internal static readonly Dictionary<Type, (long Minimum, ulong Maximum)> IntegerRanges = new()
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

    private readonly Dictionary<Type, TypeContract> _contracts = [];

    // The bind options without a DictionaryKeyPolicy, created once per builder for the keys that a policy would change.
    private JsonSerializerOptions? _keyWriteOptions;

    // The forms of the types System.Text.Json reads itself. A pattern states the form System.Text.Json reads, and
    // System.Text.Json still checks the value, such as the hours of a time span or the day of a date. A date and time
    // gets no "date-time" format, because that format needs the seconds and the offset, which System.Text.Json reads
    // without. A URI gets no "uri-reference" format either, because System.Uri takes any text as a relative
    // reference. Base64 text has to end in a character whose unused bits are 0, because only .NET refuses the others.
    private static readonly Dictionary<Type, LeafForm> _leafForms = new()
    {
        [typeof(DateTime)] = new(SR.LeafDateTime, DateTimePattern, Format: null),
        [typeof(DateTimeOffset)] = new(SR.LeafDateTime, DateTimePattern, Format: null),
        [typeof(Guid)] = new(SR.LeafGuid, "[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}", Format: "uuid"),
        [typeof(Uri)] = new(SR.LeafUri, Pattern: null, Format: null),
        [typeof(TimeSpan)] = new(SR.LeafTimeSpan, @"-?(?:\d+\.)?\d{2}:\d{2}:\d{2}(?:\.\d{1,7})?", Format: null),
        [typeof(Version)] = new(SR.LeafVersion, @"\d+(?:\.\d+){1,3}", Format: null),
        [typeof(byte[])] = new(
            SR.LeafBytes,
            "(?:[A-Za-z0-9+/]{4})*(?:[A-Za-z0-9+/][AQgw]==|[A-Za-z0-9+/]{2}[AEIMQUYcgkosw048]=)?",
            Format: null,
            ContentEncoding: "base64"),
        [typeof(char)] = new(SR.LeafChar, @"[^\uD800-\uDFFF]", Format: null),
    };

    // Reads the annotations of the members with 1 context per build, because a context isn't thread-safe and 1 build
    // runs on 1 thread.
    private readonly NullabilityInfoContext _nullability = new();

    /// <summary>
    ///     Builds the contract of a type and of every type it reaches.
    /// </summary>
    public TypeContract Build(Type type)
    {
        return Build(type, TypeNames.Display(type));
    }

    public static InvalidOperationException Refuse(string message, Exception? inner = null)
    {
        return new(message, inner);
    }

    // Runs code of the options type while the contract is built, such as a constructor or a getter, and refuses the
    // type when that code throws.
    public static T Run<T>(
        Func<T> code,
        Func<string, string, string> formatMessage,
        string label)
    {
        try
        {
            return code();
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            throw Refuse(formatMessage(label, exception.Message), exception);
        }
    }

    private TypeContract Build(
        Type type,
        string label)
    {
        if (_contracts.TryGetValue(type, out var built))
        {
            // A collection that is still waiting for its items is reached from its own items.
            if (built is CollectionContract { IsComplete: false } collection)
            {
                collection.IsRecursive = true;
            }

            return built;
        }

        // Reads a type with a converter as 1 value, because the converter decides its JSON form. A converter of the
        // settings for a number, a string or a bool counts too.
        var contract = IsConverted(type)
            ? new LeafContract(type, GetTypeInfo(type, label), form: null)
            : CreateScalar(type) ?? CreateComposite(type, label);

        _contracts[type] = contract;

        return contract;
    }

    private TypeContract CreateComposite(
        Type type,
        string label)
    {
        if (Nullable.GetUnderlyingType(type) is not null)
        {
            throw Refuse(SR.FormatContractUnsupportedType(label, TypeNames.Display(type)));
        }

        if (type.IsEnum)
        {
            return new ChoiceContract(type, ChoiceNames.Get(type, settings));
        }

        if (IsAny(type))
        {
            var kind = typeof(JsonObject).IsAssignableFrom(type) ? AnyKind.Object
                : typeof(JsonArray).IsAssignableFrom(type) ? AnyKind.Array
                : typeof(JsonValue).IsAssignableFrom(type) ? AnyKind.Value
                : AnyKind.Any;

            return new AnyContract(type, kind);
        }

        if (_leafForms.TryGetValue(type, out var form))
        {
            return new LeafContract(type, GetTypeInfo(type, label), form);
        }

        var typeInfo = GetTypeInfo(type, label);

        if (IsTuple(type))
        {
            throw Refuse(SR.FormatContractTupleType(label, TypeNames.Display(type)));
        }

        if (typeInfo.PolymorphismOptions is not null)
        {
            throw Refuse(SR.FormatContractPolymorphicType(label, TypeNames.Display(type)));
        }

        ThrowIfNumberHandlingIsLoose(typeInfo.NumberHandling, label);

        return typeInfo.Kind switch
        {
            JsonTypeInfoKind.Enumerable => CreateList(type, typeInfo, label),
            JsonTypeInfoKind.Dictionary => CreateDictionary(type, typeInfo, label),
            JsonTypeInfoKind.Object when type.IsInterface || type.IsAbstract
                => throw Refuse(SR.FormatContractAbstractType(label, TypeNames.Display(type))),
            JsonTypeInfoKind.Object => CreateObject(type, typeInfo),
            _ => throw Refuse(SR.FormatContractUnsupportedType(label, TypeNames.Display(type))),
        };
    }

    private DictionaryContract CreateDictionary(
        Type type,
        JsonTypeInfo typeInfo,
        string label)
    {
        var keyType = typeInfo.KeyType!;

        // Reads an integer or string key with the reader of keys even under a converter of the settings, because
        // System.Text.Json reads a key with its own converter when a custom one doesn't override ReadAsPropertyName.
        var key = CreateScalar(keyType) is (StringContract or IntegerContract) and var scalar ? scalar
            : keyType.IsEnum && !IsConverted(keyType) ? Build(keyType, label)
            : CreateSerializerKey(keyType, label);

        DictionaryContract contract = new(type, key);
        _contracts[type] = contract;

        // Lets a reference value take null, as System.Text.Json reads it, because only the member that reaches the
        // dictionary has annotations. WithNullability narrows the copy of a member to the annotations of that member.
        var valueType = typeInfo.ElementType!;
        var underlying = Nullable.GetUnderlyingType(valueType);
        contract.Complete(Build(underlying ?? valueType, label), valueIsNullable: underlying is not null || !valueType.IsValueType);

        return contract;
    }

    private ListContract CreateList(
        Type type,
        JsonTypeInfo typeInfo,
        string label)
    {
        // The list is known before its items are built, so an item type that reaches it again resolves to it.
        ListContract contract = new(type);
        _contracts[type] = contract;

        // Lets a reference item take null, as System.Text.Json reads it, because only the member that reaches the list
        // has annotations. WithNullability narrows the copy of a member to the annotations of that member.
        var itemType = typeInfo.ElementType!;
        var underlying = Nullable.GetUnderlyingType(itemType);
        contract.Complete(Build(underlying ?? itemType, label), itemIsNullable: underlying is not null || !itemType.IsValueType);

        return contract;
    }

    // Returns the member, or null when the property is no option: a getter-only member that the document can't fill.
    private MemberContract? CreateMember(
        Type declaringType,
        JsonPropertyInfo property,
        object? instance)
    {
        string memberName = (property.AttributeProvider as MemberInfo)?.Name ?? property.Name;
        string label = TypeNames.Display(declaringType, memberName);
        bool isPopulated = property.Set is null && property.AssociatedParameter is null;

        if (isPopulated && property.ObjectCreationHandling != JsonObjectCreationHandling.Populate)
        {
            return null;
        }

        if (property.Name.Length == 0)
        {
            throw Refuse(SR.FormatContractKeyEmpty(label));
        }

        if (property.Name.Contains(':', StringComparison.Ordinal))
        {
            throw Refuse(SR.FormatContractKeyWithColon(label, property.Name));
        }

        bool startsWithItems = false;

        if (isPopulated && instance is not null)
        {
            object start = Run(() => property.Get!(instance), SR.FormatContractGetterThrows, label)
                ?? throw Refuse(SR.FormatContractGetterReturnsNull(label));

            // An array or a read-only collection can't take the items of a document.
            if (start is Array or IList { IsReadOnly: true } or IDictionary { IsReadOnly: true })
            {
                throw Refuse(SR.FormatContractPopulatedReadOnly(label));
            }

            startsWithItems = start is IEnumerable items and not string && HasItems(items);
        }

        ThrowIfNumberHandlingIsLoose(property.NumberHandling, label);

        var attributes = new MemberAttributes(property);
        var underlying = Nullable.GetUnderlyingType(property.PropertyType);
        var type = property.CustomConverter is { } converter
            ? new LeafContract(property.PropertyType, GetConverterTypeInfo(property.PropertyType, converter, label), form: null)
            : Build(underlying ?? property.PropertyType, label);

        type = WithOptionAliases(WithNullability(type, property), attributes.Get<ChoiceAliasAttribute>(), label);

        // Reads the annotation of a reference member only under RespectNullableAnnotations, because System.Text.Json
        // takes null for any reference member otherwise.
        bool isNullable = underlying is not null
            || (!property.PropertyType.IsValueType
                && !isPopulated
                && (!settings.Json.RespectNullableAnnotations || (property.AssociatedParameter?.IsNullable ?? property.IsSetNullable)));

        // Requires a constructor parameter without a default only under RespectRequiredConstructorParameters, because
        // System.Text.Json passes the default of its type otherwise.
        bool isRequired = property.IsRequired
            || (settings.Json.RespectRequiredConstructorParameters && property.AssociatedParameter is { HasDefaultValue: false });

        MemberContract member = new(property.Name, memberName, label, property, type, isNullable, isRequired, isPopulated)
        {
            StartsWithItems = startsWithItems,
            AttributeRules = [.. MemberRuleBuilder.CreateAttributeRules(attributes)],
            CountRules = [.. MemberRuleBuilder.CreateCountRules(attributes, type, label)],
            Description = attributes.Find<DescriptionAttribute>()?.Description,
            ItemRules = [.. MemberRuleBuilder.CreateItemRules(attributes, type, label, settings)],
            Required = attributes.Find<RequiredAttribute>() is { } required ? new RequiredRule(required) : null,
        };

        MemberRuleBuilder.ThrowIfLengthsContradict(member);
        return member;
    }

    private ObjectContract CreateObject(
        Type type,
        JsonTypeInfo typeInfo)
    {
        ObjectContract contract = new(type, typeInfo, settings.KeyComparer);
        _contracts[type] = contract;

        string label = TypeNames.Display(type);

        // A new instance is read for the defaults and for the object a getter-only member returns.
        object? instance = Run(() => typeInfo.CreateObject?.Invoke(), SR.FormatContractConstructorThrows, label);

        List<MemberContract> members = [];
        bool keepsUnknownKeys = false;

        foreach (var property in typeInfo.Properties)
        {
            if (property.IsExtensionData)
            {
                keepsUnknownKeys = true;
            }
            else if (CreateMember(type, property, instance) is { } member)
            {
                members.Add(member);
            }
        }

        foreach (var member in members)
        {
            member.RequiredWhen = PresenceRuleBuilder.CreateRequiredWhen(member, members, instance);
        }

        // Runs after the members are built, so a declaration the contract refuses, such as an empty enum name, gets
        // the same message on every framework.
        ThrowIfNotCreatable(typeInfo, label);

        // Takes the handling of the type over the one of the options, as JsonTypeInfo.EffectiveUnmappedMemberHandling
        // does. The extension data keeps the unknown keys either way.
        var handling = typeInfo.UnmappedMemberHandling ?? settings.Json.UnmappedMemberHandling;

        contract.Complete(
            members,
            PresenceRuleBuilder.CreateAnyOfGroups(type, members),
            [.. type.GetCustomAttributes<ValidationAttribute>(inherit: true)],
            type.GetCustomAttribute<DescriptionAttribute>()?.Description,
            keepsUnknownKeys,
            dropsUnknownKeys: !keepsUnknownKeys && handling == JsonUnmappedMemberHandling.Skip);

        return contract;
    }

    private static TypeContract? CreateScalar(Type type)
    {
        if (IntegerRanges.TryGetValue(type, out var range))
        {
            return new IntegerContract(type, range.Minimum, range.Maximum);
        }

        return Type.GetTypeCode(type) switch
        {
            TypeCode.Double => new FloatContract(type, isSingle: false),
            TypeCode.Single => new FloatContract(type, isSingle: true),
            TypeCode.Decimal => new DecimalContract(),
            TypeCode.Boolean => new BoolContract(),
            TypeCode.String => new StringContract(),
            _ => null,
        };
    }

    // Probes the key type with an empty key, because System.Text.Json only throws a NotSupportedException for a key type
    // it doesn't read once it reads a key. The empty key fails to read for most types. That failure still means the type
    // is supported, also when a converter throws an exception other than a JsonException for it, because
    // System.Text.Json only calls the converter for a key of the document.
    private SerializerKeyContract CreateSerializerKey(
        Type keyType,
        string label)
    {
        var dictionaryType = typeof(Dictionary<,>).MakeGenericType(keyType, typeof(int));
        var dictionaryTypeInfo = GetTypeInfo(dictionaryType, label);

        try
        {
            _ = JsonSerializer.Deserialize("""{"":0}""", dictionaryTypeInfo);
        }
        catch (NotSupportedException exception)
        {
            throw Refuse(SR.FormatContractDictionaryKeyType(label, TypeNames.Display(keyType)), exception);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
        }

        // Writes a key without the DictionaryKeyPolicy, because System.Text.Json reads a key without it. A converter of
        // an enum applies the policy to the keys it writes.
        var writeTypeInfo = settings.BindOptions.DictionaryKeyPolicy is null
            ? dictionaryTypeInfo
            : GetTypeInfo(dictionaryType, label, _keyWriteOptions ??= new(settings.BindOptions) { DictionaryKeyPolicy = null });

        // Leaves a key under a converter to the converter, which reads its own form, as Build does for a value.
        var form = !IsConverted(keyType) && _leafForms.TryGetValue(keyType, out var leafForm) ? leafForm : null;

        return new(keyType, dictionaryTypeInfo, writeTypeInfo, form);
    }

    // A converter declared on a member runs with options of its own, so the pass can read the value on its own.
    private JsonTypeInfo GetConverterTypeInfo(
        Type type,
        JsonConverter converter,
        string label)
    {
        JsonSerializerOptions options = new(settings.BindOptions);
        options.Converters.Insert(0, converter);

        return GetTypeInfo(type, label, options);
    }

    private JsonTypeInfo GetTypeInfo(
        Type type,
        string label,
        JsonSerializerOptions? options = null)
    {
        try
        {
            return (options ?? settings.BindOptions).GetTypeInfo(type);
        }
        catch (Exception exception) when (exception is InvalidOperationException or NotSupportedException or ArgumentException)
        {
            ThrowIfAnEnumIsInvalid(type);
            throw Refuse(SR.FormatContractRefusedBySerializer(label, exception.Message), exception);
        }
    }

    private static bool HasItems(IEnumerable collection)
    {
        var items = collection.GetEnumerator();

        try
        {
            return items.MoveNext();
        }
        finally
        {
            (items as IDisposable)?.Dispose();
        }
    }

    private static bool IsAny(Type type)
    {
        return type == typeof(object) || type == typeof(JsonElement) || typeof(JsonNode).IsAssignableFrom(type);
    }

    private bool IsConverted(Type type)
    {
        return type.GetCustomAttribute<JsonConverterAttribute>() is not null
            || settings.Json.Converters.Any(converter => converter.CanConvert(type));
    }

    // A tuple has fields, which System.Text.Json doesn't read, so it would be an object without options.
    private static bool IsTuple(Type type)
    {
        return type.IsGenericType
            && type.Namespace == "System"
            && (type.Name.StartsWith("ValueTuple`", StringComparison.Ordinal) || type.Name.StartsWith("Tuple`", StringComparison.Ordinal));
    }

    // System.Text.Json on .NET Framework refuses an empty enum name when it reads the metadata of a type with a member
    // of that enum, so the names of the enums that the members reach are checked first, which gives the message of
    // the contract on every framework.
    private void ThrowIfAnEnumIsInvalid(Type type)
    {
        var memberTypes = type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Select(static property => property.PropertyType)
            .Concat(type.GetFields(BindingFlags.Public | BindingFlags.Instance).Select(static field => field.FieldType));

        foreach (var memberType in memberTypes)
        {
            var reached = memberType.IsGenericType ? memberType.GetGenericArguments() : [memberType.GetElementType() ?? memberType];

            foreach (var candidate in reached.Append(memberType))
            {
                var enumType = Nullable.GetUnderlyingType(candidate) ?? candidate;

                if (enumType.IsEnum)
                {
                    _ = ChoiceNames.Get(enumType, settings);
                }
            }
        }
    }

    // Binds an empty object once, so a type System.Text.Json can't create, such as one with only a private
    // constructor or one whose constructor throws for a default argument, fails here instead of at the first read
    // that sets it. A missing required member is a document error, which doesn't matter here.
    private static void ThrowIfNotCreatable(
        JsonTypeInfo typeInfo,
        string label)
    {
        try
        {
            _ = JsonSerializer.Deserialize("{}"u8, typeInfo);
        }
        catch (JsonException)
        {
            // The empty object misses a required member, which only a document can set.
        }
        catch (Exception exception) when (exception is NotSupportedException or InvalidOperationException)
        {
            throw Refuse(SR.FormatContractRefusedBySerializer(label, StjMessages.WithoutPosition(exception.Message)), exception);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            throw Refuse(SR.FormatContractConstructorThrows(label, exception.Message), exception);
        }
    }

    private static void ThrowIfNumberHandlingIsLoose(
        JsonNumberHandling? numberHandling,
        string label)
    {
        if (numberHandling is { } handling && handling != JsonNumberHandling.Strict)
        {
            throw Refuse(SR.FormatContractNumberHandling(label));
        }
    }

    // Copies a collection with the items that the annotations of the member allow to be null, because List<string> and
    // List<string?> are 1 type with 1 contract. Without RespectNullableAnnotations the shared contract already takes
    // null for every reference item.
    private TypeContract WithNullability(
        TypeContract type,
        JsonPropertyInfo property)
    {
        if (!settings.Json.RespectNullableAnnotations || type is not CollectionContract)
        {
            return type;
        }

        // Reads the constructor parameter first, because System.Text.Json passes the value to it.
        var nullability = (property.AssociatedParameter?.AttributeProvider ?? property.AttributeProvider) switch
        {
            ParameterInfo info => _nullability.Create(info),
            PropertyInfo info => _nullability.Create(info),
            FieldInfo info => _nullability.Create(info),
            _ => null,
        };

        return nullability is null ? type : type.WithNullability(nullability);
    }

    private static TypeContract WithOptionAliases(
        TypeContract type,
        IReadOnlyList<ChoiceAliasAttribute> aliases,
        string label)
    {
        if (aliases.Count == 0)
        {
            return type;
        }

        return type.WithOptionAliases(aliases, label) ?? throw Refuse(SR.FormatContractAliasOnNonChoice(label));
    }
}
