using AslHelp.Options.Errors;
using AslHelp.Options.Json;
using System;
using System.Collections.Generic;
using System.IO;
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
/// <param name="places">The map to fill with the place of the value at each checked path, or <see langword="null"/> to skip it.</param>
internal sealed class CheckContext(
    Utf8JsonWriter writer,
    OptionsReaderSettings settings,
    int sourceCount,
    HashSet<int> textSources,
    Dictionary<string, Anchor>? places)
{
    private readonly List<PlacedError> _errors = [];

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
    ///     The number of errors the check found so far.
    /// </summary>
    public int ErrorCount => _errors.Count;

    /// <summary>
    ///     The errors the check found so far.
    /// </summary>
    public IReadOnlyList<PlacedError> Errors => _errors;

    /// <summary>
    ///     Whether the current source is a text source.
    /// </summary>
    public bool IsTextSource => textSources.Contains(Source);

    /// <summary>
    ///     The map of the place of the value of each checked path, or <see langword="null"/> to skip it.
    /// </summary>
    public Dictionary<string, Anchor>? Places { get; private set; } = places;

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
    public Utf8JsonWriter Writer { get; private set; } = writer;

    /// <summary>
    ///     Sends what the check writes into a buffer until the scope is disposed.
    /// </summary>
    /// <returns>
    ///     The scope, whose <see cref="BufferScope.ToArray"/> returns what the check wrote. Disposing it restores the
    ///     writer, also when the check throws.
    /// </returns>
    public BufferScope Buffer()
    {
        MemoryStream stream = new();
        return new(this, stream, new(stream, new JsonWriterOptions { SkipValidation = true }));
    }

    /// <summary>
    ///     Discards what the check writes until the scope is disposed. The errors are still reported. The places aren't,
    ///     because the bind doesn't take the value.
    /// </summary>
    /// <returns>
    ///     The scope. Disposing it restores the writer and the places, also when the check throws.
    /// </returns>
    public DiscardScope Discard()
    {
        return new(this);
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
        _errors.Add(new(error, Source, place, token, IsAbsence: false));
    }

    public void Report(
        OptionsError error,
        int source,
        SourcePlace place,
        PlaceToken token)
    {
        _errors.Add(new(error, source, place, token, IsAbsence: false));
    }

    // An error about a member that no source sets belongs to every source, so it only has a position when there's 1.
    public void ReportAbsent(
        OptionsError error,
        Anchor anchor)
    {
        _errors.Add(new(error, anchor.Source, anchor.Place, anchor.Token, IsAbsence: sourceCount > 1));
    }

    /// <summary>
    ///     Sends the writes of a check into a buffer while it's alive.
    /// </summary>
    /// <remarks>
    ///     It's a struct with <see cref="IDisposable"/>, because a <see langword="using"/> statement disposes a struct
    ///     without boxing it. The <see langword="finally"/> block of that statement restores the writer when the check
    ///     throws.
    /// </remarks>
    public readonly struct BufferScope : IDisposable
    {
        private readonly CheckContext _context;
        private readonly Utf8JsonWriter _previousWriter;
        private readonly MemoryStream _stream;
        private readonly Utf8JsonWriter _writer;

        /// <param name="context">The context whose writer the scope replaces.</param>
        /// <param name="stream">The buffer, which the scope disposes.</param>
        /// <param name="writer">The writer into <paramref name="stream"/>, which the scope disposes.</param>
        public BufferScope(
            CheckContext context,
            MemoryStream stream,
            Utf8JsonWriter writer)
        {
            _context = context;
            _previousWriter = context.Writer;
            _stream = stream;
            _writer = writer;
            context.Writer = writer;
        }

        /// <summary>
        ///     Restores the writer of the context and frees the buffer.
        /// </summary>
        public void Dispose()
        {
            _context.Writer = _previousWriter;
            _writer.Dispose();
            _stream.Dispose();
        }

        /// <summary>
        ///     Returns what the check wrote so far.
        /// </summary>
        public byte[] ToArray()
        {
            _writer.Flush();
            return _stream.ToArray();
        }
    }

    /// <summary>
    ///     Discards the writes and the places of a check while it's alive.
    /// </summary>
    /// <remarks>
    ///     It's a struct for the same reason as <see cref="BufferScope"/>. It shares 1 writer per context, which writes
    ///     into <see cref="Stream.Null"/>.
    /// </remarks>
    public readonly struct DiscardScope : IDisposable
    {
        private readonly CheckContext _context;
        private readonly Dictionary<string, Anchor>? _previousPlaces;
        private readonly Utf8JsonWriter _previousWriter;

        /// <param name="context">The context whose writer and places the scope replaces.</param>
        public DiscardScope(CheckContext context)
        {
            _context = context;
            _previousPlaces = context.Places;
            _previousWriter = context.Writer;
            context.Writer = context._discard ??= new(Stream.Null, new JsonWriterOptions { SkipValidation = true });
            context.Places = null;
        }

        /// <summary>
        ///     Restores the writer and the places of the context.
        /// </summary>
        public void Dispose()
        {
            _context._discard!.Flush();
            _context.Writer = _previousWriter;
            _context.Places = _previousPlaces;
        }
    }
}
