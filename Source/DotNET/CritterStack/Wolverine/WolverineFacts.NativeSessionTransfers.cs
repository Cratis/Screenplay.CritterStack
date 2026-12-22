// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.Marten;
using Cratis.Screenplay.Generation.DotNet;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Cratis.CritterStack.Screenplay.Wolverine;

internal static partial class WolverineFacts
{
    static bool HasUnprovedSessionTransfers(IMethodSymbol method, DotNetProjectCompilation project) =>
        WolverineMethodSyntax.Declarations(method, project).Any(declaration =>
            HasUnprovedSessionTransfers(new WolverineMethodScope(declaration.Declaration, declaration.SemanticModel, project)));

    static bool HasUnprovedSessionTransfers(WolverineMethodScope scope) =>
        scope.Declaration.DescendantNodes().Any(node => node switch
        {
            InvocationExpressionSyntax invocation => TransfersSession(invocation, scope),
            BaseObjectCreationExpressionSyntax creation when scope.Model.GetTypeInfo(creation).Type?.TypeKind != TypeKind.Delegate =>
                creation.ArgumentList?.Arguments.Any(argument => CarriesSession(argument.Expression, scope)) == true,
            ElementAccessExpressionSyntax access => access.ArgumentList.Arguments.Any(argument => CarriesSession(argument.Expression, scope)),
            _ => false
        });

    static bool TransfersSession(InvocationExpressionSyntax invocation, WolverineMethodScope scope)
    {
        var model = scope.Model;
        var called = model.GetSymbolInfo(invocation).Symbol as IMethodSymbol;
        if (IsProvedSessionConsumer(invocation, called, model))
        {
            return false;
        }

        return invocation.ArgumentList.Arguments.Any(argument => CarriesSession(argument.Expression, scope)) ||
            TransfersSessionThroughReceiver(invocation, called, scope);
    }

    static bool TransfersSessionThroughReceiver(InvocationExpressionSyntax invocation, IMethodSymbol? called, WolverineMethodScope scope) =>
        called switch
        {
            { ReducedFrom: not null } => SessionReceiver(invocation.Expression) is { } receiver && CarriesSession(receiver, scope),
            { MethodKind: MethodKind.DelegateInvoke } => CarriesSession(invocation.Expression, scope),
            _ => false
        };

    static bool IsProvedSessionConsumer(InvocationExpressionSyntax invocation, IMethodSymbol? called, SemanticModel model) =>
        called is null
            ? model.GetOperation(invocation) is INameOfOperation
            : IsSessionRead(called.ReducedFrom ?? called) || IsHarmlessSessionConsumer(called) ||
              MartenCompiledQueryDiscovery.TryObserve(invocation, model, out _);

    static bool IsHarmlessSessionConsumer(IMethodSymbol called) => DotNetSubjectIds.MetadataName(called.ContainingType) switch
    {
        "System.Object" => string.Equals(called.Name, "ReferenceEquals", StringComparison.Ordinal),
        "System.ArgumentNullException" => string.Equals(called.Name, "ThrowIfNull", StringComparison.Ordinal),
        "System.GC" => string.Equals(called.Name, "KeepAlive", StringComparison.Ordinal),
        _ => false
    };

    static bool CarriesSession(ExpressionSyntax expression, WolverineMethodScope scope) =>
        CarriesSession(expression, scope, new HashSet<ILocalSymbol>(SymbolEqualityComparer.Default));

    // Follow values, not every descendant: passing the result of a direct read is not passing the session used to perform it.
    static bool CarriesSession(ExpressionSyntax expression, WolverineMethodScope scope, HashSet<ILocalSymbol> visited) =>
        IsSessionContract(scope.Model.GetTypeInfo(expression).Type) || expression switch
        {
            BaseObjectCreationExpressionSyntax creation => DelegateCarriesSession(creation, scope, visited),
            MemberAccessExpressionSyntax member => IsSessionMethodGroup(member, scope, visited),
            IdentifierNameSyntax identifier => LocalCarriesSession(identifier, scope, visited),
            TupleExpressionSyntax tuple => tuple.Arguments.Any(argument => CarriesSession(argument.Expression, scope, visited)),
            _ => SessionValueParts(expression).Any(part => CarriesSession(part, scope, visited))
        };

