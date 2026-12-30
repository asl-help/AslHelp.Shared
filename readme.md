# AslHelp.Shared

This repo builds the small .NET libraries the other AslHelp packages share.

| Package | Description | Depends on |
| --- | --- | --- |
| [![AslHelp.Logging on NuGet](https://img.shields.io/nuget/vpre/AslHelp.Logging?label=AslHelp.Logging)](https://www.nuget.org/packages/AslHelp.Logging) | [A small logger](src/AslHelp.Logging/readme.md) that writes to sinks | System.Memory |
| [![AslHelp.Results on NuGet](https://img.shields.io/nuget/vpre/AslHelp.Results?label=AslHelp.Results)](https://www.nuget.org/packages/AslHelp.Results) | [`Result` types](src/AslHelp.Results/readme.md) for operations that fail without throwing | nothing |
| [![AslHelp.Options on NuGet](https://img.shields.io/nuget/vpre/AslHelp.Options?label=AslHelp.Options)](https://www.nuget.org/packages/AslHelp.Options) | [Options](src/AslHelp.Options/readme.md) that bind from JSON or JSONC, with checks, a schema and an analyzer | AslHelp.Results, System.Text.Json |

## Contributing

Install the [.NET 11 SDK](https://dotnet.microsoft.com/download), [just](https://just.systems) and, on Windows, [PowerShell 7](https://github.com/PowerShell/PowerShell):

```powershell
winget install --id Microsoft.DotNet.SDK.11
winget install --id Casey.Just
winget install --id Microsoft.PowerShell
```

Run the checks:

```
just check
```

Or run the main checks without just:

```
dotnet eng/CheckEncoding.cs
dotnet format --severity info --verify-no-changes
dotnet build
dotnet test
```

`just test` and `just check` also run the Options tests on `netstandard2.0` and the analyzer tests on Roslyn 5.0.0. The `net4.8.1` tests only run on Windows.

## License

[0BSD](license.md)
