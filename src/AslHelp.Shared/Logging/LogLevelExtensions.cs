using AslHelp.Options;

namespace AslHelp.Logging;

/// <summary>
///     Provides extension methods for <see cref="LogLevel"/>.
/// </summary>
internal static class LogLevelExtensions
{
    private const string OffName = "off ";

    // Takes the names from the aliases on `LogLevel`, so a formatted line shows the same name an options file accepts.
    private static readonly string[] _shortNames = CreateShortNames();

    /// <summary>
    ///     Returns the four-character name a formatted line shows for a level.
    /// </summary>
    /// <param name="level">The level to name.</param>
    /// <returns>
    ///     The name, such as <c>info</c>, or <c>off </c> for <see cref="LogLevel.Off"/> and for a value that isn't a
    ///     defined level.
    /// </returns>
    public static string ToShortName(this LogLevel level)
    {
        return (uint)level < (uint)_shortNames.Length ? _shortNames[(int)level] : OffName;
    }

    private static string[] CreateShortNames()
    {
        string[] names = new string[(int)LogLevel.Off];

        for (int i = 0; i < names.Length; i++)
        {
            names[i] = Choice.GetAlias((LogLevel)i) ?? OffName;
        }

        return names;
    }
}
