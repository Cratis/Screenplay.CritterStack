// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Screenplay.Generation.DotNet;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Cratis.CritterStack.Screenplay.Wolverine;

internal static partial class WolverineFacts
{
    // This routes possible session-write workflows to the integration gate. It is not the proof.
    static bool IsSessionWriteCandidate(IMethodSymbol method, DotNetProjectCompilation project) =>
        WolverineMethodSyntax.Declarations(method, project).Any(declaration =>
            declaration.Declaration.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(call => IsSessionWriteCandidate(call, declaration.SemanticModel))) ||
        UsesHierarchySession(method, project, rejectUnavailable: false);

    static bool IsSessionWriteCandidate(InvocationExpressionSyntax call, SemanticModel model) =>
        model.GetOperation(call) is IInvocationOperation invocation &&
        invocation.TargetMethod.Name is not ("SaveChangesAsync" or "Delete") && !IsSessionRead(invocation.TargetMethod) &&
        IsSessionOperation(
            invocation,
            invocation.TargetMethod.ReducedFrom ?? invocation.TargetMethod,
            SessionReceiver(call.Expression) is { } receiver && IsSessionBoundValue(receiver, model));

    static bool UsesHierarchySession(IMethodSymbol method, DotNetProjectCompilation project, bool rejectUnavailable) =>
        WolverineMethodSyntax.Declarations(method, project).Any(declaration =>
            declaration.Declaration.DescendantNodes().OfType<ExpressionSyntax>()
                .Select(expression => declaration.SemanticModel.GetSymbolInfo(expression).Symbol)
                .Any(member => member is not null && IsHierarchyHelper(member, method.ContainingType) && HasHierarchySessionUse(
                    member,
                    method.ContainingType,
                    project,
                    rejectUnavailable,
                    [with(SymbolEqualityComparer.Default), method.OriginalDefinition])));

    static bool HasHierarchySessionUse(
        ISymbol member,
        INamedTypeSymbol entryPointType,
        DotNetProjectCompilation project,
        bool rejectUnavailable,
        HashSet<ISymbol> visited)
    {
        if (!visited.Add(member.OriginalDefinition))
        {
            return false;
        }

        var declarations = member.OriginalDefinition.DeclaringSyntaxReferences.Where(reference => project.AuthoredSyntaxTrees.Contains(reference.SyntaxTree)).ToArray();
        return (rejectUnavailable && declarations.Length == 0) || declarations.Any(reference =>
            HasHierarchySessionUse(reference.GetSyntax(), entryPointType, project, rejectUnavailable, visited));
    }

    static bool HasHierarchySessionUse(
        SyntaxNode body,
        INamedTypeSymbol entryPointType,
        DotNetProjectCompilation project,
        bool rejectUnavailable,
        HashSet<ISymbol> visited)
    {
        var model = project.Compilation.GetSemanticModel(body.SyntaxTree);
        return body.DescendantNodes().OfType<ExpressionSyntax>().Any(expression =>
            (rejectUnavailable ? IsSessionValue(expression, model) : expression is InvocationExpressionSyntax call && IsSessionWriteCandidate(call, model)) ||
            (model.GetSymbolInfo(expression).Symbol is { } member && IsHierarchyHelper(member, entryPointType) &&
                HasHierarchySessionUse(member, entryPointType, project, rejectUnavailable, visited)));
    }

