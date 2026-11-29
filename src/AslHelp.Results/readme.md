# AslHelp.Results

[![AslHelp.Results on NuGet](https://img.shields.io/nuget/vpre/AslHelp.Results?label=AslHelp.Results)](https://www.nuget.org/packages/AslHelp.Results)

AslHelp.Results is a small .NET library with `Result` types for operations that fail without throwing. The other AslHelp packages return them.

## Install

```
dotnet add package AslHelp.Results
```

## Usage

### Returning a result

The types are in the `AslHelp` namespace. A method returns a `Result<T>` with either a value or a `ResultError`. Each kind of failure is a sealed error record with a factory method for each case:

```cs
using AslHelp;

public sealed record LevelError : ResultError
{
    private LevelError(string message)
    {
        Message = message;
    }

    public override string Message { get; }

    public static LevelError Negative(int level)
    {
        return new($"Level {level} is negative.");
    }
}

Result<int> ReadLevel(int raw)
{
    if (raw < 0)
    {
        return LevelError.Negative(raw);
    }

    return raw;
}
```

`Result` works the same way for operations that don't return a value.

### Reading a result

`TryUnwrap` reads a result and hands the error back up when it failed:

```cs
Result<string> DescribeLevel(int raw)
{
    if (!ReadLevel(raw).TryUnwrap(out var level, out var error))
    {
        return error;
    }

    return $"Level {level}";
}
```

`Unwrap` returns the value and throws an `InvalidOperationException` with the error's message when the result failed. `Expect` throws with a message you pass, followed by the error's message. `UnwrapOr` returns a fallback in that case instead of throwing.

### Chaining

`AndThen` and `Map` run the next step only after a success. `Match` turns the outcome into one value:

```cs
string DescribeNextLevel(int raw)
{
    return ReadLevel(raw)
        .AndThen(level => ReadLevel(level + 1))
        .Map(level => level * 2)
        .Match(level => $"Level {level}", error => error.Message);
}
```

`OrElse` recovers from a failure, `MapErr` replaces the error and `Inspect` looks at the value without changing the result.

### Exceptions

`ExceptionError` turns a caught exception into a failure with the exception's message:

```cs
try
{
    return File.ReadAllText(path);
}
catch (IOException ex)
{
    return ExceptionError.FromException(ex);
}
```

## License

[0BSD](https://github.com/asl-help/AslHelp.Shared/blob/main/license.md)
