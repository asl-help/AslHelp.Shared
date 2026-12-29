# Options sample

A single-file app that reads a JSONC document and command line flags into [`Settings`](Settings.cs) and prints the result.

Run the commands from this folder:

| Command | Output | Description |
| --- | --- | --- |
| `dotnet options.cs` | [settings.txt](expected/settings.txt) | Reads [settings.jsonc](inputs/settings.jsonc). |
| `dotnet options.cs -- --size 0x80 --output:kind console` | [flags.txt](expected/flags.txt) | Overrides 2 options of the document. |
| `dotnet options.cs -- inputs/broken.jsonc` | [broken.txt](expected/broken.txt) | Prints the error in [broken.jsonc](inputs/broken.jsonc) and exits with 1. |
| `dotnet options.cs -- --schema` | [settings.schema.json](expected/settings.schema.json) | Prints the JSON schema of the settings. |
| `dotnet options.cs -- --help` | [help.txt](expected/help.txt) | Prints the arguments and flags. |

| File | Description |
| --- | --- |
| [options.cs](options.cs) | Reads the sources and prints the result. |
| [Settings.cs](Settings.cs) | Declares the options. |
| [expected.sh](expected.sh) | Runs the commands and writes their output to [expected](expected). CI fails when the output changes. |
