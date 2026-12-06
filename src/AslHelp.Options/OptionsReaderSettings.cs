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
///     An instance builds the contract for each options type once and caches it, like a
///     <see cref="JsonSerializerOptions"/> caches its metadata. Reuse 1 instance, because a new instance builds every
///     contract again.
/// </remarks>
public sealed class OptionsReaderSettings
{
    // System.Text.Json reads a MaxDepth of 0 as this depth.
    private const int DefaultMaxDepth = 64;

    // The readers that parse JSON text always allow this depth.
    private const int MinReaderMaxDepth = 256;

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
    ///         <see cref="JsonSerializerOptions.PropertyNameCaseInsensitive"/>, <see cref="JsonSerializerOptions.IncludeFields"/>,
    ///         <see cref="JsonSerializerOptions.RespectNullableAnnotations"/>,
    ///         <see cref="JsonSerializerOptions.RespectRequiredConstructorParameters"/>,
    ///         <see cref="JsonSerializerOptions.UnmappedMemberHandling"/>, <see cref="JsonSerializerOptions.AllowDuplicateProperties"/>,
    ///         <see cref="JsonSerializerOptions.MaxDepth"/>, <see cref="JsonSerializerOptions.ReadCommentHandling"/> and
    ///         <see cref="JsonSerializerOptions.AllowTrailingCommas"/>. A type with a converter in the options reads as 1
    ///         value, like a type with a <see cref="JsonConverterAttribute"/>. Every other option reaches the
    ///         System.Text.Json metadata and bind unchanged.
    ///     </para>
    ///     <para>
    ///         When <see cref="JsonSerializerOptions.AllowDuplicateProperties"/> is on, a key that 1 document sets twice
    ///         takes the last value, but the reader checks every value because System.Text.Json converts every value. A
    ///         section, dictionary or list that System.Text.Json populates takes the keys or items of every value
    ///         instead. When it's off, a repeated key is a <see cref="Errors.OptionsErrorKind.DuplicateKey"/> error,
    ///         unless the type drops unknown keys and the key is one of them. Dictionary keys count as the same after
    ///         conversion, such as <c>"1"</c> and <c>"0x1"</c> for an integer key or <c>"1"</c> and <c>"1.0"</c> for a
    ///         <see cref="double"/> key. An untyped value such as a <see cref="JsonElement"/> keeps a repeated key as
    ///         written.
    ///     </para>
    ///     <para>
    ///         Member keys match in any letter case when <see cref="JsonSerializerOptions.PropertyNameCaseInsensitive"/>
    ///         is on, as in System.Text.Json, but dictionary keys, <see cref="JsonExtensionDataAttribute"/> keys and
    ///         <c>$schema</c> stay exact. A <see cref="JsonSerializerOptions.MaxDepth"/> of 0 means 64. A value that nests
    ///         deeper than the thread stack allows is a <see cref="Errors.OptionsErrorKind.TooDeep"/> error at any
    ///         <see cref="JsonSerializerOptions.MaxDepth"/>. <see cref="JsonSerializerOptions"/> throws for
    ///         <see cref="JsonCommentHandling.Allow"/>, so the reader either skips comments or fails on them.
    ///     </para>
    ///     <para>
    ///         When <see cref="JsonSerializerOptions.RespectNullableAnnotations"/> is off, a member, item or value of a
    ///         reference type takes null, as in System.Text.Json. When it's on, a reference only takes null where the
    ///         nullable annotation of its member allows it. Unlike System.Text.Json, this also applies to collection
    ///         items, such as the <c>?</c> in <c>List&lt;string?&gt;</c>. A collection that a member doesn't reach
    ///         through its type arguments, such as the root or a class that derives from <c>List&lt;string&gt;</c>,
    ///         takes null for its items because it doesn't have annotations for them.
    ///     </para>
    ///     <para>
    ///         The reader ignores <see cref="JsonSerializerOptions.PreferredObjectCreationHandling"/> and replaces the
    ///         value of a member with a setter, unless a <see cref="JsonObjectCreationHandlingAttribute"/> on the member
    ///         or its type populates it.
    ///     </para>
    /// </remarks>
    /// <exception cref="ArgumentException">
    ///     <paramref name="json"/> sets a <see cref="JsonSerializerOptions.ReferenceHandler"/>, or a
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

        // Allows repeated keys at the bind, because the checker itself reports a repeat that the settings don't allow.
        // It writes each key once, except the key of a populated list, which it writes once for each value of the list.
        // So the option reaches that list and an untyped value, which keeps its keys as written. It also lets a key of
        // the document replace the entry a getter-only dictionary starts with, as a later source replaces an entry of an
        // earlier one. Replaces a settable member that no attribute populates, because the checker checks such a member
        // as replaced. Keeps the key case of Json, so System.Text.Json throws for 2 keys that only differ in case when it
        // builds the metadata.
        BindOptions = new(Json)
        {
            AllowDuplicateProperties = true,
            PreferredObjectCreationHandling = JsonObjectCreationHandling.Replace,
            TypeInfoResolver = Json.TypeInfoResolver.WithAddedModifier(ResolvePopulatedMembers),
        };

