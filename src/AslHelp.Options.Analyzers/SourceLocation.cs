using Microsoft.CodeAnalysis;
using System.Threading;

namespace AslHelp.Options.Analyzers;

/// <summary>
///     Finds locations inside the compilation, because Roslyn throws for a diagnostic in the syntax tree of another project.
/// </summary>
internal static class SourceLocation
{
    public static Location? Find(
        AttributeData attribute,
        Compilation compilation,
        CancellationToken cancellationToken)
    {
        return attribute.ApplicationSyntaxReference is { } reference && compilation.ContainsSyntaxTree(reference.SyntaxTree)
            ? reference.GetSyntax(cancellationToken).GetLocation()
            : null;
    }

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

    public static Location Of(
        AttributeData attribute,
        Location fallback,
        Compilation compilation,
        CancellationToken cancellationToken)
    {
        return Find(attribute, compilation, cancellationToken) ?? fallback;
    }

    public static Location Of(
        ISymbol symbol,
        Location fallback,
        Compilation compilation)
    {
        return Find(symbol, compilation) ?? fallback;
    }
}
