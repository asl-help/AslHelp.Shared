# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/2.0.0/), and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added
- Added `StreamSink`, which writes log lines to any stream and is the base class of `FileSink`.

### Changed
- **Breaking:** Renamed `FileSinkOptions` to `StreamSinkOptions`.
- Changed the analyzer of AslHelp.Options to need the .NET 10 SDK or Visual Studio 2026. An older compiler warns with CS9057 and doesn't run it.
- Changed the message of the exception that `UnwrapErr` throws on a success to "Cannot unwrap error on successful result."
- Changed `FileSink` to count a line as dropped when the formatter throws for it, instead of writing it in the default format. The line with the counts is always in the default format.
- Changed `FileSink` to leave the part of a failed write that reached the file.
- Changed `FileSink.Dispose` to wait for the whole `StreamSinkOptions.DisposeTimeout` when the formatter of the sink calls it.

### Removed
- **Breaking:** Removed `FileSinkFullMode` and `FileSinkOptions.FullMode`. A full queue always drops the new event and counts it.
- **Breaking:** Removed `FileSinkOptions.Encoding`. The file is always UTF-8 without a byte order mark. A trim erases the one an existing file starts with.
- **Breaking:** Removed `FileSinkOptions.LockTimeout`. A sink always waits up to 5 seconds while another sink or process writes to the file.
- **Breaking:** Removed writing to a pipe and to a file without read access from `FileSink`. The constructor throws for both.

## [1.0.0-preview.2] - 2026-12-13

### Changed
- Changed AslHelp.Options to depend on System.Text.Json 10.0.16, the version LiveSplit ships.

### Fixed
- Fixed the reader taking `null` for an item or a value of a list or dictionary that reaches itself through its items, such as a `Dictionary<string, Node>` whose `Node` has a member of the same dictionary type, when the annotation of the member doesn't allow it.

## [1.0.0-preview.1] - 2026-12-06

### Added
- Added `FileSinkOptions` for the formatter, the encoding, the queue capacity, the full mode, the dispose timeout and the lock timeout of a `FileSink`.
- Added `FileSinkFullMode`. `Wait` makes `Write` wait for room in a full queue instead of dropping the event.
- Added `LogParts` and `LogFormatter.Create(parts)` for the timestamp, the level and the location of a line.
- Added `LogFormat`, whose methods append the parts of a line, so a formatter of your own can reuse them.
- Added `LogTrace`, `LogDebug`, `LogInformation`, `LogWarning` and `LogError` to `Logger`.
- Added `Result.Err(error)` and `Result.Err<TValue>(error)`.
- Added a `message` parameter to `ExceptionError.FromException`.
- Added `OptionsReaderSettings`. It copies a `JsonSerializerOptions`, so a read and its schema use your converters, `PropertyNamingPolicy` and resolver. Its `RegexMatchTimeout` applies to a `[RegularExpression]` whose `MatchTimeoutInMilliseconds` is 0.
- Added overloads of `OptionsReader.Read` and `OptionsSchemaExporter.Export` that take an `OptionsReaderSettings`.
- Added `OptionsReaderSettings.AllowNullDocument`. When it's on, a `null` document reads as `null` for a reference type.
- Added `OptionsReaderSettings.ChoiceNamingPolicy`, `AllowChoiceMemberNames` and `AllowChoiceNumbers` for the names and numbers an enum takes.
- Added `HexNumber.TryParse` overloads that read a `ulong`.
- Added checks of a bound object through `IValidatableObject` and the validation attributes on its class. A result with a member name is reported at the key of that member.
- Added `OptionsError.Create` for an error that a read places later or an error at a given place.
- Added `OptionsErrors.Create` for the error of a read from a list of 1 or more problems.
- Added an `OptionsReader.Read` overload that takes a check of the bound value and returns the errors from the check with the origin, line and column of the value at their path.
- Added `OptionsAttribute`, which marks an options type for the analyzer.
- Added an analyzer to the AslHelp.Options package. It warns about a type marked `[Options]` that a read throws for (`ASLOPT001` to `ASLOPT010`).

