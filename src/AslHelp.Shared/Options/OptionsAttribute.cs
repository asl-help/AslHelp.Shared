using System;

namespace AslHelp.Options;

/// <summary>
///     Specifies that a type declares options, which an options document binds to.
/// </summary>
/// <remarks>
///     The members follow the rules of the serializer: public instance properties, fields opted in with
///     <c>[JsonInclude]</c>, members left out with <c>[JsonIgnore]</c> and keys renamed with <c>[JsonPropertyName]</c>.
///     A member whose type is marked too nests as a section. A list or a dictionary of a marked type nests each item.
/// </remarks>
[AttributeUsage(
    AttributeTargets.Class | AttributeTargets.Struct,
    AllowMultiple = false,
    Inherited = false)]
public sealed class OptionsAttribute : Attribute;
