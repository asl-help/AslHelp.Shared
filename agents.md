# agents.md

## Commands

```
just build
just test
just format
just encoding
just check
```

`just check` runs the encoding check, the format check, the build and the tests, as CI does. Run it before a commit.

The `net4.8.1` tests only run on Windows. `just test` and `just check` run the options tests a third time, against the `netstandard2.0` asset of AslHelp.Options, because that's the asset AslHelp.Engines compiles against. They also run the analyzer tests a second time with `-p:RoslynTestVersion=5.0.0`, on the compiler the analyzer builds against.

`test/AslHelp.Options.Tests/expected/corpus.txt` lists the kind, path, position and message of every error in the options corpus. Every run compares against it. The corpus also runs under each settings profile of `OptionsProfiles`, with its keys renamed for the profile. `corpus.<profile>.txt` is the result under each one. The `.schema.json` files next to it contain the exported schemas of 2 fixture types. The `.schema.anycase.json` and `.schema.stj.json` files are the same schemas exported under those 2 profiles. When a case, a message or a schema changes on purpose, the failing run writes the new text into the test output folder, as `corpus.actual.txt`, `corpus.<profile>.actual.txt` or under the name of the schema file. Check it, then copy it over the expected file.

## Layout

The repo builds 3 packages from 4 projects:

- `src/AslHelp.Results/`: `Result`, `Result<TValue>`, `ResultError` and `ExceptionError`, in the `AslHelp` namespace. It depends on no package.
- `src/AslHelp.Logging/`: the `AslHelp.Logging` namespace. It depends only on System.Memory, so a project that only uses logging doesn't get the options or System.Text.Json. It only targets `netstandard2.0`, because none of its dependencies differ between frameworks the way the System.Text.Json and DataAnnotations of AslHelp.Options do. On .NET, the System.Memory of the framework takes the place of the package.
- `src/AslHelp.Options/`: the `AslHelp.Options` namespaces. It targets `netstandard2.0`, `net4.8.1` and `net11.0`, and it depends on AslHelp.Results and System.Text.Json. Its `netstandard2.0` asset also takes the System.ComponentModel.Annotations package, while the other two use the DataAnnotations that comes with the framework.
- `src/AslHelp.Options.Analyzers/`: the analyzer for types marked `[Options]`, in the `AslHelp.Options.Analyzers` namespace. It ships as `netstandard2.0`. AslHelp.Options packs it under `analyzers/dotnet/cs`. It links 4 files from AslHelp.Options, so the analyzer checks a declaration the way the reader does.

AslHelp.Options references AslHelp.Results. It also references the analyzer, only to pack it. Apart from that, the projects don't reference each other. Each project has its tests in `test/<project>.Tests/`. Each package project also has its package settings in `<project>.Package.props` and its package readme in `readme.md`. The repo `readme.md` links the 3 packages. Each project lists the polyfills it uses in its own `MeziantouPolyfill_IncludedPolyfills`.

The build of the analyzer tests packs AslHelp.Options, because a test checks that the package contains the analyzer. A test also compiles each case and checks that the reader throws the errors of the diagnostics for its marked types. The options tests run the analyzer on the fixtures marked `[Options]`.

## Rules

- Text files are UTF-8 without a BOM. Git stores them with LF line endings.
- `readme.md`, `changelog.md` and this file change in the same commit as the code they describe.
- Text a user reads goes in the project's `SR.resx`, sorted by key. Keep the full name of each generated class unique across all asl-help assemblies, such as `AslHelp.SR` in AslHelp.Results, because ILRepack renames a second `SR` with the same full name and its lookup then fails.
- `System.Memory` and `System.Text.Json` stay at the versions the master branch of LiveSplit ships, because a plugin in LiveSplit gets the copies LiveSplit loaded. Dependabot skips both, so raise them by hand when LiveSplit does. An advisory for 1 of those versions gets a `NuGetAuditSuppress` item in `Directory.Packages.props`, which goes away with the raise.
- JsonSchema.Net stays at 8.0.5, the last version under the MIT license, and Dependabot skips it. Only the options tests use it, to check that every document the reader takes validates against the exported schema.
- Microsoft.CodeAnalysis.CSharp stays at 5.0.0 for the analyzer, because a compiler only loads an analyzer built against its own version or an older version. Dependabot skips it. It also skips Microsoft.CodeAnalysis.Analyzers, because an update of that package raises Microsoft.CodeAnalysis.CSharp to the same version. Raise Microsoft.CodeAnalysis.Analyzers by hand.
- Every asl-help library declares an error as a `sealed record` that derives from `ResultError`, with a private constructor that takes the message and a static factory method for each case, named after the case. `ExceptionError` is the one exception, because other libraries derive from it to add context. Only an error that a per-tick path creates keeps its values in fields and formats its message when something reads it. The factories of an internal error type get a `<summary>` with one sentence and nothing more. A `file` case record gets no doc comment.
- A `<param>` or `<typeparam>` can stay on one line while that line fits in the maximum line length of `.editorconfig`. Every other doc comment tag, such as `<summary>`, `<remarks>`, `<returns>`, `<value>` and `<exception>`, puts its opening tag, its text and its closing tag on lines of their own, however short the text is. The text is indented by 4 spaces after `///`.
- Commit subjects are lowercase and imperative, with no body.

## Samples

Each sample lives in `samples/<name>/` and is a single-file app whose entry point is `<name>.cs`, starting with `#!/usr/bin/env dotnet`. Its `expected.sh` runs the commands from its readme and writes their output into `expected/`. CI formats every entry point, runs every `expected.sh` and fails when `expected/` changes. A new sample also gets a `<Folder>` in `AslHelp.Shared.slnx`.
