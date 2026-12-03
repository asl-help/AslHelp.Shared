using AslHelp.Options.Errors;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace AslHelp.Options.Tests;

/// <summary>
///     1 document for 1 options type, with what the reader has to make of it.
/// </summary>
public sealed record OptionsCase(
    string Name,
    Type Type,
    string Json,
    OptionsExpectation Expect)
{
    public override string ToString()
    {
        return Name;
    }
}

/// <summary>
///     What the reader has to make of a document: a value that passes a check, or these errors in this order.
/// </summary>
public abstract record OptionsExpectation;

public sealed record ExpectOk(Func<object?, bool> Check) : OptionsExpectation;

/// <param name="Errors">The kind and path of each error, in order.</param>
/// <param name="SchemaAccepts">The number of the 2.9 exception that lets the schema take the document anyway, or 0.</param>
public sealed record ExpectFail(
    IReadOnlyList<(OptionsErrorKind Kind, string Path)> Errors,
    int SchemaAccepts = 0) : OptionsExpectation;

/// <summary>
///     Calls <see cref="OptionsReader.Read{T}(string, string)"/> for a type known at run time.
/// </summary>
public static class TypedReader
{
    private static readonly MethodInfo _readText = typeof(OptionsReader).GetMethods()
        .Single(static method => method.Name == nameof(OptionsReader.Read)
            && method.IsGenericMethodDefinition
            && method.GetParameters().Length == 2
            && method.GetParameters()[0].ParameterType == typeof(string));

    public static (object? Value, OptionsErrors? Errors) Read(Type type, string json, string origin = "case.jsonc")
    {
        object result = _readText.MakeGenericMethod(type).Invoke(null, [json, origin])!;
        var resultType = result.GetType();

        return ((OptionsErrors?)resultType.GetProperty("Error")!.GetValue(result)) is { } errors
            ? (null, errors)
            : (resultType.GetProperty("Value")!.GetValue(result), null);
    }
}
