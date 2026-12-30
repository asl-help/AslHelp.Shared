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
    public static string JoinOrigins(OptionsSource[] sources)
    {
        return string.Join(", ", sources.Select(static source => source.Origin));
    }

    /// <summary>
    ///     Sets the origin and position of each error and orders the errors by source and position, with the errors
    ///     that belong to every source last.
    /// </summary>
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

        // Sorts by place, because the check reports the values of a member together. The errors of a source
        // itself have an empty place, which sorts first.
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
    ///     Places each error from the check of the bound value at the value its path points to, unless it already has
    ///     an origin or a line.
    /// </summary>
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

    // Returns the place of the value or of the nearest value around it, or `null` when several sources leave it out.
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

        // Can cut inside a quoted key, because no path of the check matches a prefix with an open quote.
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
///     Compares the numbers of <see cref="SourcePlace.DocumentOrder"/> in order, with the start of a longer list first.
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
