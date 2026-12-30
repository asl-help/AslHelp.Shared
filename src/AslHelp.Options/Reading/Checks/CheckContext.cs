using AslHelp.Options.Errors;
using AslHelp.Options.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace AslHelp.Options.Reading.Checks;

/// <summary>
///     Represents the state of 1 document check, which every checker of the check shares.
/// </summary>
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

    public bool AllowsDuplicateKeys { get; } = settings.Json.AllowDuplicateProperties;

    /// <summary>
    ///     Gets or sets a value indicating whether missing members are reported. It's off while another source could
    ///     set them.
    /// </summary>
    public bool ChecksPresence { get; set; } = true;

    public int ErrorCount => _errors.Count;

    public IReadOnlyList<PlacedError> Errors => _errors;

    public bool IsTextSource => textSources.Contains(Source);

    /// <summary>
    ///     Gets the place of the value at each checked path, or <see langword="null"/> while places aren't collected.
    /// </summary>
    public Dictionary<string, Anchor>? Places { get; private set; } = places;

    public OptionsReaderSettings Settings { get; } = settings;

    /// <summary>
    ///     Gets or sets the index of the source that the checked value comes from.
    /// </summary>
    public int Source { get; set; }

    /// <summary>
    ///     Gets the writer of the normalized document, or the writer of the open scope.
    /// </summary>
    public Utf8JsonWriter Writer { get; private set; } = writer;

    /// <summary>
    ///     Sends what the check writes into a buffer until the scope is disposed.
    /// </summary>
    public BufferScope Buffer()
    {
        MemoryStream stream = new();
        return new(this, stream, new(stream, Settings.WriterOptions));
    }

    /// <summary>
    ///     Discards what the check writes and its places until the scope is disposed, but still reports its errors.
    /// </summary>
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

    // Reports only the first value past the depth limit or past the stack of the thread.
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
        // Doesn't build the path text or the anchor when `Places` is `null`.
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

    // Marks the error as belonging to every source when there are several, because no single source causes it.
    public void ReportAbsent(
        OptionsError error,
        Anchor anchor)
    {
        _errors.Add(new(error, anchor.Source, anchor.Place, anchor.Token, IsAbsence: sourceCount > 1));
    }

    public readonly struct BufferScope : IDisposable
    {
        private readonly CheckContext _context;
        private readonly Utf8JsonWriter _previousWriter;
        private readonly MemoryStream _stream;
        private readonly Utf8JsonWriter _writer;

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

        public void Dispose()
        {
            _context.Writer = _previousWriter;
            _writer.Dispose();
            _stream.Dispose();
        }

        public byte[] ToArray()
        {
            _writer.Flush();
            return _stream.ToArray();
        }
    }

    public readonly struct DiscardScope : IDisposable
    {
        private readonly CheckContext _context;
        private readonly Dictionary<string, Anchor>? _previousPlaces;
        private readonly Utf8JsonWriter _previousWriter;

        public DiscardScope(CheckContext context)
        {
            _context = context;
            _previousPlaces = context.Places;
            _previousWriter = context.Writer;
            context.Writer = context._discard ??= new(Stream.Null, context.Settings.WriterOptions);
            context.Places = null;
        }

        public void Dispose()
        {
            _context._discard!.Flush();
            _context.Writer = _previousWriter;
            _context.Places = _previousPlaces;
        }
    }
}
