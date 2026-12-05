using AslHelp.Options.Contracts;
using System.Collections.Generic;

namespace AslHelp.Options.Reading.Checks;

/// <summary>
///     The item rules of a member and the count rules that apply to its own value.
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

    // An item of a list or a dictionary keeps the item rules, while the counts and [Required] only apply to the
    // member's own value.
    public ValueRules ForItems()
    {
        return new(Items, [], null);
    }
}
