using AslHelp.Options.Contracts;
using AslHelp.Options.Errors;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AslHelp.Options.Reading.Checks;

/// <summary>
///     Checks and writes the merged keys of a section, then runs the rules of the section on them.
/// </summary>
/// <remarks>
///     The value of each member goes back to <see cref="DocumentChecker.CheckSlot"/>, because a member can be of any
///     type, also a section.
/// </remarks>
internal static class SectionChecker
{
    public static void CheckSection(
        DocumentChecker checker,
        List<Entry> entries,
        ObjectContract section,
        OptionsPath path,
        Anchor anchor,
        int depth,
        bool isRoot,
        object? start)
    {
        var context = checker.Context;
        var grouping = new SectionEntries(section, path, isRoot, context.AllowsDuplicateKeys);
        grouping.Add(entries);

        // The rules of a bound section only run on a complete section, which a value that another source replaces
        // isn't.
        if (!section.IsValidated || !context.ChecksPresence)
        {
            WriteSection(checker, section, grouping, path, depth);
            CheckObjectRules(context, section, grouping, path, anchor);
            return;
        }

        CheckWithObjectRules(checker, section, grouping, path, anchor, depth, start);
    }

    private static void CheckGroup(
        DocumentChecker checker,
        MemberGroup group,
        ObjectContract owner,
        OptionsPath memberPath,
        int depth)
    {
        var context = checker.Context;
        var member = group.Member;
        var values = group.All;

        // A section is written one way in each source: spelled out, or through colon keys.
        foreach (int source in values.Where(static value => value.IsColon).Select(static value => value.Source).Distinct().ToList())
        {
            if (values.Exists(value => !value.IsColon && value.Source == source))
            {
                var colon = values.First(value => value.IsColon && value.Source == source);
                context.Report(OptionsError.ColonKeyConflict(memberPath.ToString(), colon.RawKey), source, colon.Place, PlaceToken.Key);
                values = values.FindAll(value => value.Source != source);
            }
        }

        if (values.Count == 0)
        {
            return;
        }

        // Only the rules of a bound section and the places of the items of a list need the start object, because the
        // check of a value doesn't depend on it.
        bool needsStart = member.Type is ObjectContract { IsValidated: true }
            || (context.Places is not null && member is { StartsWithItems: true, Type: ListContract });
        object? start = needsStart && member.Property.ObjectCreationHandling == JsonObjectCreationHandling.Populate
            ? StartOf(context, member, owner)
            : null;

        context.Writer.WritePropertyName(member.Key);
        checker.CheckSlot(values, member.Type, member.IsNullable, ValueRules.Of(member), member, memberPath, depth, start: start);
    }

    private static void CheckObjectRules(
        CheckContext context,
        ObjectContract section,
        SectionEntries grouping,
        OptionsPath path,
        Anchor anchor)
    {
        if (!context.ChecksPresence)
        {
            return;
        }

        foreach (var member in section.Members)
        {
            if ((member.IsRequired || member.Required is not null) && !grouping.IsPresent(member))
            {
                context.ReportAbsent(ValueRuleChecker.MissingRequired(member, path.Append(member.Key)), anchor);
            }
        }

        foreach (var member in section.Members)
        {
            if (member.RequiredWhen is { } rule
                && !grouping.IsSet(member)
                && grouping.IsPresent(member) is var present
                && IsRequiredBy(rule, grouping))
            {
                var error = OptionsError.MissingRequiredWhen(
                    path.Append(member.Key).ToString(),
                    path.Append(rule.Decider.Key).ToString(),
                    rule.ValueTexts);
                var direct = grouping.DirectOf(member);

                if (present && direct is { } entry)
                {
                    context.Report(error, entry.Source, entry.Place, PlaceToken.Value);
                }
                else
                {
                    context.ReportAbsent(error, anchor);
                }
            }
        }

        foreach (var anyOf in section.AnyOfGroups)
        {
            if (!anyOf.Any(grouping.IsSet))
            {
                string keys = string.Join(", ", anyOf.Select(static member => member.Key));
                context.ReportAbsent(OptionsError.MissingAnyOf(path.ToString(), keys), anchor);
            }
        }
    }

