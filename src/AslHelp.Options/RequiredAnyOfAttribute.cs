using System;
using System.Collections.Generic;

namespace AslHelp.Options;

/// <summary>
///     Specifies that an options object must set at least one of the specified options.
/// </summary>
/// <param name="keys">The keys of the options as a document writes them, such as <c>hash</c> and <c>memorySize</c>.</param>
/// <remarks>
///     An option only counts as set when it's present and not <see langword="null"/>. The rule applies to every object
///     of the type, also for the items of a list and the values of a dictionary. It needs at least two keys, and each
///     key has to be a member of the type.
/// </remarks>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, AllowMultiple = false, Inherited = true)]
public sealed class RequiredAnyOfAttribute(
    params string[] keys) : Attribute
{
    /// <summary>
    ///     Gets the keys of the options, at least one of which must be set.
    /// </summary>
    public IReadOnlyList<string> Keys { get; } = keys ?? [];
}
