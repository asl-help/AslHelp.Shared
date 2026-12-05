# AslHelp.Shared

This repo builds the small .NET libraries the other AslHelp packages share. Each one is its own package. Only AslHelp.Options depends on another one of them:

| Package | What it has | Depends on |
|---|---|---|
| [![AslHelp.Logging on NuGet](https://img.shields.io/nuget/vpre/AslHelp.Logging?label=AslHelp.Logging)](https://www.nuget.org/packages/AslHelp.Logging) | [a `Logger`](src/AslHelp.Logging/readme.md) that writes to sinks, such as a file that trims itself | System.Memory |
| [![AslHelp.Options on NuGet](https://img.shields.io/nuget/vpre/AslHelp.Options?label=AslHelp.Options)](https://www.nuget.org/packages/AslHelp.Options) | [options](src/AslHelp.Options/readme.md) that bind from JSONC with checks, a schema and an analyzer | AslHelp.Results, System.Text.Json |
| [![AslHelp.Results on NuGet](https://img.shields.io/nuget/vpre/AslHelp.Results?label=AslHelp.Results)](https://www.nuget.org/packages/AslHelp.Results) | [`Result` types](src/AslHelp.Results/readme.md) for operations that fail without throwing | nothing |

## Contributing

You need the .NET SDK version from `global.json`. These are the commands CI runs:

```
dotnet build
dotnet test
dotnet format --severity info --verify-no-changes
```

The `net4.8.1` tests only run on Windows. The options tests run once more against the `netstandard2.0` asset:

```
dotnet test test/AslHelp.Options.Tests/AslHelp.Options.Tests.csproj --framework net11.0 -p:OptionsAsset=netstandard2.0
```

## License

[0BSD](license.md)
