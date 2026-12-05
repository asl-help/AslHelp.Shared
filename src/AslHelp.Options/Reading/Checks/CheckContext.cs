using AslHelp.Options.Errors;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace AslHelp.Options.Reading.Checks;

/// <summary>
///     The state of 1 document check, which every checker of the check reads and changes.
/// </summary>
/// <remarks>
///     <see cref="DocumentChecker"/> creates 1 context per read and passes it to the other checkers, so their errors,
///     places and writer stay shared.
/// </remarks>
/// <param name="writer">The writer of the normalized document.</param>
/// <param name="settings">
///     The settings with the depth limit, the handling of repeated keys and the bind options that bind a value for its
///     validation attributes.
/// </param>
/// <param name="sourceCount">The number of sources of the read.</param>
/// <param name="textSources">The indexes of the text sources, whose errors talk about text instead of JSON.</param>
internal sealed class CheckContext(
    Utf8JsonWriter writer,
    OptionsReaderSettings settings,
    int sourceCount,
    IReadOnlyCollection<int> textSources)
{
    private Utf8JsonWriter? _discard;
    private bool _tooDeepReported;

    /// <summary>
    ///     Whether the settings take a key that 1 object sets twice.
    /// </summary>
    public bool AllowsDuplicateKeys { get; } = settings.Json.AllowDuplicateProperties;

    /// <summary>
    ///     Whether the check runs the rules about presence, which it skips while another source can set a missing member.
    /// </summary>
    public bool ChecksPresence { get; set; } = true;

    /// <summary>
    ///     The errors the check found so far.
    /// </summary>
    public List<PlacedError> Errors { get; } = [];

    /// <summary>
    ///     Whether the current source is a text source.
    /// </summary>
    public bool IsTextSource => textSources.Contains(Source);

    /// <summary>
    ///     The map of the place of the value of each checked path, or <see langword="null"/> to skip it.
    /// </summary>
    public Dictionary<string, Anchor>? Places { get; set; }

    /// <summary>
    ///     The settings of the read.
    /// </summary>
    public OptionsReaderSettings Settings { get; } = settings;

    /// <summary>
    ///     The index of the source of the value the check is on.
    /// </summary>
    public int Source { get; set; }

    /// <summary>
    ///     The writer of the normalized document, or of a buffer while a value is checked on its own.
    /// </summary>
    public Utf8JsonWriter Writer { get; set; } = writer;

    // Checks a value and discards what it writes. Its errors are still reported. Its places aren't, because the bind
    // doesn't take the value.
    public void CheckDiscarded(Action check)
    {
        var writer = Writer;
        var places = Places;
        Writer = _discard ??= new(Stream.Null, new JsonWriterOptions { SkipValidation = true });
        Places = null;

        check();

        _discard.Flush();
        Writer = writer;
        Places = places;
    }

    public bool ExpectKind(
        JsonElement value,
        JsonValueKind kind,
        string expected,
        OptionsPath path,
        SourcePlace place)
    {
        if (value.ValueKind == kind)
        {
            return true;
        }

        Report(OptionsError.TypeMismatch(path.ToString(), expected, JsonKinds.Name(value.ValueKind)), place, PlaceToken.Value);
        return false;
    }

    // Reports the first value past the depth limit or past the stack of the thread. The error then lists the depth the
    // pass reached.
    public bool IsTooDeep(
        int depth,
        OptionsPath path,
        SourcePlace place,
        PlaceToken token)
    {
        if (depth < Settings.MaxDepth && ExecutionStack.IsSufficient())
        {
            return false;
        }

        if (!_tooDeepReported)
        {
            _tooDeepReported = true;
            Report(OptionsError.TooDeep(path.ToString(), Math.Min(depth, Settings.MaxDepth)), place, token);
        }

        return true;
    }

    public void NotePlace(
        OptionsPath path,
        int source,
        SourcePlace place,
        PlaceToken token)
    {
        // Uses the null-conditional assignment of C# 14, which skips the index, the value and the path text when Places
        // is null, because only a failed check needs the places.
        Places?[path.ToString()] = new(source, place, token);
    }

    public void Report(
        OptionsError error,
        SourcePlace place,
        PlaceToken token)
    {
        Errors.Add(new(error, Source, place, token, IsAbsence: false));
    }

    public void Report(
        OptionsError error,
        int source,
        SourcePlace place,
        PlaceToken token)
    {
        Errors.Add(new(error, source, place, token, IsAbsence: false));
    }

    // An error about a member that no source sets belongs to every source, so it only has a position when there's 1.
    public void ReportAbsent(
        OptionsError error,
        Anchor anchor)
    {
        Errors.Add(new(error, anchor.Source, anchor.Place, anchor.Token, IsAbsence: sourceCount > 1));
    }

    // Runs the write into a buffer instead of the document and returns what it wrote.
    public byte[] WriteToBuffer(Action write)
    {
        using MemoryStream buffer = new();
        var writer = Writer;

        using (Utf8JsonWriter bufferWriter = new(buffer, new JsonWriterOptions { SkipValidation = true }))
        {
            Writer = bufferWriter;
            write();
            Writer = writer;
        }

        return buffer.ToArray();
    }
}
