using AslHelp.Options.Json;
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
///     Builds the contract of a type and of every type it reaches.
/// </summary>
internal sealed class ContractBuilder(OptionsReaderSettings settings)
{
    // Matches the ISO 8601 profile of System.Text.Json, but only up to hour 23, because .NET Framework can't read 24:00.
    private const string DateTimePattern = @"\d{4}-\d{2}-\d{2}(?:T(?:[01]\d|2[0-3]):\d{2}(?::\d{2}(?:\.\d+)?)?(?:Z|[+-]\d{2}(?::\d{2})?)?)?";

    // Not shared between builds, because a contract is added before it is complete.
    private readonly Dictionary<Type, TypeContract> _contracts = [];

    // The bind options without a `DictionaryKeyPolicy`.
    private JsonSerializerOptions? _keyWriteOptions;

    // Each pattern has to read the same in .NET and JavaScript, because the reader and the schema both use it.
    // The patterns only check the form, because System.Text.Json still checks the value, such as the day of a date.
    private static readonly Dictionary<Type, LeafForm> _leafForms = new()
    {
        // Leaves out the `date-time` format, because that format needs the seconds and the offset.
        [typeof(DateTime)] = new(SR.LeafDateTime, DateTimePattern, Format: null),
        [typeof(DateTimeOffset)] = new(SR.LeafDateTime, DateTimePattern, Format: null),
        [typeof(Guid)] = new(SR.LeafGuid, "[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}", Format: "uuid"),
        // Leaves out the `uri-reference` format, because `Uri` takes any text as a relative reference.
        [typeof(Uri)] = new(SR.LeafUri, Pattern: null, Format: null),
        [typeof(TimeSpan)] = new(SR.LeafTimeSpan, @"-?(?:\d+\.)?\d{2}:\d{2}:\d{2}(?:\.\d{1,7})?", Format: null),
        [typeof(Version)] = new(SR.LeafVersion, @"\d+(?:\.\d+){1,3}", Format: null),
        // Only takes text whose unused bits are 0, because .NET fails to read other text and .NET Framework doesn't.
        [typeof(byte[])] = new(
            SR.LeafBytes,
            "(?:[A-Za-z0-9+/]{4})*(?:[A-Za-z0-9+/][AQgw]==|[A-Za-z0-9+/]{2}[AEIMQUYcgkosw048]=)?",
            Format: null,
            ContentEncoding: "base64"),
        [typeof(char)] = new(SR.LeafChar, @"[^\uD800-\uDFFF]", Format: null),
    };

    // Not shared between builds, because a `NullabilityInfoContext` isn't thread-safe.
    private readonly NullabilityInfoContext _nullability = new();

    public TypeContract Build(Type type)
    {
        return Build(type, TypeNames.Display(type));
    }

    private TypeContract Build(
        Type type,
        string label)
    {
        if (_contracts.TryGetValue(type, out var built))
        {
            // Marks the collection as recursive, because only its own items can reach it before it is complete.
            if (built is CollectionContract { IsComplete: false } collection)
            {
                collection.IsRecursive = true;
            }

            return built;
        }

        // Reads a type with a converter as 1 value, because its JSON form depends on the converter.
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
            throw ContractRefusal.Create(SR.FormatContractUnsupportedType(label, TypeNames.Display(type)));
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
            throw ContractRefusal.Create(SR.FormatContractTupleType(label, TypeNames.Display(type)));
        }

        if (typeInfo.PolymorphismOptions is not null)
        {
            throw ContractRefusal.Create(SR.FormatContractPolymorphicType(label, TypeNames.Display(type)));
        }

        ThrowIfNumberHandlingIsLoose(typeInfo.NumberHandling, label);

