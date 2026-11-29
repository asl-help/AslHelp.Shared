using AslHelp.Options;

namespace AslHelp.Logging;

/// <summary>
///     Specifies how severe a log line is.
/// </summary>
/// <remarks>
///     The alias of each level is the name a formatted line shows. An options file accepts it beside the kebab-case
///     name.
/// </remarks>
public enum LogLevel
{
    /// <summary>
    ///     Every step, down to single reads.
    /// </summary>
    [ChoiceAlias("trce")]
    Trace,

    /// <summary>
    ///     Detail that helps while a script is being written.
    /// </summary>
    [ChoiceAlias("dbug")]
    Debug,

    /// <summary>
    ///     What a script author asks to see, and the steps around it.
    /// </summary>
    [ChoiceAlias("info")]
    Information,

    /// <summary>
    ///     Something the run can continue past, but the author should hear about.
    /// </summary>
    [ChoiceAlias("warn")]
    Warning,

    /// <summary>
    ///     Something that stopped working.
    /// </summary>
    [ChoiceAlias("fail")]
    Error,

    /// <summary>
    ///     No lines at all.
    /// </summary>
    Off,
}
