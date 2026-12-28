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
    static bool HasUnprovedSessionTransfers(IMethodSymbol method, DotNetProjectCompilation project, WolverineProvedSessionWrites? provedWrites = null) =>
        WolverineMethodSyntax.Declarations(method, project).Any(declaration =>
            declaration.Declaration.DescendantNodes().OfType<ExpressionSyntax>().Any(expression =>
                provedWrites?.ContainsReceiver(expression) != true && IsSessionEscape(expression, declaration.SemanticModel))) || HasUnfollowedSessionMember(method, project);

    // Check where each session value goes, including ones buried inside an argument, initializer or closure.
    static bool IsSessionEscape(ExpressionSyntax expression, SemanticModel model) =>
        IsValueExpression(expression, model) &&
        (IsSessionBoundValue(expression, model) || IsSessionMethodGroup(expression, model)) &&
        model.GetConstantValue(expression) is not { HasValue: true, Value: null } &&
        !IsAllowedSessionUse(expression, model);

    static bool IsValueExpression(ExpressionSyntax expression, SemanticModel model) => expression.Parent switch
    {
        MemberAccessExpressionSyntax access when access.Name == expression => false,
        MemberBindingExpressionSyntax binding when binding.Name == expression => false,
        NameColonSyntax or NameEqualsSyntax => false,
        _ => !expression.IsKind(SyntaxKind.NullLiteralExpression) &&
            model.GetSymbolInfo(expression).Symbol is not (ITypeSymbol or INamespaceSymbol or IAliasSymbol)
    };

    static bool IsSessionBoundValue(ExpressionSyntax expression, SemanticModel model)
    {
        var types = model.GetTypeInfo(expression);
        return IsSessionContract(types.Type) || IsSessionContract(types.ConvertedType) || IsSessionBoundProperty(expression, model);
    }

    // Store and connection properties can expose persistence without implementing a session interface.
    static bool IsSessionBoundProperty(ExpressionSyntax expression, SemanticModel model)
    {
        if (expression is ConditionalAccessExpressionSyntax conditional)
        {
            return IsSessionBoundProperty(conditional.WhenNotNull, model);
        }

        return model.GetSymbolInfo(expression).Symbol is IPropertySymbol property &&
            property.Type.IsReferenceType && property.Type.SpecialType is not SpecialType.System_String &&
            SessionReceiver(expression) is { } receiver && IsSessionBoundValue(receiver, model);
    }

    static bool IsSessionMethodGroup(ExpressionSyntax expression, SemanticModel model) =>
        !IsInvocationTarget(expression) && model.GetSymbolInfo(expression).Symbol is IMethodSymbol &&
        SessionReceiver(expression) is { } receiver && IsSessionBoundValue(receiver, model);

    static bool IsAllowedSessionUse(ExpressionSyntax expression, SemanticModel model)
    {
        if (SessionWrapper(expression, model) is { } wrapper)
        {
            return IsAllowedSessionUse(wrapper, model);
        }

        return IsUnderNameof(expression, model) || IsAllowedSessionPosition(expression, model);
    }

    static bool IsAllowedSessionPosition(ExpressionSyntax expression, SemanticModel model) => expression.Parent switch
    {
        MemberAccessExpressionSyntax access => access.Expression == expression && IsAllowedSessionReceiver(access, model),
        ConditionalAccessExpressionSyntax access => IsAllowedConditionalReceiver(expression, access, model),
        ArgumentSyntax argument => IsAllowedSessionArgument(argument, model),
        EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax variable } => IsSessionLocal(model.GetDeclaredSymbol(variable)),
        AssignmentExpressionSyntax assignment when assignment.IsKind(SyntaxKind.SimpleAssignmentExpression) =>
            IsAllowedSessionAssignment(expression, assignment, model),
        ExpressionStatementSyntax => true,
        _ => IsNullCheck(expression, model)
    };

    static bool IsAllowedConditionalReceiver(ExpressionSyntax expression, ConditionalAccessExpressionSyntax access, SemanticModel model) =>
        access.Expression == expression && IsAllowedSessionReceiver(FirstConditionalMember(access.WhenNotNull), model);

    static ExpressionSyntax? SessionWrapper(ExpressionSyntax expression, SemanticModel model) => expression.Parent switch
    {
        ParenthesizedExpressionSyntax parenthesized => parenthesized,
        PostfixUnaryExpressionSyntax unary when unary.IsKind(SyntaxKind.SuppressNullableWarningExpression) => unary,
        CastExpressionSyntax cast when IsSessionContract(model.GetTypeInfo(cast).Type) => cast,
        BinaryExpressionSyntax binary when IsTransparentSessionBinary(binary, model) => binary,
        _ => BranchWrapper(expression)
    };

    static ExpressionSyntax? BranchWrapper(ExpressionSyntax expression) => expression.Parent switch
    {
        ConditionalExpressionSyntax conditional when conditional.Condition != expression => conditional,
        SwitchExpressionArmSyntax arm when arm.Expression == expression => arm.Parent as SwitchExpressionSyntax,
        ConditionalAccessExpressionSyntax access when access.WhenNotNull == expression => access,
        _ => null
    };

    static bool IsTransparentSessionBinary(BinaryExpressionSyntax binary, SemanticModel model) => binary.Kind() switch
    {
        SyntaxKind.CoalesceExpression => true,
        SyntaxKind.AsExpression => IsSessionContract(model.GetTypeInfo(binary).Type),
        _ => false
    };

    static bool IsAllowedSessionReceiver(ExpressionSyntax member, SemanticModel model) => model.GetSymbolInfo(member).Symbol switch
    {
        IPropertySymbol property => IsMartenSessionMember(property),
        IMethodSymbol method => !IsInvocationTarget(member) || IsMartenSessionMember(method) ||
            (member.Parent is InvocationExpressionSyntax invocation && IsProvedSessionConsumer(invocation, method, model)),
        _ => false
    };

    static bool IsMartenSessionMember(ISymbol member)
    {
        var declared = member is IMethodSymbol { ReducedFrom: { } extension } ? extension : member;
        var ns = declared.ContainingNamespace.ToDisplayString();
        return string.Equals(ns, "Marten", StringComparison.Ordinal) || string.Equals(ns, "JasperFx.Events", StringComparison.Ordinal) ||
            ns.StartsWith("Marten.", StringComparison.Ordinal) || ns.StartsWith("JasperFx.Events.", StringComparison.Ordinal);
    }

    static ExpressionSyntax FirstConditionalMember(ExpressionSyntax expression) => expression switch
    {
        InvocationExpressionSyntax invocation => FirstConditionalMember(invocation.Expression),
        MemberAccessExpressionSyntax access => FirstConditionalMember(access.Expression),
        ConditionalAccessExpressionSyntax access => FirstConditionalMember(access.Expression),
        _ => expression
    };

    static bool IsInvocationTarget(ExpressionSyntax expression) =>
        expression.Parent is InvocationExpressionSyntax invocation && invocation.Expression == expression;

    static ExpressionSyntax? SessionReceiver(ExpressionSyntax target) => target switch
    {
        MemberAccessExpressionSyntax access => access.Expression,
        MemberBindingExpressionSyntax => target.Ancestors().OfType<ConditionalAccessExpressionSyntax>()
            .FirstOrDefault(access => access.WhenNotNull.Span.Contains(target.Span))?.Expression,
        _ => null
    };

    static bool IsAllowedSessionArgument(ArgumentSyntax argument, SemanticModel model) =>
        argument.RefKindKeyword.IsKind(SyntaxKind.None) && argument.Parent?.Parent is InvocationExpressionSyntax invocation &&
        IsProvedSessionConsumer(invocation, model.GetSymbolInfo(invocation).Symbol as IMethodSymbol, model);

    static bool IsAllowedSessionAssignment(ExpressionSyntax expression, AssignmentExpressionSyntax assignment, SemanticModel model) =>
        assignment.Left == expression || IsSessionLocal(model.GetSymbolInfo(assignment.Left).Symbol) ||
        model.GetOperation(assignment.Left) is IDiscardOperation;

    static bool IsSessionLocal(ISymbol? symbol) => symbol is ILocalSymbol { RefKind: RefKind.None } local && IsSessionContract(local.Type);

    static bool IsNullCheck(ExpressionSyntax expression, SemanticModel model) => expression.Parent switch
    {
        BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.EqualsExpression) || binary.IsKind(SyntaxKind.NotEqualsExpression) =>
            IsNullComparison(expression, binary, model),
        IsPatternExpressionSyntax pattern when pattern.Expression == expression => IsNullPattern(pattern.Pattern),
        _ => false
    };

    static bool IsNullComparison(ExpressionSyntax expression, BinaryExpressionSyntax binary, SemanticModel model) =>
        model.GetSymbolInfo(binary).Symbol is not IMethodSymbol { MethodKind: MethodKind.UserDefinedOperator } &&
        model.GetConstantValue(binary.Left == expression ? binary.Right : binary.Left) is { HasValue: true, Value: null };

    static bool IsNullPattern(PatternSyntax pattern) => pattern switch
    {
        ConstantPatternSyntax constant => constant.Expression.IsKind(SyntaxKind.NullLiteralExpression),
        UnaryPatternSyntax unary => IsNullPattern(unary.Pattern),
        ParenthesizedPatternSyntax parenthesized => IsNullPattern(parenthesized.Pattern),
        RecursivePatternSyntax { Type: null, PositionalPatternClause: null, PropertyPatternClause.Subpatterns.Count: 0, Designation: null } => true,
        _ => false
    };

    static bool IsUnderNameof(ExpressionSyntax expression, SemanticModel model) =>
        expression.Ancestors().OfType<InvocationExpressionSyntax>().Any(invocation => invocation.Expression is IdentifierNameSyntax name &&
            string.Equals(name.Identifier.ValueText, "nameof", StringComparison.Ordinal) && model.GetOperation(invocation) is INameOfOperation);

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
}
