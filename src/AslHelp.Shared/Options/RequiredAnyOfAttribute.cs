using AslHelp.Options.Binding;
using System;
using System.Collections.Generic;

namespace AslHelp.Options;

/// <summary>
///     Specifies that an options object must set at least one of the specified options.
/// </summary>
/// <param name="keys">The keys of the options, as the document writes them, such as <c>hash</c> and <c>memorySize</c>.</param>
/// <remarks>
///     <see cref="OptionsValidator.ThrowIfMissingRequired(object, string)"/> checks the mark on every object of the
///     type, including the items of a list or a dictionary, and the exported schema states it as <c>anyOf</c>.
/// </remarks>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, AllowMultiple = false, Inherited = false)]
public sealed class RequiredAnyOfAttribute(
    params string[] keys) : Attribute
{
    /// <summary>
    ///     Gets the keys of the options, at least one of which must be set.
    /// </summary>
    public IReadOnlyList<string> Keys { get; } = keys;
}
