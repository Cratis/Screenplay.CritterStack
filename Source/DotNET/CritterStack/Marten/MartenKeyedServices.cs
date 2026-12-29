// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Generation.DotNet;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Cratis.CritterStack.Screenplay.Marten;

/// <summary>
/// Recognizes Marten operations whose session or store is resolved with a service key. The key does not say which store it selects,
/// so the enclosing method's store is no evidence for these operations.
/// </summary>
static class MartenKeyedServices
{
    const string FromKeyedServices = "Microsoft.Extensions.DependencyInjection.FromKeyedServicesAttribute";

    /// <summary>Determines whether the invocation's receiver comes from a keyed service parameter.</summary>
    /// <param name="project">The project containing the invocation.</param>
    /// <param name="invocation">The Marten invocation.</param>
    /// <returns>True when the receiver is a keyed parameter, or a local, field or property set from one.</returns>
    public static bool IsReceiver(DotNetProjectCompilation project, InvocationExpressionSyntax invocation) =>
        ComesFromKeyedParameter(project, invocation, [with(SymbolEqualityComparer.Default)]);

    static bool ComesFromKeyedParameter(DotNetProjectCompilation project, ExpressionSyntax expression, HashSet<ISymbol> visited)
    {
        var model = project.Compilation.GetSemanticModel(expression.SyntaxTree);
        for (var current = expression; current is not null; current = ReceiverOf(current))
        {
            if (current is InvocationExpressionSyntax ||
                model.GetSymbolInfo(current).Symbol is not { } symbol ||
                !visited.Add(symbol))
            {
                continue;
            }

            if (symbol is IParameterSymbol parameter ? IsKeyed(parameter) : ValuesOf(project, symbol).Any(value => ComesFromKeyedParameter(project, value, visited)))
            {
                return true;
            }
        }

        return false;
    }

    static ExpressionSyntax? ReceiverOf(ExpressionSyntax expression) => expression switch
    {
        InvocationExpressionSyntax invocation => invocation.Expression,
        MemberAccessExpressionSyntax access => access.Expression,
        MemberBindingExpressionSyntax binding => binding.Ancestors().OfType<ConditionalAccessExpressionSyntax>()
            .FirstOrDefault(access => access.WhenNotNull.Span.Contains(binding.Span))?.Expression,
        ConditionalAccessExpressionSyntax access => access.Expression,
        ParenthesizedExpressionSyntax parenthesized => parenthesized.Expression,
        PostfixUnaryExpressionSyntax postfix => postfix.Operand,
        AwaitExpressionSyntax awaited => awaited.Expression,
        CastExpressionSyntax cast => cast.Expression,
        _ => null
    };

    static bool IsKeyed(IParameterSymbol parameter) => parameter.GetAttributes().Any(attribute =>
        attribute.AttributeClass is { } type && string.Equals(DotNetSubjectIds.MetadataName(type), FromKeyedServices, StringComparison.Ordinal));

    static IEnumerable<ExpressionSyntax> ValuesOf(DotNetProjectCompilation project, ISymbol symbol)
    {
        if (symbol is not (ILocalSymbol or IFieldSymbol or IPropertySymbol))
        {
            return [];
        }

        var declarations = DeclarationsOf(project, symbol).ToArray();
        var initializers = declarations.Select(declaration => declaration switch
        {
            VariableDeclaratorSyntax variable => variable.Initializer?.Value,
            PropertyDeclarationSyntax property => property.Initializer?.Value ?? property.ExpressionBody?.Expression,
            _ => null
        }).OfType<ExpressionSyntax>();

        return initializers.Concat(AssignmentScopes(project, symbol, declarations)
            .SelectMany(scope => scope.DescendantNodes().OfType<AssignmentExpressionSyntax>())
            .Where(assignment => SymbolEqualityComparer.Default.Equals(
                project.Compilation.GetSemanticModel(assignment.SyntaxTree).GetSymbolInfo(assignment.Left).Symbol,
                symbol))
            .Select(assignment => assignment.Right));
    }

    static IEnumerable<SyntaxNode> AssignmentScopes(DotNetProjectCompilation project, ISymbol symbol, IEnumerable<SyntaxNode> declarations) =>
        symbol is ILocalSymbol
            ? declarations.Select(declaration => declaration.FirstAncestorOrSelf<MemberDeclarationSyntax>()).OfType<SyntaxNode>()
            : symbol.ContainingType.InstanceConstructors
                .SelectMany(constructor => DeclarationsOf(project, constructor))
                .OfType<ConstructorDeclarationSyntax>();

    static IEnumerable<SyntaxNode> DeclarationsOf(DotNetProjectCompilation project, ISymbol symbol) =>
        symbol.DeclaringSyntaxReferences
            .Where(reference => project.Compilation.ContainsSyntaxTree(reference.SyntaxTree))
            .Select(reference => reference.GetSyntax());
}