    // An unknown key of an open object takes any value, which goes into the extension data unless it's dropped. The
    // pass doesn't check a value that a later source replaces. System.Text.Json doesn't read the keys inside a value it drops, so
    // they can repeat.
    private static void CheckOpenKey(
        CheckContext context,
        OpenKey open,
        int depth)
    {
        var entry = open.Entry;
        context.Source = entry.Source;

        if (open.IsReplaced)
        {
            return;
        }

        if (open.IsDropped)
        {
            context.CheckDiscarded(
                () => UntypedChecker.CheckAny(context, entry.Value, entry.KeyPath, entry.Place, depth, reportsDuplicateKeys: false));
            return;
        }

        context.Writer.WritePropertyName(entry.Key);

        if (UntypedChecker.CheckAny(context, entry.Value, entry.KeyPath, entry.Place, depth, !context.AllowsDuplicateKeys))
        {
            entry.Value.WriteTo(context.Writer);
        }
    }

    // Writes the section into a buffer, binds it for its rules when it doesn't have an error and then writes it. The
    // lambda is in a method of its own, because C# creates the closure of captured parameters when the method starts,
    // also on a path that doesn't run the lambda.
    private static void CheckWithObjectRules(
        DocumentChecker checker,
        ObjectContract section,
        SectionEntries grouping,
        OptionsPath path,
        Anchor anchor,
        int depth,
        object? start)
    {
        var context = checker.Context;
        int errorCount = context.Errors.Count;
        byte[] normalized = context.WriteToBuffer(() => WriteSection(checker, section, grouping, path, depth));
        CheckObjectRules(context, section, grouping, path, anchor);

        if (context.Errors.Count == errorCount)
        {
            AttributeRunner.RunObjectRules(context, normalized, section, grouping, path, anchor, start);
        }

        context.Writer.WriteRawValue(normalized, skipInputValidation: true);
    }

    private static bool IsRequiredBy(
        RequiredWhenRule rule,
        SectionEntries grouping)
    {
        if (grouping.DirectOf(rule.Decider) is not { } decider)
        {
            return rule.DefaultMatches;
        }

        object? value = (rule.Decider.Type, decider.Value.ValueKind) switch
        {
            (ChoiceContract choice, _) when choice.Names.TryRead(decider.Value, out ulong bits) => bits,
            (BoolContract, JsonValueKind.True) => true,
            (BoolContract, JsonValueKind.False) => false,
            (StringContract, JsonValueKind.String) => decider.Value.GetString(),
            _ => null,
        };

        return value is not null && rule.Values.Contains(value);
    }

    // Returns the object that the getter of a populated member returns on a new owner. System.Text.Json fills that
    // object instead of a new object. The root of several types doesn't have a JsonTypeInfo of its own. There the type
    // that declares the member creates the owner.
    private static object? StartOf(
        CheckContext context,
        MemberContract member,
        ObjectContract owner)
    {
        var ownerTypeInfo = owner.TypeInfo ?? context.Settings.BindOptions.GetTypeInfo(member.Property.DeclaringType);

        return ownerTypeInfo.CreateObject?.Invoke() is { } instance ? member.Property.Get?.Invoke(instance) : null;
    }

    private static void WriteSection(
        DocumentChecker checker,
        ObjectContract section,
        SectionEntries grouping,
        OptionsPath path,
        int depth)
    {
        var context = checker.Context;
        context.Writer.WriteStartObject();

        foreach (var item in grouping.Items)
        {
            switch (item)
            {
                case MemberGroup group:
                {
                    CheckGroup(checker, group, section, path.Append(group.Member.Key), depth);
                    break;
                }
                case OpenKey open:
                {
                    CheckOpenKey(context, open, depth);
                    break;
                }
                case KeyError error:
                {
                    context.Report(error.Error, error.Source, error.Place, error.Token);
                    break;
                }
            }
        }

        context.Writer.WriteEndObject();
    }
}
