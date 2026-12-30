# AslHelp.Results

[![AslHelp.Results on NuGet](https://img.shields.io/nuget/vpre/AslHelp.Results?label=AslHelp.Results)](https://www.nuget.org/packages/AslHelp.Results)

`Result` types for .NET operations that fail without throwing.

- Methods return a value or an [error](#resulterror) with a plain `return`
- [Chained](#chaining) steps stop at the first error
- Caught exceptions can be returned as [errors](#exceptionerror)

```
dotnet add package AslHelp.Results --prerelease
```

## Usage

```cs
using AslHelp;

Console.WriteLine(DescribeLevel(4));
Console.WriteLine(DescribeLevel(-1));

static string DescribeLevel(int raw)
{
    if (!ReadLevel(raw).TryUnwrap(out int level, out var error))
    {
        return error.Message;
    }

    return $"Level {level}";
}

static Result<int> ReadLevel(int raw)
{
    if (raw < 0)
    {
        return LevelError.Negative(raw);
    }

    return raw;
}
```

```
Level 4
Level -1 is negative.
```

A method without a value returns `Result` and ends with `return Result.Ok();`.

## `ResultError`

```cs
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
```

## Reading

| `Result<T>` method | Description |
| --- | --- |
| `TryUnwrap` | Returns whether the operation succeeded, with the value or the error. |
| `Unwrap` | Returns the value, or throws an `InvalidOperationException` with the error message. |
| `Expect` | Same as `Unwrap`, with your own text in front of the error message. |
| `UnwrapOr` | Returns the value, or the fallback you pass. |

## Chaining

```cs
string text = ReadLevel(4)
    .Map(level => level + 1)
    .AndThen(level => ReadLevel(level))
    .Match(level => $"Level {level}", error => error.Message);

Console.WriteLine(text);
```

```
Level 5
```

| `Result<T>` method | Description |
| --- | --- |
| `Map` | Changes the value. |
| `MapErr` | Changes the error. |
| `AndThen` | Runs the next operation after a success. |
| `OrElse` | Runs another operation after a failure. |
| `Inspect` | Runs an action on the value and returns the same result. |
| `Match` | Turns the value or the error into 1 type. |

## `ExceptionError`

```cs
static Result<string> ReadFile(string path)
{
    try
    {
        return File.ReadAllText(path);
    }
    catch (IOException ex)
    {
        return ExceptionError.FromException(ex);
    }
}
```

The error has the message of the exception unless you pass your own.

## License

[0BSD](https://github.com/asl-help/AslHelp.Shared/blob/main/license.md)