### Changed
- **Breaking:** Moved the `formatter` parameter of the `FileSink` constructor to `FileSinkOptions.Formatter`.
- **Breaking:** Changed `LogInterpolatedStringHandler` to `LogInterpolatedStringHandler<TLevel>`. Its `TLevel` is a marker from `LogLevels`.
- **Breaking:** Changed `[RequiredWhen]` and `[RequiredAnyOf]` to take the C# name of a member, such as `nameof(Kind)`, instead of its key.
- **Breaking:** Renamed `RequiredAnyOfAttribute.Keys` to `Members`.
- **Breaking:** Changed the reader to take the last value of a key that a document sets twice, as System.Text.Json does. `AllowDuplicateProperties = false` in the settings makes it an error.
- **Breaking:** Changed `HexNumber.TryParse` so a call that passes `out var` doesn't compile, because of the `ulong` overloads. It has to write `out long` or `out ulong`.
- **Breaking:** Changed `OptionsSource.Object` to count an empty list or dictionary as set, so an empty list replaces the list of an earlier source. Only `null` and a struct collection at its default, such as `default(ImmutableArray<T>)`, stay unset.
- **Breaking:** Changed `OptionsSource.Text` to add the items of a text that is a JSON array, such as `["a", "b"]`, to a list of single values, such as numbers or strings. Any other text is still 1 item.
- Changed the reader to skip the checks of a value that a later source replaces.
- Changed the reader to fill a populated section, dictionary or list with every value of a repeated key, also when only the declaring type is marked `[JsonObjectCreationHandling(Populate)]`.
- Changed the reader and the schema to match keys in any letter case when `PropertyNameCaseInsensitive` is on. Dictionary keys and `$schema` aren't affected.
- Changed the reader and the schema to drop unknown keys when `UnmappedMemberHandling` is `Skip`. A type marked `[JsonUnmappedMemberHandling]` keeps its own handling.
- Changed the reader to stop at the `MaxDepth` of the settings instead of 64. A value that nests deeper than the stack of the thread allows fails as nested too deep.
- Changed the reader to read comments and trailing commas as `ReadCommentHandling` and `AllowTrailingCommas` set them.
- Changed `OptionsReader.Read(types, source, overrides)` to take a type that drops unknown keys. It only refuses a type with a `[JsonExtensionData]` member.
- Changed the reader and the schema to take `null` for an item or a value whose annotation allows it, such as in `List<string?>`.
- Changed the reader and the schema to take `null` for every reference member, item and value when `RespectNullableAnnotations` is off.
- Changed the reader and the schema to take `null` for the items of a collection that a member doesn't reach through its type arguments, such as the root or a class that derives from `List<string>`.
- Changed the reader and the schema to take the C# name of an enum member and a number of its underlying type, also a number that isn't the value of any member, as `JsonStringEnumConverter` reads them.
- Changed the reader and the schema to take enum names joined by commas, such as `"console, file"`, with white space around each name.
- Changed the reader and the schema to take a single name, a number or names joined by commas for a flags enum, besides a list. A list also takes numbers.
- Changed `Choice.TryParse` to take the C# name of a member.
- Changed `[ChoiceAlias(member, alias)]` to work on an enum member, where the alias stands for the given member.
- Changed `[ChoiceAlias(member, alias)]` to take any value of the enum, such as a combination of flags.
- Changed `[RequiredWhen]` to match an enum sibling in every spelling the reader takes, such as a number or names joined by commas. Its schema matches the names, the aliases and the number of the value.
- Changed the reader and the schema to take a dictionary key of every type System.Text.Json reads as a key, such as `double`, `Guid`, `DateTime` or a flags enum.
- Changed the reader and the schema to take an integer key with leading zeros, such as `"007"`. A key of a signed type also takes a plus sign.
- Changed the reader and the schema to take every spelling of an enum for an enum key, such as `"3"` or `"console, file"`.
- Changed the reader, the schema and `HexNumber.TryParse` to take a hex string with an uppercase prefix, such as `"0X40"`.
- Changed the reader to fail on every framework for a number that System.Text.Json on .NET Framework fails to read because of its exponent, such as `1e-2147483648` for a `double` or `1e-4294967296` for a `decimal`.
- Changed `OptionsSource.Text` to take `true` or `false` in any ASCII letter case for a `bool`, such as `True`.
- Changed the reader to run a validation attribute that it doesn't check itself, such as `[EmailAddress]`, on a `null` value too.
- Changed `[RequiredAnyOf]` to allow more than one on a type. An object has to set a member of each.
- Changed `[RequiredAnyOf]` to take 1 member. Without members it doesn't require anything.
- Changed `[RequiredAnyOf]` and `[RequiredWhen]` to count a member or a value listed twice once instead of throwing.
- Changed the messages of the reader to show a long value or key whole instead of cutting it at 40 characters.
- Made `LogLevelExtensions.ToShortName` public.
- Unsealed `ExceptionError` and made its constructor protected, so another library can derive from it.
- Changed `FileSink` so several sinks and processes can write the same file. Each write takes a named lock for the file.
- Changed the trim of `FileSink` to erase multiples of `linesToErase` until the file is at `maxLines` or below. It keeps a byte order mark at the start of the file.
- Changed `FileSink` to only write to a path that can't seek, such as a pipe, without trimming it.
- Changed `FileSink.Dispose` to wait on every call. On a writer thread, such as in a formatter, it returns at once.
- Changed `FileSink` to count a line that can't be formatted or encoded with the dropped lines. The line about them is now `Dropped lines: 5 (queue full: 3, failed write: 2, failed format: 0)`.

