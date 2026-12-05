using AslHelp.Options.Contracts;
using AslHelp.Options.Errors;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;

namespace AslHelp.Options.Reading.Checks;

/// <summary>
///     Binds a checked value with System.Text.Json and runs the validation attributes and
///     <see cref="IValidatableObject.Validate"/> on the result.
/// </summary>
internal static class AttributeRunner
{
    // Returns the error of a bind of the value at a path, at the path of the exception inside that value.
    public static OptionsError BindError(
        JsonException exception,
        OptionsPath path)
    {
        string message = exception.Message;

        return OptionsError.InvalidValue(path.Append(StjPath.Translate(exception.Path)).ToString(), StjMessages.IsStjText(message) ? null : message);
    }

    // Checks the merged value of a member with validation attributes, which check the merged value like [Required]. The
    // lambda is in a method of its own, because C# creates the closure of captured parameters when the method starts,
    // also on a path that doesn't run the lambda.
    public static void CheckMerged(
        DocumentChecker checker,
        List<Entry> values,
        TypeContract type,
        ValueRules rules,
        MemberContract member,
        OptionsPath path,
        int depth,
        bool isRoot,
        object? start,
        Entry last,
        PlaceToken token)
    {
        CheckWithAttributes(
            checker.Context,
            member,
            path,
            last.Source,
            last.Place,
            token,
            () => checker.CheckMerged(values, type, rules, path, depth, isRoot, start));
    }

    // Checks a value of a member with validation attributes in a method of its own, as CheckMerged does.
    public static void CheckValue(
        DocumentChecker checker,
        JsonElement value,
        SourcePlace place,
        MemberContract member,
        OptionsPath path,
        int depth,
        int firstItem)
    {
        CheckWithAttributes(
            checker.Context,
            member,
            path,
            checker.Context.Source,
            place,
            PlaceToken.Value,
            () => checker.CheckValue(value, place, member.Type, member.IsNullable, ValueRules.Of(member), path, depth, firstItem));
    }

    // The other validation attributes run on the bound value, also on null, so the member's value is checked and
    // written on its own first, then bound by STJ and handed to each attribute, when the check didn't find an error.
    public static void CheckWithAttributes(
        CheckContext context,
        MemberContract member,
        OptionsPath path,
        int source,
        SourcePlace place,
        PlaceToken token,
        Action check)
    {
        int errorCount = context.Errors.Count;
        byte[] normalized = context.WriteToBuffer(check);

        if (context.Errors.Count == errorCount)
        {
            context.Source = source;
            RunAttributes(context, normalized, member, path, place, token);
        }

        // A value with errors may have written nothing, and the output doesn't matter then.
        if (normalized.Length > 0)
        {
            context.Writer.WriteRawValue(normalized, skipInputValidation: true);
        }
    }

    // Binds the section and runs the attributes on its class and IValidatableObject.Validate. A result that points at
    // a member is reported at the value of that member.
    public static void RunObjectRules(
        CheckContext context,
        byte[] normalized,
        ObjectContract section,
        SectionEntries grouping,
        OptionsPath path,
        Anchor anchor,
        object? start)
    {
        object bound;

        try
        {
            bound = start is null
                ? JsonSerializer.Deserialize(normalized, context.Settings.BindOptions.GetTypeInfo(section.Type))!
                : Fill(context, normalized, section, start);
        }
        catch (JsonException exception)
        {
            // Reports the error that the bind reports, because the bind doesn't run after an error, and a converter or a
            // callback with state of its own may not throw there again.
            context.Report(BindError(exception, path), anchor.Source, anchor.Place, anchor.Token);
            return;
        }

        foreach (var result in section.Validate(bound, OptionsError.Subject(path.ToString())))
        {
            if (section.FindMember(result) is not { } member)
            {
                context.ReportAbsent(OptionsError.InvalidValue(path.ToString(), result.ErrorMessage), anchor);
            }
            else if (grouping.DirectOf(member) is { } entry)
            {
                var error = OptionsError.InvalidValue(path.Append(member.Key).ToString(), result.ErrorMessage);
                context.Report(error, entry.Source, entry.Place, PlaceToken.Value);
            }
            else
            {
                context.ReportAbsent(OptionsError.InvalidValue(path.Append(member.Key).ToString(), result.ErrorMessage), anchor);
            }
        }
    }

    // Fills the start object of a populated section, as the bind does. System.Text.Json doesn't have a public method
    // that fills an existing object, so a JsonTypeInfo of its own returns that object from JsonTypeInfo.CreateObject.
    // The resolver creates a new JsonTypeInfo on each call, which the cache of the options doesn't share.
    private static object Fill(
        CheckContext context,
        byte[] normalized,
        ObjectContract section,
        object start)
    {
        var options = context.Settings.BindOptions;
        var typeInfo = options.TypeInfoResolver!.GetTypeInfo(section.Type, options)!;
        typeInfo.CreateObject = () => start;

        return JsonSerializer.Deserialize(normalized, typeInfo)!;
    }

    private static void RunAttributes(
        CheckContext context,
        byte[] normalized,
        MemberContract member,
        OptionsPath path,
        SourcePlace place,
        PlaceToken token)
    {
        var typeInfo = member.Type is LeafContract { HasAuthorConverter: true } leaf
            ? leaf.ValueTypeInfo
            : context.Settings.BindOptions.GetTypeInfo(member.Property.PropertyType);

        object? bound;

        try
        {
            bound = JsonSerializer.Deserialize(normalized, typeInfo);
        }
        catch (JsonException exception)
        {
            // Reports the error that the bind reports, as RunObjectRules does.
            context.Report(BindError(exception, path), place, token);
            return;
        }

        ValidationContext validation = new(bound ?? new object()) { DisplayName = OptionsError.Subject(path.ToString()), MemberName = member.Key };

        foreach (var rule in member.AttributeRules)
        {
            if (rule.Attribute.GetValidationResult(bound, validation) is { } result && result != ValidationResult.Success)
            {
                context.Report(OptionsError.InvalidValue(path.ToString(), result.ErrorMessage), place, token);
            }
        }
    }
}
