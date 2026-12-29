using System;
using System.Collections.Generic;

namespace AslHelp.Options;

/// <summary>
///     Specifies that at least 1 of the specified options of a type has to be set.
/// </summary>
/// <param name="members">The C# names of the options, such as <c>nameof(Hash)</c> and <c>nameof(MemorySize)</c>.</param>
/// <remarks>
///     An option that is <see langword="null"/> doesn't count as set.
///     A type with several of these attributes needs at least 1 option from each.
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