### Removed
- Removed the rule that `linesToErase` is at least a sixteenth of `maxLines`.

### Fixed
- Fixed `OptionsSource.Object`, which refused an instance of the struct when the options type was a nullable struct.
- Fixed the reader, which threw the `JsonException` of a converter or a callback that failed while it bound a value for a validation attribute. The read returns it as an error at that value, with the other errors of the document.

## [0.1.0-preview.1] - 2026-11-29

### Added
- `OptionsReader.Read<T>` reads a JSONC string, UTF-8 bytes or a `JsonElement` into an options type. It checks the whole document before it binds and returns a `Result<T>`. A failed read has every problem of the document in an `OptionsErrors`, and each `OptionsError` has its kind, path, origin, line and column.
- `OptionsReader.Read<T>(source, overrides)` reads layered sources, where each later source overrides the earlier ones. A section merges member by member and a dictionary entry by entry, and required members are judged on the merged result. `OptionsSource.Json` takes a document, `OptionsSource.Text` takes keys and text values from a command line, and `OptionsSource.Object` takes the members of an instance that are set.
- `OptionsReader.Read(types, source, overrides)` reads several options types that share the root object, each from the root keys it declares, and `OptionsSchemaExporter.Export(types, title)` exports the schema of such a document.
- `[ChoiceAlias(member, alias)]` on an option, for an enum from another assembly. Its aliases only apply to that option.
- The in-box `[Required]`, `[Range]`, `[StringLength]`, `[MinLength]`, `[MaxLength]` and `[RegularExpression]` work on options, and they behave the same on every framework, because the options layer checks them itself. Any other `ValidationAttribute` runs on the bound value.
- An enum option binds from the kebab case name of each member or an alias, so an options type declares a choice as a property of the enum type.
- `Choice.TryParse` for reading an enum from text that doesn't come from a document. It returns `false` for `null`.
- `HexNumber.TryParse` for text and for a `JsonElement`. It reads a whole number or a `"0x"` hex string in the range of `long`. A `JsonElement` has to be a JSON number, where `1.0` or `1e2` counts as whole, or a hex string.
- An enum member takes the name its `[JsonStringEnumMemberName]` gives it in place of the kebab case name.
- `RequiredAnyOfAttribute` for an options object that must set at least one of several options.
- `LogEvent.Timestamp`, the time the line was written, which the formatter writes instead of the time it formats the line.
- `BeginScope(level, $"...")`, which only builds the header when a sink writes at that level.

