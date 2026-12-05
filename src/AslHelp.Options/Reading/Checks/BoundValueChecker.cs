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
    /// <param name="context">The state of the check, which takes the errors.</param>
    /// <param name="normalized">The value as the pass wrote it.</param>
    /// <param name="member">The member with the attributes.</param>
    /// <param name="path">The path of the value.</param>
    /// <param name="anchor">The place each error points at.</param>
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
            // Reports the error that the bind reports, as ValidateSection does.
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
    ///     Binds the normalized section and runs the validation attributes on its class and
    ///     <see cref="IValidatableObject.Validate"/> on it.
    /// </summary>
    /// <param name="context">The state of the check, which takes the errors.</param>
    /// <param name="normalized">The section as the pass wrote it.</param>
    /// <param name="section">The contract of the section.</param>
    /// <param name="grouping">The keys of the section, which place a result that points at a member.</param>
    /// <param name="path">The path of the section.</param>
    /// <param name="anchor">The place a result without a member points at.</param>
    /// <param name="start">The object to fill for a populated section, or <see langword="null"/> to bind a new object.</param>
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
            // Reports the error that the bind reports, because the bind doesn't run after an error, and a converter or a
            // callback with state of its own may not throw there again.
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
}
