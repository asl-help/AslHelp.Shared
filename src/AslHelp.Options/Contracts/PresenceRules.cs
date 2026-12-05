using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace AslHelp.Options.Contracts;

/// <summary>
///     Builds the <see cref="RequiredWhenAttribute"/> and <see cref="RequiredAnyOfAttribute"/> rules on the members of
///     an object.
/// </summary>
internal static class PresenceRules
{
    // Returns 1 group per [RequiredAnyOf]. A group without members is left out, because it doesn't require anything.
    public static List<IReadOnlyList<MemberContract>> CreateAnyOfGroups(
        Type type,
        List<MemberContract> members)
    {
        List<IReadOnlyList<MemberContract>> groups = [];

        foreach (var attribute in type.GetCustomAttributes<RequiredAnyOfAttribute>(inherit: true))
        {
            List<MemberContract> group = [];

            foreach (string memberName in attribute.Members)
            {
                var member = members.FirstOrDefault(member => member.MemberName == memberName)
                    ?? throw ContractRefusal.Create(SR.FormatContractRequiredAnyOfUnknownMember(TypeNames.Display(type), memberName));

                if (!group.Contains(member))
                {
                    group.Add(member);
                }
            }

            if (group.Count > 0)
            {
                groups.Add(group);
            }
        }

        return groups;
    }

    public static RequiredWhenRule? CreateRequiredWhen(
        MemberContract member,
        IReadOnlyList<MemberContract> members,
        object? instance)
    {
        if (new MemberAttributes(member.Property).Find<RequiredWhenAttribute>() is not { } attribute)
        {
            return null;
        }

        string label = member.Label;

        if (attribute.Option == member.MemberName)
        {
            throw ContractRefusal.Create(SR.FormatContractRequiredWhenSelf(label));
        }

        var decider = members.FirstOrDefault(sibling => sibling.MemberName == attribute.Option)
            ?? throw ContractRefusal.Create(SR.FormatContractRequiredWhenUnknownMember(label, attribute.Option));

        if (decider.Type is not (StringContract or BoolContract or ChoiceContract { Names.IsFlags: false }))
        {
            throw ContractRefusal.Create(SR.FormatContractRequiredWhenSiblingType(label, decider.Key));
        }

        if (attribute.Values.Count == 0)
        {
            throw ContractRefusal.Create(SR.FormatContractRequiredWhenNoValues(label));
        }

        // Without a parameterless constructor there's no new instance to read the sibling's default from.
        if (instance is null && !decider.IsRequired && decider.Property.AssociatedParameter is not { HasDefaultValue: true })
        {
            throw ContractRefusal.Create(SR.FormatContractRequiredWhenDefaultUnknown(label, decider.Key));
        }

        List<object> values = [];
        List<string> texts = [];

        foreach (object? listed in attribute.Values)
        {
            object normalized = Normalize(decider, listed)
                ?? throw ContractRefusal.Create(SR.FormatContractRequiredWhenValueType(label, listed ?? "null", decider.Key));

            if (decider.Type is ChoiceContract choice && choice.Names.FindName((ulong)normalized) is null)
            {
                throw ContractRefusal.Create(SR.FormatContractRequiredWhenValueNotMember(label, listed!, TypeNames.Display(choice.Type)));
            }

            if (!values.Contains(normalized))
            {
                values.Add(normalized);
                texts.Add(DisplayValue(decider, listed!));
            }
        }

        object? defaultValue = DefaultOf(decider, instance) is { } value ? Normalize(decider, value) : null;

        return new(decider, values, defaultValue is not null && values.Contains(defaultValue), string.Join(" or ", texts));
    }

    private static object? DefaultOf(
        MemberContract member,
        object? instance)
    {
        if (instance is not null && member.Property.Get is { } get)
        {
            return ContractRefusal.Guard(() => get(instance), SR.FormatContractGetterThrows, member.Label);
        }

        if (member.Property.AssociatedParameter is { HasDefaultValue: true } parameter)
        {
            return parameter.DefaultValue;
        }

        return member.Property.PropertyType.IsValueType ? Activator.CreateInstance(member.Property.PropertyType) : null;
    }

    private static string DisplayValue(
        MemberContract decider,
        object value)
    {
        return decider.Type is ChoiceContract choice
            ? $"\"{choice.Names.FindName(choice.Names.ToBits(value))}\""
            : value is bool flag ? (flag ? "true" : "false") : $"\"{value}\"";
    }

    // Returns the value in the form the pass compares, or null when it doesn't have the decider's type.
    private static object? Normalize(
        MemberContract decider,
        object? value)
    {
        return decider.Type switch
        {
            ChoiceContract choice when value?.GetType() == choice.Type => choice.Names.ToBits(value),
            BoolContract when value is bool flag => flag,
            StringContract when value is string text => text,
            _ => null,
        };
    }
}