### Changed
- **Breaking:** `[RequiredWhen]` takes the key of a sibling option and values of the sibling's type, such as `[RequiredWhen("kind", OutputKind.File)]`, instead of a path from the root and strings. A document can write the sibling's value in any letter case or through an alias. The attribute can also mark a field or a parameter.
- `ChoiceAliasAttribute` can be repeated.
- **Breaking:** `Choice.GetNames` returns an `IReadOnlyList<string>` instead of an array.
- **Breaking:** an enum name matches in any ASCII letter case, and every other character has to match exactly, so a name reads the same under every culture. An enum whose names or aliases are only different in letter case throws an `InvalidOperationException`, and so does an empty name or alias.
- AslHelp.Options targets `netstandard2.0`, `net4.8.1` and `net11.0`, and it depends on AslHelp.Results. On `net11.0` it uses the System.Text.Json that comes with .NET instead of the package.
- **Breaking:** the `AslHelp.Shared` package -> `AslHelp.Results`, `AslHelp.Logging` and `AslHelp.Options`. The namespaces stay the same.
- **Breaking:** `LogLevel` loses its aliases `trce`, `dbug`, `info`, `warn` and `fail`, so an options document spells a level by its kebab case name. A formatted line still shows the same short names.
- **Breaking:** `OptionsSchemaExporter.Export(type, title, allowColonKeys)` -> `OptionsSchemaExporter.Export<T>(title)` in the `AslHelp.Options` namespace. The schema is generated from the contract `OptionsReader` checks against, so every document the reader takes validates against it. It lists the colon keys of every object, takes an enum name in any ASCII letter case, states `[RequiredWhen]` as `if` and `then`, and has the `default` of each member a new instance sets and the `description` of each type.
- A choice is spelled the way `JsonNamingPolicy.KebabCaseLower` writes the member name, so `FField` is `f-field`.
- `Choice.GetNames` lists the aliases after the names.
- An enum with a `[JsonConverter]` of its own binds through that converter.
- `Logger` writes a line without taking a lock, so a sink can write or add a sink while it writes. `Logger.Log` skips a level that no sink takes. `Logger.Dispose` disposes every sink even when one throws, and then throws an `AggregateException`.
- `FileSink` formats each line on its writer thread and flushes the file once its queue is empty. Its queue takes up to 8,192 lines and drops new ones while it's full, and the writer writes one line with the number of dropped lines once it catches up. A failed write drops the lines that haven't reached the file yet and counts them with the dropped lines. A line the formatter throws for is written in the default format instead. The trim rewrites the file in place, so it works while another process reads the file.
- A formatted line writes a line break in the message as `\n` or `\r`, so one event is one line.
- `Log(level, $"...")` appends a string, a span of characters and the common value types without boxing them, and it pads a value to a width, such as `{value,8:X}`.
- **Breaking:** `FileSink` throws when `linesToErase` is less than a sixteenth of `maxLines`, because each trim rewrites the whole file.
- **Breaking:** `LogTrace`, `LogDebug`, `LogInformation`, `LogWarning` and `LogError` -> `Log(level, $"...")`, which still only builds the message when a sink writes at that level. The 5 handler types -> `LogInterpolatedStringHandler`.
- **Breaking:** `Log(level, message)`, `Log(level, $"...")` and `BeginScope(level, message)` are members of `Logger` instead of extension members on `LoggerExtensions`, so a script that calls them through `dynamic` finds them.
- `Log(level, message)` and `BeginScope(level, message)` take a `null` message and write an empty one.
- **Breaking:** `ILogSink.Write` and `LogFormatter` lose the `indent` parameter. `LogEvent.Indent` has the number of scopes the line was written in, so a sink that formats the line later still indents it.
- **Breaking:** `Logger.AddSink` throws an `ObjectDisposedException` once the logger is disposed, because the logger would never dispose that sink.
- **Breaking:** `Unwrap` on a failed result throws an `InvalidOperationException` whose message is the error's message. For an `ExceptionError` the wrapped exception is its `InnerException`.
- **Breaking:** `Expect` on a failure throws with the given message and the message of the error after it, like `Reading the level: Couldn't read 4 bytes at 0x10.`, and keeps the exception of an `ExceptionError` as the `InnerException`. `ExpectErr` on a success of a `Result<TValue>` throws with the given message and the value after it.
- **Breaking:** `Result.ToString` and `Result<TValue>.ToString` print `Ok`, `Ok: value` or `Err: message`.
- **Breaking:** `new ExceptionError(exception)` -> `ExceptionError.FromException(exception)`.
- **Breaking:** the `@default` parameter of `UnwrapOr` and `MapOr` -> `defaultValue`. The `fn` parameter of `Map`, `MapErr` and `MapOr` -> `selector`, of `UnwrapOrElse` -> `errorSelector`, of `AndThen` -> `continuation` and of `OrElse` -> `recovery`.
- **Breaking:** a method of `Result` or `Result<TValue>` that takes a function, an action or a message throws for `null` on a success and on a failure alike, not only when it would call it.
- **Breaking:** the methods of `Result` and `Result<TValue>` are members of the structs instead of extension members on `ResultExtensions`.

