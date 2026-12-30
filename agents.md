# agents.md

## Commands

```
just build
just test
just format
just encoding
just check
```

Run `just check` before a commit. A plain `dotnet test` leaves out 2 runs of `just test`: the options tests against the `netstandard2.0` asset, which AslHelp.Engines compiles against, and the analyzer tests on the oldest supported compiler. The `net4.8.1` tests only run on Windows.

CI also checks the samples, which `just check` leaves out. After a change to a sample, an options message or the schema export, run `bash expected.sh` in the sample folder and check the diff of `expected/`. Format a sample with `dotnet format <name>.cs --severity info`. A new sample needs a `#!/usr/bin/env dotnet` line in its entry point, because CI doesn't format it otherwise, and a `<Folder>` in `AslHelp.Shared.slnx`.

When an options test case, message or schema changes on purpose, the failing test writes the new text to the test output folder, as `corpus.actual.txt`, `corpus.<profile>.actual.txt` or under the name of the schema file. Check it, then copy it over the file in `test/AslHelp.Options.Tests/expected/`.

## Rules

- `System.Memory` and `System.Text.Json` stay at the versions the master branch of LiveSplit ships, because a plugin gets the copies LiveSplit loaded. Raise them by hand when LiveSplit does. An advisory for one of those versions gets a `NuGetAuditSuppress` item in `Directory.Packages.props`, which goes away with the raise.
- `JsonSchema.Net` stays at 8.0.5, because later versions aren't under the MIT license.
- `Microsoft.CodeAnalysis.CSharp` stays at 5.0.0, because an older compiler can't load an analyzer built against a newer version.
- `Microsoft.CodeAnalysis.Analyzers` is raised by hand, because Dependabot would raise `Microsoft.CodeAnalysis.CSharp` with it.
- Every affected `readme.md`, `changelog.md` and this file change in the same commit as the code they describe.
- AslHelp.Results doesn't depend on any package. AslHelp.Logging only depends on `System.Memory`, so a project that only logs doesn't get the options or `System.Text.Json`.
- Text a user reads goes in the project's `SR.resx`, sorted by key.
- Every asl-help library declares an error as a `sealed record` that derives from `ResultError`, with a private constructor that takes the message and a static factory method for each case, such as `OptionsError.UnknownKey`. Only `ExceptionError` isn't sealed, because other libraries derive from it to add context.
- Only an error that a per-tick path creates keeps its values in fields and formats its message when something reads it.
- An internal type or member only gets a doc comment when its name doesn't explain it, as a `<summary>` with one sentence. A `file` case record and a test helper don't get one.
- A `<param>` or `<typeparam>` can stay on one line while that line fits in `max_line_length`. Every other doc comment tag puts its opening tag, its text and its closing tag on lines of their own, however short the text is. The text is indented by 4 spaces after `///`.
- Commit subjects are lowercase and imperative, with no body.
