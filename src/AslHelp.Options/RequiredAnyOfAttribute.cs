using System;
using System.Collections.Generic;

namespace AslHelp.Options;

/// <summary>
///     Specifies that an options object must set at least 1 of the specified options.
/// </summary>
/// <param name="members">The C# names of the options, such as <c>nameof(Hash)</c> and <c>nameof(MemorySize)</c>.</param>
/// <remarks>
///     An option only counts as set when it's present and not <see langword="null"/>. The rule applies to every object
///     of the type, including list items and dictionary values. Each option has to be a member of that type. An object
///     of a type with several of these attributes has to set at least 1 option from each. An error message contains the
///     keys of the options as the document writes them.
/// </remarks>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, AllowMultiple = true, Inherited = true)]
public sealed class RequiredAnyOfAttribute(
    params string[] members) : Attribute
{
    /// <summary>
    ///     Gets the C# names of the options.
    /// </summary>
    public IReadOnlyList<string> Members { get; } = members ?? [];
}
