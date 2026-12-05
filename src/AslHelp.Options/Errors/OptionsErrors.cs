using System;
using System.Collections.Generic;
using System.Linq;

namespace AslHelp.Options.Errors;

/// <summary>
///     Represents a failed read, with every problem in every source.
/// </summary>
/// <remarks>
///     The problems are ordered by source and then by position in the source. In a read of several sources, missing
///     options come last because they don't belong to a single source.
/// </remarks>
public sealed record OptionsErrors : ResultError
{
    private OptionsErrors(IReadOnlyList<OptionsError> errors)
    {
        Errors = errors;
        Message = string.Join("\n", errors.Select(Describe));
    }

    /// <summary>
    ///     Gets the problems of the read, in a list that's never empty.
    /// </summary>
    public IReadOnlyList<OptionsError> Errors { get; }

    /// <summary>
    ///     Gets 1 line per problem, joined by line feeds, such as <c>settings.jsonc(4,3): 'level' must be one of …</c>.
    /// </summary>
    /// <remarks>
    ///     A line starts with the origin and, when the problem has one, its line and column in parentheses. A problem
    ///     without an origin is written as its bare message.
    /// </remarks>
    public override string Message { get; }

    /// <summary>
    ///     Returns a value that indicates whether this instance and another instance have equal problems in the same order.
    /// </summary>
    /// <param name="other">The instance to compare with.</param>
    /// <returns>
    ///     <see langword="true"/> if <paramref name="other"/> contains equal problems in the same order; otherwise,
    ///     <see langword="false"/>.
    /// </returns>
    public bool Equals(OptionsErrors? other)
    {
        return other is not null && Errors.SequenceEqual(other.Errors);
    }

    /// <summary>
    ///     Returns the hash code of the problems.
    /// </summary>
    /// <returns>
    ///     A hash code built from the problems in order.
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

    /// <summary>
    ///     Creates the error of a failed read from its problems.
    /// </summary>
    /// <param name="errors">The problems. The error keeps a copy of the list.</param>
    /// <returns>
    ///     The error.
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
