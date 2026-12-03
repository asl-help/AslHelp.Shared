using AslHelp.Options.Contracts;
using AslHelp.Options.Reading;
using System;
using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace AslHelp.Options;

/// <summary>
///     Provides the settings that <see cref="OptionsReader"/> reads a document with and
///     <see cref="OptionsSchemaExporter"/> exports a schema with.
/// </summary>
/// <remarks>
///     An instance builds the contract of each options type once and caches it, as a <see cref="JsonSerializerOptions"/>
///     caches its metadata. Create an instance once and reuse it, because a new instance builds every contract again.
/// </remarks>
public sealed class OptionsReaderSettings
{
    /// <summary>
    ///     The deepest a value can nest, which the pass checks and the bind allows.
    /// </summary>
    internal const int MaxDepth = 64;

    /// <summary>
    ///     The deepest JSON text can nest for the readers that parse it, well above <see cref="MaxDepth"/>.
    /// </summary>
    /// <remarks>
    ///     Parsing takes time that grows with the square of the depth, so text past this depth fails right away and the
    ///     read reports it as nested too deep, instead of taking minutes for a small file of brackets.
    /// </remarks>
    internal const int ReaderMaxDepth = 256;

    // Resolves the kind of a type with a plain resolver, because the modifier runs while the bind options are built.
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
    ///     Initializes a new instance of the <see cref="OptionsReaderSettings"/> class with a copy of serializer
    ///     options.
    /// </summary>
    /// <param name="json">The options to copy. The constructor doesn't change them.</param>
    /// <remarks>
    ///     <para>
    ///         The reader and the exporter use <see cref="JsonSerializerOptions.Converters"/>,
    ///         <see cref="JsonSerializerOptions.TypeInfoResolver"/>, <see cref="JsonSerializerOptions.PropertyNamingPolicy"/>,
    ///         <see cref="JsonSerializerOptions.IncludeFields"/> and
    ///         <see cref="JsonSerializerOptions.RespectRequiredConstructorParameters"/>. A type with a converter in the
    ///         options is read as 1 value, like a type with a <see cref="JsonConverterAttribute"/>. Every other option
    ///         reaches the metadata and the bind of System.Text.Json unchanged.
    ///     </para>
    ///     <para>
    ///         The reader ignores <see cref="JsonSerializerOptions.PropertyNameCaseInsensitive"/>,
    ///         <see cref="JsonSerializerOptions.UnmappedMemberHandling"/>, <see cref="JsonSerializerOptions.MaxDepth"/>,
    ///         <see cref="JsonSerializerOptions.AllowDuplicateProperties"/>,
    ///         <see cref="JsonSerializerOptions.RespectNullableAnnotations"/>,
    ///         <see cref="JsonSerializerOptions.PreferredObjectCreationHandling"/>,
    ///         <see cref="JsonSerializerOptions.ReadCommentHandling"/> and
    ///         <see cref="JsonSerializerOptions.AllowTrailingCommas"/>. It always matches keys exactly, refuses unknown
    ///         and repeated keys, refuses null for a member that isn't nullable, replaces the value of a member with a
    ///         setter, stops at a depth of 64 and reads comments and trailing commas.
    ///     </para>
    /// </remarks>
    /// <exception cref="ArgumentException">
    ///     <paramref name="json"/> has a <see cref="JsonSerializerOptions.ReferenceHandler"/> or a
    ///     <see cref="JsonSerializerOptions.NumberHandling"/> other than <see cref="JsonNumberHandling.Strict"/>.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="json"/> is <see langword="null"/>.
    /// </exception>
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

        // Fills in the reflection resolver that System.Text.Json falls back to, because MakeReadOnly throws for options
        // without a resolver.
        Json = new(json);
        Json.TypeInfoResolver ??= new DefaultJsonTypeInfoResolver();
        Json.MakeReadOnly();

        // Allows repeated keys at the bind, because the checker reports them itself. That way a key of the document
        // replaces the entry a getter-only dictionary starts with, as a later source replaces an entry of an earlier one.
        // Matches keys exactly and replaces settable members, because the checker writes exact keys and checks a
        // settable member as replaced.
        BindOptions = new(Json)
        {
            AllowDuplicateProperties = true,
            MaxDepth = MaxDepth,
            PreferredObjectCreationHandling = JsonObjectCreationHandling.Replace,
            PropertyNameCaseInsensitive = false,
            TypeInfoResolver = Json.TypeInfoResolver.WithAddedModifier(PopulateGetterOnlyMembers),
        };

