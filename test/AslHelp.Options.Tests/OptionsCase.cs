using AslHelp.Options.Errors;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace AslHelp.Options.Tests;

public sealed record OptionsCase(
    string Name,
    Type Type,
    string Json,
    OptionsExpectation Expect)
{
    // Empty for a case of the default profile, which the other profiles read with renamed keys.
    public IReadOnlyList<OptionsProfile> Profiles { get; init; } = [];

    public OptionsCase In(OptionsProfile profile)
    {
        return this with { Profiles = [.. Profiles, profile] };
    }

    public override string ToString()
    {
        return Name;
    }
}

public abstract record OptionsExpectation;

public sealed record ExpectOk(Func<object?, bool> Check) : OptionsExpectation;

// `Errors` has the order of the reader. `SchemaAccepts` numbers the rule the schema can't express, or is 0 if the document fails there too.
public sealed record ExpectFail(
    IReadOnlyList<(OptionsErrorKind Kind, string Path)> Errors,
    int SchemaAccepts = 0) : OptionsExpectation;

public static class TypedReader
{
    private static readonly MethodInfo _readText = typeof(OptionsReader).GetMethods()
        .Single(static method => method.Name == nameof(OptionsReader.Read)
            && method.IsGenericMethodDefinition
            && method.GetParameters().Length == 3
            && method.GetParameters()[0].ParameterType == typeof(string));

    public static (object? Value, OptionsErrors? Errors) Read(Type type, string json, string origin = "case.jsonc")
    {
        return Read(type, json, OptionsReaderSettings.Default, origin);
    }

    public static (object? Value, OptionsErrors? Errors) Read(Type type, string json, OptionsReaderSettings settings, string origin = "case.jsonc")
    {
        object result = _readText.MakeGenericMethod(type).Invoke(null, [json, origin, settings])!;
        var resultType = result.GetType();

        return ((OptionsErrors?)resultType.GetProperty("Error")!.GetValue(result)) is { } errors
            ? (null, errors)
            : (resultType.GetProperty("Value")!.GetValue(result), null);
    }
}
