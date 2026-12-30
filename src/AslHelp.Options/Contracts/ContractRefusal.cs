using System;

namespace AslHelp.Options.Contracts;

/// <summary>
///     Creates the exceptions for invalid declarations in an options type.
/// </summary>
internal static class ContractRefusal
{
    public static InvalidOperationException Create(
        string message,
        Exception? inner = null)
    {
        return new(message, inner);
    }

    /// <summary>
    ///     Runs code of the options type, such as a constructor, and turns its exception into a contract error.
    /// </summary>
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
