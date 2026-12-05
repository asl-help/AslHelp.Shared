using AslHelp.Options.Errors;
using AslHelp.Options.Reading.Checks;
using System;
using System.Collections.Generic;
using System.Linq;

namespace AslHelp.Options.Reading;

/// <summary>
///     Sets the origin, line and column of each error in a read.
/// </summary>
internal static class ErrorPlacer
{
    /// <summary>
    ///     Returns the origins of every source joined by commas, for an error that belongs to all of them.
    /// </summary>
    public static string JoinOrigins(OptionsSource[] sources)
    {
        return string.Join(", ", sources.Select(static source => source.Origin));
    }

    /// <summary>
    ///     Sets the origin and position of the source errors and the check errors.
    /// </summary>
    /// <param name="errors">The errors from the check.</param>
    /// <param name="sourceErrors">The errors found in each source before the check, such as a syntax error.</param>
    /// <param name="sources">The sources of the read.</param>
    /// <param name="parsed">The parsed form of each source, with its bytes for a source with positions.</param>
    /// <param name="settings">The settings that parsed the sources.</param>
    /// <returns>
    ///     The errors ordered by source and then by position in the source. In a read of several sources, the errors
    ///     about members that no source sets come last.
    /// </returns>
    public static List<OptionsError> Place(
        IReadOnlyList<PlacedError> errors,
        List<(int Source, OptionsError Error)> sourceErrors,
        OptionsSource[] sources,
        ParsedSource[] parsed,
        OptionsReaderSettings settings)
    {
        var positions = SourcePositions.FindEach(
            errors.Where(static error => !error.IsAbsence).Select(static error => (error.Source, error.Place, error.Token)),
            [.. parsed.Select(static source => source.Utf8)],
            settings.ReaderOptions);
        string allOrigins = JoinOrigins(sources);

        OptionsError placeOne(PlacedError error)
        {
            if (error.IsAbsence)
            {
                return error.Error.At(allOrigins, null, null);
            }

            string origin = sources[error.Source].Origin;

            return positions[error.Source].TryGetValue((error.Place, error.Token), out var position)
                ? error.Error.At(origin, position.Line, position.Column)
                : error.Error.At(origin, null, null);
        }

        // The pass reports the values of a member together, such as the colon keys of a section or the items of a list
        // before the count of the list, so the errors of the pass are sorted by where they are in their source. The
        // errors a source has before the pass, such as a syntax error, come first.
        var fromSources = sourceErrors.Select(static pair => (Order: pair.Source, Place: (int[])[], pair.Error));
        var fromCheck = errors.Select(error => error.IsAbsence
            ? (Order: sources.Length, Place: [], Error: placeOne(error))
            : (Order: error.Source, Place: error.Place.DocumentOrder(error.Token), Error: placeOne(error)));

        return
        [
            .. fromSources.Concat(fromCheck)
                .OrderBy(static entry => entry.Order)
                .ThenBy(static entry => entry.Place, DocumentOrderComparer.Instance)
                .Select(static entry => entry.Error),
        ];
    }

    /// <summary>
    ///     Places each error from the check of the bound value at the value its path points to.
    /// </summary>
    /// <param name="errors">The errors the check returned.</param>
    /// <param name="places">The place of the value at each path, from a second check of the sources.</param>
    /// <param name="sources">The sources of the read.</param>
    /// <param name="settings">The settings that parsed the sources.</param>
    /// <returns>
    ///     The errors in the order of <paramref name="errors"/>. An error with an origin or a line stays as it is.
    /// </returns>
    public static OptionsError[] PlaceChecked(
        List<OptionsError> errors,
        Dictionary<string, Anchor> places,
        OptionsSource[] sources,
        OptionsReaderSettings settings)
    {
        var anchors = errors
            .Select(error => error.Origin.Length == 0 && error.Line is null ? FindAnchor(error.Path, places, sources.Length) : null)
            .ToArray();
        var positions = SourcePositions.FindEach(
            anchors.OfType<Anchor>().Select(static anchor => (anchor.Source, anchor.Place, anchor.Token)),
            [.. sources.Select(static source => source.Utf8)],
            settings.ReaderOptions);

        var placed = new OptionsError[errors.Count];
        string? allOrigins = null;

        for (int i = 0; i < placed.Length; i++)
        {
            var error = errors[i];

            if (error.Origin.Length > 0 || error.Line is not null)
            {
                placed[i] = error;
            }
            else if (anchors[i] is not { } anchor)
            {
                placed[i] = error.At(allOrigins ??= JoinOrigins(sources), null, null);
            }
            else
            {
                string origin = sources[anchor.Source].Origin;

                placed[i] = positions[anchor.Source].TryGetValue((anchor.Place, anchor.Token), out var position)
                    ? error.At(origin, position.Line, position.Column)
                    : error.At(origin, null, null);
            }
        }

        return placed;
    }

    // Returns the place of the value at a path. A path that no source sets is placed like a missing option. It gets the
    // place of the nearest object around it when there's 1 source and null for every source otherwise.
    private static Anchor? FindAnchor(
        string path,
        Dictionary<string, Anchor> places,
        int sourceCount)
    {
        if (places.TryGetValue(path, out var anchor))
        {
            return anchor;
        }

        if (sourceCount > 1)
        {
            return null;
        }

        // Cuts the path before each dot or bracket from the end. A cut inside a quoted key doesn't match any path the pass
        // writes, because its quote isn't closed.
        for (int i = path.Length - 1; i > 0; i--)
        {
            if ((path[i] is '.' or '[') && places.TryGetValue(path[..i], out anchor))
            {
                return anchor;
            }
        }

        return places.TryGetValue("", out anchor) ? anchor : null;
    }
}

/// <summary>
///     Compares the numbers of <see cref="SourcePlace.DocumentOrder"/> in order. A list that's the start of a longer
///     list comes first.
/// </summary>
file sealed class DocumentOrderComparer : IComparer<int[]>
{
    public static readonly DocumentOrderComparer Instance = new();

    public int Compare(
        int[]? x,
        int[]? y)
    {
        int length = Math.Min(x!.Length, y!.Length);

        for (int i = 0; i < length; i++)
        {
            if (x[i] != y[i])
            {
                return x[i].CompareTo(y[i]);
            }
        }

        return x.Length.CompareTo(y.Length);
    }
}
