using System;

namespace AslHelp.Options;

/// <summary>
///     Specifies another name that an options document can use for an enum member.
/// </summary>
/// <remarks>
///     On an enum member, the alias applies wherever the enum is read, including <see cref="Choice"/>.
///     On an option, the alias only applies to that option and needs the constructor that takes a member.
///     The option can also be a collection of the enum or a dictionary with the enum as its key.
///     When letter case is ignored, an alias can't equal a name or another alias of the enum. An alias on an option
///     can't equal another alias of that option either.
/// </remarks>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property | AttributeTargets.Parameter, AllowMultiple = true, Inherited = true)]
public sealed class ChoiceAliasAttribute : Attribute
{
    /// <summary>
    ///     Initializes a new instance of the <see cref="ChoiceAliasAttribute"/> class for the enum member it's placed
    ///     on.
    /// </summary>
    /// <param name="alias">The other name of the member.</param>
    public ChoiceAliasAttribute(string alias)
    {
        Alias = alias;
    }

    /// <summary>
    ///     Initializes a new instance of the <see cref="ChoiceAliasAttribute"/> class for the specified enum value.
    /// </summary>
    /// <param name="member">
    ///     The value that the alias stands for, such as <c>DayOfWeek.Monday</c>. It doesn't have to be a declared
    ///     member.
    /// </param>
    /// <param name="alias">The other name of the value.</param>
    public ChoiceAliasAttribute(
        object member,
        string alias)
    {
        Member = member;
        Alias = alias;
    }

    /// <summary>
    ///     Gets the other name.
    /// </summary>
    public string Alias { get; }

    /// <summary>
    ///     Gets the value that the alias stands for, or <see langword="null"/> for the member that the attribute is
    ///     placed on.
    /// </summary>
    public object? Member { get; }
}
