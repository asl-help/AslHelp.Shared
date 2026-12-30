using System;
using System.Collections.Generic;
using System.Linq;

namespace AslHelp.Options.Errors;

/// <summary>
///     Represents the problems of a failed read.
/// </summary>
/// <remarks>
///     <see cref="OptionsReader"/> orders the problems it finds by source. In a read of several sources, missing
///     options come last.
///     Problems from a check stay in the order the check returned them.
/// </remarks>
public sealed record OptionsErrors : ResultError
{
    private OptionsErrors(IReadOnlyList<OptionsError> errors)
    {
        Errors = errors;
        Message = string.Join("\n", errors.Select(Describe));
    }

    /// <summary>
    ///     Gets the problems of the read. The list is never empty.
    /// </summary>
    public IReadOnlyList<OptionsError> Errors { get; }

    /// <summary>
    ///     Gets the messages of the problems, joined by line feeds, such as
    ///     <c>settings.jsonc(1,1): 'size' is required.</c>
    /// </summary>
    /// <remarks>
    ///     The origin comes before each message, with the line and column when the problem has a line.
    ///     A problem without an origin only has its message.
    /// </remarks>
    public override string Message { get; }

    /// <summary>
    ///     Creates an error from the problems of a read.
    /// </summary>
    /// <param name="errors">The problems. The list is copied.</param>
    /// <returns>
    ///     An <see cref="OptionsErrors"/> with <paramref name="errors"/>.
    /// </returns>
    /// <exception cref="ArgumentException">
    ///     <paramref name="errors"/> is empty.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="errors"/> is <see langword="null"/>.
    /// </exception>
    public static OptionsErrors Create(IReadOnlyList<OptionsError> errors)
    {
        ArgumentNullException.ThrowIfNull(errors);

        if (errors.Count == 0)
        {
            throw new ArgumentException(SR.ErrorsEmpty, nameof(errors));
        }

        return new([.. errors]);
    }

    /// <summary>
    ///     Determines whether another instance has equal problems in the same order.
    /// </summary>
    /// <param name="other">The instance to compare with.</param>
    /// <returns>
    ///     <see langword="true"/> if <paramref name="other"/> has equal problems in the same order, or
    ///     <see langword="false"/> for any other instance or <see langword="null"/>.
    /// </returns>
    public bool Equals(OptionsErrors? other)
    {
        return other is not null && Errors.SequenceEqual(other.Errors);
    }

    /// <summary>
    ///     Returns a hash code for the problems and their order.
    /// </summary>
    /// <returns>
    ///     The hash code.
    /// </returns>
    public override int GetHashCode()
    {
        HashCode hash = new();

        foreach (var error in Errors)
        {
            hash.Add(error);
        }

        return hash.ToHashCode();
    }

    private static string Describe(OptionsError error)
    {
        if (error.Origin.Length == 0)
        {
            return error.Message;
        }

        return error.Line is { } line
            ? $"{error.Origin}({line},{error.Column}): {error.Message}"
            : $"{error.Origin}: {error.Message}";
    }
}
