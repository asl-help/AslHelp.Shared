namespace AslHelp.Logging;

/// <summary>
///     Provides extension methods for <see cref="LogLevel"/>.
/// </summary>
public static class LogLevelExtensions
{
    /// <summary>
    ///     Returns the 4-character name that a formatted line shows for the level.
    /// </summary>
    /// <param name="level">The level to name.</param>
    /// <returns>
    ///     The name, such as <c>info</c>, or <c>off </c> for <see cref="LogLevel.Off"/> and for a value that isn't a
    ///     defined level.
    /// </returns>
    public static string ToShortName(this LogLevel level)
    {
        return level switch
        {
            LogLevel.Trace => "trce",
            LogLevel.Debug => "dbug",
            LogLevel.Information => "info",
            LogLevel.Warning => "warn",
            LogLevel.Error => "fail",
            _ => "off ",
        };
    }
}
