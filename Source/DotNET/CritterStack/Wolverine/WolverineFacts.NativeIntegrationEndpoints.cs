// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.Marten;
using Cratis.Screenplay.Generation;
using Cratis.Screenplay.Generation.DotNet;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Cratis.CritterStack.Screenplay.Wolverine;

/// <summary>
/// Source-native emission of HTTP command endpoints with proved Marten effects.
/// </summary>
internal static partial class WolverineFacts
{
    static void EmitIntegrationEndpoints(
        WolverineFactScope scope,
        DotNetAnalysisContext context,
        WolverineHandlerDiscoveryPolicy policy,
        WolverineValidationAuthorizationDiscoveryResult validation,
        BackendOwnership defaultOwnership)
    {
        var store = new IntegrationEndpointStore(defaultOwnership, new(() => HasUnconfiguredGuidStore(context, scope.Subjects)));
        var endpoints = ObserveEntryPoints(scope.Project, policy)
            .Select(entry => entry.Endpoint)
            .OfType<HttpEndpoint>();
        foreach (var endpoint in endpoints)
        {
            if (endpoint.IsQuery)
            {
                EmitIntegrationQueryForDefaultStore(scope, context, endpoint, validation, defaultOwnership);
            }
            else
            {
                EmitIntegrationEndpoint(scope, context, endpoint, validation, store);
            }
        }
    }

    /// <summary>Distinguishes stream starts from other returned operations to apply the stream-specific proof.</summary>
    /// <param name="method">The endpoint.</param>
    /// <param name="project">The project compilation.</param>
    /// <returns>Whether the endpoint has a stream-start result.</returns>
    static bool HasStreamStartResult(IMethodSymbol method, DotNetProjectCompilation project) =>
        HasReturnedMartenOperation(method) &&
        (WolverineReturnTypes.CreatedValues(method).Any(IsStreamStartResult) || CallsStreamStart(method, project));

    static bool CallsStreamStart(IMethodSymbol method, DotNetProjectCompilation project) =>
        WolverineMethodSyntax.Declarations(method, project).Any(declaration =>
            declaration.Declaration.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(invocation =>
                declaration.SemanticModel.GetSymbolInfo(invocation).Symbol is IMethodSymbol called &&
                string.Equals(called.Name, "StartStream", StringComparison.Ordinal) && IsExactNativeType(called.ContainingType, WellKnownTypes.WolverineMartenOps, project)));

    static bool IsStreamStartResult(ITypeSymbol type) => type switch
    {
        IArrayTypeSymbol array => IsStreamStartResult(array.ElementType),
        INamedTypeSymbol named => WolverineReturnTypes.IsAssignableTo(named, WellKnownTypes.WolverineStartStream) ||
            named.AllInterfaces.Append(named).Any(contract =>
                contract.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T &&
                contract.TypeArguments[0] is INamedTypeSymbol element && WolverineReturnTypes.IsAssignableTo(element, WellKnownTypes.WolverineStartStream)),
        _ => false
    };

    static void EmitIntegrationEndpoint(
        WolverineFactScope scope,
        DotNetAnalysisContext context,
        HttpEndpoint endpoint,
        WolverineValidationAuthorizationDiscoveryResult validation,
        IntegrationEndpointStore store)
    {
        var startsStream = HasStreamStartResult(endpoint.Method, scope.Project);
        var returnsOperation = HasReturnedMartenOperation(endpoint.Method);
        if (!returnsOperation && !HasMartenAggregateWorkflow(endpoint.Method, scope.Project) &&
            !IsSessionWriteCandidate(endpoint.Method, scope.Project))
        {
            return;
        }

        var legacy = scope.WithOwnership(BackendOwnership.Legacy);
        var stages = EndpointStages(legacy, endpoint);
        var command = DescribeEndpointCommand(legacy, endpoint);

        // The Wolverine adapter emits an exact document delete whatever attributes it carries.
        if (!startsStream && stages.Count == 0 && IsDocumentDeleteEndpointCommand(legacy, command))
        {
            return;
        }

        var firstFact = scope.Facts.Count;
        if (UsesDefaultMartenStore(scope, endpoint.Method, store.Ownership) && HasIntegrationEndpointProof(legacy, command, (returnsOperation, startsStream), store.HasPlainGuidIdentity))
        {
            AnalyzeWithSlicePattern(scope, endpoint.Method, endpoint, owned =>
                EmitEndpointCommand(
                    owned,
                    owned.WithOwnership(BackendOwnership.Legacy),
                    context,
                    command,
                    stages,
                    validation,
                    supported: true,
                    deletesDocuments: false,
                    handledCommands: []));
        }

        if (scope.Facts.Count == firstFact)
        {
            var reason = IsSessionWriteCandidate(endpoint.Method, scope.Project) switch
            {
                true => "could not prove its session writes and save",
                _ when returnsOperation && !startsStream => "could not prove its returned Marten operation",
                _ => "could not prove its complete aggregate workflow"
            };
            ReportOmittedIntegrationEndpoint(scope, endpoint, reason, "command");
        }
    }