    static IEnumerable<ExpressionSyntax> SessionValueParts(ExpressionSyntax expression) => expression switch
    {
        ConditionalExpressionSyntax conditional => [conditional.WhenTrue, conditional.WhenFalse],
        SwitchExpressionSyntax @switch => @switch.Arms.Select(arm => arm.Expression),
        BinaryExpressionSyntax binary => BinarySessionValueParts(binary),
        _ => UnwrappedSessionValue(expression)
    };

    static IEnumerable<ExpressionSyntax> UnwrappedSessionValue(ExpressionSyntax expression) => expression switch
    {
        ParenthesizedExpressionSyntax parenthesized => [parenthesized.Expression],
        PostfixUnaryExpressionSyntax suppression when suppression.IsKind(SyntaxKind.SuppressNullableWarningExpression) => [suppression.Operand],
        CastExpressionSyntax cast => [cast.Expression],
        _ => []
    };

    static IEnumerable<ExpressionSyntax> BinarySessionValueParts(BinaryExpressionSyntax binary) => binary.Kind() switch
    {
        SyntaxKind.AsExpression => [binary.Left],
        SyntaxKind.CoalesceExpression => [binary.Left, binary.Right],
        _ => []
    };

    static bool DelegateCarriesSession(BaseObjectCreationExpressionSyntax creation, WolverineMethodScope scope, HashSet<ILocalSymbol> visited) =>
        scope.Model.GetTypeInfo(creation).Type?.TypeKind == TypeKind.Delegate &&
        creation.ArgumentList?.Arguments.Any(argument => CarriesSession(argument.Expression, scope, visited)) == true;

    static bool IsSessionMethodGroup(MemberAccessExpressionSyntax member, WolverineMethodScope scope, HashSet<ILocalSymbol> visited) =>
        scope.Model.GetSymbolInfo(member).Symbol is IMethodSymbol && CarriesSession(member.Expression, scope, visited);

    static ExpressionSyntax? SessionReceiver(ExpressionSyntax target) => target switch
    {
        MemberAccessExpressionSyntax access => access.Expression,
        MemberBindingExpressionSyntax => target.FirstAncestorOrSelf<ConditionalAccessExpressionSyntax>()?.Expression,
        _ => null
    };

    static bool LocalCarriesSession(IdentifierNameSyntax identifier, WolverineMethodScope scope, HashSet<ILocalSymbol> visited)
    {
        if (scope.Model.GetSymbolInfo(identifier).Symbol is not ILocalSymbol local || !visited.Add(local))
        {
            return false;
        }

        var variable = local.DeclaringSyntaxReferences.SingleOrDefault()?.GetSyntax() as VariableDeclaratorSyntax;
        return HasSessionInitializer(variable, scope, visited) || HasSessionAssignment(local, scope, visited);
    }

    static bool HasSessionInitializer(VariableDeclaratorSyntax? variable, WolverineMethodScope scope, HashSet<ILocalSymbol> visited) =>
        variable?.Initializer?.Value is { } initializer && CarriesSession(initializer, scope, visited);

    static bool HasSessionAssignment(ILocalSymbol local, WolverineMethodScope scope, HashSet<ILocalSymbol> visited) =>
        scope.Declaration.DescendantNodes().OfType<AssignmentExpressionSyntax>().Any(assignment =>
            SymbolEqualityComparer.Default.Equals(scope.Model.GetSymbolInfo(assignment.Left).Symbol, local) &&
            CarriesSession(assignment.Right, scope, visited));
}