        BindOptions.Converters.Add(new NativeIntegerConverter());
        BindOptions.Converters.Add(new NativeUnsignedIntegerConverter());
        BindOptions.MakeReadOnly();

        // Uses the comparer System.Text.Json builds its property cache with in JsonTypeInfo.ConfigureProperties.
        KeyComparer = Json.PropertyNameCaseInsensitive ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        MaxDepth = Json.MaxDepth == 0 ? DefaultMaxDepth : Json.MaxDepth;
        // Keeps the depth below int.MaxValue because TextChecks.FindTooDeep reads 1 level past it. A MaxDepth of
        // int.MaxValue is valid for System.Text.Json.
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
    ///     Gets the settings that the overloads without settings use.
    /// </summary>
    /// <value>
    ///     Keys are in camel case and match exactly. An unknown key and a <see langword="null"/> document are errors. A
    ///     repeated key takes its last value. A <see langword="null"/> value only reads where a nullable annotation
    ///     allows it. Comments and trailing commas are allowed. Enum values read by their kebab case name, C# name or
    ///     number. A pattern match times out after 2 seconds.
    /// </value>
    public static OptionsReaderSettings Default { get; } = new();

    /// <summary>
    ///     Gets or sets whether an enum value also reads from the C# name of a member, such as <c>DebugGame</c>, in any
    ///     ASCII letter case.
    /// </summary>
    /// <value>
    ///     <see langword="true"/> to read the C# names too, as <see cref="JsonStringEnumConverter"/> reads them. The
    ///     default is <see langword="true"/>.
    /// </value>
    /// <remarks>
    ///     A name from <see cref="ChoiceNamingPolicy"/> or an alias takes precedence over a C# name that matches it in
    ///     another letter case.
    /// </remarks>
    public bool AllowChoiceMemberNames { get; init; } = true;

    /// <summary>
    ///     Gets or sets whether an enum value also reads from a number of its underlying type.
    /// </summary>
    /// <value>
    ///     <see langword="true"/> to read a JSON number such as <c>1</c> or a string such as <c>"1"</c>, as
    ///     <see cref="JsonStringEnumConverter"/> reads them. The default is <see langword="true"/>.
    /// </value>
    /// <remarks>
    ///     A number reads if it fits the underlying type, even when no member has that value.
    /// </remarks>
    public bool AllowChoiceNumbers { get; init; } = true;

    /// <summary>
    ///     Gets or sets whether a <see langword="null"/> document reads as <see langword="null"/> for an options type
    ///     that's a reference type.
    /// </summary>
    /// <value>
    ///     <see langword="true"/> to read a <see langword="null"/> document as <see langword="null"/>, as
    ///     System.Text.Json reads it. The default is <see langword="false"/>, because <c>Read&lt;Options?&gt;</c> and
    ///     <c>Read&lt;Options&gt;</c> pass the same type, so the reader can't check the <c>?</c>.
    /// </value>
    /// <remarks>
    ///     A <see cref="Nullable{T}"/> options type always takes a <see langword="null"/> document. A struct and a read
    ///     of several types always fail for it.
    /// </remarks>
    public bool AllowNullDocument { get; init; }

    /// <summary>
    ///     Gets or sets the policy that converts the C# name of an enum member to the name a document writes.
    /// </summary>
    /// <value>
    ///     The policy, or <see langword="null"/> to take the C# names. The default is
    ///     <see cref="JsonNamingPolicy.KebabCaseLower"/>, so <c>DebugGame</c> is <c>debug-game</c>.
    /// </value>
    /// <remarks>
    ///     A <see cref="JsonStringEnumMemberNameAttribute"/> on a member replaces the converted name. Names match in any
    ///     ASCII letter case. An enum with a converter, from a <see cref="JsonConverterAttribute"/> or
    ///     <see cref="JsonSerializerOptions.Converters"/>, reads through that converter instead.
    /// </remarks>
    public JsonNamingPolicy? ChoiceNamingPolicy { get; init; } = JsonNamingPolicy.KebabCaseLower;

    /// <summary>
    ///     Gets the serializer options that contracts are built from.
    /// </summary>
    /// <value>
    ///     A read-only copy of the options the instance was created with.
    /// </value>
    public JsonSerializerOptions Json { get; }