    static bool HasIntegrationEndpointProof(
        WolverineFactScope scope,
        EndpointCommand command,
        (bool ReturnsOperation, bool StartsStream) returnEffects,
        Lazy<bool> guidDefaultStore)
    {
        var project = scope.Project;
        var method = command.Endpoint.Method;
        var shape = command.Shape;
        var request = RequestParameter(method, project);
        if (HasUnprovedEndpointInvocation(scope, command.Endpoint, request))
        {
            return false;
        }

        if (IsSessionWriteCandidate(command.Endpoint.Method, project))
        {
            return HasIntegrationSessionWriteProof(scope, shape, request, isHttpEndpoint: true);
        }

        if (returnEffects.StartsStream)
        {
            return HasEndpointStreamStartProof(scope, shape);
        }

        if (returnEffects.ReturnsOperation)
        {
            return HasEndpointDocumentOperationProof(scope, shape);
        }

        if (shape.ParameterBindings.Count > 0 && HasMartenStreamEndpointProof(scope, command, request, guidDefaultStore))
        {
            return true;
        }

        if (HasUnprovedEndpointEffects(scope, shape))
        {
            return false;
        }

        if (NeedsEventSourcingProof(shape, project, isMartenAggregate: true))
        {
            return HasNativeDeciderProof(shape, request, project, isHttpEndpoint: true, isMartenAggregate: true);
        }

        return method.Parameters.Any(parameter => HasExactNativeAttribute(parameter, WellKnownTypes.WolverineLegacyReadAggregateAttribute, project)) &&
            (command.CommandType is not { } commandType || !ForwardsOnlyCommand(project, shape, commandType));
    }

    static bool HasEndpointStreamStartProof(WolverineFactScope scope, StateChangeShape shape) =>
        shape.ProvedStreamStart is { Slot: 1 } &&
        shape.ReturnConsequences is [{ Kind: WolverineReturnConsequenceKind.HttpResponse } response, _] &&
        WolverineReturnConsequences.WritesResponseBody(shape.Method, response.Type) &&
        HasIntegrationStreamStartProof(scope, shape);

    static bool HasEndpointDocumentOperationProof(WolverineFactScope scope, StateChangeShape shape) =>
        shape.ProvedDocumentOperation is { } operation && HasIntegrationDocumentOperationProof(scope, shape) &&
        ((operation.Slot == 0 && shape.ReturnConsequences.Count == 1) ||
            (operation.Slot == 1 && shape.ReturnConsequences is [{ Kind: WolverineReturnConsequenceKind.HttpResponse } response, _] &&
                WolverineReturnConsequences.WritesResponseBody(shape.Method, response.Type)));

    // Wolverine throws for an [AggregateHandler] that has no request to find the stream identity on.
    static bool HasUnprovedEndpointInvocation(WolverineFactScope scope, HttpEndpoint endpoint, IParameterSymbol? request) =>
        !HasExactCommandVerb(endpoint, scope.Project) ||
        (request is null && HasNativeDeciderAttribute(endpoint.Method, scope.Project, isMartenAggregate: true)) ||
        HasUnprovedPipeline(scope, endpoint.Method, request?.Type ?? endpoint.Method.ContainingType, isHttpEndpoint: true);

    static bool HasUnprovedEndpointEffects(WolverineFactScope scope, StateChangeShape shape) =>
        HasUnprovedAggregateEffects(scope, shape) ||
        (shape.ProvedReturnedEvents is null && CreatesEventCollection(shape.Method, scope.Project)) ||
        !shape.ReturnConsequences.All(_ => _.Slot == shape.ProvedReturnedEvents?.Slot || _.Kind is WolverineReturnConsequenceKind.HttpResponse
            or WolverineReturnConsequenceKind.Cascade
            or WolverineReturnConsequenceKind.OutgoingMessages
            or WolverineReturnConsequenceKind.PersistedEvent);

    static void ReportOmittedIntegrationEndpoint(WolverineFactScope scope, HttpEndpoint endpoint, string reason, string subjectKind) => ReportIntegrationOmission(
        scope,
        endpoint.Method,
        $"HTTP {endpoint.Verb} endpoint '{endpoint.Method.ContainingType.Name}.{endpoint.Method.Name}' is not emitted because the Wolverine-Marten adapter {reason}",
        subjectKind,
        "Wolverine-Marten HTTP endpoint");

    sealed record IntegrationEndpointStore(BackendOwnership Ownership, Lazy<bool> HasPlainGuidIdentity);
}
