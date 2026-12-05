using System;
using System.Collections.Generic;

namespace AslHelp.Options;

/// <summary>
///     Specifies that an options object must set at least one of the specified options.
/// </summary>
/// <param name="members">The C# names of the options, such as <c>nameof(Hash)</c> and <c>nameof(MemorySize)</c>.</param>
/// <remarks>
///     An option only counts as set when it's present and not <see langword="null"/>. The rule applies to every object
///     of the type, also for the items of a list and the values of a dictionary. Each option has to be a member of the
///     type. A type can have several of the attributes. An object then has to set an option of each. An error of a
///     document prints the keys of the options in that document.
/// </remarks>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, AllowMultiple = true, Inherited = true)]
public sealed class RequiredAnyOfAttribute(
    params string[] members) : Attribute
{
    /// <summary>
    ///     Gets the C# names of the options. At least 1 of them must be set.
    /// </summary>
    public IReadOnlyList<string> Members { get; } = members ?? [];
}