        return typeInfo.Kind switch
        {
            JsonTypeInfoKind.Enumerable => CreateList(type, typeInfo, label),
            JsonTypeInfoKind.Dictionary => CreateDictionary(type, typeInfo, label),
            JsonTypeInfoKind.Object when type.IsInterface || type.IsAbstract
                => throw ContractRefusal.Create(SR.FormatContractAbstractType(label, TypeNames.Display(type))),
            JsonTypeInfoKind.Object => CreateObject(type, typeInfo),
            _ => throw ContractRefusal.Create(SR.FormatContractUnsupportedType(label, TypeNames.Display(type))),
        };
    }

    private DictionaryContract CreateDictionary(
        Type type,
        JsonTypeInfo typeInfo,
        string label)
    {
        var keyType = typeInfo.KeyType!;

        // Ignores a converter for an integer or string key, because System.Text.Json reads the key itself unless `ReadAsPropertyName` is overridden.
        var key = CreateScalar(keyType) is (StringContract or IntegerContract) and var scalar ? scalar
            : keyType.IsEnum && !IsConverted(keyType) ? Build(keyType, label)
            : CreateSerializerKey(keyType, label);

        // Allows `null` for a reference value, because only a member has annotations, which `WithNullability` applies.
        var valueType = typeInfo.ElementType!;
        var underlying = Nullable.GetUnderlyingType(valueType);
        DictionaryContract contract = new(type, key, underlying ?? valueType, valueIsNullable: underlying is not null || !valueType.IsValueType);
        _contracts[type] = contract;

        contract.Complete(Build(contract.ItemType, label));

        return contract;
    }

    private ListContract CreateList(
        Type type,
        JsonTypeInfo typeInfo,
        string label)
    {
        // Allows `null` for a reference item, because only a member has annotations, which `WithNullability` applies.
        var itemType = typeInfo.ElementType!;
        var underlying = Nullable.GetUnderlyingType(itemType);
        ListContract contract = new(type, underlying ?? itemType, itemIsNullable: underlying is not null || !itemType.IsValueType);
        _contracts[type] = contract;

        contract.Complete(Build(contract.ItemType, label));

        return contract;
    }

    // Returns `null` for a getter-only member that the document can't fill, because it isn't an option.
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
            throw ContractRefusal.Create(SR.FormatContractKeyEmpty(label));
        }

        if (property.Name.Contains(':', StringComparison.Ordinal))
        {
            throw ContractRefusal.Create(SR.FormatContractKeyWithColon(label, property.Name));
        }

        bool startsWithItems = false;

        if (isPopulated && instance is not null)
        {
            object start = ContractRefusal.Guard(() => property.Get!(instance), SR.FormatContractGetterThrows, label)
                ?? throw ContractRefusal.Create(SR.FormatContractGetterReturnsNull(label));

            // Throws for an array or a read-only collection, because it can't take the items of a document.
            if (start is Array or IList { IsReadOnly: true } or IDictionary { IsReadOnly: true })
            {
                throw ContractRefusal.Create(SR.FormatContractPopulatedReadOnly(label));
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

        // Ignores the annotation without `RespectNullableAnnotations`, because System.Text.Json takes `null` for any reference member then.
        bool isNullable = underlying is not null
            || (!property.PropertyType.IsValueType
                && !isPopulated
                && (!settings.Json.RespectNullableAnnotations || (property.AssociatedParameter?.IsNullable ?? property.IsSetNullable)));

        // Requires a constructor parameter only under `RespectRequiredConstructorParameters`, because System.Text.Json passes a default otherwise.
        bool isRequired = property.IsRequired
            || (settings.Json.RespectRequiredConstructorParameters && property.AssociatedParameter is { HasDefaultValue: false });

        MemberContract member = new(property.Name, memberName, label, property, type, isNullable, isRequired, isPopulated)
        {
            StartsWithItems = startsWithItems,
            AttributeRules = [.. MemberRules.CreateAttributeRules(attributes)],
            CountRules = [.. MemberRules.CreateCountRules(attributes, type, label)],
            Description = attributes.Find<DescriptionAttribute>()?.Description,
            ItemRules = [.. MemberRules.CreateItemRules(attributes, type, label, settings)],
            Required = attributes.Find<RequiredAttribute>() is { } required ? new RequiredRule(required) : null,
        };

        MemberRules.ThrowIfLengthsContradict(member);
        return member;
    }

    private ObjectContract CreateObject(
        Type type,
        JsonTypeInfo typeInfo)
    {
        ObjectContract contract = new(type, typeInfo, settings.KeyComparer);
        _contracts[type] = contract;

        string label = TypeNames.Display(type);

        // Creates an instance to read the defaults and the objects of getter-only members from.
        object? instance = ContractRefusal.Guard(() => typeInfo.CreateObject?.Invoke(), SR.FormatContractConstructorThrows, label);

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
            member.RequiredWhen = PresenceRules.CreateRequiredWhen(member, members, instance);
        }

        // Runs after the members are built, so an invalid declaration gets the same message on every framework.
        ThrowIfNotCreatable(typeInfo, label);

        // Prefers the handling of the type, as `JsonTypeInfo.EffectiveUnmappedMemberHandling` does.
        var handling = typeInfo.UnmappedMemberHandling ?? settings.Json.UnmappedMemberHandling;

        contract.Complete(
            members,
            PresenceRules.CreateAnyOfGroups(type, members),
            [.. type.GetCustomAttributes<ValidationAttribute>(inherit: true)],
            type.GetCustomAttribute<DescriptionAttribute>()?.Description,
            keepsUnknownKeys,
            dropsUnknownKeys: !keepsUnknownKeys && handling == JsonUnmappedMemberHandling.Skip);

        return contract;
    }

    private static TypeContract? CreateScalar(Type type)
    {
        if (IntegerContract.Ranges.TryGetValue(type, out var range))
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

    private SerializerKeyContract CreateSerializerKey(
        Type keyType,
        string label)
    {
        var dictionaryType = typeof(Dictionary<,>).MakeGenericType(keyType, typeof(int));
        var dictionaryTypeInfo = GetTypeInfo(dictionaryType, label);

        try
        {
            // Reads an empty key, because System.Text.Json only throws for an unsupported key type once it reads a key.
            _ = JsonSerializer.Deserialize("""{"":0}""", dictionaryTypeInfo);
        }
        catch (NotSupportedException exception)
        {
            throw ContractRefusal.Create(SR.FormatContractDictionaryKeyType(label, TypeNames.Display(keyType)), exception);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // Ignores other failures, because a supported type can fail to read an empty key.
        }

        // Writes a key without the policy, because System.Text.Json also reads it without the policy.
        var writeTypeInfo = settings.BindOptions.DictionaryKeyPolicy is null
            ? dictionaryTypeInfo
            : GetTypeInfo(dictionaryType, label, _keyWriteOptions ??= new(settings.BindOptions) { DictionaryKeyPolicy = null });

        // Leaves out the form for a key with a converter, because the converter reads its own form.
        var form = !IsConverted(keyType) && _leafForms.TryGetValue(keyType, out var leafForm) ? leafForm : null;

        return new(keyType, dictionaryTypeInfo, writeTypeInfo, form);
    }

    // Adds the converter of a member to a copy of the options, so the value can be read without the member.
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
            throw ContractRefusal.Create(SR.FormatContractRefusedBySerializer(label, exception.Message), exception);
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

    // A `ValueTuple` only has fields, which System.Text.Json doesn't read by default.
    private static bool IsTuple(Type type)
    {
        return type.IsGenericType
            && type.Namespace == "System"
            && (type.Name.StartsWith("ValueTuple`", StringComparison.Ordinal) || type.Name.StartsWith("Tuple`", StringComparison.Ordinal));
    }

    // Checks the enum names, so an empty name gets the same message on .NET Framework, where System.Text.Json throws for it.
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

    // Binds an empty object, so a type that System.Text.Json can't create fails here and not at the first read.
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
            // Ignores a missing required member, because only a document sets it.
        }
        catch (Exception exception) when (exception is NotSupportedException or InvalidOperationException)
        {
            throw ContractRefusal.Create(SR.FormatContractRefusedBySerializer(label, StjErrors.WithoutPosition(exception.Message)), exception);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            throw ContractRefusal.Create(SR.FormatContractConstructorThrows(label, exception.Message), exception);
        }
    }

    private static void ThrowIfNumberHandlingIsLoose(
        JsonNumberHandling? numberHandling,
        string label)
    {
        if (numberHandling is { } handling && handling != JsonNumberHandling.Strict)
        {
            throw ContractRefusal.Create(SR.FormatContractNumberHandling(label));
        }
    }

    // Copies a collection, because `List<string>` and `List<string?>` are 1 type with 1 contract.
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

        return type.WithOptionAliases(aliases, label) ?? throw ContractRefusal.Create(SR.FormatContractAliasOnNonChoice(label));
    }
}
