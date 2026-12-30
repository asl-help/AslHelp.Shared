using AslHelp.Options.Contracts;
using System.Collections.Generic;

namespace AslHelp.Options.Reading.Checks;

/// <summary>
///     Represents the rules of a member for the value being checked.
/// </summary>
internal readonly record struct ValueRules(
    IReadOnlyList<ValueRule> Items,
    IReadOnlyList<CountRule> Counts,
    RequiredRule? Required)
{
    public static ValueRules None { get; } = new([], [], null);

    public static ValueRules Of(MemberContract member)
    {
        return new(member.ItemRules, member.CountRules, member.Required);
    }

    // Drops the counts and `[Required]`, because they only apply to the value of the member itself.
    public ValueRules ForItems()
    {
        return new(Items, [], null);
    }
}