    static bool IsHierarchyHelper(ISymbol member, INamedTypeSymbol entryPointType) =>
        (member is IMethodSymbol { MethodKind: MethodKind.Ordinary } or IPropertySymbol) && member.ContainingType.SpecialType != SpecialType.System_Object &&
        SessionMemberHierarchy(entryPointType).Any(type => SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, member.ContainingType.OriginalDefinition));

    static bool IsSessionValue(ExpressionSyntax expression, SemanticModel model) =>
        IsValueExpression(expression, model) && (IsSessionBoundValue(expression, model) || IsSessionMethodGroup(expression, model));

    static bool HasIntegrationSessionWriteProof(WolverineFactScope scope, StateChangeShape shape, IParameterSymbol? request, bool isHttpEndpoint)
    {
        var project = scope.Project;
        var method = shape.Method;
        return shape.ProvedSessionWrites is { } proof && !IsPartialIntegrationMethod(method) &&
            (request is null || IsAuthoredStateType(request.Type, project)) &&
            (proof.EventTypes.Count > 0 || (isHttpEndpoint && proof.DocumentTypes.Count > 0)) &&
            !HasOtherSessionWriteInputs(shape, project, proof) && !HasOtherSessionWriteConsequences(shape, project) &&
            HasConsistentSessionWriteEffects(shape, proof) &&
            !HasUnsupportedPersistenceApi(scope, method, provedWrites: proof) && HasOnlyProvedEventOperations(shape, project) &&
            !HasUnprovedPipeline(
                scope,
                method,
                request?.Type ?? method.ContainingType,
                isHttpEndpoint,
                proof.HasUnprovedStage);
    }

    static bool HasOtherSessionWriteInputs(StateChangeShape shape, DotNetProjectCompilation project, WolverineProvedSessionWrites proof) =>
        shape.AggregateWorkflow || shape.Dcb is not null || HasMartenAggregateWorkflow(shape.Method, project) ||
        HasNativeDeciderAttribute(shape.Method, project, isMartenAggregate: true) || HasSessionWriteStoreOverride(shape.Method) ||
        HasMessageBusDependency(shape.Method.ContainingType) ||
        shape.Method.Parameters.Any(parameter => HasUnsupportedBoundary(parameter, project) || IsStateInputParameter(parameter, project) ||
            IsPersistenceBoundParameter(parameter) || IsOtherSessionService(parameter, project, proof));

    static bool IsOtherSessionService(IParameterSymbol parameter, DotNetProjectCompilation project, WolverineProvedSessionWrites proof) =>
        !proof.IsMessagingParameter(parameter) && (IsMessageBusParameter(parameter) ||
            (IsMartenType(parameter.Type) && !IsExactNativeType(parameter.Type, WellKnownTypes.MartenDocumentSession, project)));

    static bool HasOtherSessionWriteConsequences(StateChangeShape shape, DotNetProjectCompilation project) =>
        HasReturnedMartenOperation(shape.Method) || CreatesEventCollection(shape.Method, project) || HasUnprovedReturns(shape, project) ||
        shape.ReturnEvents.Count > 0 || shape.Yields.Count > 0 || shape.OutgoingMessages.Count > 0 ||
        shape.ReturnConsequences.Any(consequence => consequence.Kind != WolverineReturnConsequenceKind.HttpResponse) ||
        shape.StreamBindings.Count > 0 || shape.AppendDiscovery.HasDirectWrite;

    // Discovery stays the source of emitted productions, but an effect the proof did not see disqualifies the entire entry point.
    static bool HasConsistentSessionWriteEffects(StateChangeShape shape, WolverineProvedSessionWrites proof)
    {
        HashSet<ITypeSymbol> discovered = [with(SymbolEqualityComparer.Default), .. shape.BodyEvents, .. shape.SessionAppends.Select(append => append.EventType)];
        return discovered.SetEquals(proof.EventTypes) && proof.MatchesMessaging(shape.BusConsequences);
    }

    static bool HasSessionWriteStoreOverride(IMethodSymbol method) =>
        DotNetSymbols.HasAttributeAssignableTo(method, WellKnownTypes.WolverineMartenStoreAttribute) ||
        method.Parameters.Any(parameter => DotNetSymbols.HasAttributeAssignableTo(parameter, WellKnownTypes.WolverineMartenStoreAttribute)) ||
        SessionMemberHierarchy(method.ContainingType).Any(type => DotNetSymbols.HasAttributeAssignableTo(type, WellKnownTypes.WolverineMartenStoreAttribute));

    static bool HasSessionWriteStageUse(IMethodSymbol stage, DotNetProjectCompilation project) =>
        HasMessageBusDependency(stage.ContainingType) ||
        stage.Parameters.Any(parameter => IsSessionContract(parameter.Type)) || HasUnprovedSessionCalls(stage, project) ||
        HasUnfollowedSessionMember(stage, project) || UsesHierarchySession(stage, project, rejectUnavailable: true) ||
        WolverineMethodSyntax.Declarations(stage, project).Any(declaration =>
            declaration.Declaration.DescendantNodes().OfType<ExpressionSyntax>().Any(expression => IsSessionValue(expression, declaration.SemanticModel)));
}
