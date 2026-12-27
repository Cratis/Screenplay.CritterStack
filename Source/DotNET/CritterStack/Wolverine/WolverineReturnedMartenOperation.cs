// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Generation.DotNet;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.Text;

namespace Cratis.CritterStack.Screenplay.Wolverine;

internal static partial class WolverineFacts
{
    /// <summary>Recognizes entry points that return a Marten operation or a collection of operations.</summary>
    /// <param name="method">The entry point.</param>
    /// <returns>Whether the entry point returns a Marten operation or a collection of operations.</returns>
    static bool HasReturnedMartenOperation(IMethodSymbol method) => WolverineReturnTypes.CreatedValues(method).Any(IsOperationResult);

    static bool IsOperationResult(ITypeSymbol type) => type switch
    {
        IArrayTypeSymbol array => IsOperationResult(array.ElementType),
        INamedTypeSymbol named => IsMartenOperation(named) || named.AllInterfaces.Concat([named]).Any(contract =>
            string.Equals(DotNetSubjectIds.MetadataName(contract.OriginalDefinition), "System.Collections.Generic.IEnumerable`1", StringComparison.Ordinal) &&
            IsMartenOperation(contract.TypeArguments[0])),
        _ => false
    };

    static bool IsMartenOperation(ITypeSymbol? type) =>
        type is INamedTypeSymbol named && WolverineReturnTypes.IsAssignableTo(named, WellKnownTypes.WolverineMartenOp);

    static ExpressionSyntax? ReturnedValue(ExpressionSyntax expression, int slot, WolverineProductionScope scope)
    {
        var returned = Unwrap(expression, scope.SemanticModel);
        if (returned is not TupleExpressionSyntax tuple)
        {
            return slot == 0 ? returned : null;
        }

        var value = tuple.Arguments.ElementAtOrDefault(slot)?.Expression;
        return value is null ? null : Unwrap(value, scope.SemanticModel);
    }

    static ExpressionSyntax Unwrap(ExpressionSyntax expression, SemanticModel model)
    {
        while (true)
        {
            switch (expression)
            {
                case ParenthesizedExpressionSyntax parentheses:
                    expression = parentheses.Expression;
                    break;
                case CastExpressionSyntax cast when model.GetOperation(cast) is IConversionOperation { Conversion: { IsIdentity: true } or { IsReference: true, IsImplicit: true } }:
                    expression = cast.Expression;
                    break;
                case InvocationExpressionSyntax invocation when model.GetOperation(invocation) is IInvocationOperation { TargetMethod: var target } &&
                    IsReturnedOperationTaskResult(target) &&
                    invocation.ArgumentList.Arguments is [var argument]:
                    expression = argument.Expression;
                    break;
                default:
                    return expression;
            }
        }
    }

    static bool IsReturnedOperationTaskResult(IMethodSymbol target)
    {
        var type = DotNetSubjectIds.MetadataName(target.ContainingType);
        return target.IsStatic && string.Equals(target.Name, "FromResult", StringComparison.Ordinal) &&
            (string.Equals(type, "System.Threading.Tasks.Task", StringComparison.Ordinal) ||
                string.Equals(type, "System.Threading.Tasks.ValueTask", StringComparison.Ordinal));
    }

    static ExpressionSyntax? ResolveReturnedOperation(ExpressionSyntax? expression, IReadOnlyList<ExpressionSyntax?> returned, WolverineProductionScope scope)
    {
        if (expression is not IdentifierNameSyntax identifier || scope.SemanticModel.GetSymbolInfo(identifier).Symbol is not ILocalSymbol local)
        {
            return expression;
        }

        return OperationLocalReferences(local, scope).All(reference => returned.Any(value => value?.Span == reference.Span)) &&
            OperationLocalInitializer(local, scope) is { } initializer ? Unwrap(initializer, scope.SemanticModel) : null;
    }

    static bool IsOtherMartenOperation(ExpressionSyntax expression, WolverineProductionScope scope, IReadOnlySet<TextSpan> calls) => expression switch
    {
        InvocationExpressionSyntax call => !calls.Contains(call.Span) &&
            scope.SemanticModel.GetOperation(call) is IInvocationOperation invocation && IsMartenOperation(invocation.Type),
        BaseObjectCreationExpressionSyntax creation => IsMartenOperation(scope.SemanticModel.GetTypeInfo(creation).Type),
        _ => false
    };

    static IEnumerable<IdentifierNameSyntax> OperationLocalReferences(ILocalSymbol local, WolverineProductionScope scope) => scope.Declaration.DescendantNodes().OfType<IdentifierNameSyntax>()
        .Where(reference => SymbolEqualityComparer.Default.Equals(scope.SemanticModel.GetSymbolInfo(reference).Symbol, local));

    static ExpressionSyntax? OperationLocalInitializer(ILocalSymbol local, WolverineProductionScope scope) => local.RefKind == RefKind.None &&
        local.DeclaringSyntaxReferences is [var declaration] && declaration.GetSyntax() is VariableDeclaratorSyntax variable &&
        WolverineProductionLinks.IsInHandlerBody(variable, scope.Declaration) &&
        variable.Parent?.Parent is LocalDeclarationStatementSyntax { UsingKeyword.RawKind: 0 } &&
        variable.Initializer is { Value: var value } && !scope.SemanticModel.GetConversion(value).IsUserDefined
            ? value
            : null;
}
