using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using System;
using System.Collections.Concurrent;
using System.Collections.Immutable;

namespace AslHelp.Options.Analyzers;

/// <summary>
///     Reports the declarations of a type marked <c>[Options]</c> that are wrong for the options reader.
/// </summary>
/// <remarks>
///     Each diagnostic mirrors a contract error of the reader under the default settings. Only a
///     <c>[RequiredAnyOf]</c> without members doesn't, because the reader ignores it.
///     A converter in <c>OptionsReaderSettings.Json</c> can make the reader take a type that a diagnostic points at,
///     such as an interface.
///     An error that depends on code that runs, such as a constructor that throws, isn't reported.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class OptionsAnalyzer : DiagnosticAnalyzer
{
    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => OptionsDescriptors.All;

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        context.RegisterCompilationStartAction(static start =>
        {
            // Skips a compilation without `AslHelp.Options`, because it can't mark a type.
            if (start.Compilation.GetTypeByMetadataName("AslHelp.Options.OptionsAttribute") is not { } optionsAttribute)
            {
                return;
            }

            KnownSymbols symbols = new(start.Compilation, optionsAttribute);
            ConcurrentDictionary<INamedTypeSymbol, EnumCheck> enumChecks = new(SymbolEqualityComparer.Default);
            start.RegisterSymbolAction(symbol => Check(symbol, symbols, enumChecks), SymbolKind.NamedType);
        });
    }

    private static void Check(
        SymbolAnalysisContext context,
        KnownSymbols symbols,
        ConcurrentDictionary<INamedTypeSymbol, EnumCheck> enumChecks)
    {
        var type = (INamedTypeSymbol)context.Symbol;

        if (KnownSymbols.Find(type, symbols.OptionsAttribute) is null)
        {
            return;
        }

        var markedType = MarkedType.Create(type, context.Compilation, symbols);

        foreach (var member in markedType.OwnMembers)
        {
            MemberRuleChecker.Check(context, symbols, member);
        }

        ChoiceChecker.Check(context, symbols, enumChecks, markedType);
        PresenceRuleChecker.Check(context, symbols, markedType);
        OptionTypeChecker.Check(context, symbols, markedType);
    }
}