### Removed
- **Breaking:** `ChoiceAttribute`, `Choice.Parse` and `Choice.GetAliases`.
- **Breaking:** `OptionsBinder`, `OptionsValidator`, `ColonKeys`, `OptionsContract` and `OptionMember`, with the `AslHelp.Options.Binding` namespace. `OptionsReader.Read<T>` checks and binds a document in one pass, colon keys included.
- **Breaking:** `OptionsAttribute`. Every type an options type reaches is read by the same rules, so there's nothing to mark.
- **Breaking:** `OptionValidationAttribute`. A rule of your own is a `ValidationAttribute`.
- **Breaking:** `HexNumber.Parse` and `HexNumber.Read`. `HexNumber.TryParse` reads the same input and returns `false` instead of throwing.
- **Breaking:** `HexNumberConverter`, `CapabilityAttribute`, `CapabilityState` and `UnavailableCapability`.
- **Breaking:** `OptionsSchemaExporter.Minify`, and the schema of a type or converter from its public static `WriteSchema` or `WriteRules` method. The validation attributes and `[RequiredAnyOf]` state those rules.
- **Breaking:** `Logger.WithPrefix`, `Logger.Prefix`, `Logger.GetSink` and `LogEvent.Prefix`.
- **Breaking:** `LogFormatter.FormatPlain`, `FormatWithTimestamp`, `FormatWithLocation` and `FormatWithTimestampAndLocation`. `LogFormatter.Create` still returns them.
- **Breaking:** `Result.Err` and `Result.Err<TValue>`. A `ResultError` converts to a failed result on its own.
- **Breaking:** `Result<TValue>.MapOrElse`. `Match` takes the same functions in the same order.
- **Breaking:** the `ExceptionError(exception, message)` constructor.
- **Breaking:** `LazyKeyedCollection<TKey, TValue>` and `IReadOnlyKeyedCollection<TKey, TValue>`.

### Fixed
- Disposing a scope also closes the scopes opened inside it, so a script that disposes the outer scope first doesn't leave every later line indented.
- `FileSink` resolves a relative path once, when it's created, so a later change of the current directory doesn't move the log. An empty or invalid path throws from the constructor instead of dropping every line.
- On .NET Framework, `FileSink` writes a trace line from a file whose name has a character that isn't allowed in a path, instead of dropping it.

## [0.1.0-alpha.3] - 2026-11-26

### Changed
- The package depends on System.Text.Json 10.0.8, the version LiveSplit ships.
- A key that no option member matches now fails with `{type} doesn't have a member the document calls '{key}'.`.
- **Breaking:** `ILogSink.Emit` -> `ILogSink.Write` on every sink, `FileSink` included. Its `e` parameter is now `logEvent`, as on `LogFormatter` and `Logger.Log`.
- **Breaking:** `Logger.Add` -> `Logger.AddSink` and the `where` parameter of `Logger.GetSink` -> `predicate`.
- **Breaking:** `LogFormatter.ForLevel` -> `LogFormatter.Create`, with `stamped` -> `includeTimestamp`. The formatters `Plain`, `Stamped`, `Located` and `Traced` -> `FormatPlain`, `FormatWithTimestamp`, `FormatWithLocation` and `FormatWithTimestampAndLocation`.
- **Breaking:** `OptionCheckAttribute` -> `OptionValidationAttribute`, with `Check` -> `Validate` on it and on `ChoiceAttribute`.
- **Breaking:** `ChoiceAliasAttribute.Spelling` -> `ChoiceAliasAttribute.Alias`. `Choice.Spellings` -> `Choice.GetNames`, `Choice.Aliases` -> `Choice.GetAliases` and the `option` parameter of `Choice.Parse` -> `path`.
- **Breaking:** the `named` parameter of `HexNumber.Parse` and `HexNumber.Read` -> `paramName`.
- **Breaking:** `UnavailableCapability.Check` -> `UnavailableCapability.Validate` and `UnavailableCapability.Require` -> `UnavailableCapability.ThrowIfUnavailable`.
- **Breaking:** `OptionsValidator.Require` -> `ThrowIfMissingRequired`, `Unset` -> `GetUnsetKeys`, `CheckKeys` -> `ValidateKeys` and `CheckValues` -> `ValidateValues`. The `owner` parameter of `ValidateKeys` is now `objectName`.
- **Breaking:** `OptionsContract.Members` -> `GetMembers`, `Member` -> `GetMember`, `Read` -> `GetValue` and `Capabilities` -> `GetCapabilities`. `TryMember` -> `TryGetMember`, which returns a `bool` and sets the member through an `out` parameter.
- **Breaking:** `OptionsBinder.Bind` -> `OptionsBinder.Deserialize` and `Overlay` -> `ApplyOverrides`.
- **Breaking:** `OptionsSchemaExporter.Minified` -> `OptionsSchemaExporter.Minify` and the `colonKeys` parameter of `Export` -> `allowColonKeys`.

