namespace AslHelp;

/// <summary>
///     Represents the error of a failed <see cref="Result"/> or <see cref="Result{TValue}"/>.
/// </summary>
public abstract record ResultError
{
    /// <summary>
    ///     Gets the message that describes the error.
    /// </summary>
    public abstract string Message { get; }

    /// <summary>
    ///     Returns a string that represents the error.
    /// </summary>
    /// <returns>
    ///     The full name of the error's type followed by its message, such as <c>AslHelp.ExceptionError: message</c>.
    /// </returns>
    public sealed override string ToString()
    {
        return $"{GetType().FullName}: {Message}";
    }
}
