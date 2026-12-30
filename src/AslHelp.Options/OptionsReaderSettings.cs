using AslHelp.Options.Contracts;
using AslHelp.Options.Json;
using AslHelp.Options.Reading;
using System;
using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace AslHelp.Options;

/// <summary>
///     Provides the settings for <see cref="OptionsReader"/> and <see cref="OptionsSchemaExporter"/>.
/// </summary>
/// <remarks>
///     Reuse an instance, because each one caches what it builds for a type.
/// </remarks>
public sealed class OptionsReaderSettings
{
    // The depth that System.Text.Json uses for a `MaxDepth` of 0.
    private const int DefaultMaxDepth = 64;

    // Parses at least this deep, so a value just past `MaxDepth` doesn't hide the other problems of a document.
    private const int MinReaderMaxDepth = 256;

    // Has a plain resolver, because `IsPopulatable` runs while the bind options are built.
    private static readonly JsonSerializerOptions _kindOptions = new() { TypeInfoResolver = new DefaultJsonTypeInfoResolver() };

    /// <summary>
    ///     Initializes a new instance of the <see cref="OptionsReaderSettings"/> class with the values of
    ///     <see cref="Default"/>.
    /// </summary>
    public OptionsReaderSettings()
        : this(CreateDefaultJson())
    {
    }

    /// <summary>
    ///     Initializes a new instance of the <see cref="OptionsReaderSettings"/> class with a copy of the specified
    ///     serializer options.
    /// </summary>
    /// <param name="json">The serializer options to copy.</param>
    /// <exception cref="ArgumentException">
    ///     <paramref name="json"/> has a <see cref="JsonSerializerOptions.ReferenceHandler"/>, or a
    ///     <see cref="JsonSerializerOptions.NumberHandling"/> other than <see cref="JsonNumberHandling.Strict"/>.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="json"/> is <see langword="null"/>.
    /// </exception>
    /// <remarks>
    ///     When <see cref="JsonSerializerOptions.AllowDuplicateProperties"/> is on, every value of a repeated key is
    ///     checked, unless a later source replaces it. A populated member takes each of them in turn.
    ///     <see cref="JsonSerializerOptions.RespectNullableAnnotations"/> also applies to the items in the declared
    ///     type of a member, such as <c>List&lt;string?&gt;</c>.
    ///     <see cref="JsonSerializerOptions.PropertyNameCaseInsensitive"/> doesn't apply to the keys of a dictionary or
    ///     extension data, or to <c>$schema</c>.
    ///     <see cref="JsonSerializerOptions.PreferredObjectCreationHandling"/> is ignored. Use a
    ///     <see cref="JsonObjectCreationHandlingAttribute"/> on a member or its declaring type instead.
    /// </remarks>
    public OptionsReaderSettings(JsonSerializerOptions json)
    {
        ArgumentNullException.ThrowIfNull(json);

        if (json.ReferenceHandler is not null)
        {
            throw new ArgumentException(SR.SettingsReferenceHandler, nameof(json));
        }

        if (json.NumberHandling != JsonNumberHandling.Strict)
        {
            throw new ArgumentException(SR.FormatSettingsNumberHandling(json.NumberHandling), nameof(json));
        }

        Json = new(json);

        // Sets a resolver, because `MakeReadOnly` throws for options without one.
        Json.TypeInfoResolver ??= new DefaultJsonTypeInfoResolver();
        Json.MakeReadOnly();

        BindOptions = new(Json)
        {
            // Allows every repeated key, because the checker already reports the ones the settings don't allow.
            AllowDuplicateProperties = true,
            // Replaces by default, because the checker treats a settable member as replaced unless an attribute populates it.
            PreferredObjectCreationHandling = JsonObjectCreationHandling.Replace,
            TypeInfoResolver = Json.TypeInfoResolver.WithAddedModifier(ResolvePopulatedMembers),
        };

        BindOptions.Converters.Add(new NativeIntegerConverter());
        BindOptions.Converters.Add(new NativeUnsignedIntegerConverter());
        BindOptions.MakeReadOnly();

        // Compares keys like System.Text.Json, because the check and the bind have to find the same member.
        KeyComparer = Json.PropertyNameCaseInsensitive ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        MaxDepth = Json.MaxDepth == 0 ? DefaultMaxDepth : Json.MaxDepth;
        // Stays below `int.MaxValue`, because `TextChecks.FindTooDeep` reads 1 level deeper.
        ReaderMaxDepth = (int)Math.Min(Math.Max(MinReaderMaxDepth, MaxDepth + 1L), int.MaxValue - 1);
        ReaderOptions = new()
        {
            AllowTrailingCommas = Json.AllowTrailingCommas,
            CommentHandling = Json.ReadCommentHandling,
            MaxDepth = ReaderMaxDepth,
        };
        DocumentOptions = new()
        {
            AllowDuplicateProperties = true,
            AllowTrailingCommas = Json.AllowTrailingCommas,
            CommentHandling = Json.ReadCommentHandling,
            MaxDepth = ReaderMaxDepth,
        };
        WriterOptions = new()
        {
            MaxDepth = ReaderMaxDepth,
            SkipValidation = true,
        };
    }

    /// <summary>
    ///     Gets the settings that a read or an export uses when none are specified.
    /// </summary>
    public static OptionsReaderSettings Default { get; } = new();

    /// <summary>
    ///     Gets a read-only copy of the serializer options the settings were created with.
    /// </summary>
    public JsonSerializerOptions Json { get; }

