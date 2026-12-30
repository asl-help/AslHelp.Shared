using System;
using System.Collections.Generic;
using System.Text.Json;

namespace AslHelp.Options.Tests;

public sealed record OptionsProfile(
    string Name,
    OptionsReaderSettings Settings)
{
    public override string ToString()
    {
        return Name;
    }
}

public static class OptionsProfiles
{
    public static IReadOnlyList<OptionsProfile> All => [Default, Stj, Strict, AnyCase, Snake, NoChoiceNumbers];

    public static OptionsProfile AnyCase { get; } = new("anycase", With(static json => json.PropertyNameCaseInsensitive = true));

    public static OptionsProfile Default { get; } = new("default", OptionsReaderSettings.Default);

    public static OptionsProfile NoChoiceNumbers { get; } = new("no-choice-numbers", new() { AllowChoiceNumbers = false });

    public static OptionsProfile Snake { get; } = new("snake", With(static json => json.PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower));

    public static OptionsProfile Stj { get; } = new("stj", new(new JsonSerializerOptions()));

    public static OptionsProfile Strict { get; } = new("strict", new(JsonSerializerOptions.Strict));

    private static OptionsReaderSettings With(Action<JsonSerializerOptions> change)
    {
        JsonSerializerOptions json = new(OptionsReaderSettings.Default.Json);
        change(json);

        return new(json);
    }
}
