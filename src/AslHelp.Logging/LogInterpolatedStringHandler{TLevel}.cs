using System;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

namespace AslHelp.Logging;

/// <summary>
///     Represents an interpolated log message that is only built when a sink writes at its level.
/// </summary>
/// <typeparam name="TLevel">
///     The level's marker type, such as <see cref="LogLevels.Debug"/>, or <see cref="LogLevels.Unspecified"/> for a level
///     that is passed as an argument.
/// </typeparam>
/// <remarks>
///     Values are formatted with the invariant culture.
/// </remarks>
[InterpolatedStringHandler]
public readonly ref struct LogInterpolatedStringHandler<TLevel>
    where TLevel : struct, ILogLevel
{
    // A builder that grew past this many characters isn't kept for the next message.
    private const int MaxCachedCapacity = 1024;

    private readonly StringBuilder? _builder;

    /// <summary>
    ///     Initializes a new instance of the <see cref="LogInterpolatedStringHandler{TLevel}"/> struct at the level of
    ///     <typeparamref name="TLevel"/>.
    /// </summary>
    /// <param name="literalLength">The number of characters in the literal parts of the message.</param>
    /// <param name="formattedCount">The number of interpolated values in the message.</param>
    /// <param name="logger">The logger the message is written to.</param>
    /// <param name="isEnabled">
    ///     <see langword="true"/> if a sink writes at the level of <typeparamref name="TLevel"/>, or
    ///     <see langword="false"/> for a level no sink writes.
    /// </param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="logger"/> is <see langword="null"/>.
    /// </exception>
    public LogInterpolatedStringHandler(int literalLength, int formattedCount, Logger logger, out bool isEnabled)
        : this(literalLength, formattedCount, logger, default(TLevel).Level, out isEnabled) { }

    /// <summary>
    ///     Initializes a new instance of the <see cref="LogInterpolatedStringHandler{TLevel}"/> struct at the specified
    ///     level.
    /// </summary>
    /// <param name="literalLength">The number of characters in the literal parts of the message.</param>
    /// <param name="formattedCount">The number of interpolated values in the message.</param>
    /// <param name="logger">The logger the message is written to.</param>
    /// <param name="level">The level the message is written at.</param>
    /// <param name="isEnabled">
    ///     <see langword="true"/> if a sink writes at <paramref name="level"/>, or <see langword="false"/> for a level no
    ///     sink writes.
    /// </param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="logger"/> is <see langword="null"/>.
    /// </exception>
    public LogInterpolatedStringHandler(int literalLength, int formattedCount, Logger logger, LogLevel level, out bool isEnabled)
    {
        ArgumentNullException.ThrowIfNull(logger);

        isEnabled = logger.IsEnabled(level);
        _builder = isEnabled ? RentBuilder(literalLength + (formattedCount * 8)) : null;
    }

    internal bool IsEnabled => _builder is not null;

    /// <summary>
    ///     Appends a literal part of the message.
    /// </summary>
    /// <param name="value">The literal to append.</param>
    public void AppendLiteral(string value)
    {
        _ = _builder?.Append(value);
    }

    /// <summary>
    ///     Appends an interpolated value.
    /// </summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="value">The value to append.</param>
    public void AppendFormatted<T>(T value)
    {
        AppendFormatted(value, null);
    }

    /// <summary>
    ///     Appends an interpolated value with a format.
    /// </summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="value">The value to append.</param>
    /// <param name="format">The format to render the value with, such as <c>"X"</c>.</param>
    public void AppendFormatted<T>(T value, string? format)
    {
        _ = _builder?.Append(value is IFormattable formattable
            ? formattable.ToString(format, CultureInfo.InvariantCulture)
            : value?.ToString());
    }

    /// <summary>
    ///     Appends an interpolated value padded to a width, with a format.
    /// </summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="value">The value to append.</param>
    /// <param name="alignment">
    ///     The width to pad the value to with spaces. A positive width aligns the value to the right, a negative
    ///     one to the left.
    /// </param>
    /// <param name="format">
    ///     The format to render the value with, such as <c>"X"</c>, or <see langword="null"/> for the default format.
    /// </param>
    public void AppendFormatted<T>(T value, int alignment, string? format = null)
    {
        if (_builder is null)
        {
            return;
        }

        int start = _builder.Length;

        AppendFormatted(value, format);
        Pad(start, alignment);
    }

    /// <summary>
    ///     Appends an interpolated string.
    /// </summary>
    /// <param name="value">The string to append.</param>
    public void AppendFormatted(string? value)
    {
        _ = _builder?.Append(value);
    }

    /// <summary>
    ///     Appends an interpolated string padded to a width.
    /// </summary>
    /// <param name="value">The string to append.</param>
    /// <param name="alignment">
    ///     The width to pad the string to with spaces. A positive width aligns the string to the right, a negative
    ///     one to the left.
    /// </param>
    public void AppendFormatted(string? value, int alignment)
    {
        if (_builder is null)
        {
            return;
        }

        int start = _builder.Length;

        _ = _builder.Append(value);
        Pad(start, alignment);
    }

    /// <summary>
    ///     Appends an interpolated span of characters.
    /// </summary>
    /// <param name="value">The characters to append.</param>
    public unsafe void AppendFormatted(ReadOnlySpan<char> value)
    {
        if (_builder is null || value.IsEmpty)
        {
            return;
        }

        // .NET Standard 2.0 has no span overload of `Append`.
        fixed (char* chars = value)
        {
            _ = _builder.Append(chars, value.Length);
        }
    }

    /// <summary>
    ///     Appends an interpolated span of characters padded to a width.
    /// </summary>
    /// <param name="value">The characters to append.</param>
    /// <param name="alignment">
    ///     The width to pad the characters to with spaces. A positive width aligns them to the right, a negative one to
    ///     the left.
    /// </param>
    public void AppendFormatted(ReadOnlySpan<char> value, int alignment)
    {
        if (_builder is null)
        {
            return;
        }

        int start = _builder.Length;

        AppendFormatted(value);
        Pad(start, alignment);
    }

    /// <summary>
    ///     Appends an interpolated <see cref="bool"/>.
    /// </summary>
    /// <param name="value">The value to append.</param>
    public void AppendFormatted(bool value)
    {
        _ = _builder?.Append(value ? bool.TrueString : bool.FalseString);
    }

    /// <summary>
    ///     Appends an interpolated <see cref="bool"/> padded to a width.
    /// </summary>
    /// <param name="value">The value to append.</param>
    /// <param name="alignment">
    ///     The width to pad the value to with spaces. A positive width aligns the value to the right, a negative
    ///     one to the left.
    /// </param>
    public void AppendFormatted(bool value, int alignment)
    {
        if (_builder is null)
        {
            return;
        }

        int start = _builder.Length;

        AppendFormatted(value);
        Pad(start, alignment);
    }

    /// <inheritdoc cref="AppendFormatted{T}(T)"/>
    public void AppendFormatted(int value)
    {
        AppendFormatted(value, null);
    }

    /// <inheritdoc cref="AppendFormatted{T}(T, string?)"/>
    public void AppendFormatted(int value, string? format)
    {
        _ = _builder?.Append(value.ToString(format, CultureInfo.InvariantCulture));
    }

    /// <inheritdoc cref="AppendFormatted{T}(T, int, string?)"/>
    public void AppendFormatted(int value, int alignment, string? format = null)
    {
        if (_builder is null)
        {
            return;
        }

        int start = _builder.Length;

        AppendFormatted(value, format);
        Pad(start, alignment);
    }

    /// <inheritdoc cref="AppendFormatted{T}(T)"/>
    public void AppendFormatted(long value)
    {
        AppendFormatted(value, null);
    }

    /// <inheritdoc cref="AppendFormatted{T}(T, string?)"/>
    public void AppendFormatted(long value, string? format)
    {
        _ = _builder?.Append(value.ToString(format, CultureInfo.InvariantCulture));
    }

    /// <inheritdoc cref="AppendFormatted{T}(T, int, string?)"/>
    public void AppendFormatted(long value, int alignment, string? format = null)
    {
        if (_builder is null)
        {
            return;
        }

        int start = _builder.Length;

        AppendFormatted(value, format);
        Pad(start, alignment);
    }

    /// <inheritdoc cref="AppendFormatted{T}(T)"/>
    public void AppendFormatted(uint value)
    {
        AppendFormatted(value, null);
    }

    /// <inheritdoc cref="AppendFormatted{T}(T, string?)"/>
    public void AppendFormatted(uint value, string? format)
    {
        _ = _builder?.Append(value.ToString(format, CultureInfo.InvariantCulture));
    }

    /// <inheritdoc cref="AppendFormatted{T}(T, int, string?)"/>
    public void AppendFormatted(uint value, int alignment, string? format = null)
    {
        if (_builder is null)
        {
            return;
        }

        int start = _builder.Length;

        AppendFormatted(value, format);
        Pad(start, alignment);
    }

    /// <inheritdoc cref="AppendFormatted{T}(T)"/>
    public void AppendFormatted(ulong value)
    {
        AppendFormatted(value, null);
    }

    /// <inheritdoc cref="AppendFormatted{T}(T, string?)"/>
    public void AppendFormatted(ulong value, string? format)
    {
        _ = _builder?.Append(value.ToString(format, CultureInfo.InvariantCulture));
    }

    /// <inheritdoc cref="AppendFormatted{T}(T, int, string?)"/>
    public void AppendFormatted(ulong value, int alignment, string? format = null)
    {
        if (_builder is null)
        {
            return;
        }

        int start = _builder.Length;

        AppendFormatted(value, format);
        Pad(start, alignment);
    }

    /// <inheritdoc cref="AppendFormatted{T}(T)"/>
    public void AppendFormatted(float value)
    {
        AppendFormatted(value, null);
    }

    /// <inheritdoc cref="AppendFormatted{T}(T, string?)"/>
    public void AppendFormatted(float value, string? format)
    {
        _ = _builder?.Append(value.ToString(format, CultureInfo.InvariantCulture));
    }

    /// <inheritdoc cref="AppendFormatted{T}(T, int, string?)"/>
    public void AppendFormatted(float value, int alignment, string? format = null)
    {
        if (_builder is null)
        {
            return;
        }

        int start = _builder.Length;

        AppendFormatted(value, format);
        Pad(start, alignment);
    }

    /// <inheritdoc cref="AppendFormatted{T}(T)"/>
    public void AppendFormatted(double value)
    {
        AppendFormatted(value, null);
    }

    /// <inheritdoc cref="AppendFormatted{T}(T, string?)"/>
    public void AppendFormatted(double value, string? format)
    {
        _ = _builder?.Append(value.ToString(format, CultureInfo.InvariantCulture));
    }

    /// <inheritdoc cref="AppendFormatted{T}(T, int, string?)"/>
    public void AppendFormatted(double value, int alignment, string? format = null)
    {
        if (_builder is null)
        {
            return;
        }

        int start = _builder.Length;

        AppendFormatted(value, format);
        Pad(start, alignment);
    }

    /// <summary>
    ///     Appends an address.
    /// </summary>
    /// <param name="value">The address to append.</param>
    public void AppendFormatted(nint value)
    {
        AppendFormatted(value, null);
    }

    /// <summary>
    ///     Appends an address with a format.
    /// </summary>
    /// <param name="value">The address to append.</param>
    /// <param name="format">
    ///     The format to render the address with, such as <c>"X"</c>, or <see langword="null"/> for a decimal number.
    /// </param>
    public void AppendFormatted(nint value, string? format)
    {
        // Casts to an integer of the same size, because `nint` isn't `IFormattable` on .NET Framework.
        if (IntPtr.Size == sizeof(int))
        {
            AppendFormatted((int)value, format);
        }
        else
        {
            AppendFormatted((long)value, format);
        }
    }

    /// <summary>
    ///     Appends an address padded to a width, with a format.
    /// </summary>
    /// <param name="value">The address to append.</param>
    /// <param name="alignment">
    ///     The width to pad the address to with spaces. A positive width aligns the address to the right, a negative
    ///     one to the left.
    /// </param>
    /// <param name="format">
    ///     The format to render the address with, such as <c>"X"</c>, or <see langword="null"/> for a decimal number.
    /// </param>
    public void AppendFormatted(nint value, int alignment, string? format = null)
    {
        if (_builder is null)
        {
            return;
        }

        int start = _builder.Length;

        AppendFormatted(value, format);
        Pad(start, alignment);
    }

    /// <inheritdoc cref="AppendFormatted(nint)"/>
    public void AppendFormatted(nuint value)
    {
        AppendFormatted((ulong)value, null);
    }

    /// <inheritdoc cref="AppendFormatted(nint, string?)"/>
    public void AppendFormatted(nuint value, string? format)
    {
        AppendFormatted((ulong)value, format);
    }

    /// <inheritdoc cref="AppendFormatted(nint, int, string?)"/>
    public void AppendFormatted(nuint value, int alignment, string? format = null)
    {
        AppendFormatted((ulong)value, alignment, format);
    }

    // Called once, after the last append, because the builder goes back to the thread's cache.
    internal string ToStringAndClear()
    {
        if (_builder is null)
        {
            return "";
        }

        string message = _builder.ToString();

        if (_builder.Capacity <= MaxCachedCapacity)
        {
            _ = _builder.Clear();
            MessageBuilderCache.Builder = _builder;
        }

        return message;
    }

    // Pads the text appended since `start`, on the left if `alignment` is positive or on the right if it's negative.
    private void Pad(int start, int alignment)
    {
        int width = alignment == int.MinValue ? int.MaxValue : Math.Abs(alignment);
        int padding = width - (_builder!.Length - start);

        if (padding <= 0)
        {
            return;
        }

        _ = alignment > 0 ? _builder.Insert(start, " ", padding) : _builder.Append(' ', padding);
    }

    private static StringBuilder RentBuilder(int capacity)
    {
        var builder = MessageBuilderCache.Builder;

        if (builder is null)
        {
            return new(capacity);
        }

        // Takes the builder out of the cache, because a value can log while it's formatted.
        MessageBuilderCache.Builder = null;
        _ = builder.EnsureCapacity(capacity);

        return builder;
    }
}

// Has a type of its own, because a static field of the generic handler would keep one builder per marker type.
file static class MessageBuilderCache
{
    [ThreadStatic]
    public static StringBuilder? Builder;
}
