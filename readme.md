# AslHelp.Shared

This repo builds the small .NET libraries the other AslHelp packages share. Each one is its own package. None of them depends on another one:

| Package | What it has | Depends on |
|---|---|---|
| [![AslHelp.Logging on NuGet](https://img.shields.io/nuget/vpre/AslHelp.Logging?label=AslHelp.Logging)](https://www.nuget.org/packages/AslHelp.Logging) | [a `Logger`](src/AslHelp.Logging/readme.md) that writes to sinks, such as a file that trims itself | System.Memory |
| [![AslHelp.Options on NuGet](https://img.shields.io/nuget/vpre/AslHelp.Options?label=AslHelp.Options)](https://www.nuget.org/packages/AslHelp.Options) | [options](src/AslHelp.Options/readme.md) that bind from JSONC with checks and a schema | System.Text.Json |
| [![AslHelp.Results on NuGet](https://img.shields.io/nuget/vpre/AslHelp.Results?label=AslHelp.Results)](https://www.nuget.org/packages/AslHelp.Results) | [`Result` types](src/AslHelp.Results/readme.md) for operations that fail without throwing | nothing |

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
