using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Reeve.CommentAnalyzer;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class NoCommentsAnalyzer : DiagnosticAnalyzer
{
    public const string DiagnosticId = "REEVE0103";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        "Source code carries no comments",
        "Remove this comment, because names, types and tests carry the meaning and only documentation comments on externally visible declarations are allowed",
        "Reeve.Style",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSemanticModelAction(Analyze);
    }

    private static void Analyze(SemanticModelAnalysisContext context)
    {
        var root = context.SemanticModel.SyntaxTree.GetRoot(context.CancellationToken);
        foreach (var trivia in root.DescendantTrivia(descendIntoTrivia: true))
        {
            var kind = Classify(trivia);
            if (kind == TriviaKind.Other) continue;
            if (kind == TriviaKind.Documentation && IsOnVisibleDeclaration(trivia, context.SemanticModel, context.CancellationToken)) continue;
            context.ReportDiagnostic(Diagnostic.Create(Rule, trivia.GetLocation()));
        }
    }

    private enum TriviaKind
    {
        Other,
        Comment,
        Documentation,
    }

    private static TriviaKind Classify(SyntaxTrivia trivia)
    {
        var text = trivia.ToString();
        switch (trivia.Kind())
        {
            case SyntaxKind.SingleLineCommentTrivia:
                return text.StartsWith("///", StringComparison.Ordinal) && !text.StartsWith("////", StringComparison.Ordinal)
                    ? TriviaKind.Documentation
                    : TriviaKind.Comment;
            case SyntaxKind.MultiLineCommentTrivia:
                return text.StartsWith("/**", StringComparison.Ordinal) && !text.StartsWith("/**/", StringComparison.Ordinal) && !text.StartsWith("/***", StringComparison.Ordinal)
                    ? TriviaKind.Documentation
                    : TriviaKind.Comment;
            case SyntaxKind.SingleLineDocumentationCommentTrivia:
            case SyntaxKind.MultiLineDocumentationCommentTrivia:
                return TriviaKind.Documentation;
            default:
                return TriviaKind.Other;
        }
    }

    private static bool IsOnVisibleDeclaration(SyntaxTrivia trivia, SemanticModel model, System.Threading.CancellationToken cancellationToken)
    {
        var token = trivia.Token;
        if (token.LeadingTrivia.IndexOf(trivia) < 0) return false;
        for (var node = token.Parent; node is not null; node = node.Parent)
        {
            if (node.GetFirstToken(includeZeroWidth: true) != token) return false;
            if (node is MemberDeclarationSyntax or EnumMemberDeclarationSyntax)
            {
                return node is not BaseNamespaceDeclarationSyntax && IsVisible(DeclaredSymbol(node, model, cancellationToken));
            }
        }

        return false;
    }

    private static ISymbol? DeclaredSymbol(SyntaxNode node, SemanticModel model, System.Threading.CancellationToken cancellationToken) =>
        node is BaseFieldDeclarationSyntax field
            ? model.GetDeclaredSymbol(field.Declaration.Variables[0], cancellationToken)
            : model.GetDeclaredSymbol(node, cancellationToken);

    private static bool IsVisible(ISymbol? symbol)
    {
        for (var current = symbol; current is not null && current is not INamespaceSymbol; current = current.ContainingSymbol)
        {
            if (SymbolEqualityComparer.Default.Equals(current, symbol) && IsExplicitInterfaceImplementation(current)) continue;
            if (current.DeclaredAccessibility is not (Accessibility.Public or Accessibility.Protected or Accessibility.ProtectedOrInternal)) return false;
        }

        return symbol is not null;
    }

    private static bool IsExplicitInterfaceImplementation(ISymbol symbol) => symbol switch
    {
        IMethodSymbol method => !method.ExplicitInterfaceImplementations.IsEmpty,
        IPropertySymbol property => !property.ExplicitInterfaceImplementations.IsEmpty,
        IEventSymbol evt => !evt.ExplicitInterfaceImplementations.IsEmpty,
        _ => false,
    };
}
