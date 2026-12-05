using System;
using System.Collections.Generic;
using System.Text.Json;

namespace AslHelp.Options.Tests;

/// <summary>
///     Represents reader settings with a name. The test cases, their expected files and the schema round trip run under each one.
/// </summary>
public sealed record OptionsProfile(
    string Name,
    OptionsReaderSettings Settings)
{
    public override string ToString()
    {
        return Name;
    }
}

/// <summary>
///     Provides the profiles every test case runs under.
/// </summary>
public static class OptionsProfiles
{
    /// <summary>
    ///     Gets every profile, starting with <see cref="Default"/>.
    /// </summary>
    public static IReadOnlyList<OptionsProfile> All => [Default, Stj, Strict, AnyCase, Snake, NoChoiceNumbers];

    /// <summary>
    ///     Gets the default settings with keys in any letter case.
    /// </summary>
    public static OptionsProfile AnyCase { get; } = new("anycase", With(static json => json.PropertyNameCaseInsensitive = true));

    /// <summary>
    ///     Gets the profile of <see cref="OptionsReaderSettings.Default"/>, which the test cases are written for.
    /// </summary>
    public static OptionsProfile Default { get; } = new("default", OptionsReaderSettings.Default);

    /// <summary>
    ///     Gets the default settings without numbers for enum values.
    /// </summary>
    public static OptionsProfile NoChoiceNumbers { get; } = new("no-choice-numbers", new() { AllowChoiceNumbers = false });

    /// <summary>
    ///     Gets the default settings with keys in snake case.
    /// </summary>
    public static OptionsProfile Snake { get; } = new("snake", With(static json => json.PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower));

    /// <summary>
    ///     Gets the profile of <c>new JsonSerializerOptions()</c>. Keys are the C# names, unknown keys are dropped and the
    ///     last value of a repeated key wins. Comments and trailing commas fail.
    /// </summary>
    public static OptionsProfile Stj { get; } = new("stj", new(new JsonSerializerOptions()));

    /// <summary>
    ///     Gets the profile of <see cref="JsonSerializerOptions.Strict"/>. Keys are the C# names and unknown keys,
    ///     repeated keys, comments and trailing commas fail.
    /// </summary>
    public static OptionsProfile Strict { get; } = new("strict", new(JsonSerializerOptions.Strict));

    private static OptionsReaderSettings With(Action<JsonSerializerOptions> change)
    {
        JsonSerializerOptions json = new(OptionsReaderSettings.Default.Json);
        change(json);

        return new(json);
    }
}
