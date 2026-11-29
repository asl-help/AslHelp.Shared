# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/2.0.0/), and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added
- An enum option binds from the kebab case name of each member or an alias, so an options type declares a choice as a property of the enum type.
- `Choice.TryParse` for reading an enum from text that doesn't come from a document.
- `PatternAttribute` for an option that must match a regular expression.
- `RequiredAnyOfAttribute` for an options object that must set at least one of several options.
- `LogEvent.Timestamp`, the time the line was written, which the formatter writes instead of the time it formats the line.
- `BeginScope(level, $"...")`, which only builds the header when a sink writes at that level.

### Changed
- AslHelp.Options targets `netstandard2.0`, `net4.8.1` and `net11.0`, and it depends on AslHelp.Results. On `net11.0` it uses the System.Text.Json that comes with .NET instead of the package.
- **Breaking:** the `AslHelp.Shared` package -> `AslHelp.Results`, `AslHelp.Logging` and `AslHelp.Options`. The namespaces stay the same.
- **Breaking:** `LogLevel` loses its aliases `trce`, `dbug`, `info`, `warn` and `fail`, so an options document spells a level by its kebab case name. A formatted line still shows the same short names.
- `OptionsValidator.ThrowIfMissingRequired` and `OptionsValidator.ValidateValues` check the items of every list and dictionary of an options type. A validation mark on a list applies to each item. An error names an item by its path, such as `versions[0].hash`.
- `OptionsBinder.Deserialize` checks every choice of a document and fails with `The '{path}' option has the unknown value '{value}'. Use one of {spellings}.`.
- An unknown key at the root fails with `The document has an unknown option '{key}'. Use one of {keys}.`. An unknown key further down names its object by the full path.
- The exported schema lists the options declared `required` and states `[RequiredAnyOf]` and the rules of the validation marks. A nullable enum or `int` takes `null` in the schema.
- An `int` option takes a negative hex string such as `"-0x10"`, so both spellings take the range of `int`. A value outside that range fails with `'{text}' doesn't fit in a 32-bit integer.`.
- A choice is spelled the way `JsonNamingPolicy.KebabCaseLower` writes the member name, so `FField` is `f-field`.
- `Choice.GetNames` lists the aliases after the names.
- `OptionsBinder.Deserialize` checks every `int` of a document and fails with `The '{path}' option has the value '{value}', which isn't a whole number or a 0x hex string.` or `The '{path}' option has the value '{value}', which doesn't fit in a 32-bit integer.`.
- A fraction such as `1.5` for an `int` fails saying it isn't a whole number, instead of saying it doesn't fit.
- The validator, the binder and the schema reach through nested lists and dictionaries, such as `List<List<T>>` or `Dictionary<string, List<T>>`, so a validation mark applies to each innermost item.
- `[RequiredWhen]` compares a choice by member, so it can list an alias. It can mark a field too.
- `OptionsContract.GetMembers` and `OptionsContract.TryGetMember` leave out the `[JsonExtensionData]` member.
- An enum with a `[JsonConverter]` of its own binds through that converter. Writing an enum value that no member has fails.
- `PatternAttribute` matches the way the JSON schema does: `$` only matches at the end of the value, and `\d` and `\w` only take ASCII characters. A match that runs longer than one second fails like a mismatch, and a malformed pattern throws an `ArgumentException` when the attribute is created.
- `Logger` writes a line without taking a lock, so a sink can write or add a sink while it writes. `Logger.Log` skips a level that no sink takes. `Logger.Dispose` disposes every sink even when one throws, and then throws an `AggregateException`.
- `FileSink` formats each line on its writer thread and flushes the file once its queue is empty. Its queue takes up to 8,192 lines and drops new ones while it's full, and the writer writes one line with the number of dropped lines once it catches up. A failed write drops the lines that haven't reached the file yet and counts them with the dropped lines. A line the formatter throws for is written in the default format instead. The trim rewrites the file in place, so it works while another process reads the file.
- A formatted line writes a line break in the message as `\n` or `\r`, so one event is one line.
- `Log(level, $"...")` appends a string, a span of characters and the common value types without boxing them, and it pads a value to a width, such as `{value,8:X}`.
- **Breaking:** `ColonKeys.Expand(node)` -> `ColonKeys.Expand(node, type)`, which follows the options type. It expands a colon key in every object of a type marked `[Options]`, also in an item of a list or a value of a dictionary, and leaves the keys of a dictionary whole. A key or a document that nests deeper than 64 levels fails. The schema takes colon keys in exactly those objects.
- **Breaking:** `FileSink` throws when `linesToErase` is less than a sixteenth of `maxLines`, because each trim rewrites the whole file.
- **Breaking:** `LogTrace`, `LogDebug`, `LogInformation`, `LogWarning` and `LogError` -> `Log(level, $"...")`, which still only builds the message when a sink writes at that level. The 5 handler types -> `LogInterpolatedStringHandler`.
- **Breaking:** `Log(level, message)`, `Log(level, $"...")` and `BeginScope(level, message)` are members of `Logger` instead of extension members on `LoggerExtensions`, so a script that calls them through `dynamic` finds them.
- `Log(level, message)` and `BeginScope(level, message)` take a `null` message and write an empty one.
- **Breaking:** `ILogSink.Write` and `LogFormatter` lose the `indent` parameter. `LogEvent.Indent` has the number of scopes the line was written in, so a sink that formats the line later still indents it.
- **Breaking:** `Logger.AddSink` throws an `ObjectDisposedException` once the logger is disposed, because the logger would never dispose that sink.
- **Breaking:** `HexNumber.Read` -> a `HexNumber.Parse` overload that takes a `JsonElement`. Both overloads take a required `label` that names the value in an error, with no default.
- **Breaking:** `OptionValidationAttribute.WriteSchema(Utf8JsonWriter)` -> `WriteSchema(JsonObject)`, which adds the keywords of the rule to the schema of the value instead of replacing it. It writes nothing by default.
- **Breaking:** `Unwrap` on a failed result throws an `InvalidOperationException` whose message is the error's message. For an `ExceptionError` the wrapped exception is its `InnerException`.
- **Breaking:** `Expect` on a failure throws with the given message and the message of the error after it, like `Reading the level: Couldn't read 4 bytes at 0x10.`, and keeps the exception of an `ExceptionError` as the `InnerException`. `ExpectErr` on a success of a `Result<TValue>` throws with the given message and the value after it.
- **Breaking:** `Result.ToString` and `Result<TValue>.ToString` print `Ok`, `Ok: value` or `Err: message`.
- **Breaking:** `new ExceptionError(exception)` -> `ExceptionError.FromException(exception)`.
- **Breaking:** the `@default` parameter of `UnwrapOr` and `MapOr` -> `defaultValue`. The `fn` parameter of `Map`, `MapErr` and `MapOr` -> `selector`, of `UnwrapOrElse` -> `errorSelector`, of `AndThen` -> `continuation` and of `OrElse` -> `recovery`.
- **Breaking:** a method of `Result` or `Result<TValue>` that takes a function, an action or a message throws for `null` on a success and on a failure alike, not only when it would call it.
- **Breaking:** the methods of `Result` and `Result<TValue>` are members of the structs instead of extension members on `ResultExtensions`.

