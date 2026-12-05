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
/// <param name="context">The state of the check, which the checker shares with <paramref name="valueChecker"/>.</param>
/// <param name="valueChecker">The checker of the value of each member, because a member can be of any type, also a section.</param>
internal sealed class SectionChecker(
    CheckContext context,
    DocumentChecker valueChecker)
{
    /// <summary>
    ///     Checks and writes the merged keys of a section, then reports the missing members and runs the rules on the
    ///     bound section.
    /// </summary>
    /// <param name="entries">The keys of every source, in source order.</param>
    /// <param name="section">The contract of the section.</param>
    /// <param name="path">The path of the section.</param>
    /// <param name="anchor">The place an error about the whole section points at.</param>
    /// <param name="depth">The depth of the keys of the section.</param>
    /// <param name="isRoot">Whether the section is the root, which takes the <c>$schema</c> key.</param>
    /// <param name="start">The object that System.Text.Json fills for a populated section, or <see langword="null"/>.</param>
    public void CheckSection(
        List<Entry> entries,
        ObjectContract section,
        OptionsPath path,
        Anchor anchor,
        int depth,
        bool isRoot,
        object? start)
    {
        var grouping = new SectionEntries(section, path, isRoot, context.AllowsDuplicateKeys);
        grouping.Add(entries);

        // The rules of a bound section only run on a complete section, which a value that another source replaces
        // isn't.
        if (!section.IsValidated || !context.ChecksPresence)
        {
            WriteSection(section, grouping, path, depth);
            CheckPresence(section, grouping, path, anchor);
            return;
        }

        CheckValidated(section, grouping, path, anchor, depth, start);
    }

    private void CheckGroup(
        MemberGroup group,
        ObjectContract owner,
        OptionsPath memberPath,
        int depth)
    {
        var member = group.Member;
        var values = group.All;

        // A section is written one way in each source: spelled out, or through colon keys.
        if (values.Count > 1 && values.Exists(static value => value.IsColon))
        {
            values = WithoutConflicts(values, memberPath);

            if (values.Count == 0)
            {
                return;
            }
        }

        // Only the rules of a bound section and the places of the items of a list need the start object, because the
        // check of a value doesn't depend on it.
        bool needsStart = member.Type is ObjectContract { IsValidated: true }
            || (context.Places is not null && member is { StartsWithItems: true, Type: ListContract });
        object? start = needsStart && member.Property.ObjectCreationHandling == JsonObjectCreationHandling.Populate
            ? StartOf(member, owner)
            : null;

        context.Writer.WritePropertyName(member.Key);
        valueChecker.CheckSlot(values, member.Type, member.IsNullable, ValueRules.Of(member), member, memberPath, depth, start: start);
    }

    // An unknown key of an open object takes any value, which goes into the extension data unless it's dropped. The
    // pass doesn't check a value that a later source replaces. The keys inside a dropped value can repeat, because
    // System.Text.Json doesn't read them.
    private void CheckOpenKey(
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
            using (context.Discard())
            {
                _ = SerializerValueChecker.CheckAny(context, entry.Value, entry.KeyPath, entry.Place, depth, reportsDuplicateKeys: false);
            }

            return;
        }

        context.Writer.WritePropertyName(entry.Key);

        if (SerializerValueChecker.CheckAny(context, entry.Value, entry.KeyPath, entry.Place, depth, !context.AllowsDuplicateKeys))
        {
            entry.Value.WriteTo(context.Writer);
        }
    }

    // Reports the members that are required and missing: [Required], required members, [RequiredWhen] and
    // [RequiredAnyOf].
    private void CheckPresence(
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

    // Writes the section into a buffer, binds it for its rules when it doesn't have an error and then writes it.
    private void CheckValidated(
        ObjectContract section,
        SectionEntries grouping,
        OptionsPath path,
        Anchor anchor,
        int depth,
        object? start)
    {
        int errorCount = context.ErrorCount;
        byte[] normalized;

        using (var buffer = context.Buffer())
        {
            WriteSection(section, grouping, path, depth);
            normalized = buffer.ToArray();
        }

        CheckPresence(section, grouping, path, anchor);

        if (context.ErrorCount == errorCount)
        {
            BoundValueChecker.ValidateSection(context, normalized, section, grouping, path, anchor, start);
        }

        context.Writer.WriteRawValue(normalized, skipInputValidation: true);
    }

    private static bool HasDirectValue(
        List<Entry> values,
        int source)
    {
        foreach (var value in values)
        {
            if (!value.IsColon && value.Source == source)
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsFirstColonOfSource(
        List<Entry> values,
        int index)
    {
        for (int i = 0; i < index; i++)
        {
            if (values[i].IsColon && values[i].Source == values[index].Source)
            {
                return false;
            }
        }

        return true;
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
    private object? StartOf(
        MemberContract member,
        ObjectContract owner)
    {
        var ownerTypeInfo = owner.TypeInfo ?? context.Settings.BindOptions.GetTypeInfo(member.Property.DeclaringType);

        return ownerTypeInfo.CreateObject?.Invoke() is { } instance ? member.Property.Get?.Invoke(instance) : null;
    }

    // Reports the first colon key of each source that writes the member both ways and returns the values without those
    // sources. Returns the same list when every source writes the member 1 way.
    private List<Entry> WithoutConflicts(
        List<Entry> values,
        OptionsPath memberPath)
    {
        var kept = values;

        for (int i = 0; i < values.Count; i++)
        {
            var colon = values[i];

            if (!colon.IsColon || !IsFirstColonOfSource(values, i) || !HasDirectValue(values, colon.Source))
            {
                continue;
            }

            context.Report(OptionsError.ColonKeyConflict(memberPath.ToString(), colon.RawKey), colon.Source, colon.Place, PlaceToken.Key);

            if (ReferenceEquals(kept, values))
            {
                kept = [.. values];
            }

            for (int k = kept.Count - 1; k >= 0; k--)
            {
                if (kept[k].Source == colon.Source)
                {
                    kept.RemoveAt(k);
                }
            }
        }

        return kept;
    }

    private void WriteSection(
        ObjectContract section,
        SectionEntries grouping,
        OptionsPath path,
        int depth)
    {
        context.Writer.WriteStartObject();

        foreach (var item in grouping.Items)
        {
            switch (item)
            {
                case MemberGroup group:
                {
                    CheckGroup(group, section, path.Append(group.Member.Key), depth);
                    break;
                }
                case OpenKey open:
                {
                    CheckOpenKey(open, depth);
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
