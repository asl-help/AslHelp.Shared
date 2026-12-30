using AslHelp.Options.Contracts;
using AslHelp.Options.Errors;
using AslHelp.Options.Json;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;

namespace AslHelp.Options.Reading.Checks;

/// <summary>
///     Binds a checked value with System.Text.Json and runs the validation attributes and
///     <see cref="IValidatableObject.Validate"/> on the result.
/// </summary>
internal static class BoundValueChecker
{
    /// <summary>
    ///     Binds the normalized value of a member and runs the validation attributes of the member on it.
    /// </summary>
    public static void CheckAttributes(
        CheckContext context,
        byte[] normalized,
        MemberContract member,
        OptionsPath path,
        Anchor anchor)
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
            // Reports the exception here, as `ValidateSection` does.
            context.Report(StjErrors.ToError(exception, path), anchor.Source, anchor.Place, anchor.Token);
            return;
        }

        ValidationContext validation = new(bound ?? new object()) { DisplayName = OptionsError.Subject(path.ToString()), MemberName = member.Key };

        foreach (var rule in member.AttributeRules)
        {
            if (rule.Attribute.GetValidationResult(bound, validation) is { } result && result != ValidationResult.Success)
            {
                context.Report(OptionsError.InvalidValue(path.ToString(), result.ErrorMessage), anchor.Source, anchor.Place, anchor.Token);
            }
        }
    }

    /// <summary>
    ///     Binds the normalized section and runs its validation attributes and
    ///     <see cref="IValidatableObject.Validate"/> on it.
    /// </summary>
    public static void ValidateSection(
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
            // Reports the exception here, because a converter or callback with state may not throw it again in the bind.
            context.Report(StjErrors.ToError(exception, path), anchor.Source, anchor.Place, anchor.Token);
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

    // Uses `CreateObject`, because System.Text.Json doesn't have a public method that fills an existing object.
    private static object Fill(
        CheckContext context,
        byte[] normalized,
        ObjectContract section,
        object start)
    {
        var options = context.Settings.BindOptions;
        // Gets new type info from the resolver, because the type info that the options cache is read-only.
        var typeInfo = options.TypeInfoResolver!.GetTypeInfo(section.Type, options)!;
        typeInfo.CreateObject = () => start;

        return JsonSerializer.Deserialize(normalized, typeInfo)!;
    }
}