### Removed
- **Breaking:** `ChoiceAttribute`, `Choice.Parse` and `Choice.GetAliases`.
- **Breaking:** `CapabilityAttribute`, `CapabilityState`, `UnavailableCapability`, `OptionsContract.GetCapabilities` and the `OptionsValidator.ThrowIfMissingRequired` overload that takes unavailable capabilities.
- **Breaking:** `OptionsBinder.ApplyOverrides`, `OptionsBinder.Options` and the `OptionsBinder.Deserialize` overload that takes a string.
- **Breaking:** `OptionsContract.GetMember` and `OptionsContract.GetValue`.
- **Breaking:** `OptionMember.Get`, `Set`, `Type`, `IsSection`, `IsRequired`, `RequiredWhen` and `Capabilities`. `OptionMember.Key` stays.
- **Breaking:** `OptionsValidator.GetUnsetKeys` and `OptionsValidator.ValidateKeys`. `OptionsBinder.Deserialize` still checks every key.
- **Breaking:** `OptionsSchemaExporter.Minify` and the schema of a type or converter with a public static `WriteSchema` or `WriteRules` method. The validation marks and `[RequiredAnyOf]` state those rules.
- **Breaking:** `HexNumberConverter`. `OptionsBinder` still binds every `int` through it.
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

[Unreleased]: https://github.com/asl-help/AslHelp.Shared/compare/0.1.0-alpha.3...HEAD
[0.1.0-alpha.3]: https://github.com/asl-help/AslHelp.Shared/compare/0.1.0-alpha.2...0.1.0-alpha.3
[0.1.0-alpha.2]: https://github.com/asl-help/AslHelp.Shared/compare/0.1.0-alpha.1...0.1.0-alpha.2
[0.1.0-alpha.1]: https://github.com/asl-help/AslHelp.Shared/releases/tag/0.1.0-alpha.1
