set windows-shell := ["pwsh", "-NoLogo", "-NoProfile", "-Command"]

# List the recipes.
default:
    @just --list

# Build every project.
build:
    dotnet build

# Run every test, then the options tests against the netstandard2.0 asset of AslHelp.Options and the analyzer tests on the
# compiler the analyzer builds against.
test:
    dotnet test
    dotnet test test/AslHelp.Options.Tests/AslHelp.Options.Tests.csproj --framework net11.0 -p:OptionsAsset=netstandard2.0
    dotnet test test/AslHelp.Options.Analyzers.Tests/AslHelp.Options.Analyzers.Tests.csproj -p:AnalyzerTestOnFloor=true

# Format every file in place.
format:
    dotnet format --severity info

# Check the encoding and the line endings of every tracked file, as CI does.
encoding:
    dotnet eng/CheckEncoding.cs

# Run the checks CI runs: the encoding check, the format check, the build and the tests.
check: encoding
    dotnet format --severity info --verify-no-changes
    dotnet build --no-incremental
    dotnet test --no-build
    dotnet test test/AslHelp.Options.Tests/AslHelp.Options.Tests.csproj --framework net11.0 -p:OptionsAsset=netstandard2.0
    dotnet test test/AslHelp.Options.Analyzers.Tests/AslHelp.Options.Analyzers.Tests.csproj -p:AnalyzerTestOnFloor=true
