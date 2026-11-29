using System;

namespace AslHelp.Options;

/// <summary>
///     Specifies another spelling an options document can use for an enum member, beside its kebab-case name.
/// </summary>
/// <param name="alias">The other spelling.</param>
[AttributeUsage(AttributeTargets.Field, AllowMultiple = false, Inherited = false)]
public sealed class ChoiceAliasAttribute(
    string alias) : Attribute
{
    /// <summary>
    ///     Gets the other spelling.
    /// </summary>
    public string Alias { get; } = alias;
}
