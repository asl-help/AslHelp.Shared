#!/usr/bin/env dotnet
#:project ../../src/AslHelp.Options/AslHelp.Options.csproj
#:package System.CommandLine
#:property PublishAot=false
#:include Settings.cs

using AslHelp.Options;
using System;
using System.Collections.Generic;
using System.CommandLine;
using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;

Argument<FileInfo> input = new("input")
{
    Description = "The settings document to read.",
    DefaultValueFactory = _ => new("inputs/settings.jsonc"),
};

Option<bool> schema = new("--schema")
{
    Description = "Print the JSON schema of the settings instead of reading a document.",
};

Option<string?> size = new("--size")
{
    Description = "Overrides the size in the document.",
};

Option<string?> outputKind = new("--output:kind")
{
    Description = "Overrides the output kind in the document.",
};

RootCommand root = [with("Reads a JSONC settings document, checks it and prints what it bound."), input, schema, size, outputKind];

root.SetAction(result => result.GetValue(schema) ? printSchema() : print(result.GetValue(input)!.FullName, flags(result)));

return root.Parse(args).Invoke();

static int printSchema()
{
    JsonSerializerOptions indented = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, WriteIndented = true };
    Console.WriteLine(OptionsSchemaExporter.Export<Settings>("Sample settings").ToJsonString(indented));

    return 0;
}

// Passes each flag that's given as a text value, keyed by its name without the dashes.
List<KeyValuePair<string, string?>> flags(ParseResult result)
{
    List<KeyValuePair<string, string?>> values = [];

    foreach (var option in new[] { size, outputKind })
    {
        if (result.GetValue(option) is { } text)
        {
            values.Add(new(option.Name.TrimStart('-'), text));
        }
    }

    return values;
}

static int print(string path, List<KeyValuePair<string, string?>> flags)
{
    var result = OptionsReader.Read<Settings>(
        OptionsSource.Json(File.ReadAllText(path), Path.GetFileName(path)),
        OptionsSource.Text(flags, "command line"));

    if (!result.TryUnwrap(out var settings, out var error))
    {
        Console.Error.WriteLine(error.Message);

        return 1;
    }

    Console.WriteLine($"level:  {settings.Level}");
    Console.WriteLine($"size:   {settings.Size} (0x{settings.Size:X})");
    Console.WriteLine($"output: {settings.Output.Kind}, {settings.Output.Path ?? "no path"}");

    return 0;
}
