using AslHelp.Options.Contracts;
using AslHelp.Options.Errors;
using System;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;

namespace AslHelp.Options.Reading;

/// <summary>
///     Binds a checked value with System.Text.Json and runs the validation attributes and
///     <see cref="IValidatableObject.Validate"/> on the result.
/// </summary>
internal static class AttributeRunner
{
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
        object bound = start is null
            ? JsonSerializer.Deserialize(normalized, context.Settings.BindOptions.GetTypeInfo(section.Type))!
            : Fill(context, normalized, section, start);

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

        object? bound = JsonSerializer.Deserialize(normalized, typeInfo);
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