    /// <summary>
    ///     Gets or sets the time that a
    ///     <see cref="System.ComponentModel.DataAnnotations.RegularExpressionAttribute"/> pattern can take to match 1
    ///     value.
    /// </summary>
    /// <value>
    ///     The time, or <see cref="System.Text.RegularExpressions.Regex.InfiniteMatchTimeout"/> for no limit. The
    ///     default is 2 seconds.
    /// </value>
    /// <remarks>
    ///     <para>
    ///         The time only applies to an attribute whose <c>MatchTimeoutInMilliseconds</c> is 0. On .NET Framework that's
    ///         every attribute that doesn't set a timeout. On .NET it's only an attribute that sets 0, because the property
    ///         starts at 2000 there.
    ///     </para>
    ///     <para>
    ///         A match that takes longer is a <see cref="Errors.OptionsErrorKind.PatternTimeout"/> error. Reading or
    ///         exporting a type with such a pattern throws an <see cref="ArgumentOutOfRangeException"/> when the time
    ///         isn't valid for <see cref="System.Text.RegularExpressions.Regex"/>, such as 0 or a negative time.
    ///     </para>
    /// </remarks>
    public TimeSpan RegexMatchTimeout { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>
    ///     Gets the options that bind the checked document: a copy of <see cref="Json"/> that allows repeated keys,
    ///     replaces the value of a settable member, converts native integers and populates getter-only members.
    /// </summary>
    /// <remarks>
    ///     Each member of a type that prefers to populate uses the handling System.Text.Json picks for that member.
    /// </remarks>
    internal JsonSerializerOptions BindOptions { get; }

    /// <summary>
    ///     Gets the choices for each enum, built on first use.
    /// </summary>
    internal ConcurrentDictionary<Type, ChoiceNames> ChoiceNames { get; } = new();

    /// <summary>
    ///     Gets the contract for each type that a read of 1 type binds, built on first use.
    /// </summary>
    internal ConcurrentDictionary<Type, RootContract> Contracts { get; } = new();

    /// <summary>
    ///     Gets the options that parse a document, with the comment and trailing comma handling of <see cref="Json"/>,
    ///     repeated keys allowed and a depth limit of <see cref="ReaderMaxDepth"/>.
    /// </summary>
    internal JsonDocumentOptions DocumentOptions { get; }

    /// <summary>
    ///     Gets the comparer for member keys, which ignores letter case when
    ///     <see cref="JsonSerializerOptions.PropertyNameCaseInsensitive"/> is on.
    /// </summary>
    internal StringComparer KeyComparer { get; }

    /// <summary>
    ///     Gets the deepest level a value can nest at, which the pass checks and the bind allows:
    ///     <see cref="JsonSerializerOptions.MaxDepth"/>, with 0 read as 64.
    /// </summary>
    internal int MaxDepth { get; }

    /// <summary>
    ///     Gets the contract for each list of types in a read of several types, built on first use.
    /// </summary>
    internal ConcurrentDictionary<TypeList, RootContract> PartContracts { get; } = new();

    /// <summary>
    ///     Gets the depth limit of the readers that parse JSON text: the larger of 256 and <see cref="MaxDepth"/> + 1, up
    ///     to <see cref="int.MaxValue"/> - 1.
    /// </summary>
    /// <remarks>
    ///     Text 1 level past <see cref="MaxDepth"/> still parses, so the pass can report the first value that's too deep
    ///     with its position. Text past this depth fails right away as nested too deep, because parsing time grows with
    ///     the square of the depth.
    /// </remarks>
    internal int ReaderMaxDepth { get; }

    /// <summary>
    ///     Gets the options that read JSON text token by token, with the comments, trailing commas and depth of
    ///     <see cref="DocumentOptions"/>.
    /// </summary>
    internal JsonReaderOptions ReaderOptions { get; }

    /// <summary>
    ///     Gets the options that write the checked document and the buffers of a read, with the depth of
    ///     <see cref="ReaderOptions"/> and without validation.
    /// </summary>
    /// <remarks>
    ///     A writer throws for a value deeper than its depth limit, even without validation. A depth limit of 0 means
    ///     1000.
    /// </remarks>
    internal JsonWriterOptions WriterOptions { get; }

    // Starts from the strict preset of System.Text.Json, which doesn't allow unknown keys or null for a member that isn't
    // nullable. Allows repeated keys again, as plain System.Text.Json allows them.
    private static JsonSerializerOptions CreateDefaultJson()
    {
        return new(JsonSerializerOptions.Strict)
        {
            AllowDuplicateProperties = true,
            AllowTrailingCommas = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            ReadCommentHandling = JsonCommentHandling.Skip,
        };
    }

    // Reads the kind of the type from a plain resolver, since only an object, a list or a dictionary that STJ can
    // create can be filled. A struct needs a setter, because STJ fills a copy and sets it back.
    private static bool IsPopulatable(JsonPropertyInfo property)
    {
        var type = property.PropertyType;

        if (type.IsArray || (type.IsValueType && property.Set is null))
        {
            return false;
        }

        var typeInfo = _kindOptions.GetTypeInfo(type);
        return typeInfo.Kind != JsonTypeInfoKind.None && typeInfo.CreateObject is not null;
    }

    // Lets the document fill the section, list or dictionary that a getter-only member returns. The declaring type needs
    // a parameterless constructor, because System.Text.Json can't populate a member of an object it builds through a
    // constructor with parameters. A member marked Replace stays out. Sets the handling that a type marked with
    // JsonObjectCreationHandlingAttribute prefers on each of its members, because the checker only reads the handling of
    // a member. System.Text.Json falls back to Replace for a member it can't populate, so the member gets Replace.
    private static void ResolvePopulatedMembers(JsonTypeInfo typeInfo)
    {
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
                property.ObjectCreationHandling = JsonObjectCreationHandling.Replace;
            }
        }
    }
}