        BindOptions.Converters.Add(new NativeIntegerConverter());
        BindOptions.Converters.Add(new NativeUnsignedIntegerConverter());
        BindOptions.MakeReadOnly();
    }

    /// <summary>
    ///     Gets the settings that the overloads without settings use.
    /// </summary>
    /// <value>
    ///     Keys in camel case that match exactly, unknown and repeated keys refused, comments and trailing commas
    ///     allowed, and a match timeout of 2 seconds.
    /// </value>
    public static OptionsReaderSettings Default { get; } = new();

    /// <summary>
    ///     Gets the serializer options that the contract of a type is built from.
    /// </summary>
    /// <value>
    ///     A read-only copy of the options the instance was created with.
    /// </value>
    public JsonSerializerOptions Json { get; }

    /// <summary>
    ///     Gets or sets the time a pattern of <see cref="System.ComponentModel.DataAnnotations.RegularExpressionAttribute"/>
    ///     can take to match 1 value.
    /// </summary>
    /// <value>
    ///     The time a match can take or <see cref="System.Text.RegularExpressions.Regex.InfiniteMatchTimeout"/> for no
    ///     limit. The default is 2 seconds.
    /// </value>
    /// <remarks>
    ///     <para>
    ///         It only applies to an attribute whose <c>MatchTimeoutInMilliseconds</c> is 0. On .NET Framework an
    ///         attribute starts at 0, so the time applies to every pattern that doesn't set its own. On .NET an attribute
    ///         starts at 2000, so the time only applies to a pattern whose attribute sets 0.
    ///     </para>
    ///     <para>
    ///         A match that takes longer is a <see cref="Errors.OptionsErrorKind.PatternTimeout"/> error. A read or
    ///         export of a type with such a pattern throws an <see cref="ArgumentOutOfRangeException"/> when
    ///         <see cref="System.Text.RegularExpressions.Regex"/> refuses the time, such as 0 or a negative time.
    ///     </para>
    /// </remarks>
    public TimeSpan RegexMatchTimeout { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>
    ///     Gets the options that bind the checked document. They copy <see cref="Json"/>, allow repeated keys, match
    ///     keys exactly, replace the value of a settable member, stop at <see cref="MaxDepth"/>, convert native integers
    ///     and populate getter-only members.
    /// </summary>
    internal JsonSerializerOptions BindOptions { get; }

    /// <summary>
    ///     Gets the choices of each enum, built on first use.
    /// </summary>
    internal ConcurrentDictionary<Type, ChoiceNames> ChoiceNames { get; } = new();

    /// <summary>
    ///     Gets the contract of each type of a read of 1 type, built on first use.
    /// </summary>
    internal ConcurrentDictionary<Type, RootContract> Contracts { get; } = new();

    /// <summary>
    ///     Gets the contract of each list of types of a read of several types, built on first use.
    /// </summary>
    internal ConcurrentDictionary<TypeList, RootContract> PartContracts { get; } = new();

    // Starts from the strict preset of System.Text.Json, which refuses unknown and repeated keys and null for a member
    // that isn't nullable.
    private static JsonSerializerOptions CreateDefaultJson()
    {
        return new(JsonSerializerOptions.Strict)
        {
            AllowTrailingCommas = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            ReadCommentHandling = JsonCommentHandling.Skip,
        };
    }

    // Reads the kind of the type from a plain resolver, since only an object, a list or a dictionary that STJ can
    // create can be filled.
    private static bool IsPopulatable(Type type)
    {
        if (type.IsValueType || type.IsArray)
        {
            return false;
        }

        var typeInfo = _kindOptions.GetTypeInfo(type);
        return typeInfo.Kind != JsonTypeInfoKind.None && typeInfo.CreateObject is not null;
    }

    // Lets the document fill the section, list or dictionary that a getter-only member returns. The
    // declaring type needs a parameterless constructor, because System.Text.Json can't populate a member of an object
    // it builds through a constructor with parameters. A member marked Replace stays out.
    private static void PopulateGetterOnlyMembers(JsonTypeInfo typeInfo)
    {
        if (typeInfo.Kind != JsonTypeInfoKind.Object || typeInfo.CreateObject is null)
        {
            return;
        }

        foreach (var property in typeInfo.Properties)
        {
            if (property.Set is null
                && property.Get is not null
                && property.AssociatedParameter is null
                && property.ObjectCreationHandling is null
                && IsPopulatable(property.PropertyType))
            {
                property.ObjectCreationHandling = JsonObjectCreationHandling.Populate;
            }
        }
    }
}
