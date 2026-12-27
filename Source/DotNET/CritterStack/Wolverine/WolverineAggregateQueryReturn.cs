// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Generation.DotNet;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Cratis.CritterStack.Screenplay.Wolverine;

/// <summary>
/// Proves that a query returns its loaded parameter rather than a replacement or projection.
/// </summary>
static class WolverineAggregateQueryReturn
{
    public static bool Proves(IMethodSymbol method, IParameterSymbol parameter, bool optional, DotNetProjectCompilation project)
    {
        if ((!method.IsAsync && !SymbolEqualityComparer.Default.Equals(method.ReturnType, parameter.Type)) ||
            WolverineMethodSyntax.Declarations(method, project).ToArray() is not [var declaration] ||
            declaration.SemanticModel.GetOperation(declaration.Declaration) is not IMethodBodyOperation body ||
            ReassignsParameter(body, parameter))
        {
            return false;
        }

        // Get the operation from each return so an implicit conversion cannot be lost by asking for its operand's syntax.
        var expressions = ReturnValues(body).ToArray();
        return expressions.Any(expression => ReturnsParameter(expression, parameter)) &&
            expressions.All(expression => IsProvedValue(expression, parameter, optional));
    }

    static IEnumerable<IOperation> ReturnValues(IOperation operation)
    {
        switch (operation)
        {
            case IAnonymousFunctionOperation or ILocalFunctionOperation:
                yield break;
            case IReturnOperation { ReturnedValue: { } value }:
                yield return value;
                yield break;
        }

        foreach (var child in operation.ChildOperations)
        {
            foreach (var value in ReturnValues(child))
            {
                yield return value;
            }
        }
    }

    static bool ReassignsParameter(IOperation body, IParameterSymbol parameter) =>
        body.Descendants().Any(operation => operation switch
        {
            IAssignmentOperation assignment => ContainsParameter(assignment.Target, parameter),
            IIncrementOrDecrementOperation increment => ContainsParameter(increment.Target, parameter),
            IArgumentOperation argument when argument.Parameter?.RefKind is RefKind.Ref or RefKind.Out => ContainsParameter(argument.Value, parameter),
            IParameterReferenceOperation reference when reference.Syntax.Ancestors().OfType<RefExpressionSyntax>().Any() => IsReference(reference, parameter),
            _ => false
        });

    static bool ContainsParameter(IOperation target, IParameterSymbol parameter) =>
        target.DescendantsAndSelf().OfType<IParameterReferenceOperation>().Any(reference => IsReference(reference, parameter));

    static bool ReturnsParameter(IOperation operation, IParameterSymbol parameter) => Unwrap(operation) switch
    {
        IParameterReferenceOperation reference => IsReference(reference, parameter),
        IConditionalOperation { WhenFalse: { } whenFalse } conditional =>
            ReturnsParameter(conditional.WhenTrue, parameter) || ReturnsParameter(whenFalse, parameter),
        _ => false
    };

    static bool IsProvedValue(IOperation operation, IParameterSymbol parameter, bool optional) => Unwrap(operation) switch
    {
        IParameterReferenceOperation reference => IsReference(reference, parameter),
        IConditionalOperation { WhenFalse: { } whenFalse } conditional =>
            IsProvedValue(conditional.WhenTrue, parameter, optional) && IsProvedValue(whenFalse, parameter, optional),
        ILiteralOperation literal => optional && literal.Syntax.IsKind(SyntaxKind.NullLiteralExpression),
        _ => false
    };

    static IOperation Unwrap(IOperation operation) => operation switch
    {
        IParenthesizedOperation parenthesized => Unwrap(parenthesized.Operand),
        IConversionOperation { IsImplicit: true, Conversion.IsIdentity: true } conversion => Unwrap(conversion.Operand),
        IConversionOperation { IsImplicit: true, Conversion.IsUserDefined: false, Operand: ILiteralOperation literal }
            when literal.Syntax.IsKind(SyntaxKind.NullLiteralExpression) => literal,
        _ => operation
    };

    static bool IsReference(IParameterReferenceOperation reference, IParameterSymbol parameter) =>
        SymbolEqualityComparer.Default.Equals(reference.Parameter, parameter);
}