    /// <summary>
    ///     Gets or sets the policy that converts the C# name of an enum member, or <see langword="null"/> to keep it.
    ///     The default is <see cref="JsonNamingPolicy.KebabCaseLower"/>, which writes <c>DebugGame</c> as
    ///     <c>debug-game</c>.
    /// </summary>
    /// <remarks>
    ///     A <see cref="JsonStringEnumMemberNameAttribute"/> on a member replaces the converted name.
    ///     The policy doesn't apply to an enum with a converter.
    /// </remarks>
    public JsonNamingPolicy? ChoiceNamingPolicy { get; init; } = JsonNamingPolicy.KebabCaseLower;

    /// <summary>
    ///     Gets or sets a value indicating whether an enum member can also be written with its C# name, such as
    ///     <c>DebugGame</c>. The default is <see langword="true"/>.
    /// </summary>
    /// <remarks>
    ///     When a C# name matches the name or alias of another member, the name or alias applies.
    /// </remarks>
    public bool AllowChoiceMemberNames { get; init; } = true;

    /// <summary>
    ///     Gets or sets a value indicating whether an enum value can also be written as a number, such as <c>1</c> or
    ///     <c>"1"</c>. The default is <see langword="true"/>.
    /// </summary>
    /// <remarks>
    ///     The number has to fit the underlying type of the enum but doesn't have to be the value of a member.
    /// </remarks>
    public bool AllowChoiceNumbers { get; init; } = true;

    /// <summary>
    ///     Gets or sets a value indicating whether a <see langword="null"/> document reads as <see langword="null"/>
    ///     for an options type that is a reference type. The default is <see langword="false"/>.
    /// </summary>
    /// <remarks>
    ///     A <see cref="Nullable{T}"/> options type can always be read from a <see langword="null"/> document.
    ///     A read of several types always fails for a <see langword="null"/> document.
    /// </remarks>
    public bool AllowNullDocument { get; init; }

    /// <summary>
    ///     Gets or sets the time that a <see cref="System.ComponentModel.DataAnnotations.RegularExpressionAttribute"/>
    ///     pattern can take to match 1 value. The default is 2 seconds.
    /// </summary>
    /// <remarks>
    ///     The time applies to an attribute whose <c>MatchTimeoutInMilliseconds</c> is 0. That is the default on .NET
    ///     Framework, but the default on .NET is 2000.
    ///     Use <see cref="System.Text.RegularExpressions.Regex.InfiniteMatchTimeout"/> for no limit.
    ///     A read or an export of a type with such a pattern throws an <see cref="ArgumentOutOfRangeException"/> for a
    ///     time that <see cref="System.Text.RegularExpressions.Regex"/> doesn't support, such as 0.
    /// </remarks>
    public TimeSpan RegexMatchTimeout { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>
    ///     Gets the options that bind the checked document.
    /// </summary>
    internal JsonSerializerOptions BindOptions { get; }

    /// <summary>
    ///     Gets the choices of each enum, built on first use.
    /// </summary>
    internal ConcurrentDictionary<Type, ChoiceNames> ChoiceNames { get; } = new();

    /// <summary>
    ///     Gets the contract for each options type, built on first use.
    /// </summary>
    internal ConcurrentDictionary<Type, RootContract> Contracts { get; } = new();

    internal JsonDocumentOptions DocumentOptions { get; }

    /// <summary>
    ///     Gets the comparer for the keys of members.
    /// </summary>
    internal StringComparer KeyComparer { get; }

    /// <summary>
    ///     Gets the number of levels a value can nest.
    /// </summary>
    internal int MaxDepth { get; }

    /// <summary>
    ///     Gets the contract for each list of types in a read of several types, built on first use.
    /// </summary>
    internal ConcurrentDictionary<TypeList, RootContract> PartContracts { get; } = new();

    /// <summary>
    ///     Gets the number of levels that JSON text is parsed to.
    /// </summary>
    internal int ReaderMaxDepth { get; }

    internal JsonReaderOptions ReaderOptions { get; }

    /// <summary>
    ///     Gets the options that write the checked document.
    /// </summary>
    internal JsonWriterOptions WriterOptions { get; }

    private static JsonSerializerOptions CreateDefaultJson()
    {
        return new(JsonSerializerOptions.Strict)
        {
            // Allows repeated keys, because `Strict` doesn't.
            AllowDuplicateProperties = true,
            AllowTrailingCommas = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            ReadCommentHandling = JsonCommentHandling.Skip,
        };
    }

    private static bool IsPopulatable(JsonPropertyInfo property)
    {
        var type = property.PropertyType;

        // Needs a setter for a struct, because System.Text.Json fills a copy and sets it back.
        if (type.IsArray || (type.IsValueType && property.Set is null))
        {
            return false;
        }

        var typeInfo = _kindOptions.GetTypeInfo(type);
        return typeInfo.Kind != JsonTypeInfoKind.None && typeInfo.CreateObject is not null;
    }

    // Sets the handling on each member, because the checker doesn't read the handling of a type.
    private static void ResolvePopulatedMembers(JsonTypeInfo typeInfo)
    {
        // Leaves out a type without `CreateObject`, because System.Text.Json can't populate its members.
        if (typeInfo.Kind != JsonTypeInfoKind.Object || typeInfo.CreateObject is null)
        {
            return;
        }

        bool prefersPopulate = typeInfo.PreferredPropertyObjectCreationHandling == JsonObjectCreationHandling.Populate;

        foreach (var property in typeInfo.Properties)
        {
            if (property.Get is null
                || property.AssociatedParameter is not null
                || property.ObjectCreationHandling is not null
                || (property.Set is not null && !prefersPopulate))
            {
                continue;
            }

            if (IsPopulatable(property))
            {
                property.ObjectCreationHandling = JsonObjectCreationHandling.Populate;
            }
            else if (prefersPopulate)
            {
                // Matches System.Text.Json, which replaces a member it can't populate.
                property.ObjectCreationHandling = JsonObjectCreationHandling.Replace;
            }
        }
    }
}
