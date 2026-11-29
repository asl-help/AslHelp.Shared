# AslHelp.Shared

This repo builds the small .NET libraries the other AslHelp packages share. Each one is its own package:

| Package | What it has |
|---|---|
| [![AslHelp.Results on NuGet](https://img.shields.io/nuget/vpre/AslHelp.Results?label=AslHelp.Results)](https://www.nuget.org/packages/AslHelp.Results) | [`Result` types](src/AslHelp.Results/readme.md) for operations that fail without throwing |
| [![AslHelp.Shared on NuGet](https://img.shields.io/nuget/vpre/AslHelp.Shared?label=AslHelp.Shared)](https://www.nuget.org/packages/AslHelp.Shared) | [a `Logger` with sinks and options](src/AslHelp.Shared/readme.md) that bind from JSONC with checks and a schema |

## Contributing

You need the .NET SDK version from `global.json`. These are the commands CI runs:

```
dotnet build
dotnet test
dotnet format --severity info --verify-no-changes
```

The `net4.8.1` tests only run on Windows.

## License

[0BSD](license.md)
