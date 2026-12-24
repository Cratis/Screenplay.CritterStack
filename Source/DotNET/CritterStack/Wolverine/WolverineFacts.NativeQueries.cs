// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.CritterStack.Screenplay.Marten;
using Cratis.Screenplay.Generation;
using Cratis.Screenplay.Generation.DotNet;
using Microsoft.CodeAnalysis;

namespace Cratis.CritterStack.Screenplay.Wolverine;

/// <summary>
/// Source-native emission of HTTP queries with supported Wolverine reads.
/// </summary>
internal static partial class WolverineFacts
{
    static void EmitNativeQuery(
        WolverineFactScope scope,
        DotNetAnalysisContext context,
        HttpEndpoint endpoint,
        WolverineValidationAuthorizationDiscoveryResult validation)
    {
        if (!endpoint.Method.Parameters.Any(IsPersistenceBoundParameter))
        {
            scope = scope.WithOwnership(BackendOwnership.Legacy);
        }

        var project = scope.Project;
        var method = endpoint.Method;
        var stages = EndpointStages(scope, endpoint);
        var subject = MethodSubject(project, method, "query");
        var compiledQueries = MartenCompiledQueryDiscovery.Discover(method, subject, project, scope.Adapter, scope.Subjects);
        if (compiledQueries.Links.Count > 0 ||
            compiledQueries.Diagnostics.Count > 0 ||
            HasUnsupportedPersistenceApi(scope, method) ||
            IsAggregateWorkflow(method) ||
            method.Parameters.Any(parameter => IsReadModelParameter(parameter, project) ||
                IsUnsupportedStateInput(parameter, project) || HasUnsupportedBoundary(parameter, project)) ||
            stages.Any(stage => StageHasUnprovedConsequences(scope, stage)))
        {
            scope.Diagnostics.Add(NativeOmitted(
                $"HTTP {endpoint.Verb} query endpoint '{method.ContainingType.Name}.{method.Name}' has persistence, state-input or Marten reads",
                MethodEvidence(method, project, scope.Adapter, EvidenceStrength.Exact, "Wolverine HTTP endpoint").Source,
                subject,
                HasMartenAggregateWorkflow(method, project)));
            return;
        }

        if (RequestParameter(method, project)?.Type is INamedTypeSymbol requestType)
        {
            scope.Diagnostics.AddRange(validation.ValidationDiagnostics(method, requestType, subject, isHttpEndpoint: true));
        }

        scope.Diagnostics.AddRange(validation.AuthorizationDiagnostics(method, subject));
        if (ObserveQuery(project, endpoint) is not { } observation)
        {
            return;
        }

        var result = QueryArtifacts(project, context, scope.Options, scope.Adapter).Emit(observation, scope.Ownership);
        foreach (var fact in result.Facts)
        {
            AddNativeFact(scope.Facts, fact);
        }

        scope.Placements.AddRange(result.Placements ?? []);
        scope.Diagnostics.AddRange(result.Diagnostics);
        if (!scope.Ownership.CanEmit)
        {
            return;
        }

        AddPersistenceBoundReads(scope, subject, method, aggregateParameter: null, unscopedSource: true);
        AddResolvedCompoundStageConsequences(scope, subject, method, stages);
    }
}
