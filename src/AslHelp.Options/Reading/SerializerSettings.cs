using System;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace AslHelp.Options.Reading;

/// <summary>
///     Provides the one set of serializer options that the contract and the final bind use.
/// </summary>
/// <remarks>
///     The options start from <see cref="JsonSerializerOptions.Strict"/>. They have no comment or trailing comma
///     settings, because System.Text.Json only ever reads the document the pass has checked and written again.
/// </remarks>
internal static class SerializerSettings
{
    /// <summary>
    ///     The deepest a value can nest, which the pass checks and the bind allows.
    /// </summary>
    public const int MaxDepth = 64;

    /// <summary>
    ///     The deepest JSON text can nest for the readers that parse it, well above <see cref="MaxDepth"/>.
    /// </summary>
    /// <remarks>
    ///     Parsing takes time that grows with the square of the depth, so text past this depth fails right away and the
    ///     read reports it as nested too deep, instead of taking minutes for a small file of brackets.
    /// </remarks>
    public const int ReaderMaxDepth = 256;

    // A plain resolver, so the kind of a type can be asked for while the real options are still being built.
    private static readonly JsonSerializerOptions _kindOptions = new() { TypeInfoResolver = new DefaultJsonTypeInfoResolver() };

    public static JsonSerializerOptions Options { get; } = Create();

    private static JsonSerializerOptions Create()
    {
        // The pass reports duplicate keys itself, so the bind allows them. That way a key of the document replaces the
        // entry a getter-only dictionary starts with, as a later source replaces an entry of an earlier one.
        JsonSerializerOptions options = new(JsonSerializerOptions.Strict)
        {
            AllowDuplicateProperties = true,
            MaxDepth = MaxDepth,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { PopulateGetterOnlyMembers } },
        };

        options.Converters.Add(new NativeIntegerConverter());
        options.Converters.Add(new NativeUnsignedIntegerConverter());
        options.MakeReadOnly();

        return options;
    }

    // Lets the document fill the object a getter-only member returns: a section, a list or a dictionary. The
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

    // Asks a plain resolver for the kind of the type, since only an object, a list or a dictionary that STJ can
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
}