### Removed
- **Breaking:** `ProfileCatalogue<TKey, TOptions>`, `VersionedProfileCatalogue<TOptions>`, `ProfileKey`, `ProfileVersions`, `ProfileFallback` and `EngineVersionAttribute`.
- **Breaking:** `OptionsBinder.ParseProfile` and `OptionsBinder.EnumerateShipped`.

## [0.1.0-alpha.2] - 2026-10-23

### Added
- `Unwrap`, `Expect`, `UnwrapOr`, `UnwrapOrDefault`, `UnwrapOrElse`, `TryUnwrap`, `UnwrapErr`, `ExpectErr` and `TryUnwrapErr` for reading a result's value or error.
- `Map`, `MapErr`, `MapOr`, `MapOrElse` and `Match` for turning a result into another result or a value.
- `And`, `AndThen`, `Or` and `OrElse` for chaining results.
- `Inspect` and `InspectErr` for running an action on a result without changing it.
- `LazyKeyedCollection<TKey, TValue>` and `IReadOnlyKeyedCollection<TKey, TValue>` for finding items by key in a source that is enumerated lazily and cached.
- `Logger` for writing log lines to sinks, with `ILogSink`, `LogEvent`, `LogLevel` and the `Plain`, `Stamped`, `Located` and `Traced` formatters.
- `LogTrace`, `LogDebug`, `LogInformation`, `LogWarning` and `LogError` for writing an interpolated message that is only composed when a sink writes at that level, plus `Log` and `BeginScope` that take a level and a message.
- `FileSink` for writing log lines to a file on a separate thread, erasing the oldest lines once the file gets too long.
- `LogFormatter.ForLevel` for picking the formatter that fits a sink's lowest level.
- `Choice` and `ChoiceAliasAttribute` for reading an enum from its kebab-case name or an alias.
- `HexNumber` and `HexNumberConverter` for reading a number written as `0x` hex.
- `OptionsBinder` for binding a JSONC document to an options type, reading a validated profile with `ParseProfile` and overlaying one bound object onto another.
- `OptionsContract` for reading the members an options type binds and the values under them.
- `OptionsValidator` for checking required leaves, marked values and document keys.
- `OptionsSchemaExporter` for exporting a JSON schema of an options type, with each member's `[Description]`.
- `CapabilityAttribute` and `UnavailableCapability` for options an entry may leave out when it declares the capability that reads them unavailable.
- `ProfileCatalogue<TKey, TOptions>` and `VersionedProfileCatalogue<TOptions>` for registering profiles and choosing the newest one at or below a target's version, with `ProfileKey` as the key.
- `ProfileVersions` for ordering engine versions the way Unity orders its releases.
- `ProfileFallback` for warning about versions that use the data of a nearby entry.
- `EngineVersionAttribute` for checking that an option is an engine version.

## [0.1.0-alpha.1] - 2026-10-22

### Added
- `Result` and `Result<TValue>` for operations that fail without throwing, with `ResultError` as the base type for their errors.
- `ExceptionError` for returning a caught exception as a failure.

[Unreleased]: https://github.com/asl-help/AslHelp.Shared/compare/1.0.0-preview.2...HEAD
[1.0.0-preview.2]: https://github.com/asl-help/AslHelp.Shared/compare/1.0.0-preview.1...1.0.0-preview.2
[1.0.0-preview.1]: https://github.com/asl-help/AslHelp.Shared/compare/0.1.0-preview.1...1.0.0-preview.1
[0.1.0-preview.1]: https://github.com/asl-help/AslHelp.Shared/compare/0.1.0-alpha.3...0.1.0-preview.1
[0.1.0-alpha.3]: https://github.com/asl-help/AslHelp.Shared/compare/0.1.0-alpha.2...0.1.0-alpha.3
[0.1.0-alpha.2]: https://github.com/asl-help/AslHelp.Shared/compare/0.1.0-alpha.1...0.1.0-alpha.2
[0.1.0-alpha.1]: https://github.com/asl-help/AslHelp.Shared/releases/tag/0.1.0-alpha.1
