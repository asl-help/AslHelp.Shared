using Microsoft.CodeAnalysis;
using System.Threading;

namespace AslHelp.Options.Analyzers;

/// <summary>
///     Finds the location in the analyzed compilation that a diagnostic points at.
/// </summary>
/// <remarks>
///     A location only counts when the compilation contains its syntax tree. A base type from a project reference has
///     source locations in a tree of the other project. Roslyn throws for a diagnostic in such a tree.
/// </remarks>
internal static class SourceLocation
{
    /// <summary>
    ///     Returns the location of an attribute, or <see langword="null"/> for an attribute outside the compilation.
    /// </summary>
    public static Location? Find(
        AttributeData attribute,
        Compilation compilation,
        CancellationToken cancellationToken)
    {
        return attribute.ApplicationSyntaxReference is { } reference && compilation.ContainsSyntaxTree(reference.SyntaxTree)
            ? reference.GetSyntax(cancellationToken).GetLocation()
            : null;
    }

    /// <summary>
    ///     Returns the first location of a symbol, or <see langword="null"/> for a symbol outside the compilation.
    /// </summary>
    public static Location? Find(
        ISymbol symbol,
        Compilation compilation)
    {
        foreach (var location in symbol.Locations)
        {
            if (location.SourceTree is { } tree && compilation.ContainsSyntaxTree(tree))
            {
                return location;
            }
        }

        return null;
    }

    /// <summary>
    ///     Returns the location of an attribute, or the fallback for an attribute outside the compilation.
    /// </summary>
    public static Location Of(
        AttributeData attribute,
        Location fallback,
        Compilation compilation,
        CancellationToken cancellationToken)
    {
        return Find(attribute, compilation, cancellationToken) ?? fallback;
    }

    /// <summary>
    ///     Returns the first location of a symbol, or the fallback for a symbol outside the compilation.
    /// </summary>
    public static Location Of(
        ISymbol symbol,
        Location fallback,
        Compilation compilation)
    {
        return Find(symbol, compilation) ?? fallback;
    }
}
