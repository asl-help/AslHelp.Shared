set windows-shell := ["pwsh", "-NoLogo", "-NoProfile", "-Command"]

# List all recipes.
default:
    @just --list

# Build every project.
build:
    dotnet build

# Run all tests, plus the Options tests on netstandard2.0 and the analyzer tests on Roslyn 5.0.0.
test:
    dotnet test
    dotnet test test/AslHelp.Options.Tests/AslHelp.Options.Tests.csproj --framework net11.0 -p:OptionsAsset=netstandard2.0
    dotnet test test/AslHelp.Options.Analyzers.Tests/AslHelp.Options.Analyzers.Tests.csproj -p:RoslynTestVersion=5.0.0

# Format code.
format:
    dotnet format --severity info

# Check the encoding and the line endings of tracked files.
encoding:
    dotnet eng/CheckEncoding.cs

# Run the checks of the CI apart from the samples: encoding, format, build and tests.
check: encoding
    dotnet format --severity info --verify-no-changes
    dotnet build --no-incremental
    dotnet test --no-build
    dotnet test test/AslHelp.Options.Tests/AslHelp.Options.Tests.csproj --framework net11.0 -p:OptionsAsset=netstandard2.0
    dotnet test test/AslHelp.Options.Analyzers.Tests/AslHelp.Options.Analyzers.Tests.csproj -p:RoslynTestVersion=5.0.0
