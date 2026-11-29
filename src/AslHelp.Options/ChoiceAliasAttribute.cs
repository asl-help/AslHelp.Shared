using System;

namespace AslHelp.Options;

/// <summary>
///     Specifies another name that an options document can use for an enum member.
/// </summary>
/// <remarks>
///     <para>
///         On a member of an enum you own, use the constructor that only takes the alias. The alias then applies
///         wherever the enum is read, <see cref="Choice"/> included.
///     </para>
///     <para>
///         For an enum from another assembly, put the attribute on the option instead, once per alias, and name the
///         member it stands for. Those aliases only apply to that option, also when the option is a nullable enum, a
///         list or a set of the enum or a dictionary keyed by it. They add to the aliases the enum declares itself.
///     </para>
///     <para>
///         An alias matches in any ASCII letter case, like a name, so an alias can't be equal to another name or alias
///         of the same option when letter case is ignored.
///     </para>
/// </remarks>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property | AttributeTargets.Parameter, AllowMultiple = true, Inherited = true)]
public sealed class ChoiceAliasAttribute : Attribute
{
    /// <summary>
    ///     Initializes a new instance of the <see cref="ChoiceAliasAttribute"/> class for the enum member it's placed on.
    /// </summary>
    /// <param name="alias">The other name of the member.</param>
    public ChoiceAliasAttribute(string alias)
    {
        Alias = alias;
    }

    /// <summary>
    ///     Initializes a new instance of the <see cref="ChoiceAliasAttribute"/> class for a member of the enum of the
    ///     option it's placed on.
    /// </summary>
    /// <param name="member">The enum member that the alias stands for, such as <c>DayOfWeek.Monday</c>.</param>
    /// <param name="alias">The other name of the member.</param>
    public ChoiceAliasAttribute(
        object member,
        string alias)
    {
        Member = member;
        Alias = alias;
    }

    /// <summary>
    ///     Gets the other name of the member.
    /// </summary>
    public string Alias { get; }

    /// <summary>
    ///     Gets the enum member that the alias stands for, or <see langword="null"/> when the attribute is placed on the
    ///     member itself.
    /// </summary>
    public object? Member { get; }
}
