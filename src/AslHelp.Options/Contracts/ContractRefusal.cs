using System;

namespace AslHelp.Options.Contracts;

/// <summary>
///     Creates the exception for an options type whose declarations are invalid.
/// </summary>
internal static class ContractRefusal
{
    /// <summary>
    ///     Creates the exception for an invalid declaration.
    /// </summary>
    /// <param name="message">The message, with the type and the member in it.</param>
    /// <param name="inner">The exception that showed the declaration is invalid, or <see langword="null"/>.</param>
    public static InvalidOperationException Create(
        string message,
        Exception? inner = null)
    {
        return new(message, inner);
    }

    /// <summary>
    ///     Runs code of the options type while the contract is built, such as a constructor or a getter.
    /// </summary>
    /// <typeparam name="T">The type of the value the code returns.</typeparam>
    /// <param name="code">The code to run.</param>
    /// <param name="formatMessage">The format of the message, which takes the label and the message of the exception.</param>
    /// <param name="label">The type and the member, as messages write them.</param>
    /// <returns>
    ///     The value of the code.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    ///     The code threw an exception other than an <see cref="OutOfMemoryException"/>.
    /// </exception>
    public static T Guard<T>(
        Func<T> code,
        Func<string, string, string> formatMessage,
        string label)
    {
        try
        {
            return code();
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            throw Create(formatMessage(label, exception.Message), exception);
        }
    }
}
